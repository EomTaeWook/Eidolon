using System.Numerics;

namespace Eidolon.Modeling
{
    internal static class ModelingChartBuilder
    {
        private const int SmoothingPasses = 3;
        private const int SmallestChart = 8;
        private const float WeakestSmoothing = 0.35f;
        private const float WeakestMerge = 0.25f;

        public static List<ModelingChart> Build(ModelingPaintSurface surface, float texelSize, CancellationToken token)
        {
            int[] neighbors = FindNeighbors(surface);
            ModelingSide[] sides = FindSides(surface, neighbors);
            List<ModelingChart> charts = new();
            bool[] assigned = new bool[surface.FaceCount];
            int[] lastAttempt = new int[surface.FaceCount];
            // Each cell holds the number of the last chart that covers it on that side.
            int[][] cells = new int[ModelingProjection.SideCount][];
            Queue<int> queue = new();
            for (int seed = 0; seed < surface.FaceCount; seed++)
            {
                if (assigned[seed] == true)
                {
                    continue;
                }
                token.ThrowIfCancellationRequested();
                int number = charts.Count + 1;
                ModelingSide side = sides[seed];
                cells[(int)side] ??= new int[FindCellColumns(surface, side, texelSize) * FindCellRows(surface, side, texelSize)];
                List<int> faces = new();
                Vector2 minimum = new(float.PositiveInfinity);
                Vector2 maximum = new(float.NegativeInfinity);
                queue.Enqueue(seed);
                lastAttempt[seed] = number;
                while (queue.TryDequeue(out int face) == true)
                {
                    if (ClaimCells(surface, face, side, texelSize, cells[(int)side], number) == false)
                    {
                        // The face would cover another face of this chart. It starts a new chart later.
                        continue;
                    }
                    assigned[face] = true;
                    faces.Add(face);
                    for (int corner = 0; corner < 4; corner++)
                    {
                        int vertex = surface.Mesh.Faces[face * 4 + corner];
                        if (vertex >= 0)
                        {
                            Vector2 point = Flatten(surface, side, vertex);
                            minimum = Vector2.Min(minimum, point);
                            maximum = Vector2.Max(maximum, point);
                        }
                        int neighbor = neighbors[face * 4 + corner];
                        if (neighbor < 0)
                        {
                            continue;
                        }
                        if (assigned[neighbor] == true)
                        {
                            continue;
                        }
                        if (lastAttempt[neighbor] == number)
                        {
                            continue;
                        }
                        if (sides[neighbor] != side)
                        {
                            continue;
                        }
                        lastAttempt[neighbor] = number;
                        queue.Enqueue(neighbor);
                    }
                }
                charts.Add(new ModelingChart(side, faces, minimum, maximum));
            }
            return charts;
        }

        public static Vector2 Flatten(ModelingPaintSurface surface, ModelingSide side, int vertex)
        {
            Vector3 point = ModelingProjection.Project(side, surface.GetPoint(vertex));
            return new Vector2(point.X, point.Y);
        }

        private static int FindCellColumns(ModelingPaintSurface surface, ModelingSide side, float cellSize)
        {
            return (int)((ModelingProjection.Project(side, surface.Maximum).X - ModelingProjection.Project(side, surface.Minimum).X) / cellSize) + 2;
        }

        private static int FindCellRows(ModelingPaintSurface surface, ModelingSide side, float cellSize)
        {
            return (int)((ModelingProjection.Project(side, surface.Maximum).Y - ModelingProjection.Project(side, surface.Minimum).Y) / cellSize) + 2;
        }

        private static bool ClaimCells(ModelingPaintSurface surface, int face, ModelingSide side, float cellSize, int[] cells, int number)
        {
            int columns = FindCellColumns(surface, side, cellSize);
            Vector3 corner = ModelingProjection.Project(side, surface.Minimum);
            Vector2 origin = new(corner.X, corner.Y);
            List<int> covered = new();
            for (int entry = 0; entry < 2; entry++)
            {
                int triangle = surface.FaceTriangles[face * 2 + entry];
                if (triangle < 0)
                {
                    continue;
                }
                Vector2 first = (Flatten(surface, side, surface.Indices[triangle]) - origin) / cellSize;
                Vector2 second = (Flatten(surface, side, surface.Indices[triangle + 1]) - origin) / cellSize;
                Vector2 third = (Flatten(surface, side, surface.Indices[triangle + 2]) - origin) / cellSize;
                Vector2 minimum = Vector2.Min(first, Vector2.Min(second, third));
                Vector2 maximum = Vector2.Max(first, Vector2.Max(second, third));
                for (int row = (int)minimum.Y; row <= (int)maximum.Y; row++)
                {
                    for (int column = (int)minimum.X; column <= (int)maximum.X; column++)
                    {
                        // A small margin keeps cells on a shared edge from counting as an overlap.
                        if (ModelingProjection.FindWeights(first, second, third, new Vector2(column + 0.5f, row + 0.5f), 0.01f, out _) == false)
                        {
                            continue;
                        }
                        int cell = row * columns + column;
                        if (cells[cell] == number)
                        {
                            return false;
                        }
                        covered.Add(cell);
                    }
                }
            }
            foreach (int cell in covered)
            {
                cells[cell] = number;
            }
            return true;
        }

        private static int[] FindNeighbors(ModelingPaintSurface surface)
        {
            int[] places = ModelingPaintSurface.FindPlaces(surface.Mesh.Vertices);
            int[] faces = surface.Mesh.Faces;
            int[] neighbors = new int[faces.Length];
            Array.Fill(neighbors, -1);
            Dictionary<(int, int), int> edges = new(faces.Length);
            for (int offset = 0; offset < faces.Length; offset++)
            {
                if (faces[offset] < 0)
                {
                    continue;
                }
                int face = offset / 4;
                int next = offset + 1;
                if (next == face * 4 + 4)
                {
                    next = face * 4;
                }
                else if (faces[next] < 0)
                {
                    next = face * 4;
                }
                int start = places[faces[offset]];
                int end = places[faces[next]];
                (int, int) key = (Math.Min(start, end), Math.Max(start, end));
                if (edges.Remove(key, out int other) == true)
                {
                    neighbors[offset] = other / 4;
                    neighbors[other] = face;
                    continue;
                }
                edges[key] = offset;
            }
            return neighbors;
        }

        private static ModelingSide[] FindSides(ModelingPaintSurface surface, int[] neighbors)
        {
            ModelingSide[] sides = new ModelingSide[surface.FaceCount];
            for (int face = 0; face < sides.Length; face++)
            {
                float strongest = float.NegativeInfinity;
                for (int side = 0; side < ModelingProjection.SideCount; side++)
                {
                    float facing = ModelingProjection.Project((ModelingSide)side, surface.GetFaceNormal(face)).Z;
                    if (facing > strongest)
                    {
                        strongest = facing;
                        sides[face] = (ModelingSide)side;
                    }
                }
            }
            int[] votes = new int[ModelingProjection.SideCount];
            for (int pass = 0; pass < SmoothingPasses; pass++)
            {
                for (int face = 0; face < sides.Length; face++)
                {
                    Array.Clear(votes);
                    int neighborCount = 0;
                    for (int corner = 0; corner < 4; corner++)
                    {
                        int neighbor = neighbors[face * 4 + corner];
                        if (neighbor >= 0)
                        {
                            votes[(int)sides[neighbor]]++;
                            neighborCount++;
                        }
                    }
                    int favorite = Array.IndexOf(votes, votes.Max());
                    if (votes[favorite] * 2 <= neighborCount)
                    {
                        continue;
                    }
                    if (ModelingProjection.Project((ModelingSide)favorite, surface.GetFaceNormal(face)).Z > WeakestSmoothing)
                    {
                        sides[face] = (ModelingSide)favorite;
                    }
                }
            }
            MergeSmallGroups(surface, neighbors, sides);
            return sides;
        }

        private static void MergeSmallGroups(ModelingPaintSurface surface, int[] neighbors, ModelingSide[] sides)
        {
            bool[] visited = new bool[sides.Length];
            Queue<int> queue = new();
            for (int seed = 0; seed < sides.Length; seed++)
            {
                if (visited[seed] == true)
                {
                    continue;
                }
                ModelingSide side = sides[seed];
                List<int> group = new();
                HashSet<ModelingSide> surroundings = new();
                visited[seed] = true;
                queue.Enqueue(seed);
                while (queue.TryDequeue(out int face) == true)
                {
                    group.Add(face);
                    for (int corner = 0; corner < 4; corner++)
                    {
                        int neighbor = neighbors[face * 4 + corner];
                        if (neighbor < 0)
                        {
                            continue;
                        }
                        if (sides[neighbor] != side)
                        {
                            surroundings.Add(sides[neighbor]);
                            continue;
                        }
                        if (visited[neighbor] == false)
                        {
                            visited[neighbor] = true;
                            queue.Enqueue(neighbor);
                        }
                    }
                }
                if (group.Count >= SmallestChart)
                {
                    continue;
                }
                float strongest = WeakestMerge;
                foreach (ModelingSide candidate in surroundings)
                {
                    float weakest = group.Min(face => ModelingProjection.Project(candidate, surface.GetFaceNormal(face)).Z);
                    if (weakest > strongest)
                    {
                        strongest = weakest;
                        side = candidate;
                    }
                }
                foreach (int face in group)
                {
                    sides[face] = side;
                }
            }
        }
    }
}
