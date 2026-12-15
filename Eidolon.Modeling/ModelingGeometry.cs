using System.Numerics;
using System.Text.Json.Nodes;

namespace Eidolon.Modeling
{
    internal static class ModelingGeometry
    {
        public static ModelingMesh Build(string name, JsonObject part, int resolution)
        {
            Vector3 center = ReadVector(part["center"], Vector3.Zero);
            Matrix4x4 transform = ReadRotation(part);
            Vector3 color = ReadVector(part["color"], new Vector3(0.65f));
            foreach (float channel in new[] { color.X, color.Y, color.Z })
            {
                if (channel < 0)
                {
                    throw new InvalidDataException("Color channels must be 0–1.");
                }
                if (channel > 1)
                {
                    throw new InvalidDataException("Color channels must be 0–1.");
                }
            }
            int segments = part["segments"]?.GetValue<int>() ?? 24;
            if (segments < 3)
            {
                throw new InvalidDataException("A curved part needs at least three segments.");
            }
            if (segments > 64)
            {
                throw new InvalidDataException("A curved part supports at most 64 segments.");
            }
            segments = Math.Min(segments, resolution);
            string shape = part["shape"]?.GetValue<string>();
            (Vector3[] Vertices, int[] Indices) geometry;
            bool smooth = false;
            switch (shape)
            {
                case "box":
                    geometry = Box(ReadSize(part["size"]));
                    break;
                case "ellipsoid":
                    geometry = Ellipsoid(ReadSize(part["size"]) / 2, segments);
                    smooth = true;
                    break;
                case "loft":
                    geometry = Loft(part["sections"].AsArray(), segments);
                    smooth = true;
                    break;
                case "mesh":
                    geometry = CustomMesh(part["vertices"].AsArray(), part["triangles"].AsArray());
                    smooth = part["smooth"]?.GetValue<bool>() ?? false;
                    break;
                default:
                    throw new InvalidDataException("Unknown shape: " + shape);
            }
            Vector3[] vertices = geometry.Vertices;
            for (int index = 0; index < vertices.Length; index++)
            {
                vertices[index] = Vector3.Transform(vertices[index], transform) + center;
            }
            int[] indices = geometry.Indices;
            Vector3[] normals = Array.Empty<Vector3>();
            if (smooth == true)
            {
                normals = new Vector3[vertices.Length];
            }
            for (int index = 0; index < indices.Length; index += 3)
            {
                int first = indices[index];
                int second = indices[index + 1];
                int third = indices[index + 2];
                Vector3 normal = Vector3.Cross(vertices[second] - vertices[first], vertices[third] - vertices[first]);
                if (normal.LengthSquared() <= 0)
                {
                    throw new InvalidDataException("The part contains a degenerate triangle.");
                }
                if (smooth == true)
                {
                    normals[first] += normal;
                    normals[second] += normal;
                    normals[third] += normal;
                }
            }
            for (int index = 0; index < normals.Length; index++)
            {
                if (normals[index].LengthSquared() > 0)
                {
                    normals[index] = Vector3.Normalize(normals[index]);
                    continue;
                }
                normals[index] = Vector3.UnitY;
            }
            return new ModelingMesh(name, color, vertices, indices, normals);
        }

        public static Vector3 ViewDirection(string view)
        {
            switch (view)
            {
                case "front":
                    return Vector3.UnitZ;
                case "left":
                    return Vector3.UnitX;
                case "right":
                    return -Vector3.UnitX;
                case "back":
                    return -Vector3.UnitZ;
                default:
                    throw new InvalidDataException("Unknown surface view: " + view);
            }
        }

        public static void FitSurface(JsonObject part, ModelingMesh target, Vector3 towardCamera, CancellationToken token)
        {
            Vector3 center = ReadVector(part["center"], Vector3.Zero);
            string shape = part["shape"].GetValue<string>();
            if (shape == "ellipsoid")
            {
                Vector3 fitted = ProjectToSurface(center, target, towardCamera, token);
                part["center"] = new JsonArray(fitted.X, fitted.Y, fitted.Z);
                return;
            }
            if (shape != "loft")
            {
                throw new InvalidDataException("Surface fitting requires an ellipsoid or a loft.");
            }
            Matrix4x4 rotation = ReadRotation(part);
            Matrix4x4 inverseRotation = Matrix4x4.Transpose(rotation);
            foreach (JsonNode node in part["sections"].AsArray())
            {
                JsonArray section = RequireArray(node, 5);
                Vector3 local = new(ReadCoordinate(section[0]), ReadCoordinate(section[1]), ReadCoordinate(section[2]));
                Vector3 world = Vector3.Transform(local, rotation) + center;
                Vector3 fitted = ProjectToSurface(world, target, towardCamera, token);
                Vector3 position = Vector3.Transform(fitted - center, inverseRotation);
                section[0] = position.X;
                section[1] = position.Y;
                section[2] = position.Z;
            }
        }

        private static Vector3 ProjectToSurface(Vector3 point, ModelingMesh target, Vector3 towardCamera, CancellationToken token)
        {
            // Keep the two screen coordinates and choose the visible depth regardless of triangle winding.
            const float tolerance = 0.000001f;
            Vector3 projected = point - towardCamera * Vector3.Dot(point, towardCamera);
            float closestDepth = float.NegativeInfinity;
            for (int index = 0; index < target.Indices.Length; index += 3)
            {
                if (index % 1536 == 0)
                {
                    token.ThrowIfCancellationRequested();
                }
                Vector3 origin = target.Vertices[target.Indices[index]];
                Vector3 firstEdge = target.Vertices[target.Indices[index + 1]] - origin;
                Vector3 secondEdge = target.Vertices[target.Indices[index + 2]] - origin;
                float area = Vector3.Dot(Vector3.Cross(firstEdge, secondEdge), towardCamera);
                if (area == 0)
                {
                    continue;
                }
                Vector3 relative = projected - origin;
                float firstWeight = Vector3.Dot(Vector3.Cross(relative, secondEdge), towardCamera) / area;
                if (firstWeight < -tolerance)
                {
                    continue;
                }
                float secondWeight = Vector3.Dot(Vector3.Cross(firstEdge, relative), towardCamera) / area;
                if (secondWeight < -tolerance)
                {
                    continue;
                }
                if (firstWeight + secondWeight > 1 + tolerance)
                {
                    continue;
                }
                Vector3 hit = origin + firstWeight * firstEdge + secondWeight * secondEdge;
                closestDepth = MathF.Max(closestDepth, Vector3.Dot(hit, towardCamera));
            }
            if (float.IsFinite(closestDepth) == false)
            {
                throw new InvalidDataException("The detail projects outside the target silhouette.");
            }
            return projected + towardCamera * closestDepth;
        }

        private static Matrix4x4 ReadRotation(JsonObject part)
        {
            Vector3 rotation = ReadVector(part["rotation"], Vector3.Zero) * (MathF.PI / 180);
            return Matrix4x4.CreateRotationX(rotation.X) * Matrix4x4.CreateRotationY(rotation.Y) * Matrix4x4.CreateRotationZ(rotation.Z);
        }

        private static (Vector3[], int[]) Box(Vector3 size)
        {
            Vector3 radius = size / 2;
            Vector3[] vertices =
            [
                new(-radius.X, -radius.Y, -radius.Z), new(radius.X, -radius.Y, -radius.Z),
                new(radius.X, radius.Y, -radius.Z), new(-radius.X, radius.Y, -radius.Z),
                new(-radius.X, -radius.Y, radius.Z), new(radius.X, -radius.Y, radius.Z),
                new(radius.X, radius.Y, radius.Z), new(-radius.X, radius.Y, radius.Z)
            ];
            int[] indices = [0, 3, 2, 0, 2, 1, 4, 5, 6, 4, 6, 7, 0, 4, 7, 0, 7, 3, 1, 2, 6, 1, 6, 5, 0, 1, 5, 0, 5, 4, 3, 7, 6, 3, 6, 2];
            return (vertices, indices);
        }

        private static (Vector3[], int[]) Ellipsoid(Vector3 radius, int segments)
        {
            int latitudeBands = Math.Max(3, segments / 2);
            int rings = latitudeBands - 1;
            Vector3[] vertices = new Vector3[rings * segments + 2];
            for (int ring = 0; ring < rings; ring++)
            {
                float latitude = (ring + 1) * MathF.PI / latitudeBands;
                Vector2 radii = new(radius.X * MathF.Sin(latitude), radius.Z * MathF.Sin(latitude));
                Vector3 center = new(0, -radius.Y * MathF.Cos(latitude), 0);
                WriteRing(vertices, ring * segments, segments, center, -Vector3.UnitX, Vector3.UnitZ, radii);
            }
            vertices[^2] = -Vector3.UnitY * radius.Y;
            vertices[^1] = Vector3.UnitY * radius.Y;
            return (vertices, ConnectRings(rings, segments));
        }

        private static (Vector3[], int[]) Loft(JsonArray sections, int segments)
        {
            if (sections.Count < 2)
            {
                throw new InvalidDataException("A loft needs at least two sections.");
            }
            if (sections.Count > 128)
            {
                throw new InvalidDataException("A loft supports at most 128 sections.");
            }
            Vector3[] centers = new Vector3[sections.Count];
            Vector2[] radii = new Vector2[sections.Count];
            for (int index = 0; index < sections.Count; index++)
            {
                JsonArray section = RequireArray(sections[index], 5);
                centers[index] = new Vector3(ReadCoordinate(section[0]), ReadCoordinate(section[1]), ReadCoordinate(section[2]));
                radii[index] = new Vector2(ReadPositiveSize(section[3]), ReadPositiveSize(section[4]));
                if (index > 0)
                {
                    if (Vector3.DistanceSquared(centers[index], centers[index - 1]) < 0.00000001f)
                    {
                        throw new InvalidDataException("Adjacent loft centers must be distinct.");
                    }
                }
            }
            Vector3[] vertices = new Vector3[sections.Count * segments + 2];
            Vector3 across = Vector3.UnitX;
            for (int index = 0; index < centers.Length; index++)
            {
                Vector3 path = centers[Math.Min(index + 1, centers.Length - 1)] - centers[Math.Max(index - 1, 0)];
                if (path.LengthSquared() < 0.00000001f)
                {
                    throw new InvalidDataException("The loft path doubles back at a section.");
                }
                Vector3 tangent = Vector3.Normalize(path);
                across -= tangent * Vector3.Dot(across, tangent);
                if (across.LengthSquared() < 0.000001f)
                {
                    across = Vector3.UnitZ - tangent * tangent.Z;
                }
                if (across.LengthSquared() < 0.000001f)
                {
                    across = Vector3.UnitX - tangent * tangent.X;
                }
                across = Vector3.Normalize(across);
                Vector3 secondAxis = Vector3.Cross(tangent, across);
                WriteRing(vertices, index * segments, segments, centers[index], across, secondAxis, radii[index]);
            }
            vertices[^2] = centers[0];
            vertices[^1] = centers[^1];
            return (vertices, ConnectRings(centers.Length, segments));
        }

        private static void WriteRing(Vector3[] vertices, int offset, int segments, Vector3 center, Vector3 firstAxis, Vector3 secondAxis, Vector2 radii)
        {
            for (int segment = 0; segment < segments; segment++)
            {
                float angle = MathF.Tau * segment / segments;
                vertices[offset + segment] = center + firstAxis * (MathF.Cos(angle) * radii.X) + secondAxis * (MathF.Sin(angle) * radii.Y);
            }
        }

        private static int[] ConnectRings(int rings, int segments)
        {
            int[] indices = new int[rings * segments * 6];
            int offset = 0;
            int firstCap = rings * segments;
            int lastRing = (rings - 1) * segments;
            for (int ring = 0; ring < rings; ring++)
            {
                for (int segment = 0; segment < segments; segment++)
                {
                    int first = ring * segments + segment;
                    int next = ring * segments + (segment + 1) % segments;
                    if (ring < rings - 1)
                    {
                        indices[offset++] = first;
                        indices[offset++] = next;
                        indices[offset++] = first + segments;
                        indices[offset++] = next;
                        indices[offset++] = next + segments;
                        indices[offset++] = first + segments;
                        continue;
                    }
                    indices[offset++] = firstCap;
                    indices[offset++] = next - lastRing;
                    indices[offset++] = segment;
                    indices[offset++] = firstCap + 1;
                    indices[offset++] = first;
                    indices[offset++] = next;
                }
            }
            return indices;
        }

        private static (Vector3[], int[]) CustomMesh(JsonArray points, JsonArray triangles)
        {
            if (points.Count > 16_384)
            {
                throw new InvalidDataException("Too many vertices in an explicit mesh.");
            }
            if (triangles.Count > 32_768)
            {
                throw new InvalidDataException("Too many triangles in an explicit mesh.");
            }
            if (triangles.Count == 0)
            {
                throw new InvalidDataException("An explicit mesh needs triangles.");
            }
            Vector3[] vertices = new Vector3[points.Count];
            for (int index = 0; index < points.Count; index++)
            {
                JsonArray point = RequireArray(points[index], 3);
                vertices[index] = new Vector3(ReadCoordinate(point[0]), ReadCoordinate(point[1]), ReadCoordinate(point[2]));
            }
            int[] indices = new int[triangles.Count * 3];
            for (int triangle = 0; triangle < triangles.Count; triangle++)
            {
                JsonArray corners = RequireArray(triangles[triangle], 3);
                for (int corner = 0; corner < 3; corner++)
                {
                    int index = corners[corner].GetValue<int>();
                    if ((uint)index >= vertices.Length)
                    {
                        throw new InvalidDataException("Mesh vertex index is out of range.");
                    }
                    indices[triangle * 3 + corner] = index;
                }
            }
            return (vertices, indices);
        }

        private static Vector3 ReadVector(JsonNode value, Vector3 defaultValue)
        {
            if (value == null)
            {
                return defaultValue;
            }
            JsonArray vector = RequireArray(value, 3);
            return new Vector3(ReadCoordinate(vector[0]), ReadCoordinate(vector[1]), ReadCoordinate(vector[2]));
        }

        private static Vector3 ReadSize(JsonNode value)
        {
            JsonArray size = RequireArray(value, 3);
            return new Vector3(ReadPositiveSize(size[0]), ReadPositiveSize(size[1]), ReadPositiveSize(size[2]));
        }

        private static JsonArray RequireArray(JsonNode value, int length)
        {
            if (value is JsonArray array)
            {
                if (array.Count == length)
                {
                    return array;
                }
            }
            throw new InvalidDataException("An array must contain exactly " + length + " values.");
        }

        private static float ReadPositiveSize(JsonNode value)
        {
            float number = ReadCoordinate(value);
            if (number < 0.0001f)
            {
                throw new InvalidDataException("Part sizes must be positive and at least 0.0001.");
            }
            return number;
        }

        private static float ReadCoordinate(JsonNode value)
        {
            float number = value.GetValue<float>();
            if (float.IsFinite(number) == false)
            {
                throw new InvalidDataException("Geometry values must be finite.");
            }
            if (MathF.Abs(number) > 10_000)
            {
                throw new InvalidDataException("Geometry values must be within 10,000 units.");
            }
            return number;
        }
    }
}
