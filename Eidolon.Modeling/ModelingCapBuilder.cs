using System.Numerics;

namespace Eidolon.Modeling
{
    internal static class ModelingCapBuilder
    {
        public static void Add(List<Vector3> vertices, int offset, int count, bool reversed, List<int> indices, List<int> faces)
        {
            List<int> corners = FindDistinctCorners(vertices, offset, count);
            if (corners.Count < 3)
            {
                return;
            }
            Vector3 center = Vector3.Zero;
            foreach (int corner in corners)
            {
                center += vertices[corner];
            }
            center /= corners.Count;
            Vector3 normal = Vector3.Zero;
            float surface = 0;
            float extent = 0;
            for (int index = 0; index < corners.Count; index++)
            {
                Vector3 position = vertices[corners[index]] - center;
                Vector3 area = Vector3.Cross(position, vertices[corners[(index + 1) % corners.Count]] - center);
                normal += area;
                surface += area.Length();
                extent = MathF.Max(extent, position.LengthSquared());
            }
            if (surface <= extent * 0.000001f)
            {
                // A ring flattened to a line or a point leaves no opening to close.
                return;
            }
            List<int[]> triangles;
            List<int[]> polygons;
            if (normal.Length() <= surface * 0.001f)
            {
                // An outline that crosses itself has no inside. Keep it closed around its center.
                triangles = ConnectToCenter(corners.Count);
                polygons = triangles;
            }
            else
            {
                (double X, double Y)[] points = Project(vertices, corners, center, Vector3.Normalize(normal));
                double tolerance = surface * 0.000001;
                triangles = Divide(points, corners.Count, tolerance);
                polygons = MergeTriangles(points, triangles, tolerance);
            }
            if (triangles.Any(triangle => triangle.Contains(corners.Count)) == true)
            {
                corners.Add(vertices.Count);
                vertices.Add(center);
            }
            foreach (int[] triangle in triangles)
            {
                AddPolygon(triangle, corners, reversed, indices);
            }
            foreach (int[] polygon in polygons)
            {
                AddPolygon(polygon, corners, reversed, faces);
                if (polygon.Length == 3)
                {
                    faces.Add(-1);
                }
            }
        }

        private static List<int> FindDistinctCorners(List<Vector3> vertices, int offset, int count)
        {
            List<int> corners = new(count + 1);
            for (int index = offset; index < offset + count; index++)
            {
                if (corners.Count > 0)
                {
                    if (vertices[index] == vertices[corners[^1]])
                    {
                        continue;
                    }
                }
                corners.Add(index);
            }
            while (corners.Count > 1)
            {
                if (vertices[corners[^1]] != vertices[corners[0]])
                {
                    break;
                }
                corners.RemoveAt(corners.Count - 1);
            }
            return corners;
        }

        private static (double X, double Y)[] Project(List<Vector3> vertices, List<int> corners, Vector3 center, Vector3 normal)
        {
            Vector3 reference = Vector3.UnitX;
            if (MathF.Abs(normal.X) > 0.7f)
            {
                reference = Vector3.UnitY;
            }
            Vector3 across = Vector3.Normalize(Vector3.Cross(normal, reference));
            Vector3 up = Vector3.Cross(normal, across);
            // The last point is the center of the outline.
            (double X, double Y)[] points = new (double X, double Y)[corners.Count + 1];
            for (int index = 0; index < corners.Count; index++)
            {
                Vector3 position = vertices[corners[index]] - center;
                points[index] = (Vector3.Dot(position, across), Vector3.Dot(position, up));
            }
            return points;
        }

        private static List<int[]> Divide((double X, double Y)[] points, int count, double tolerance)
        {
            if (count > 4)
            {
                if (CanConnectToCenter(points, count, tolerance) == true)
                {
                    return ConnectToCenter(count);
                }
            }
            List<int[]> triangles = new(count - 2);
            List<int> remaining = Enumerable.Range(0, count).ToList();
            while (remaining.Count > 3)
            {
                int selected = -1;
                double shortest = double.PositiveInfinity;
                for (int index = 0; index < remaining.Count; index++)
                {
                    int previous = remaining[(index + remaining.Count - 1) % remaining.Count];
                    int next = remaining[(index + 1) % remaining.Count];
                    double length = FindSquaredDistance(points[previous], points[next]);
                    if (length >= shortest)
                    {
                        continue;
                    }
                    if (CanCutCorner(points, remaining, previous, remaining[index], next, tolerance) == false)
                    {
                        continue;
                    }
                    shortest = length;
                    selected = index;
                }
                if (selected < 0)
                {
                    // Outlines that cross themselves cannot be divided from the inside.
                    return ConnectToCenter(count);
                }
                triangles.Add(new[] { remaining[(selected + remaining.Count - 1) % remaining.Count], remaining[selected], remaining[(selected + 1) % remaining.Count] });
                remaining.RemoveAt(selected);
            }
            triangles.Add(remaining.ToArray());
            return triangles;
        }

        private static bool CanConnectToCenter((double X, double Y)[] points, int count, double tolerance)
        {
            double turn = 0;
            for (int index = 0; index < count; index++)
            {
                (double X, double Y) first = points[index];
                (double X, double Y) second = points[(index + 1) % count];
                double area = FindArea(points[count], first, second);
                if (area <= tolerance)
                {
                    return false;
                }
                turn += Math.Atan2(area, first.X * second.X + first.Y * second.Y);
            }
            return turn < Math.PI * 3;
        }

        private static List<int[]> ConnectToCenter(int count)
        {
            List<int[]> triangles = new(count);
            for (int index = 0; index < count; index++)
            {
                triangles.Add(new[] { count, index, (index + 1) % count });
            }
            return triangles;
        }

        private static bool CanCutCorner((double X, double Y)[] points, List<int> remaining, int previous, int corner, int next, double tolerance)
        {
            if (FindArea(points[previous], points[corner], points[next]) <= tolerance)
            {
                return false;
            }
            foreach (int other in remaining)
            {
                if (other == previous)
                {
                    continue;
                }
                if (other == corner)
                {
                    continue;
                }
                if (other == next)
                {
                    continue;
                }
                if (FindArea(points[previous], points[corner], points[other]) < -tolerance)
                {
                    continue;
                }
                if (FindArea(points[corner], points[next], points[other]) < -tolerance)
                {
                    continue;
                }
                if (FindArea(points[next], points[previous], points[other]) < -tolerance)
                {
                    continue;
                }
                return false;
            }
            return true;
        }

        private static List<int[]> MergeTriangles((double X, double Y)[] points, List<int[]> triangles, double tolerance)
        {
            Dictionary<(int First, int Second), (int[] Corners, double Quality)> pairs = new();
            for (int first = 0; first < triangles.Count; first++)
            {
                for (int second = first + 1; second < triangles.Count; second++)
                {
                    int[] corners = JoinTriangles(triangles[first], triangles[second]);
                    if (corners == null)
                    {
                        continue;
                    }
                    double quality = FindQuadQuality(points, corners, tolerance);
                    if (quality > 0)
                    {
                        pairs.Add((first, second), (corners, quality));
                    }
                }
            }
            List<int[]> polygons = new(triangles.Count);
            HashSet<int> merged = new();
            while (pairs.Count > 0)
            {
                // Start with the triangle that has the fewest choices so that fewer triangles are left over.
                int triangle = Enumerable.Range(0, triangles.Count).Where(index => pairs.Keys.Any(pair => IsInPair(pair, index))).MinBy(index => pairs.Keys.Count(pair => IsInPair(pair, index)));
                KeyValuePair<(int First, int Second), (int[] Corners, double Quality)> selected = pairs.Where(pair => IsInPair(pair.Key, triangle)).MaxBy(pair => pair.Value.Quality);
                polygons.Add(selected.Value.Corners);
                merged.Add(selected.Key.First);
                merged.Add(selected.Key.Second);
                foreach ((int First, int Second) pair in pairs.Keys.ToArray())
                {
                    if (merged.Contains(pair.First) == true)
                    {
                        pairs.Remove(pair);
                    }
                    else if (merged.Contains(pair.Second) == true)
                    {
                        pairs.Remove(pair);
                    }
                }
            }
            for (int index = 0; index < triangles.Count; index++)
            {
                if (merged.Contains(index) == false)
                {
                    polygons.Add(triangles[index]);
                }
            }
            return polygons;
        }

        private static bool IsInPair((int First, int Second) pair, int triangle)
        {
            if (pair.First == triangle)
            {
                return true;
            }
            return pair.Second == triangle;
        }

        private static int[] JoinTriangles(int[] first, int[] second)
        {
            for (int edge = 0; edge < 3; edge++)
            {
                int start = first[edge];
                int end = first[(edge + 1) % 3];
                for (int opposite = 0; opposite < 3; opposite++)
                {
                    if (second[opposite] != end)
                    {
                        continue;
                    }
                    if (second[(opposite + 1) % 3] != start)
                    {
                        continue;
                    }
                    return new[] { first[(edge + 2) % 3], start, second[(opposite + 2) % 3], end };
                }
            }
            return null;
        }

        private static double FindQuadQuality((double X, double Y)[] points, int[] corners, double tolerance)
        {
            double quality = double.PositiveInfinity;
            for (int corner = 0; corner < 4; corner++)
            {
                (double X, double Y) previous = points[corners[(corner + 3) % 4]];
                (double X, double Y) current = points[corners[corner]];
                (double X, double Y) next = points[corners[(corner + 1) % 4]];
                double area = FindArea(previous, current, next);
                if (area <= tolerance)
                {
                    return 0;
                }
                quality = Math.Min(quality, area / Math.Sqrt(FindSquaredDistance(previous, current) * FindSquaredDistance(current, next)));
            }
            return quality;
        }

        private static double FindArea((double X, double Y) first, (double X, double Y) second, (double X, double Y) third)
        {
            return (second.X - first.X) * (third.Y - first.Y) - (second.Y - first.Y) * (third.X - first.X);
        }

        private static double FindSquaredDistance((double X, double Y) first, (double X, double Y) second)
        {
            double x = second.X - first.X;
            double y = second.Y - first.Y;
            return x * x + y * y;
        }

        private static void AddPolygon(int[] polygon, List<int> corners, bool reversed, List<int> output)
        {
            output.Add(corners[polygon[0]]);
            for (int corner = 1; corner < polygon.Length; corner++)
            {
                int position = corner;
                if (reversed == true)
                {
                    position = polygon.Length - corner;
                }
                output.Add(corners[polygon[position]]);
            }
        }
    }
}
