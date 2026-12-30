using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Eidolon.Modeling
{
    internal class ModelingScene
    {
        private const int MaximumParts = 256;
        private const int MaximumTriangles = 1_000_000;
        private const int MaximumProblems = 24;
        private const int LatestVersion = 3;
        private static readonly string[] FinishFields = { "gloss", "metal", "marks" };
        // The triangle budget and the fits write these fields while a plan is built.
        private static readonly string[] BuildFields = { "segments", "subdivide", "smooth", "center", "sections" };
        private readonly Dictionary<string, JsonObject> _parts = new(StringComparer.Ordinal);
        // Fit commands stay here until a build succeeds.
        private readonly List<(string Name, string Target, Vector3 Direction)> _fits = new();

        public ModelingScene()
        {
        }

        public static ModelingScene Read(JsonElement document)
        {
            if (IsSupportedVersion(document.GetProperty("version").GetInt32()) == false)
            {
                throw new InvalidDataException("Unsupported modeling project version.");
            }
            ModelingScene scene = new();
            foreach (JsonElement element in document.GetProperty("parts").EnumerateArray())
            {
                JsonObject part = JsonNode.Parse(element.GetRawText()).AsObject();
                string name = ReadName(part, "name");
                if (scene._parts.TryAdd(name, part) == false)
                {
                    throw new InvalidDataException("Repeated modeling part name: " + name);
                }
                if (scene._parts.Count > MaximumParts)
                {
                    throw new InvalidDataException("Too many parts in the modeling scene.");
                }
            }
            return scene;
        }

        public static bool IsSupportedVersion(int version)
        {
            if (version < 1)
            {
                return false;
            }
            return version <= LatestVersion;
        }

        public string Serialize(JsonSerializerOptions options = null)
        {
            JsonArray parts = new();
            foreach (JsonObject part in _parts.Values)
            {
                parts.Add(part.DeepClone());
            }
            return new JsonObject { ["version"] = GetVersion(), ["parts"] = parts }.ToJsonString(options);
        }

        public int GetVersion()
        {
            // Projects without the newer geometry stay readable by earlier releases.
            int version = 1;
            foreach (JsonObject part in _parts.Values)
            {
                if (FinishFields.Any(part.ContainsKey) == true)
                {
                    return LatestVersion;
                }
                if ((part["subdivide"]?.ToJsonString() ?? "0") != "0")
                {
                    return LatestVersion;
                }
                if (part["shape"]?.ToJsonString() == "\"skin\"")
                {
                    version = 2;
                }
                if (part["faces"] != null)
                {
                    version = 2;
                }
                if (part["mirrored"] != null)
                {
                    version = 2;
                }
            }
            return version;
        }

        public ModelingAssembly ApplyAndBuild(string operations, ModelingScene library, int maximumTriangleCount, CancellationToken token)
        {
            using JsonDocument plan = JsonDocument.Parse(operations);
            JsonElement commands = plan.RootElement;
            if (commands.GetArrayLength() > MaximumParts * 2)
            {
                throw new InvalidDataException("Too many modeling operations.");
            }
            // Collect every problem. One repair request can then correct them all and keep the rest of the plan.
            List<string> problems = new();
            List<(string Name, string Target, Vector3 Direction)> fits = new();
            HashSet<string> removedNames = new(StringComparer.Ordinal);
            HashSet<string> failedNames = new(StringComparer.Ordinal);
            int number = 0;
            foreach (JsonElement commandElement in commands.EnumerateArray())
            {
                token.ThrowIfCancellationRequested();
                number++;
                string label = "Operation " + number;
                string name = string.Empty;
                try
                {
                    JsonObject command = JsonNode.Parse(commandElement.GetRawText()).AsObject();
                    name = ReadName(command, "name");
                    string operation = ReadName(command, "op");
                    label += " (" + operation + " " + name + ")";
                    switch (operation)
                    {
                        case "put":
                            JsonObject part = command["part"].AsObject();
                            part.Remove("name");
                            part["name"] = name;
                            if (_parts.TryGetValue(name, out JsonObject replaced) == true)
                            {
                                ModelingGeometry.ContinueMirroring(part, replaced);
                                KeepFinish(part, replaced);
                            }
                            _parts[name] = part;
                            break;
                        case "material":
                            ChangeMaterial(FindPart(name), command);
                            break;
                        case "paint":
                            ChangeMarks(FindPart(name), command["marks"].AsArray());
                            break;
                        case "subdivide":
                            ChangeSubdivision(FindPart(name), command["level"].GetValue<int>());
                            break;
                        case "mirror":
                            JsonObject mirrored = ModelingGeometry.Mirror(FindPart(ReadName(command, "source")));
                            mirrored["name"] = name;
                            _parts[name] = mirrored;
                            break;
                        case "remove":
                            if (_parts.Remove(name) == false)
                            {
                                throw new InvalidDataException("The part does not exist: " + name);
                            }
                            removedNames.Add(name);
                            break;
                        case "copy":
                            string source = ReadName(command, "source");
                            if (library._parts.TryGetValue(source, out JsonObject original) == false)
                            {
                                throw new InvalidDataException("The selected parts project has no part named " + source + ".");
                            }
                            if (_parts.ContainsKey(name) == true)
                            {
                                throw new InvalidDataException("The copy needs a new part name: " + name);
                            }
                            JsonObject copy = original.DeepClone().AsObject();
                            copy["name"] = name;
                            if (command["center"] != null)
                            {
                                copy["center"] = command["center"].DeepClone();
                            }
                            if (command["rotation"] != null)
                            {
                                copy["rotation"] = command["rotation"].DeepClone();
                            }
                            _parts.Add(name, copy);
                            break;
                        case "fit":
                            string target = ReadName(command, "target");
                            if (target == name)
                            {
                                throw new InvalidDataException("A detail cannot be fitted to itself: " + name);
                            }
                            fits.Add((name, target, ModelingGeometry.ViewDirection(ReadName(command, "view"))));
                            break;
                        default:
                            throw new InvalidDataException("Unsupported modeling operation.");
                    }
                }
                catch (Exception error) when (error is InvalidOperationException or InvalidDataException or FormatException or NullReferenceException)
                {
                    failedNames.Add(name);
                    AddProblem(problems, label + ": " + error.Message);
                }
            }
            RecordFits(fits, removedNames);
            CheckSize(problems);
            // A fit that cannot run only leaves its detail unplaced, so the other fits are still checked. Any problem before this point leaves no complete scene to build.
            bool canBuild = problems.Count == 0;
            HashSet<string> misplacedNames = new(StringComparer.Ordinal);
            CheckFits(failedNames, misplacedNames, problems);
            CheckFitLoops(misplacedNames, problems);
            Dictionary<string, JsonObject> listedFields = CopyBuildFields();
            try
            {
                List<string> notes = new();
                List<ModelingMesh> meshes = BuildMeshes(canBuild, maximumTriangleCount, problems, notes, token);
                FitDetails(meshes, misplacedNames, problems, token);
                // Fitting writes longer coordinates into the parts, so the project can outgrow the limit only now.
                CheckSize(problems);
                ThrowProblems(problems);
                ModelingAssembly assembly = PaintParts(meshes, notes, token);
                _fits.Clear();
                return assembly;
            }
            catch (ModelingPlanException)
            {
                // The budget and the fits wrote into the parts. The corrected plan needs a new budget for the requested detail and runs the recorded fits again.
                RestoreBuildFields(listedFields);
                throw;
            }
        }

        public ModelingAssembly Build(CancellationToken token)
        {
            List<string> notes = new();
            List<ModelingMesh> meshes = BuildMeshes(true, 0, new List<string>(), notes, token);
            return ModelingPainter.Paint(meshes, _parts, notes, token);
        }

        private List<ModelingMesh> BuildMeshes(bool canBuild, int maximumTriangleCount, List<string> problems, List<string> notes, CancellationToken token)
        {
            if (_parts.Count == 0)
            {
                AddProblem(problems, "The modeling scene has no parts.");
                canBuild = false;
            }
            // Count first. A scene far above the limit must not build every requested surface before the budget reduces it.
            Dictionary<string, long> triangleCounts = new(_parts.Count, StringComparer.Ordinal);
            foreach ((string name, JsonObject part) in _parts)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    triangleCounts.Add(name, ModelingGeometry.CountTriangles(name, part));
                }
                catch (Exception error) when (error is InvalidOperationException or InvalidDataException or FormatException or NullReferenceException)
                {
                    AddProblem(problems, "Invalid modeling part " + name + ": " + error.Message);
                    canBuild = false;
                }
            }
            if (canBuild == false)
            {
                throw new ModelingPlanException(problems);
            }
            int limit = MaximumTriangles;
            if (maximumTriangleCount > 0)
            {
                limit = maximumTriangleCount;
            }
            long total = triangleCounts.Values.Sum();
            if (total > limit)
            {
                if (maximumTriangleCount == 0)
                {
                    AddProblem(problems, "The scene needs " + total + " triangles and exceeds the engine limit of " + limit + ".");
                    throw new ModelingPlanException(problems);
                }
                try
                {
                    ModelingBudget.Reduce(_parts, triangleCounts, limit, notes, token);
                }
                catch (InvalidDataException error)
                {
                    AddProblem(problems, error.Message);
                    throw new ModelingPlanException(problems);
                }
            }
            List<ModelingMesh> meshes = new(_parts.Count);
            foreach ((string name, JsonObject part) in _parts)
            {
                token.ThrowIfCancellationRequested();
                meshes.Add(ModelingGeometry.Build(name, part));
            }
            return meshes;
        }

        private void RecordFits(List<(string Name, string Target, Vector3 Direction)> fits, HashSet<string> removedNames)
        {
            // A corrected command replaces the one that an earlier attempt recorded for the same detail.
            _fits.RemoveAll(recorded => fits.Any(fit => fit.Name == recorded.Name));
            // A correction may also drop the detail or its surface. Nothing is left to fit then.
            _fits.RemoveAll(recorded => _parts.ContainsKey(recorded.Name) == false);
            foreach (string removedName in removedNames)
            {
                if (_parts.ContainsKey(removedName) == false)
                {
                    _fits.RemoveAll(recorded => recorded.Target == removedName);
                }
            }
            _fits.AddRange(fits);
        }

        private void CheckFits(HashSet<string> failedNames, HashSet<string> misplacedNames, List<string> problems)
        {
            // Report wrong names together with the other problems. A discarded command cannot block the repair.
            foreach ((string Name, string Target, Vector3 Direction) fit in _fits.ToList())
            {
                string missingName = fit.Name;
                if (_parts.TryGetValue(fit.Name, out JsonObject detail) == true)
                {
                    missingName = fit.Target;
                    // An unknown shape is reported with its part. The command stays valid for the corrected part.
                    if (detail["shape"]?.ToString() is "box" or "skin" or "mesh")
                    {
                        _fits.Remove(fit);
                        misplacedNames.Add(fit.Name);
                        AddProblem(problems, "Cannot fit " + fit.Name + " to " + fit.Target + ": Surface fitting requires an ellipsoid or a loft.");
                        continue;
                    }
                }
                if (_parts.ContainsKey(missingName) == true)
                {
                    continue;
                }
                if (failedNames.Contains(missingName) == true)
                {
                    // The command that should create this part is already listed as a problem.
                    continue;
                }
                _fits.Remove(fit);
                misplacedNames.Add(fit.Name);
                AddProblem(problems, "Cannot fit " + fit.Name + " to " + fit.Target + ": The part does not exist: " + missingName);
            }
        }

        private void CheckFitLoops(HashSet<string> misplacedNames, List<string> problems)
        {
            // Parts that rest on each other have no surface to start from. Leave out every fit that starts or ends outside a loop.
            List<(string Name, string Target, Vector3 Direction)> looped = new(_fits);
            int previousCount = -1;
            while (looped.Count != previousCount)
            {
                previousCount = looped.Count;
                looped = looped.Where(fit => looped.Any(other => other.Name == fit.Target)).Where(fit => looped.Any(other => other.Target == fit.Name)).ToList();
            }
            foreach ((string Name, string Target, Vector3 Direction) fit in looped)
            {
                _fits.Remove(fit);
                misplacedNames.Add(fit.Name);
                AddProblem(problems, "Cannot fit " + fit.Name + " to " + fit.Target + ": These parts are fitted to each other in a loop. Place one of them directly or fit it to another part.");
            }
        }

        private void CheckSize(List<string> problems)
        {
            // The saved project must open again. Count the parts after the whole plan because a correction may also remove some.
            if (_parts.Count > MaximumParts)
            {
                AddProblem(problems, "The scene has " + _parts.Count + " parts. It supports at most " + MaximumParts + ".");
            }
            int size = Encoding.UTF8.GetByteCount(Serialize());
            if (size > ModelingFiles.MaximumControlBytes)
            {
                AddProblem(problems, "The saved project would need " + size + " bytes. It supports at most " + ModelingFiles.MaximumControlBytes + ". Use fewer explicit points and faces.");
            }
        }

        private Dictionary<string, JsonObject> CopyBuildFields()
        {
            Dictionary<string, JsonObject> listedFields = new(_parts.Count, StringComparer.Ordinal);
            foreach ((string name, JsonObject part) in _parts)
            {
                JsonObject listed = new();
                foreach (string field in BuildFields)
                {
                    if (part[field] != null)
                    {
                        listed[field] = part[field].DeepClone();
                    }
                }
                listedFields.Add(name, listed);
            }
            return listedFields;
        }

        private void RestoreBuildFields(Dictionary<string, JsonObject> listedFields)
        {
            foreach ((string name, JsonObject part) in _parts)
            {
                foreach (string field in BuildFields)
                {
                    if (listedFields[name][field] == null)
                    {
                        part.Remove(field);
                        continue;
                    }
                    part[field] = listedFields[name][field].DeepClone();
                }
            }
        }

        private void FitDetails(List<ModelingMesh> meshes, HashSet<string> misplacedNames, List<string> problems, CancellationToken token)
        {
            // Fit against the final tessellation. The budget records reduced detail in the parts.
            foreach ((string Name, string Target, Vector3 Direction) fit in OrderFits())
            {
                token.ThrowIfCancellationRequested();
                if (misplacedNames.Contains(fit.Target) == true)
                {
                    // Its surface is not in place yet. The command runs again after that problem is corrected.
                    misplacedNames.Add(fit.Name);
                    continue;
                }
                int index = meshes.FindIndex(mesh => mesh.Name == fit.Name);
                ModelingMesh target = meshes.Find(mesh => mesh.Name == fit.Target);
                try
                {
                    ModelingGeometry.FitSurface(_parts[fit.Name], target, fit.Direction, token);
                    meshes[index] = ModelingGeometry.Build(fit.Name, _parts[fit.Name]);
                }
                catch (InvalidDataException error)
                {
                    // The new places can make the part invalid. The rejected plan returns every part to its listed place.
                    misplacedNames.Add(fit.Name);
                    _fits.Remove(fit);
                    AddProblem(problems, "Cannot fit " + fit.Name + " to " + fit.Target + ": " + error.Message);
                }
            }
        }

        private List<(string Name, string Target, Vector3 Direction)> OrderFits()
        {
            // A corrected command is recorded last. Place each surface before the details that rest on it. Loops were already reported.
            List<(string Name, string Target, Vector3 Direction)> remaining = new(_fits);
            List<(string Name, string Target, Vector3 Direction)> ordered = new(_fits.Count);
            while (remaining.Count > 0)
            {
                int next = remaining.FindIndex(fit => remaining.Any(other => other.Name == fit.Target) == false);
                ordered.Add(remaining[next]);
                remaining.RemoveAt(next);
            }
            return ordered;
        }

        private ModelingAssembly PaintParts(List<ModelingMesh> meshes, List<string> notes, CancellationToken token)
        {
            try
            {
                return ModelingPainter.Paint(meshes, _parts, notes, token);
            }
            catch (InvalidDataException error)
            {
                throw new ModelingPlanException(new[] { error.Message });
            }
        }

        private JsonObject FindPart(string name)
        {
            if (_parts.TryGetValue(name, out JsonObject part) == false)
            {
                throw new InvalidDataException("The part does not exist: " + name);
            }
            return part;
        }

        private static void KeepFinish(JsonObject replacement, JsonObject previous)
        {
            foreach (string field in FinishFields)
            {
                if (replacement[field] != null)
                {
                    continue;
                }
                if (previous[field] != null)
                {
                    replacement[field] = previous[field].DeepClone();
                }
            }
        }

        private static void ChangeMaterial(JsonObject part, JsonObject command)
        {
            foreach (string field in new[] { "color", "gloss", "metal" })
            {
                // A null field keeps its current value.
                if (command[field] != null)
                {
                    part[field] = command[field].DeepClone();
                }
            }
        }

        private static void ChangeSubdivision(JsonObject part, int level)
        {
            JsonObject requested = new() { ["shape"] = part["shape"].DeepClone(), ["subdivide"] = level };
            // Check the level first so that a rejected command leaves the part usable.
            ModelingGeometry.ReadSubdivision(requested);
            part["subdivide"] = level;
        }

        private static void ChangeMarks(JsonObject part, JsonArray marks)
        {
            if (marks.Count == 0)
            {
                part.Remove("marks");
                return;
            }
            ModelingMark.ReadAll(marks);
            part["marks"] = marks.DeepClone();
        }

        private static void AddProblem(List<string> problems, string problem)
        {
            if (problems.Count < MaximumProblems)
            {
                problems.Add(problem);
            }
        }

        private static void ThrowProblems(List<string> problems)
        {
            if (problems.Count > 0)
            {
                throw new ModelingPlanException(problems);
            }
        }

        private static string ReadName(JsonObject value, string key)
        {
            string name = value[key]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(name) == true)
            {
                throw new InvalidDataException("Missing modeling field: " + key);
            }
            if (name.Length > 96)
            {
                throw new InvalidDataException("Modeling field is too long: " + key);
            }
            return name;
        }
    }
}
