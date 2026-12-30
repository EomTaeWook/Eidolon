using System.Numerics;

namespace Eidolon.Modeling
{
    internal static class ModelingSubdivision
    {
        public const int MaximumLevel = 2;
        private const int FittingPasses = 3;

        public static (Vector3[] Vertices, int[] Faces) Refine(Vector3[] vertices, int[] faces, int level)
        {
            (Vector3[] cage, int[] cageFaces) = FitCage(vertices, faces, level);
            return Split(cage, cageFaces, level);
        }

        public static long CountTriangles(Vector3[] vertices, int[] faces, int level)
        {
            // The first step makes one four-corner face from each corner. Every further step makes four from each face.
            long faceCount = Weld(vertices, faces).Faces.Count(corner => corner >= 0);
            return faceCount * 2 << (level - 1) * 2;
        }

        public static float[] MeasureErrors(Vector3[] vertices, int[] faces, int level)
        {
            // Each entry is the average gap that remains when refinement stops at that level.
            float[] errors = new float[level];
            (Vector3[] points, int[] corners) = FitCage(vertices, faces, level);
            for (int step = 0; step < level; step++)
            {
                (Vector3[] refinedPoints, int[] refinedCorners) = SplitOnce(points, corners);
                double total = 0;
                int count = 0;
                for (int offset = 0; offset < refinedCorners.Length; offset += 4)
                {
                    // A refined face starts at an old corner and continues to the point between that corner and the next one.
                    int corner = offset / 4;
                    int start = refinedCorners[offset];
                    int middle = refinedCorners[offset + 1];
                    int end = FindNextCorner(refinedCorners, corner);
                    total += Vector3.DistanceSquared(refinedPoints[middle], (points[start] + points[end]) / 2);
                    count++;
                }
                errors[step] = (float)Math.Sqrt(total / count);
                points = refinedPoints;
                corners = refinedCorners;
            }
            for (int step = level - 2; step >= 0; step--)
            {
                errors[step] += errors[step + 1];
            }
            return errors;
        }

        private static int FindNextCorner(int[] refinedCorners, int corner)
        {
            // Faces that share the same center point come from one old face and follow its corner order.
            int center = refinedCorners[corner * 4 + 2];
            int next = corner + 1;
            if (next * 4 < refinedCorners.Length)
            {
                if (refinedCorners[next * 4 + 2] == center)
                {
                    return refinedCorners[next * 4];
                }
            }
            int first = corner;
            while (first > 0)
            {
                if (refinedCorners[(first - 1) * 4 + 2] != center)
                {
                    break;
                }
                first--;
            }
            return refinedCorners[first * 4];
        }

        private static (Vector3[] Cage, int[] Faces) FitCage(Vector3[] vertices, int[] faces, int level)
        {
            // Refinement pulls the surface inside its cage. Move the cage outward until the surface passes near the listed points.
            (Vector3[] targets, int[] corners) = Weld(vertices, faces);
            Vector3[] cage = targets.ToArray();
            for (int pass = 0; pass < FittingPasses; pass++)
            {
                Vector3[] refined = Split(cage, corners, level).Vertices;
                for (int index = 0; index < cage.Length; index++)
                {
                    cage[index] += targets[index] - refined[index];
                }
            }
            return (cage, corners);
        }

        private static (Vector3[] Vertices, int[] Faces) Split(Vector3[] vertices, int[] faces, int level)
        {
            for (int step = 0; step < level; step++)
            {
                (vertices, faces) = SplitOnce(vertices, faces);
            }
            return (vertices, faces);
        }

        private static (Vector3[] Vertices, int[] Faces) Weld(Vector3[] vertices, int[] faces)
        {
            Dictionary<Vector3, int> numbers = new();
            List<Vector3> points = new();
            List<int> corners = new(faces.Length);
            int[] face = new int[4];
            for (int offset = 0; offset < faces.Length; offset += 4)
            {
                int count = 0;
                for (int corner = 0; corner < 4; corner++)
                {
                    int index = faces[offset + corner];
                    if (index < 0)
                    {
                        continue;
                    }
                    if (numbers.TryGetValue(vertices[index], out int number) == false)
                    {
                        number = points.Count;
                        numbers.Add(vertices[index], number);
                        points.Add(vertices[index]);
                    }
                    if (face.AsSpan(0, count).Contains(number) == true)
                    {
                        continue;
                    }
                    face[count] = number;
                    count++;
                }
                if (count < 3)
                {
                    continue;
                }
                if (count == 3)
                {
                    face[3] = -1;
                }
                corners.AddRange(face);
            }
            return (points.ToArray(), corners.ToArray());
        }

        private static (Vector3[] Vertices, int[] Faces) SplitOnce(Vector3[] vertices, int[] faces)
        {
            int faceCount = faces.Length / 4;
            Vector3[] faceCenters = new Vector3[faceCount];
            int[] cornerEdges = new int[faces.Length];
            Dictionary<(int, int), int> edgeNumbers = new(faces.Length);
            List<int> edgeStarts = new(faces.Length);
            List<int> edgeEnds = new(faces.Length);
            List<int> edgeFaceCounts = new(faces.Length);
            List<Vector3> edgeFaceSums = new(faces.Length);
            int[] vertexFaceCounts = new int[vertices.Length];
            Vector3[] vertexFaceSums = new Vector3[vertices.Length];
            int cornerTotal = 0;
            for (int face = 0; face < faceCount; face++)
            {
                int count = CountCorners(faces, face);
                cornerTotal += count;
                Vector3 center = Vector3.Zero;
                for (int corner = 0; corner < count; corner++)
                {
                    center += vertices[faces[face * 4 + corner]];
                }
                center /= count;
                faceCenters[face] = center;
                for (int corner = 0; corner < count; corner++)
                {
                    int start = faces[face * 4 + corner];
                    int end = faces[face * 4 + (corner + 1) % count];
                    vertexFaceCounts[start]++;
                    vertexFaceSums[start] += center;
                    (int, int) key = (Math.Min(start, end), Math.Max(start, end));
                    if (edgeNumbers.TryGetValue(key, out int edge) == false)
                    {
                        edge = edgeStarts.Count;
                        edgeNumbers.Add(key, edge);
                        edgeStarts.Add(start);
                        edgeEnds.Add(end);
                        edgeFaceCounts.Add(0);
                        edgeFaceSums.Add(Vector3.Zero);
                    }
                    edgeFaceCounts[edge]++;
                    edgeFaceSums[edge] += center;
                    cornerEdges[face * 4 + corner] = edge;
                }
            }
            int edgeCount = edgeStarts.Count;
            Vector3[] points = new Vector3[vertices.Length + edgeCount + faceCount];
            int[] vertexEdgeCounts = new int[vertices.Length];
            Vector3[] vertexEdgeSums = new Vector3[vertices.Length];
            int[] borderCounts = new int[vertices.Length];
            Vector3[] borderSums = new Vector3[vertices.Length];
            for (int edge = 0; edge < edgeCount; edge++)
            {
                int start = edgeStarts[edge];
                int end = edgeEnds[edge];
                Vector3 middle = (vertices[start] + vertices[end]) / 2;
                vertexEdgeCounts[start]++;
                vertexEdgeCounts[end]++;
                vertexEdgeSums[start] += middle;
                vertexEdgeSums[end] += middle;
                if (edgeFaceCounts[edge] == 2)
                {
                    points[vertices.Length + edge] = (middle + edgeFaceSums[edge] / 2) / 2;
                    continue;
                }
                points[vertices.Length + edge] = middle;
                borderCounts[start]++;
                borderCounts[end]++;
                borderSums[start] += vertices[end];
                borderSums[end] += vertices[start];
            }
            for (int index = 0; index < vertices.Length; index++)
            {
                points[index] = MoveVertex(vertices[index], vertexFaceCounts[index], vertexFaceSums[index], vertexEdgeCounts[index], vertexEdgeSums[index], borderCounts[index], borderSums[index]);
            }
            int firstCenter = vertices.Length + edgeCount;
            faceCenters.CopyTo(points, firstCenter);
            int[] refined = new int[cornerTotal * 4];
            int position = 0;
            for (int face = 0; face < faceCount; face++)
            {
                int count = CountCorners(faces, face);
                for (int corner = 0; corner < count; corner++)
                {
                    refined[position++] = faces[face * 4 + corner];
                    refined[position++] = vertices.Length + cornerEdges[face * 4 + corner];
                    refined[position++] = firstCenter + face;
                    refined[position++] = vertices.Length + cornerEdges[face * 4 + (corner + count - 1) % count];
                }
            }
            return (points, refined);
        }

        private static Vector3 MoveVertex(Vector3 vertex, int faceCount, Vector3 faceSum, int edgeCount, Vector3 edgeSum, int borderCount, Vector3 borderSum)
        {
            if (borderCount == 2)
            {
                return (vertex * 6 + borderSum) / 8;
            }
            if (borderCount > 0)
            {
                return vertex;
            }
            if (faceCount != edgeCount)
            {
                // Two closed surfaces touch only at this point.
                return vertex;
            }
            if (faceCount < 3)
            {
                return vertex;
            }
            return (faceSum / faceCount + edgeSum * 2 / faceCount + vertex * (faceCount - 3)) / faceCount;
        }

        private static int CountCorners(int[] faces, int face)
        {
            if (faces[face * 4 + 3] < 0)
            {
                return 3;
            }
            return 4;
        }
    }
}
