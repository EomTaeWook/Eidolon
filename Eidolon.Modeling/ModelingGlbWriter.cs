using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;

namespace Eidolon.Modeling
{
    internal static class ModelingGlbWriter
    {
        public static void Write(string path, IReadOnlyList<ModelingMesh> model, CancellationToken token)
        {
            JsonArray nodes = new();
            JsonArray sceneNodes = new();
            JsonArray meshes = new();
            JsonArray materials = new();
            JsonArray views = new();
            JsonArray accessors = new();
            using MemoryStream binary = new();
            using BinaryWriter buffer = new(binary, Encoding.UTF8, true);
            foreach (ModelingMesh part in model)
            {
                token.ThrowIfCancellationRequested();
                int partIndex = nodes.Count;
                nodes.Add(new JsonObject { ["name"] = part.Name, ["mesh"] = partIndex });
                sceneNodes.Add(partIndex);
                materials.Add(new JsonObject
                {
                    ["name"] = part.Name,
                    ["pbrMetallicRoughness"] = new JsonObject
                    {
                        ["baseColorFactor"] = new JsonArray(ToLinear(part.Color.X), ToLinear(part.Color.Y), ToLinear(part.Color.Z), 1),
                        ["metallicFactor"] = 0,
                        ["roughnessFactor"] = 0.75
                    },
                    ["doubleSided"] = true
                });
                int offset = (int)binary.Position;
                Vector3 minimum = part.Vertices[0];
                Vector3 maximum = minimum;
                foreach (Vector3 point in part.Vertices)
                {
                    WriteVector(buffer, point);
                    minimum = Vector3.Min(minimum, point);
                    maximum = Vector3.Max(maximum, point);
                }
                JsonObject positions = AddAccessor(views, accessors, offset, (int)binary.Position, part.Vertices.Length, 5126, "VEC3", 34962);
                positions["min"] = new JsonArray(minimum.X, minimum.Y, minimum.Z);
                positions["max"] = new JsonArray(maximum.X, maximum.Y, maximum.Z);
                JsonObject attributes = new() { ["POSITION"] = accessors.Count - 1 };
                if (part.Normals.Length > 0)
                {
                    offset = (int)binary.Position;
                    foreach (Vector3 normal in part.Normals)
                    {
                        WriteVector(buffer, normal);
                    }
                    AddAccessor(views, accessors, offset, (int)binary.Position, part.Normals.Length, 5126, "VEC3", 34962);
                    attributes["NORMAL"] = accessors.Count - 1;
                }
                offset = (int)binary.Position;
                foreach (int index in part.Indices)
                {
                    buffer.Write((uint)index);
                }
                AddAccessor(views, accessors, offset, (int)binary.Position, part.Indices.Length, 5125, "SCALAR", 34963);
                JsonObject primitive = new() { ["attributes"] = attributes, ["indices"] = accessors.Count - 1, ["material"] = partIndex };
                meshes.Add(new JsonObject { ["name"] = part.Name, ["primitives"] = new JsonArray(primitive) });
            }
            JsonObject document = new()
            {
                ["asset"] = new JsonObject { ["version"] = "2.0", ["generator"] = "Eidolon" },
                ["scene"] = 0,
                ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = sceneNodes }),
                ["nodes"] = nodes,
                ["meshes"] = meshes,
                ["materials"] = materials,
                ["buffers"] = new JsonArray(new JsonObject { ["byteLength"] = binary.Length }),
                ["bufferViews"] = views,
                ["accessors"] = accessors
            };
            byte[] json = Encoding.UTF8.GetBytes(document.ToJsonString());
            int padding = (4 - json.Length % 4) % 4;
            token.ThrowIfCancellationRequested();
            using FileStream stream = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            using BinaryWriter output = new(stream, Encoding.UTF8, true);
            output.Write(0x46546C67u);
            output.Write(2u);
            output.Write(28 + json.Length + padding + (int)binary.Length);
            output.Write(json.Length + padding);
            output.Write(0x4E4F534Au);
            output.Write(json);
            for (int index = 0; index < padding; index++)
            {
                output.Write((byte)0x20);
            }
            output.Write((int)binary.Length);
            output.Write(0x004E4942u);
            binary.Position = 0;
            binary.CopyTo(stream);
        }

        private static JsonObject AddAccessor(JsonArray views, JsonArray accessors, int start, int end, int count, int format, string type, int target)
        {
            JsonObject accessor = new() { ["bufferView"] = views.Count, ["componentType"] = format, ["count"] = count, ["type"] = type };
            views.Add(new JsonObject { ["buffer"] = 0, ["byteOffset"] = start, ["byteLength"] = end - start, ["target"] = target });
            accessors.Add(accessor);
            return accessor;
        }

        private static void WriteVector(BinaryWriter writer, Vector3 vector)
        {
            writer.Write(vector.X);
            writer.Write(vector.Y);
            writer.Write(vector.Z);
        }

        private static float ToLinear(float value)
        {
            if (value <= 0.04045f)
            {
                return value / 12.92f;
            }
            return MathF.Pow((value + 0.055f) / 1.055f, 2.4f);
        }
    }
}
