using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;

namespace Eidolon.Modeling
{
    internal static class ModelingGeometry
    {
        private const int DefaultSegments = 24;

        public static ModelingMesh Build(string name, JsonObject part)
        {
            return Build(name, part, ReadSubdivision(part));
        }

        // Checks the part on its listed faces. The refined surface is only counted because it can be many times larger.
        public static long CountTriangles(string name, JsonObject part)
        {
            int level = ReadSubdivision(part);
            ModelingMesh listed = Build(name, part, 0);
            if (level == 0)
            {
                return listed.Indices.Length / 3;
            }
            (Vector3[] vertices, _, int[] faces) = CreateShape(FindOriginalSide(part));
            if (part["shape"].GetValue<string>() == "mesh")
            {
                EnsureFaceAreas(vertices, faces);
            }
            return ModelingSubdivision.CountTriangles(vertices, faces, level);
        }

        public static JsonObject FindOriginalSide(JsonObject part)
        {
            bool mirrored = part["mirrored"]?.GetValue<bool>() ?? false;
            if (mirrored == true)
            {
                // Build the original side and reflect its vertices. Reflected coordinates alone would start each ring at another angle.
                return ReflectCoordinates(part);
            }
            return part;
        }

        private static ModelingMesh Build(string name, JsonObject part, int level)
        {
            bool mirrored = part["mirrored"]?.GetValue<bool>() ?? false;
            part = FindOriginalSide(part);
            Vector3 center = ReadVector(part["center"], Vector3.Zero);
            Matrix4x4 transform = ReadRotation(part);
            Vector3 color = new(0.65f);
            if (part["color"] != null)
            {
                color = ReadColor(part["color"]);
            }
            float gloss = part["gloss"]?.GetValue<float>() ?? ModelingMesh.DefaultGloss;
            if (gloss is not (>= 0 and <= 1))
            {
                throw new InvalidDataException("Gloss must be 0–1.");
            }
            (Vector3[] Vertices, int[] Indices, int[] Faces) geometry = CreateShape(part);
            string shape = part["shape"].GetValue<string>();
            bool smooth = IsSmooth(part);
            if (level > 0)
            {
                (Vector3[] refinedVertices, int[] refinedFaces) = ModelingSubdivision.Refine(geometry.Vertices, geometry.Faces, level);
                geometry = (refinedVertices, SplitFaces(refinedVertices, refinedFaces), refinedFaces);
                smooth = true;
            }
            Vector3[] vertices = geometry.Vertices;
            for (int index = 0; index < vertices.Length; index++)
            {
                vertices[index] = Vector3.Transform(vertices[index], transform) + center;
            }
            int[] indices = geometry.Indices;
            if (mirrored == true)
            {
                for (int index = 0; index < vertices.Length; index++)
                {
                    vertices[index].X = -vertices[index].X;
                }
                ReverseFaces(indices, geometry.Faces);
            }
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
                    if (shape == "skin")
                    {
                        // Narrow skin tips can lose their area to rounding after the part is moved.
                        continue;
                    }
                    if (level > 0)
                    {
                        continue;
                    }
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
            return new ModelingMesh(name, color, vertices, indices, geometry.Faces, normals)
            {
                Gloss = gloss,
                IsMetal = part["metal"]?.GetValue<bool>() ?? false
            };
        }

        public static Vector3 ReadColor(JsonNode value)
        {
            Vector3 color = ReadPoint(value);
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
            return color;
        }

        public static Vector3 ReadValues(JsonNode value, int length)
        {
            JsonArray values = RequireArray(value, length);
            Vector3 point = Vector3.Zero;
            for (int index = 0; index < length; index++)
            {
                point[index] = ReadCoordinate(values[index]);
            }
            return point;
        }

        public static Vector3[] FindLocalPoints(JsonObject part, Vector3[] points)
        {
            Vector3 center = ReadVector(part["center"], Vector3.Zero);
            Matrix4x4 inverseRotation = Matrix4x4.Transpose(ReadRotation(part));
            return Array.ConvertAll(points, point => Vector3.Transform(point - center, inverseRotation));
        }

        public static Vector3[] FindLocalDirections(JsonObject part, Vector3[] directions)
        {
            Matrix4x4 inverseRotation = Matrix4x4.Transpose(ReadRotation(part));
            return Array.ConvertAll(directions, direction => Vector3.Transform(direction, inverseRotation));
        }

        public static (Vector3[] Vertices, int[] Indices, int[] Faces) CreateShape(JsonObject part)
        {
            int segments = ReadSegments(part);
            string shape = part["shape"]?.GetValue<string>();
            switch (shape)
            {
                case "box":
                    return Box(ReadSize(part["size"]));
                case "ellipsoid":
                    return Ellipsoid(ReadSize(part["size"]) / 2, segments);
                case "loft":
                    return Loft(part["sections"].AsArray(), segments);
                case "skin":
                    return Skin(part["rings"].AsArray());
                case "mesh":
                    // Projects saved before four-corner faces keep their list under triangles.
                    JsonNode polygons = part["faces"] ?? part["triangles"];
                    return CustomMesh(part["vertices"].AsArray(), polygons.AsArray());
                default:
                    throw new InvalidDataException("Unknown shape: " + shape);
            }
        }

        private static bool IsSmooth(JsonObject part)
        {
            switch (part["shape"].GetValue<string>())
            {
                case "box":
                    return false;
                case "skin":
                    return part["smooth"]?.GetValue<bool>() ?? true;
                case "mesh":
                    return part["smooth"]?.GetValue<bool>() ?? false;
                default:
                    return true;
            }
        }

        public static int ReadSegments(JsonObject part)
        {
            int segments = part["segments"]?.GetValue<int>() ?? DefaultSegments;
            if (segments < 3)
            {
                throw new InvalidDataException("A curved part needs at least three segments.");
            }
            if (segments > 64)
            {
                throw new InvalidDataException("A curved part supports at most 64 segments.");
            }
            return segments;
        }

        public static int ReadSubdivision(JsonObject part)
        {
            int level = part["subdivide"]?.GetValue<int>() ?? 0;
            if (level == 0)
            {
                return 0;
            }
            if (level < 0)
            {
                throw new InvalidDataException("The subdivision level must be 0–2.");
            }
            if (level > ModelingSubdivision.MaximumLevel)
            {
                throw new InvalidDataException("The subdivision level must be 0–2.");
            }
            if (part["shape"]?.GetValue<string>() is "loft" or "skin" or "mesh")
            {
                return level;
            }
            throw new InvalidDataException("Only a loft, skin or mesh can be subdivided.");
        }

        public static float FindLargestRadius(JsonObject part)
        {
            if (part["shape"].GetValue<string>() == "ellipsoid")
            {
                Vector3 size = ReadSize(part["size"]);
                return MathF.Max(size.X, MathF.Max(size.Y, size.Z)) / 2;
            }
            float radius = 0;
            foreach (JsonNode section in part["sections"].AsArray())
            {
                radius = MathF.Max(radius, MathF.Max(ReadPositiveSize(section[3]), ReadPositiveSize(section[4])));
            }
            return radius;
        }

        public static int CountRoundTriangles(JsonObject part, int segments)
        {
            if (part["shape"].GetValue<string>() == "ellipsoid")
            {
                return 2 * segments * (FindLatitudeBands(segments) - 1);
            }
            return 2 * segments * part["sections"].AsArray().Count;
        }

        private static int[] SplitFaces(Vector3[] vertices, int[] faces)
        {
            List<int> indices = new(faces.Length / 2 * 3);
            for (int face = 0; face < faces.Length; face += 4)
            {
                int first = faces[face];
                int second = faces[face + 1];
                int third = faces[face + 2];
                int fourth = faces[face + 3];
                if (fourth >= 0)
                {
                    float firstDiagonal = Vector3.DistanceSquared(vertices[first], vertices[third]);
                    float secondDiagonal = Vector3.DistanceSquared(vertices[second], vertices[fourth]);
                    if (secondDiagonal < firstDiagonal)
                    {
                        // The shorter diagonal follows a curved face more closely.
                        AddTriangles(vertices, indices, second, third, fourth, first);
                        continue;
                    }
                }
                AddTriangles(vertices, indices, first, second, third, fourth);
            }
            return indices.ToArray();
        }

        public static JsonObject Mirror(JsonObject source)
        {
            JsonObject part = ReflectCoordinates(source);
            if (part["marks"] is JsonArray marks)
            {
                ModelingMark.Reflect(marks);
            }
            if (KeepsMirroredOrder(part) == false)
            {
                return part;
            }
            bool mirrored = part["mirrored"]?.GetValue<bool>() ?? false;
            if (mirrored == true)
            {
                part.Remove("mirrored");
                return part;
            }
            part["mirrored"] = true;
            return part;
        }

        public static void ContinueMirroring(JsonObject replacement, JsonObject previous)
        {
            // Codex copies the listed coordinates to edit a mirrored part and never writes the field itself.
            if (previous["mirrored"] == null)
            {
                return;
            }
            if (KeepsMirroredOrder(replacement) == false)
            {
                return;
            }
            if (replacement["shape"].GetValue<string>() != previous["shape"].GetValue<string>())
            {
                return;
            }
            replacement["mirrored"] = previous["mirrored"].DeepClone();
        }

        private static bool KeepsMirroredOrder(JsonObject part)
        {
            return part["shape"]?.GetValue<string>() is "loft" or "ellipsoid" or "skin";
        }

        private static JsonObject ReflectCoordinates(JsonObject source)
        {
            JsonObject part = source.DeepClone().AsObject();
            NegateCoordinate(part["center"], 0, 3);
            NegateCoordinate(part["rotation"], 1, 3);
            NegateCoordinate(part["rotation"], 2, 3);
            switch (part["shape"]?.GetValue<string>())
            {
                case "loft":
                    foreach (JsonNode section in part["sections"].AsArray())
                    {
                        NegateCoordinate(section, 0, 5);
                    }
                    break;
                case "skin":
                    foreach (JsonNode ring in part["rings"].AsArray())
                    {
                        foreach (JsonNode point in ring.AsArray())
                        {
                            NegateCoordinate(point, 0, 3);
                        }
                    }
                    break;
                case "mesh":
                    foreach (JsonNode vertex in part["vertices"].AsArray())
                    {
                        NegateCoordinate(vertex, 0, 3);
                    }
                    ReverseCorners(part["faces"] ?? part["triangles"]);
                    break;
            }
            return part;
        }

        private static void NegateCoordinate(JsonNode value, int index, int length)
        {
            if (value == null)
            {
                return;
            }
            JsonArray coordinates = RequireArray(value, length);
            coordinates[index] = -ReadCoordinate(coordinates[index]);
        }

        private static void ReverseCorners(JsonNode polygons)
        {
            foreach (JsonNode polygon in polygons.AsArray())
            {
                JsonArray corners = polygon.AsArray();
                int[] order = corners.Select(corner => corner.GetValue<int>()).ToArray();
                // Keep the first corner so a four-corner face is split along the matching diagonal.
                for (int corner = 1; corner < order.Length; corner++)
                {
                    corners[corner] = order[order.Length - corner];
                }
            }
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
            if (part["shape"].GetValue<string>() == "ellipsoid")
            {
                Vector3 fitted = ProjectToSurface(center, target, towardCamera, token);
                part["center"] = new JsonArray(fitted.X, fitted.Y, fitted.Z);
                return;
            }
            Matrix4x4 rotation = ReadRotation(part);
            Matrix4x4 inverseRotation = Matrix4x4.Transpose(rotation);
            // Change the copy so that a section outside the target leaves the whole part as it was.
            JsonArray sections = part["sections"].DeepClone().AsArray();
            foreach (JsonNode node in sections)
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
            part["sections"] = sections;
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

        private static (Vector3[], int[], int[]) Box(Vector3 size)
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
            int[] faces = [0, 3, 2, 1, 4, 5, 6, 7, 0, 4, 7, 3, 1, 2, 6, 5, 0, 1, 5, 4, 3, 7, 6, 2];
            return (vertices, indices, faces);
        }

        private static (Vector3[], int[], int[]) Ellipsoid(Vector3 radius, int segments)
        {
            int latitudeBands = FindLatitudeBands(segments);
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
            return (vertices, ConnectRings(rings, segments), ConnectRingFaces(rings, segments, false));
        }

        private static int FindLatitudeBands(int segments)
        {
            return Math.Max(3, segments / 2);
        }

        private static (Vector3[], int[], int[]) Loft(JsonArray sections, int segments)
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
            return (vertices, ConnectRings(centers.Length, segments), ConnectRingFaces(centers.Length, segments, true));
        }

        private static (Vector3[], int[], int[]) Skin(JsonArray rings)
        {
            if (rings.Count < 2)
            {
                throw new InvalidDataException("A skin needs at least two rings.");
            }
            if (rings.Count > 128)
            {
                throw new InvalidDataException("A skin supports at most 128 rings.");
            }
            List<Vector3[]> contours = new(rings.Count);
            int segments = 0;
            foreach (JsonNode ring in rings)
            {
                JsonArray points = ring.AsArray();
                if (points.Count < 3)
                {
                    throw new InvalidDataException("A skin ring needs at least three points.");
                }
                if (points.Count > 64)
                {
                    throw new InvalidDataException("A skin ring supports at most 64 points.");
                }
                Vector3[] contour = new Vector3[points.Count];
                for (int index = 0; index < points.Count; index++)
                {
                    contour[index] = ReadPoint(points[index]);
                }
                contours.Add(contour);
                segments = Math.Max(segments, contour.Length);
            }
            List<Vector3> ringPoints = new(contours.Count * segments + 2);
            foreach (Vector3[] contour in contours)
            {
                if (contour.Length == segments)
                {
                    ringPoints.AddRange(contour);
                    continue;
                }
                ringPoints.AddRange(ResampleContour(contour, segments));
            }
            List<int> indices = new((contours.Count + 1) * segments * 6);
            List<int> faces = new((contours.Count + 1) * segments * 4);
            int lastRing = (contours.Count - 1) * segments;
            for (int ring = 0; ring < lastRing; ring += segments)
            {
                for (int segment = 0; segment < segments; segment++)
                {
                    int first = ring + segment;
                    int next = ring + (segment + 1) % segments;
                    indices.AddRange(new[] { first, next, first + segments, next, next + segments, first + segments });
                    AddFace(faces, first, next, next + segments, first + segments);
                }
            }
            ModelingCapBuilder.Add(ringPoints, 0, segments, true, indices, faces);
            ModelingCapBuilder.Add(ringPoints, lastRing, segments, false, indices, faces);
            Vector3[] vertices = ringPoints.ToArray();
            int[] triangles = indices.ToArray();
            int[] polygons = faces.ToArray();
            if (FindSignedVolume(vertices, triangles) < 0)
            {
                ReverseFaces(triangles, polygons);
            }
            return RemoveCollapsedFaces(vertices, triangles, polygons);
        }

        private static Vector3[] ResampleContour(Vector3[] contour, int count)
        {
            float[] distances = new float[contour.Length + 1];
            for (int index = 0; index < contour.Length; index++)
            {
                distances[index + 1] = distances[index] + Vector3.Distance(contour[index], contour[(index + 1) % contour.Length]);
            }
            Vector3[] points = new Vector3[count];
            int edge = 0;
            for (int index = 0; index < count; index++)
            {
                float distance = distances[^1] * index / count;
                while (edge < contour.Length - 1)
                {
                    if (distances[edge + 1] > distance)
                    {
                        break;
                    }
                    edge++;
                }
                float length = distances[edge + 1] - distances[edge];
                float amount = 0;
                if (length > 0)
                {
                    amount = (distance - distances[edge]) / length;
                }
                points[index] = Vector3.Lerp(contour[edge], contour[(edge + 1) % contour.Length], amount);
            }
            return points;
        }

        private static double FindSignedVolume(Vector3[] vertices, int[] indices)
        {
            Vector3 origin = vertices[0];
            double volume = 0;
            for (int index = 0; index < indices.Length; index += 3)
            {
                Vector3 first = vertices[indices[index]] - origin;
                Vector3 second = vertices[indices[index + 1]] - origin;
                Vector3 third = vertices[indices[index + 2]] - origin;
                volume += Vector3.Dot(first, Vector3.Cross(second, third));
            }
            return volume;
        }

        private static void ReverseFaces(int[] indices, int[] faces)
        {
            for (int index = 0; index < indices.Length; index += 3)
            {
                (indices[index + 1], indices[index + 2]) = (indices[index + 2], indices[index + 1]);
            }
            for (int face = 0; face < faces.Length; face += 4)
            {
                int lastCorner = face + 3;
                if (faces[lastCorner] < 0)
                {
                    lastCorner = face + 2;
                }
                (faces[face + 1], faces[lastCorner]) = (faces[lastCorner], faces[face + 1]);
            }
        }

        private static (Vector3[], int[], int[]) RemoveCollapsedFaces(Vector3[] vertices, int[] indices, int[] faces)
        {
            List<int> remainingIndices = new(indices.Length);
            for (int index = 0; index < indices.Length; index += 3)
            {
                Vector3 origin = vertices[indices[index]];
                Vector3 normal = Vector3.Cross(vertices[indices[index + 1]] - origin, vertices[indices[index + 2]] - origin);
                if (normal.LengthSquared() <= 0)
                {
                    continue;
                }
                remainingIndices.Add(indices[index]);
                remainingIndices.Add(indices[index + 1]);
                remainingIndices.Add(indices[index + 2]);
            }
            if (remainingIndices.Count == 0)
            {
                throw new InvalidDataException("The skin has no visible surface.");
            }
            List<int> remainingFaces = new(faces.Length);
            int[] corners = new int[4];
            for (int face = 0; face < faces.Length; face += 4)
            {
                int count = 0;
                for (int corner = 0; corner < 4; corner++)
                {
                    int index = faces[face + corner];
                    if (index < 0)
                    {
                        continue;
                    }
                    if (count > 0)
                    {
                        if (vertices[index] == vertices[corners[count - 1]])
                        {
                            continue;
                        }
                    }
                    corners[count] = index;
                    count++;
                }
                if (count > 1)
                {
                    if (vertices[corners[0]] == vertices[corners[count - 1]])
                    {
                        count--;
                    }
                }
                if (count < 3)
                {
                    continue;
                }
                if (count == 3)
                {
                    corners[3] = -1;
                }
                remainingFaces.AddRange(corners);
            }
            return (vertices, remainingIndices.ToArray(), remainingFaces.ToArray());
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

        private static int[] ConnectRingFaces(int rings, int segments, bool flatCaps)
        {
            List<int> faces = new((rings + 1) * segments * 4);
            for (int ring = 0; ring < rings - 1; ring++)
            {
                for (int segment = 0; segment < segments; segment++)
                {
                    int first = ring * segments + segment;
                    int next = ring * segments + (segment + 1) % segments;
                    AddFace(faces, first, next, next + segments, first + segments);
                }
            }
            int firstCap = rings * segments;
            int lastRing = (rings - 1) * segments;
            int step = 1;
            if (segments == 4)
            {
                if (flatCaps == true)
                {
                    AddFace(faces, 3, 2, 1, 0);
                    AddFace(faces, lastRing, lastRing + 1, lastRing + 2, lastRing + 3);
                    return faces.ToArray();
                }
            }
            else if (segments > 4)
            {
                // Merge two neighboring cap triangles. Fewer segments would make the merged face concave.
                step = 2;
            }
            for (int segment = 0; segment < segments; segment += step)
            {
                int next = (segment + 1) % segments;
                int opposite = -1;
                if (segment + 2 <= segments)
                {
                    if (step == 2)
                    {
                        opposite = (segment + 2) % segments;
                    }
                }
                if (opposite < 0)
                {
                    AddFace(faces, firstCap, next, segment, -1);
                    AddFace(faces, firstCap + 1, lastRing + segment, lastRing + next, -1);
                    continue;
                }
                AddFace(faces, firstCap, opposite, next, segment);
                AddFace(faces, firstCap + 1, lastRing + segment, lastRing + next, lastRing + opposite);
            }
            return faces.ToArray();
        }

        private static void AddFace(List<int> faces, int first, int second, int third, int fourth)
        {
            faces.Add(first);
            faces.Add(second);
            faces.Add(third);
            faces.Add(fourth);
        }

        private static (Vector3[], int[], int[]) CustomMesh(JsonArray points, JsonArray polygons)
        {
            if (points.Count > 16_384)
            {
                throw new InvalidDataException("Too many vertices in an explicit mesh.");
            }
            if (polygons.Count > 32_768)
            {
                throw new InvalidDataException("Too many faces in an explicit mesh.");
            }
            if (polygons.Count == 0)
            {
                throw new InvalidDataException("An explicit mesh needs faces.");
            }
            Vector3[] vertices = new Vector3[points.Count];
            for (int index = 0; index < points.Count; index++)
            {
                vertices[index] = ReadPoint(points[index]);
            }
            List<int> indices = new(polygons.Count * 6);
            int[] faces = new int[polygons.Count * 4];
            for (int polygon = 0; polygon < polygons.Count; polygon++)
            {
                JsonArray corners = polygons[polygon].AsArray();
                if (corners.Count is not (3 or 4))
                {
                    throw new InvalidDataException("A mesh face needs three or four corners.");
                }
                int offset = polygon * 4;
                faces[offset + 3] = -1;
                for (int corner = 0; corner < corners.Count; corner++)
                {
                    int index = corners[corner].GetValue<int>();
                    if ((uint)index >= vertices.Length)
                    {
                        throw new InvalidDataException("Mesh vertex index is out of range.");
                    }
                    faces[offset + corner] = index;
                }
                EnsureUsableFace(vertices, faces, offset);
                AddTriangles(vertices, indices, faces[offset], faces[offset + 1], faces[offset + 2], faces[offset + 3]);
            }
            return (vertices, indices.ToArray(), faces);
        }

        private static void EnsureUsableFace(Vector3[] vertices, int[] faces, int offset)
        {
            int cornerCount = 4;
            if (faces[offset + 3] < 0)
            {
                cornerCount = 3;
            }
            string faceName = "Mesh face " + (offset / 4).ToString(CultureInfo.InvariantCulture);
            for (int corner = 1; corner < cornerCount; corner++)
            {
                for (int previous = 0; previous < corner; previous++)
                {
                    if (vertices[faces[offset + corner]] == vertices[faces[offset + previous]])
                    {
                        throw new InvalidDataException(faceName + " repeats a corner.");
                    }
                }
            }
            if (cornerCount == 3)
            {
                return;
            }
            Vector3 first = vertices[faces[offset]];
            Vector3 second = vertices[faces[offset + 1]];
            Vector3 third = vertices[faces[offset + 2]];
            Vector3 fourth = vertices[faces[offset + 3]];
            if (CanSplit(first, second, third, fourth) == true)
            {
                return;
            }
            // A strongly bent face folds in every corner order. A crossed face becomes usable once two corners change places.
            bool isCrossed = CanSplit(first, second, fourth, third);
            if (isCrossed == false)
            {
                isCrossed = CanSplit(first, third, second, fourth);
            }
            if (isCrossed == true)
            {
                throw new InvalidDataException(faceName + " crosses itself. List its corners in order around the outline.");
            }
        }

        private static void EnsureFaceAreas(Vector3[] vertices, int[] faces)
        {
            // Refinement spreads the points of a flat face, so the face would no longer be recognizable afterwards.
            const float smallestRatio = 0.000001f;
            for (int face = 0; face < faces.Length; face += 4)
            {
                Vector3 first = vertices[faces[face]];
                Vector3 second = vertices[faces[face + 1]] - first;
                Vector3 third = vertices[faces[face + 2]] - first;
                float area = Vector3.Cross(second, third).Length();
                float size = MathF.Max(second.LengthSquared(), third.LengthSquared());
                if (faces[face + 3] >= 0)
                {
                    Vector3 fourth = vertices[faces[face + 3]] - first;
                    area = MathF.Max(area, MathF.Max(Vector3.Cross(third, fourth).Length(), Vector3.Cross(second, fourth).Length()));
                    size = MathF.Max(size, fourth.LengthSquared());
                }
                if (area <= size * smallestRatio)
                {
                    throw new InvalidDataException("Mesh face " + (face / 4).ToString(CultureInfo.InvariantCulture) + " has no area.");
                }
            }
        }

        private static bool CanSplit(Vector3 first, Vector3 second, Vector3 third, Vector3 fourth)
        {
            if (HasMatchingSides(first, second, third, fourth) == true)
            {
                return true;
            }
            return HasMatchingSides(second, third, fourth, first);
        }

        private static bool HasMatchingSides(Vector3 first, Vector3 second, Vector3 third, Vector3 fourth)
        {
            Vector3 diagonal = third - first;
            Vector3 firstNormal = Vector3.Cross(second - first, diagonal);
            Vector3 secondNormal = Vector3.Cross(diagonal, fourth - first);
            return Vector3.Dot(firstNormal, secondNormal) > 0;
        }

        private static void AddTriangles(Vector3[] vertices, List<int> indices, int first, int second, int third, int fourth)
        {
            if (fourth < 0)
            {
                indices.AddRange(new[] { first, second, third });
                return;
            }
            if (HasMatchingSides(vertices[first], vertices[second], vertices[third], vertices[fourth]) == true)
            {
                indices.AddRange(new[] { first, second, third, first, third, fourth });
                return;
            }
            // This diagonal folds a concave face. Split across the other two corners.
            indices.AddRange(new[] { first, second, fourth, second, third, fourth });
        }

        private static Vector3 ReadPoint(JsonNode value)
        {
            JsonArray point = RequireArray(value, 3);
            return new Vector3(ReadCoordinate(point[0]), ReadCoordinate(point[1]), ReadCoordinate(point[2]));
        }

        private static Vector3 ReadVector(JsonNode value, Vector3 defaultValue)
        {
            if (value == null)
            {
                return defaultValue;
            }
            return ReadPoint(value);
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
