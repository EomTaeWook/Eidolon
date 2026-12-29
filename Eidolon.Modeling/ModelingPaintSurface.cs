using System.Numerics;
using System.Text.Json.Nodes;

namespace Eidolon.Modeling
{
    // Finds the color of any point on a painted part.
    internal class ModelingPaintSurface
    {
        private const int DepthCells = 384;
        // A mark of one side fades out where the surface is almost parallel to the view. It would smear there.
        private const float WeakestFacing = 0.17f;
        private const float FullFacing = 0.3f;
        // A mark of both sides runs on instead, so its halves meet without a gap.
        private const float SeamFacing = 0.05f;
        private readonly Vector3[] _points;
        private readonly Vector3[] _normals;
        private readonly Vector3[] _faceNormals;
        private readonly List<ModelingMark> _marks;
        private readonly bool[] _touched;
        private readonly float[][] _depths = new float[ModelingProjection.SideCount][];
        private readonly Vector2[] _origins = new Vector2[ModelingProjection.SideCount];
        private readonly float _cellSize;

        public ModelingPaintSurface(ModelingMesh mesh, JsonObject part)
        {
            Mesh = mesh;
            _marks = ModelingMark.ReadAll(part["marks"].AsArray());
            _touched = new bool[_marks.Count];
            _points = ModelingGeometry.FindLocalPoints(part, mesh.Vertices);
            _normals = ModelingGeometry.FindLocalDirections(part, mesh.Normals);
            Indices = mesh.Indices;
            FaceTriangles = MatchTriangles(Indices);
            if (FaceTriangles == null)
            {
                // Some caps list other triangles than their faces. Split the faces so both share texture coordinates.
                Indices = ModelingGeometry.SplitFaces(mesh.Vertices, mesh.Faces);
                FaceTriangles = MatchTriangles(Indices);
            }
            _faceNormals = FindFaceNormals();
            Vector3 minimum = new(float.PositiveInfinity);
            Vector3 maximum = new(float.NegativeInfinity);
            foreach (Vector3 point in _points)
            {
                minimum = Vector3.Min(minimum, point);
                maximum = Vector3.Max(maximum, point);
            }
            Vector3 size = maximum - minimum;
            _cellSize = MathF.Max(size.X, MathF.Max(size.Y, size.Z)) / DepthCells;
            Minimum = minimum;
            Maximum = maximum;
        }

        public ModelingMesh Mesh
        {
            get;
        }

        public int[] Indices
        {
            get;
        }

        // Two entries per face. Each is the first position of a triangle in Indices or -1.
        public int[] FaceTriangles
        {
            get;
        }

        public int FaceCount
        {
            get
            {
                return Mesh.Faces.Length / 4;
            }
        }

        public Vector3 Minimum
        {
            get;
        }

        public Vector3 Maximum
        {
            get;
        }

        public Vector3 GetPoint(int vertex)
        {
            return _points[vertex];
        }

        public Vector3 GetFaceNormal(int face)
        {
            return _faceNormals[face];
        }

        public IEnumerable<string> FindUntouchedMarks()
        {
            for (int index = 0; index < _marks.Count; index++)
            {
                if (_touched[index] == false)
                {
                    yield return _marks[index].Label;
                }
            }
        }

        public bool MayHaveMark(int face)
        {
            foreach (ModelingMark mark in _marks)
            {
                float weakest = WeakestFacing;
                if (mark.Sides.Count > 1)
                {
                    weakest = -SeamFacing;
                }
                foreach (ModelingSide side in mark.Sides)
                {
                    Vector2 minimum = new(float.PositiveInfinity);
                    Vector2 maximum = new(float.NegativeInfinity);
                    float facing = ModelingProjection.Project(side, _faceNormals[face]).Z;
                    for (int corner = 0; corner < 4; corner++)
                    {
                        int vertex = Mesh.Faces[face * 4 + corner];
                        if (vertex < 0)
                        {
                            continue;
                        }
                        Vector3 point = ModelingProjection.Project(side, _points[vertex]);
                        minimum = Vector2.Min(minimum, new Vector2(point.X, point.Y));
                        maximum = Vector2.Max(maximum, new Vector2(point.X, point.Y));
                        if (_normals.Length > 0)
                        {
                            facing = MathF.Max(facing, ModelingProjection.Project(side, _normals[vertex]).Z);
                        }
                    }
                    if (facing <= weakest)
                    {
                        continue;
                    }
                    if (IsApart(minimum, maximum, mark) == true)
                    {
                        continue;
                    }
                    return true;
                }
            }
            return false;
        }

        public Vector3 FindColor(int face, int triangle, Vector3 weights, float texelSize)
        {
            int first = Indices[triangle];
            int second = Indices[triangle + 1];
            int third = Indices[triangle + 2];
            Vector3 position = _points[first] * weights.X + _points[second] * weights.Y + _points[third] * weights.Z;
            Vector3 normal = _faceNormals[face];
            if (_normals.Length > 0)
            {
                Vector3 blended = _normals[first] * weights.X + _normals[second] * weights.Y + _normals[third] * weights.Z;
                if (blended.LengthSquared() > 0)
                {
                    normal = Vector3.Normalize(blended);
                }
            }
            Vector3 color = Mesh.Color;
            for (int index = 0; index < _marks.Count; index++)
            {
                ModelingMark mark = _marks[index];
                float coverage = 0;
                foreach (ModelingSide side in mark.Sides)
                {
                    coverage = MathF.Max(coverage, FindCoverage(mark, side, position, normal, texelSize));
                }
                if (coverage <= 0)
                {
                    continue;
                }
                _touched[index] = true;
                color = Vector3.Lerp(color, mark.Color, coverage);
            }
            return color;
        }

        private float FindCoverage(ModelingMark mark, ModelingSide side, Vector3 position, Vector3 normal, float texelSize)
        {
            Vector3 projected = ModelingProjection.Project(side, position);
            Vector2 point = new(projected.X, projected.Y);
            if (IsApart(point - new Vector2(texelSize), point + new Vector2(texelSize), mark) == true)
            {
                return 0;
            }
            float slope = ModelingProjection.Project(side, normal).Z;
            float strength = (slope - WeakestFacing) / (FullFacing - WeakestFacing);
            if (mark.Sides.Count > 1)
            {
                strength = slope + SeamFacing;
            }
            if (strength <= 0)
            {
                return 0;
            }
            float coverage = Math.Clamp(0.5f - mark.FindDistance(point) / texelSize, 0, 1);
            if (coverage <= 0)
            {
                return 0;
            }
            if (slope <= SeamFacing)
            {
                // Both sides see this surface edge on. Its depth does not tell whether it is hidden.
                return coverage;
            }
            if (IsVisible(side, projected, _cellSize / slope) == false)
            {
                return 0;
            }
            if (mark.Sides.Count > 1)
            {
                return coverage;
            }
            return coverage * MathF.Min(strength, 1);
        }

        private static bool IsApart(Vector2 minimum, Vector2 maximum, ModelingMark mark)
        {
            if (minimum.X > mark.Maximum.X)
            {
                return true;
            }
            if (minimum.Y > mark.Maximum.Y)
            {
                return true;
            }
            if (maximum.X < mark.Minimum.X)
            {
                return true;
            }
            return maximum.Y < mark.Minimum.Y;
        }

        private bool IsVisible(ModelingSide side, Vector3 projected, float tolerance)
        {
            // Another area of the same part may cover this point from the marked side.
            float[] depths = _depths[(int)side];
            if (depths == null)
            {
                depths = CreateDepths(side);
                _depths[(int)side] = depths;
            }
            Vector2 origin = _origins[(int)side];
            int column = (int)((projected.X - origin.X) / _cellSize) + 1;
            int row = (int)((projected.Y - origin.Y) / _cellSize) + 1;
            float surface = float.PositiveInfinity;
            for (int nearRow = row - 1; nearRow <= row + 1; nearRow++)
            {
                for (int nearColumn = column - 1; nearColumn <= column + 1; nearColumn++)
                {
                    float depth = depths[Math.Clamp(nearRow, 0, DepthCells + 2) * (DepthCells + 3) + Math.Clamp(nearColumn, 0, DepthCells + 2)];
                    if (float.IsFinite(depth) == true)
                    {
                        surface = MathF.Min(surface, depth);
                    }
                }
            }
            if (float.IsFinite(surface) == false)
            {
                return true;
            }
            // The depth changes faster across one cell where the surface turns away from the side.
            return projected.Z >= surface - tolerance;
        }

        private float[] CreateDepths(ModelingSide side)
        {
            const int width = DepthCells + 3;
            float[] depths = new float[width * width];
            Array.Fill(depths, float.NegativeInfinity);
            Vector3 origin = ModelingProjection.Project(side, Minimum);
            _origins[(int)side] = new Vector2(origin.X, origin.Y);
            for (int triangle = 0; triangle < Indices.Length; triangle += 3)
            {
                Vector3 first = FindCell(side, Indices[triangle], origin);
                Vector3 second = FindCell(side, Indices[triangle + 1], origin);
                Vector3 third = FindCell(side, Indices[triangle + 2], origin);
                Vector3 minimum = Vector3.Min(first, Vector3.Min(second, third));
                Vector3 maximum = Vector3.Max(first, Vector3.Max(second, third));
                for (int row = (int)minimum.Y; row <= (int)maximum.Y; row++)
                {
                    for (int column = (int)minimum.X; column <= (int)maximum.X; column++)
                    {
                        Vector2 center = new(column + 0.5f, row + 0.5f);
                        if (ModelingProjection.FindWeights(new Vector2(first.X, first.Y), new Vector2(second.X, second.Y), new Vector2(third.X, third.Y), center, 0, out Vector3 weights) == false)
                        {
                            continue;
                        }
                        float depth = first.Z * weights.X + second.Z * weights.Y + third.Z * weights.Z;
                        int cell = row * width + column;
                        depths[cell] = MathF.Max(depths[cell], depth);
                    }
                }
            }
            return depths;
        }

        private Vector3 FindCell(ModelingSide side, int vertex, Vector3 origin)
        {
            Vector3 point = ModelingProjection.Project(side, _points[vertex]);
            return new Vector3((point.X - origin.X) / _cellSize + 1, (point.Y - origin.Y) / _cellSize + 1, point.Z);
        }

        private Vector3[] FindFaceNormals()
        {
            // Explicit faces may all point inward. The enclosed volume tells which side is outside.
            double volume = 0;
            Vector3 origin = _points[0];
            for (int index = 0; index < Indices.Length; index += 3)
            {
                volume += Vector3.Dot(_points[Indices[index]] - origin, Vector3.Cross(_points[Indices[index + 1]] - origin, _points[Indices[index + 2]] - origin));
            }
            Vector3[] normals = new Vector3[FaceCount];
            for (int face = 0; face < normals.Length; face++)
            {
                Vector3 first = _points[Mesh.Faces[face * 4]];
                Vector3 second = _points[Mesh.Faces[face * 4 + 1]];
                Vector3 third = _points[Mesh.Faces[face * 4 + 2]];
                Vector3 last = second;
                if (Mesh.Faces[face * 4 + 3] >= 0)
                {
                    last = _points[Mesh.Faces[face * 4 + 3]];
                }
                Vector3 normal = Vector3.Cross(third - first, last - second);
                if (last == second)
                {
                    normal = Vector3.Cross(second - first, third - first);
                }
                if (volume < 0)
                {
                    normal = -normal;
                }
                if (normal.LengthSquared() > 0)
                {
                    normal = Vector3.Normalize(normal);
                }
                normals[face] = normal;
            }
            if (volume < 0)
            {
                for (int index = 0; index < _normals.Length; index++)
                {
                    _normals[index] = -_normals[index];
                }
            }
            return normals;
        }

        private int[] MatchTriangles(int[] indices)
        {
            int[] places = FindPlaces(_points);
            Dictionary<(int, int, int), int> faces = new(FaceCount * 4);
            for (int face = 0; face < FaceCount; face++)
            {
                int first = places[Mesh.Faces[face * 4]];
                int second = places[Mesh.Faces[face * 4 + 1]];
                int third = places[Mesh.Faces[face * 4 + 2]];
                faces.TryAdd(SortCorners(first, second, third), face);
                if (Mesh.Faces[face * 4 + 3] < 0)
                {
                    continue;
                }
                int fourth = places[Mesh.Faces[face * 4 + 3]];
                faces.TryAdd(SortCorners(first, second, fourth), face);
                faces.TryAdd(SortCorners(first, third, fourth), face);
                faces.TryAdd(SortCorners(second, third, fourth), face);
            }
            int[] triangles = new int[FaceCount * 2];
            Array.Fill(triangles, -1);
            for (int triangle = 0; triangle < indices.Length; triangle += 3)
            {
                if (faces.TryGetValue(SortCorners(places[indices[triangle]], places[indices[triangle + 1]], places[indices[triangle + 2]]), out int face) == false)
                {
                    return null;
                }
                if (triangles[face * 2] < 0)
                {
                    triangles[face * 2] = triangle;
                    continue;
                }
                if (triangles[face * 2 + 1] >= 0)
                {
                    return null;
                }
                triangles[face * 2 + 1] = triangle;
            }
            return triangles;
        }

        public static int[] FindPlaces(Vector3[] points)
        {
            Dictionary<Vector3, int> numbers = new(points.Length);
            int[] places = new int[points.Length];
            for (int index = 0; index < points.Length; index++)
            {
                if (numbers.TryGetValue(points[index], out int place) == false)
                {
                    place = index;
                    numbers.Add(points[index], index);
                }
                places[index] = place;
            }
            return places;
        }

        private static (int, int, int) SortCorners(int first, int second, int third)
        {
            if (first > second)
            {
                (first, second) = (second, first);
            }
            if (second > third)
            {
                (second, third) = (third, second);
            }
            if (first > second)
            {
                (first, second) = (second, first);
            }
            return (first, second, third);
        }
    }
}
