using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Eidolon.Modeling
{
    public class ModelingResultStore
    {
        private const string ReferencePrefix = "Reference-";

        public ModelingResultStore()
        {
        }

        public async Task<ModelingResult> ReadAsync(string requestDirectory, CancellationToken token)
        {
            string completionPath = Path.Combine(requestDirectory, "Control", "Draft.json");
            ModelingFiles.EnsurePathHasNoLinks(completionPath);
            if (File.Exists(completionPath) == false)
            {
                return null;
            }
            using JsonDocument completionDocument = await ModelingFiles.ReadControlJsonAsync(completionPath, token).ConfigureAwait(false);
            JsonElement completion = completionDocument.RootElement;
            if (completion.TryGetProperty("error", out JsonElement error) == false)
            {
                throw new InvalidDataException("Missing modeling completion state.");
            }
            string errorMessage = error.GetString();
            if (string.IsNullOrEmpty(errorMessage) == false)
            {
                throw new ModelingException(requestDirectory, new InvalidDataException(errorMessage));
            }
            if (completion.TryGetProperty("triangleCount", out JsonElement triangleCountValue) == false)
            {
                return null;
            }
            int triangleCount = triangleCountValue.GetInt32();
            if (triangleCount < 0)
            {
                throw new InvalidDataException("Invalid exported triangle count.");
            }
            string draftDirectory = Path.Combine(requestDirectory, "Draft");
            string glbPath = Path.Combine(draftDirectory, "Model.glb");
            if (HasContent(glbPath) == false)
            {
                return null;
            }
            string projectPath = string.Empty;
            if (completion.TryGetProperty("projectVersion", out JsonElement projectVersion) == true)
            {
                if (ModelingScene.IsSupportedVersion(projectVersion.GetInt32()) == false)
                {
                    return null;
                }
                projectPath = Path.Combine(draftDirectory, "Model" + ModelingService.ProjectExtension);
                if (HasContent(projectPath) == false)
                {
                    return null;
                }
            }
            string requestPath = Path.Combine(requestDirectory, "Control", "Request.json");
            using JsonDocument emptyDocument = JsonDocument.Parse("{}");
            JsonElement request = emptyDocument.RootElement;
            IReadOnlyList<ModelingReference> references = FindUnrecordedReferences(requestDirectory);
            if (HasContent(requestPath) == true)
            {
                using JsonDocument requestDocument = await ModelingFiles.ReadControlJsonAsync(requestPath, token).ConfigureAwait(false);
                request = requestDocument.RootElement.Clone();
                references = ReadReferences(request, requestDirectory);
            }
            ModelingFaceType faceType = ModelingFaceType.Triangle;
            string objPath = string.Empty;
            string materialPath = string.Empty;
            string texturePath = string.Empty;
            if (ReadText(request, "faceType") == "quad")
            {
                faceType = ModelingFaceType.Quad;
                objPath = Path.Combine(draftDirectory, "Model.obj");
                if (HasContent(objPath) == false)
                {
                    return null;
                }
                (materialPath, texturePath) = FindMaterial(draftDirectory);
            }
            return new ModelingResult(requestDirectory, projectPath, glbPath, triangleCount)
            {
                ObjPath = objPath,
                MaterialPath = materialPath,
                TexturePath = texturePath,
                FaceCount = ReadNumber(completion, "faceCount", 0),
                QuadCount = ReadNumber(completion, "quadCount", 0),
                FaceType = faceType,
                MaximumTriangleCount = ReadNumber(request, "maximumTriangleCount", 0),
                MaximumReviewRounds = ReadNumber(request, "maximumReviewRounds", ModelingInput.ReviewRoundLimit),
                Revision = ReadNumber(request, "revision", 1),
                Instructions = ReadText(request, "instructions"),
                PreviousInstructions = ReadTexts(request, "previousInstructions"),
                References = references,
                SourceProjectPath = ReadText(request, "sourceProjectPath"),
                PartsProjectPath = ReadText(request, "partsProjectPath"),
                CompletedAtUtc = File.GetLastWriteTimeUtc(completionPath),
                ReviewIncomplete = ReadFlag(completion, "reviewIncomplete"),
                ReviewStopped = ReadFlag(completion, "reviewStopped")
            };
        }

        public async Task<List<ModelingResult>> ReadRecentAsync(string modelingDirectory, int maximumCount, CancellationToken token)
        {
            List<ModelingResult> results = new();
            if (Directory.Exists(modelingDirectory) == false)
            {
                return results;
            }
            List<(string Directory, DateTime CompletedAtUtc)> candidates = new();
            foreach (string requestDirectory in Directory.EnumerateDirectories(modelingDirectory))
            {
                token.ThrowIfCancellationRequested();
                if (Guid.TryParse(Path.GetFileName(requestDirectory), out _) == false)
                {
                    continue;
                }
                if (File.Exists(Path.Combine(requestDirectory, "Failure.txt")) == true)
                {
                    continue;
                }
                string completionPath = Path.Combine(requestDirectory, "Control", "Draft.json");
                if (File.Exists(completionPath) == false)
                {
                    continue;
                }
                candidates.Add((requestDirectory, File.GetLastWriteTimeUtc(completionPath)));
            }
            foreach ((string requestDirectory, _) in candidates.OrderByDescending(candidate => candidate.CompletedAtUtc))
            {
                if (results.Count >= maximumCount)
                {
                    break;
                }
                try
                {
                    ModelingResult result = await ReadAsync(requestDirectory, token).ConfigureAwait(false);
                    if (result == null)
                    {
                        continue;
                    }
                    if (result.ProjectPath.Length == 0)
                    {
                        continue;
                    }
                    results.Add(result);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or FormatException or JsonException or ModelingException)
                {
                    // One unreadable request must not hide the other results.
                }
            }
            return results;
        }

        internal async Task<ModelingResult> FindSourceAsync(string projectPath, string modelingDirectory, CancellationToken token)
        {
            if (projectPath.Length == 0)
            {
                return null;
            }
            string draftDirectory = Path.GetDirectoryName(Path.GetFullPath(projectPath));
            if (Path.GetFileName(draftDirectory) != "Draft")
            {
                return null;
            }
            string requestDirectory = Path.GetDirectoryName(draftDirectory);
            if (string.Equals(Path.GetDirectoryName(requestDirectory), modelingDirectory, StringComparison.OrdinalIgnoreCase) == false)
            {
                return null;
            }
            ModelingResult source = await ReadAsync(requestDirectory, token).ConfigureAwait(false);
            if (source == null)
            {
                return null;
            }
            if (string.Equals(source.ProjectPath, Path.GetFullPath(projectPath), StringComparison.OrdinalIgnoreCase) == false)
            {
                return null;
            }
            return source;
        }

        internal async Task<ModelingInput> WriteRequestAsync(string requestDirectory, ModelingInput input, IReadOnlyList<ModelingReference> references, CancellationToken token)
        {
            string request = SerializeRequest(input, references);
            // The record is read back after Codex finishes. Fit it to the read limit before any call is made.
            while (Encoding.UTF8.GetByteCount(request) > ModelingFiles.MaximumControlBytes)
            {
                if (input.PreviousInstructions.Count == 0)
                {
                    throw new InvalidDataException("The modeling request is too long to record. Shorten the instructions.");
                }
                input = input.RemoveOldestInstructions();
                request = SerializeRequest(input, references);
            }
            await ModelingFiles.WriteNewTextAsync(Path.Combine(requestDirectory, "Control", "Request.json"), request, token).ConfigureAwait(false);
            return input;
        }

        private static string SerializeRequest(ModelingInput input, IReadOnlyList<ModelingReference> references)
        {
            JsonArray referenceItems = new();
            foreach (ModelingReference reference in references)
            {
                referenceItems.Add(new JsonObject { ["direction"] = reference.Direction, ["fileName"] = Path.GetFileName(reference.ImagePath) });
            }
            JsonArray previousInstructions = new();
            foreach (string instructions in input.PreviousInstructions)
            {
                previousInstructions.Add(instructions);
            }
            string faceType = "triangle";
            if (input.FaceType == ModelingFaceType.Quad)
            {
                faceType = "quad";
            }
            JsonObject request = new()
            {
                ["revision"] = input.Revision,
                ["instructions"] = input.Instructions ?? string.Empty,
                ["previousInstructions"] = previousInstructions,
                ["references"] = referenceItems,
                ["sourceProjectPath"] = input.SourceProjectPath,
                ["partsProjectPath"] = input.PartsProjectPath,
                ["faceType"] = faceType,
                ["maximumTriangleCount"] = input.MaximumTriangleCount,
                ["maximumReviewRounds"] = input.MaximumReviewRounds
            };
            return request.ToJsonString(ModelingService.PromptJsonOptions);
        }

        internal async Task PublishAsync(string requestDirectory, ModelingDraft draft, ModelingReviewOutcome reviewOutcome, CancellationToken token)
        {
            JsonObject completion = new()
            {
                ["error"] = "",
                ["triangleCount"] = draft.TriangleCount,
                ["faceCount"] = draft.FaceCount,
                ["quadCount"] = draft.QuadCount,
                ["projectVersion"] = draft.ProjectVersion
            };
            if (reviewOutcome == ModelingReviewOutcome.Incomplete)
            {
                completion["reviewIncomplete"] = true;
            }
            if (reviewOutcome == ModelingReviewOutcome.Stopped)
            {
                completion["reviewStopped"] = true;
            }
            string controlDirectory = Path.Combine(requestDirectory, "Control");
            string marker = Path.Combine(controlDirectory, "Draft.pending.json");
            await ModelingFiles.WriteNewTextAsync(marker, completion.ToJsonString(), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            Directory.Move(draft.DirectoryPath, Path.Combine(requestDirectory, "Draft"));
            File.Move(marker, Path.Combine(controlDirectory, "Draft.json"));
        }

        private static List<ModelingReference> ReadReferences(JsonElement request, string requestDirectory)
        {
            List<ModelingReference> references = new();
            if (request.TryGetProperty("references", out JsonElement items) == false)
            {
                return references;
            }
            foreach (JsonElement item in items.EnumerateArray())
            {
                string fileName = ReadText(item, "fileName");
                if (Path.GetFileName(fileName) != fileName)
                {
                    throw new InvalidDataException("A recorded modeling reference must stay in its request folder.");
                }
                string imagePath = Path.Combine(requestDirectory, fileName);
                if (HasContent(imagePath) == false)
                {
                    continue;
                }
                references.Add(new ModelingReference(ReadText(item, "direction"), imagePath));
            }
            return references;
        }

        private static List<ModelingReference> FindUnrecordedReferences(string requestDirectory)
        {
            // Results made before Request.json keep their images without view names.
            List<string> imagePaths = Directory.EnumerateFiles(requestDirectory, ReferencePrefix + "*").OrderBy(path => path, StringComparer.Ordinal).ToList();
            List<ModelingReference> references = new();
            foreach (string imagePath in imagePaths)
            {
                string direction = "reference";
                if (imagePaths.Count > 1)
                {
                    direction = "unnamed view " + (references.Count + 1).ToString(CultureInfo.InvariantCulture);
                }
                references.Add(new ModelingReference(direction, imagePath));
            }
            return references;
        }

        private static (string MaterialPath, string TexturePath) FindMaterial(string draftDirectory)
        {
            string materialPath = Path.Combine(draftDirectory, "Model.mtl");
            string texturePath = Path.Combine(draftDirectory, "Model.png");
            try
            {
                bool hasTexture = HasContent(texturePath);
                if (HasContent(materialPath) == false)
                {
                    return (string.Empty, string.Empty);
                }
                // The image is useless without the material file that names it, and a painted material is incomplete without its image.
                if (ModelingMaterialFile.GetState(materialPath) != ModelingMaterialState.Usable)
                {
                    return (string.Empty, string.Empty);
                }
                if (hasTexture == false)
                {
                    return (materialPath, string.Empty);
                }
                return (materialPath, texturePath);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // The colors are optional. A linked or refused color file must not hide the finished model.
                return (string.Empty, string.Empty);
            }
        }

        private static bool HasContent(string path)
        {
            ModelingFiles.EnsurePathHasNoLinks(path);
            FileInfo file = new(path);
            if (file.Exists == false)
            {
                return false;
            }
            return file.Length > 0;
        }

        private static string ReadText(JsonElement item, string name)
        {
            if (item.TryGetProperty(name, out JsonElement value) == false)
            {
                return string.Empty;
            }
            return value.GetString() ?? string.Empty;
        }

        private static string[] ReadTexts(JsonElement item, string name)
        {
            if (item.TryGetProperty(name, out JsonElement values) == false)
            {
                return Array.Empty<string>();
            }
            return values.EnumerateArray().Select(value => value.GetString() ?? string.Empty).ToArray();
        }

        private static int ReadNumber(JsonElement item, string name, int defaultValue)
        {
            if (item.TryGetProperty(name, out JsonElement value) == false)
            {
                return defaultValue;
            }
            return value.GetInt32();
        }

        private static bool ReadFlag(JsonElement item, string name)
        {
            if (item.TryGetProperty(name, out JsonElement value) == false)
            {
                return false;
            }
            return value.ValueKind == JsonValueKind.True;
        }
    }
}
