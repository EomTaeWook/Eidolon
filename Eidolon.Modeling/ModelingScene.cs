using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Eidolon.Modeling
{
    internal class ModelingScene
    {
        private const int MaximumParts = 256;
        private const int MaximumTriangles = 1_000_000;
        private readonly Dictionary<string, JsonObject> _parts = new(StringComparer.Ordinal);

        public ModelingScene()
        {
        }

        public static ModelingScene Read(JsonElement document)
        {
            if (document.GetProperty("version").GetInt32() is not (1 or 2))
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
                scene.EnsurePartLimit();
            }
            return scene;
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
            foreach (JsonObject part in _parts.Values)
            {
                if (part["shape"]?.GetValue<string>() == "skin")
                {
                    return 2;
                }
                if (part["faces"] != null)
                {
                    return 2;
                }
                if (part["mirrored"] != null)
                {
                    return 2;
                }
            }
            return 1;
        }

        public List<ModelingMesh> ApplyAndBuild(string operations, ModelingScene library, int maximumTriangleCount, CancellationToken token)
        {
            using JsonDocument plan = JsonDocument.Parse(operations);
            JsonElement commands = plan.RootElement;
            if (commands.GetArrayLength() > MaximumParts * 2)
            {
                throw new InvalidDataException("Too many modeling operations.");
            }
            List<(string Name, string Target, Vector3 Direction)> fits = new();
            int number = 0;
            foreach (JsonElement commandElement in commands.EnumerateArray())
            {
                token.ThrowIfCancellationRequested();
                number++;
                try
                {
                    JsonObject command = JsonNode.Parse(commandElement.GetRawText()).AsObject();
                    string name = ReadName(command, "name");
                    switch (ReadName(command, "op"))
                    {
                        case "put":
                            JsonObject part = command["part"].AsObject();
                            part.Remove("name");
                            part["name"] = name;
                            if (_parts.TryGetValue(name, out JsonObject replaced) == true)
                            {
                                ModelingGeometry.ContinueMirroring(part, replaced);
                            }
                            _parts[name] = part;
                            break;
                        case "material":
                            if (_parts.TryGetValue(name, out JsonObject recolored) == false)
                            {
                                throw new InvalidDataException("The part does not exist: " + name);
                            }
                            recolored["color"] = command["color"].DeepClone();
                            break;
                        case "mirror":
                            string mirrorSource = ReadName(command, "source");
                            if (_parts.TryGetValue(mirrorSource, out JsonObject opposite) == false)
                            {
                                throw new InvalidDataException("The part to mirror does not exist: " + mirrorSource);
                            }
                            JsonObject mirrored = ModelingGeometry.Mirror(opposite);
                            mirrored["name"] = name;
                            _parts[name] = mirrored;
                            break;
                        case "remove":
                            if (_parts.Remove(name) == false)
                            {
                                throw new InvalidDataException("The part does not exist: " + name);
                            }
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
                    EnsurePartLimit();
                }
                catch (Exception error) when (error is InvalidOperationException or InvalidDataException or FormatException or NullReferenceException)
                {
                    throw new InvalidDataException("Modeling operation " + number + ": " + error.Message, error);
                }
            }
            // Fit against the final tessellation. Build records any reduced segment counts in the parts.
            List<ModelingMesh> meshes = Build(maximumTriangleCount, token);
            foreach ((string name, string targetName, Vector3 direction) in fits)
            {
                token.ThrowIfCancellationRequested();
                int index = meshes.FindIndex(mesh => mesh.Name == name);
                if (index < 0)
                {
                    throw new InvalidDataException("Missing detail to fit: " + name);
                }
                ModelingMesh target = meshes.Find(mesh => mesh.Name == targetName);
                if (target == null)
                {
                    throw new InvalidDataException("Missing surface for " + name + ": " + targetName);
                }
                JsonObject part = _parts[name];
                try
                {
                    ModelingGeometry.FitSurface(part, target, direction, token);
                    meshes[index] = ModelingGeometry.Build(name, part, 64);
                }
                catch (InvalidDataException error)
                {
                    throw new InvalidDataException("Cannot fit " + name + " to " + targetName + ": " + error.Message, error);
                }
            }
            return meshes;
        }

        public List<ModelingMesh> Build(int maximumTriangleCount, CancellationToken token)
        {
            if (_parts.Count == 0)
            {
                throw new InvalidDataException("The modeling scene has no parts.");
            }
            int limit = MaximumTriangles;
            if (maximumTriangleCount > 0)
            {
                limit = maximumTriangleCount;
            }
            List<ModelingMesh> meshes = BuildAtResolution(64, token);
            if (meshes.Sum(mesh => mesh.Indices.Length / 3) <= limit)
            {
                return meshes;
            }
            if (maximumTriangleCount == 0)
            {
                throw new InvalidDataException("The scene exceeds the engine triangle limit.");
            }
            int minimum = 3;
            int maximum = 63;
            int selectedResolution = 0;
            List<ModelingMesh> best = null;
            while (minimum <= maximum)
            {
                int resolution = (minimum + maximum) / 2;
                meshes = BuildAtResolution(resolution, token);
                if (meshes.Sum(mesh => mesh.Indices.Length / 3) <= limit)
                {
                    best = meshes;
                    selectedResolution = resolution;
                    minimum = resolution + 1;
                    continue;
                }
                maximum = resolution - 1;
            }
            if (best == null)
            {
                throw new InvalidDataException("The parts cannot fit the requested triangle limit. Reduce explicit mesh faces or use fewer parts.");
            }
            foreach (JsonObject part in _parts.Values)
            {
                if (part["shape"].GetValue<string>() is "loft" or "ellipsoid")
                {
                    int originalSegments = part["segments"]?.GetValue<int>() ?? 24;
                    if (originalSegments > selectedResolution)
                    {
                        part["segments"] = selectedResolution;
                    }
                }
            }
            return best;
        }

        private List<ModelingMesh> BuildAtResolution(int resolution, CancellationToken token)
        {
            List<ModelingMesh> meshes = new(_parts.Count);
            foreach ((string name, JsonObject part) in _parts)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    meshes.Add(ModelingGeometry.Build(name, part, resolution));
                }
                catch (Exception error) when (error is InvalidOperationException or InvalidDataException or FormatException or NullReferenceException)
                {
                    throw new InvalidDataException("Invalid modeling part " + name + ": " + error.Message, error);
                }
            }
            return meshes;
        }

        private void EnsurePartLimit()
        {
            if (_parts.Count > MaximumParts)
            {
                throw new InvalidDataException("Too many parts in the modeling scene.");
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
