using System.Numerics;

namespace Eidolon.Modeling
{
    // Groups the faces and triangles that cover the same area. A group keeps both lists on the same texture coordinates.
    internal class ModelingPatches
    {
        private readonly int[] _facePatches;
        private readonly int[] _faceStarts;
        private readonly int[] _faceOrder;
        private readonly int[] _triangleStarts;
        private readonly int[] _triangleOrder;

        public ModelingPatches(ModelingMesh mesh, int[] places)
        {
            int[] triangleFaces = MatchTriangles(mesh, places, out bool[] completed);
            int[] trianglePatches = new int[triangleFaces.Length];
            _facePatches = new int[completed.Length];
            Count = NumberPatches(mesh, places, triangleFaces, completed, _facePatches, trianglePatches);
            (_faceStarts, _faceOrder) = Sort(_facePatches, Count);
            (_triangleStarts, _triangleOrder) = Sort(trianglePatches, Count);
        }

        public int Count
        {
            get;
        }

        public int FindPatch(int face)
        {
            return _facePatches[face];
        }

        public ReadOnlySpan<int> GetFaces(int patch)
        {
            return _faceOrder.AsSpan(_faceStarts[patch], _faceStarts[patch + 1] - _faceStarts[patch]);
        }

        public ReadOnlySpan<int> GetTriangles(int patch)
        {
            return _triangleOrder.AsSpan(_triangleStarts[patch], _triangleStarts[patch + 1] - _triangleStarts[patch]);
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

        private static int[] MatchTriangles(ModelingMesh mesh, int[] places, out bool[] completed)
        {
            // A four-corner face offers the triangles of both diagonals. The two halves of one diagonal differ only in the lowest bit.
            completed = new bool[mesh.Faces.Length / 4];
            Dictionary<(int, int, int), int> firstOffers = new(mesh.Faces.Length);
            int[] nextOffers = new int[mesh.Faces.Length];
            for (int face = completed.Length - 1; face >= 0; face--)
            {
                int first = places[mesh.Faces[face * 4]];
                int second = places[mesh.Faces[face * 4 + 1]];
                int third = places[mesh.Faces[face * 4 + 2]];
                AddOffer(firstOffers, nextOffers, face * 4, first, second, third);
                if (mesh.Faces[face * 4 + 3] < 0)
                {
                    continue;
                }
                int fourth = places[mesh.Faces[face * 4 + 3]];
                AddOffer(firstOffers, nextOffers, face * 4 + 1, first, third, fourth);
                AddOffer(firstOffers, nextOffers, face * 4 + 2, first, second, fourth);
                AddOffer(firstOffers, nextOffers, face * 4 + 3, second, third, fourth);
            }
            int[] acceptedOffers = new int[completed.Length];
            Array.Fill(acceptedOffers, -1);
            int[] triangleFaces = new int[mesh.Indices.Length / 3];
            Array.Fill(triangleFaces, -1);
            for (int triangle = 0; triangle < triangleFaces.Length; triangle++)
            {
                (int, int, int) corners = StartAtSmallest(places[mesh.Indices[triangle * 3]], places[mesh.Indices[triangle * 3 + 1]], places[mesh.Indices[triangle * 3 + 2]]);
                if (firstOffers.TryGetValue(corners, out int offer) == false)
                {
                    continue;
                }
                int chosen = -1;
                while (offer >= 0)
                {
                    int accepted = acceptedOffers[offer / 4];
                    if (completed[offer / 4] == false)
                    {
                        if (accepted == (offer ^ 1))
                        {
                            chosen = offer;
                            break;
                        }
                        if (accepted < 0)
                        {
                            if (chosen < 0)
                            {
                                chosen = offer;
                            }
                        }
                    }
                    offer = nextOffers[offer];
                }
                if (chosen < 0)
                {
                    continue;
                }
                int face = chosen / 4;
                triangleFaces[triangle] = face;
                if (mesh.Faces[face * 4 + 3] < 0)
                {
                    completed[face] = true;
                }
                else if (acceptedOffers[face] >= 0)
                {
                    completed[face] = true;
                }
                acceptedOffers[face] = chosen;
            }
            return triangleFaces;
        }

        private static void AddOffer(Dictionary<(int, int, int), int> firstOffers, int[] nextOffers, int offer, int first, int second, int third)
        {
            (int, int, int) corners = StartAtSmallest(first, second, third);
            if (firstOffers.TryGetValue(corners, out int next) == false)
            {
                next = -1;
            }
            nextOffers[offer] = next;
            firstOffers[corners] = offer;
        }

        private static int NumberPatches(ModelingMesh mesh, int[] places, int[] triangleFaces, bool[] completed, int[] facePatches, int[] trianglePatches)
        {
            // Some caps list other triangles than their faces. Those faces and triangles become one patch.
            int[] parents = new int[places.Length];
            Array.Fill(parents, -1);
            for (int triangle = 0; triangle < triangleFaces.Length; triangle++)
            {
                if (triangleFaces[triangle] >= 0)
                {
                    continue;
                }
                int root = FindRoot(parents, places[mesh.Indices[triangle * 3]]);
                parents[FindRoot(parents, places[mesh.Indices[triangle * 3 + 1]])] = root;
                parents[FindRoot(parents, places[mesh.Indices[triangle * 3 + 2]])] = root;
            }
            int count = 0;
            int[] groupPatches = new int[places.Length];
            Array.Fill(groupPatches, -1);
            for (int face = 0; face < facePatches.Length; face++)
            {
                int group = -1;
                if (completed[face] == false)
                {
                    group = FindGroup(mesh, places, parents, face);
                }
                if (group < 0)
                {
                    facePatches[face] = count;
                    count++;
                    continue;
                }
                if (groupPatches[group] < 0)
                {
                    groupPatches[group] = count;
                    count++;
                }
                facePatches[face] = groupPatches[group];
            }
            for (int triangle = 0; triangle < triangleFaces.Length; triangle++)
            {
                if (triangleFaces[triangle] >= 0)
                {
                    trianglePatches[triangle] = facePatches[triangleFaces[triangle]];
                    continue;
                }
                int group = FindRoot(parents, places[mesh.Indices[triangle * 3]]);
                if (groupPatches[group] < 0)
                {
                    groupPatches[group] = count;
                    count++;
                }
                trianglePatches[triangle] = groupPatches[group];
            }
            return count;
        }

        private static int FindRoot(int[] parents, int place)
        {
            if (parents[place] < 0)
            {
                parents[place] = place;
                return place;
            }
            while (parents[place] != place)
            {
                parents[place] = parents[parents[place]];
                place = parents[place];
            }
            return place;
        }

        private static int FindGroup(ModelingMesh mesh, int[] places, int[] parents, int face)
        {
            // A face beside a cap shares two corners with it. Three corners mean that its area belongs to the cap.
            for (int start = 0; start < 2; start++)
            {
                int startPlace = places[mesh.Faces[face * 4 + start]];
                if (parents[startPlace] < 0)
                {
                    continue;
                }
                int root = FindRoot(parents, startPlace);
                int shared = 0;
                for (int corner = 0; corner < 4; corner++)
                {
                    int vertex = mesh.Faces[face * 4 + corner];
                    if (vertex < 0)
                    {
                        continue;
                    }
                    if (parents[places[vertex]] < 0)
                    {
                        continue;
                    }
                    if (FindRoot(parents, places[vertex]) == root)
                    {
                        shared++;
                    }
                }
                if (shared >= 3)
                {
                    return root;
                }
            }
            return -1;
        }

        private static (int[] Starts, int[] Order) Sort(int[] patches, int count)
        {
            int[] starts = new int[count + 1];
            foreach (int patch in patches)
            {
                starts[patch + 1]++;
            }
            for (int patch = 0; patch < count; patch++)
            {
                starts[patch + 1] += starts[patch];
            }
            int[] order = new int[patches.Length];
            int[] next = starts.AsSpan(0, count).ToArray();
            for (int index = 0; index < patches.Length; index++)
            {
                order[next[patches[index]]++] = index;
            }
            return (starts, order);
        }

        private static (int, int, int) StartAtSmallest(int first, int second, int third)
        {
            // Rotating the corners keeps the side that the triangle faces.
            if (second < first)
            {
                if (second <= third)
                {
                    return (second, third, first);
                }
            }
            if (third < first)
            {
                if (third <= second)
                {
                    return (third, first, second);
                }
            }
            return (first, second, third);
        }
    }
}
