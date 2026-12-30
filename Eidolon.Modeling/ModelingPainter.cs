using System.Numerics;
using System.Text.Json.Nodes;

namespace Eidolon.Modeling
{
    // Paints the marks of all parts into one shared texture.
    internal static class ModelingPainter
    {
        private const int TexelsAcrossScene = 1400;
        private const int SmallestTexture = 256;
        private const int LargestTexture = 2048;
        private const int Padding = 4;
        // A chart keeps its padding and up to two texels however coarse the texels become. More charts than this never fit.
        private const int LargestChartCount = (LargestTexture / (Padding * 2 + 2)) * (LargestTexture / (Padding * 2 + 2));

        public static ModelingAssembly Paint(List<ModelingMesh> meshes, IReadOnlyDictionary<string, JsonObject> parts, List<string> notes, CancellationToken token)
        {
            List<ModelingPaintSurface> surfaces = new();
            Vector3 minimum = new(float.PositiveInfinity);
            Vector3 maximum = new(float.NegativeInfinity);
            foreach (ModelingMesh mesh in meshes)
            {
                foreach (Vector3 vertex in mesh.Vertices)
                {
                    minimum = Vector3.Min(minimum, vertex);
                    maximum = Vector3.Max(maximum, vertex);
                }
                if (parts[mesh.Name]["marks"] != null)
                {
                    surfaces.Add(new ModelingPaintSurface(mesh, parts[mesh.Name]));
                }
            }
            if (surfaces.Count == 0)
            {
                return new ModelingAssembly(meshes, null, notes);
            }
            Vector3 extent = maximum - minimum;
            float texelSize = MathF.Max(extent.X, MathF.Max(extent.Y, extent.Z)) / TexelsAcrossScene;
            List<List<ModelingChart>> charts = new(surfaces.Count);
            foreach (ModelingPaintSurface surface in surfaces)
            {
                charts.Add(FindPaintedCharts(surface, texelSize, token));
            }
            List<ModelingChart> allCharts = charts.SelectMany(group => group).ToList();
            if (allCharts.Count > LargestChartCount)
            {
                throw new InvalidDataException("The painted parts break into " + allCharts.Count + " separate areas, but the texture holds at most " + LargestChartCount + ". Connect their faces along shared edges or paint fewer parts.");
            }
            int size = SmallestTexture;
            while (Pack(allCharts, texelSize, size) == false)
            {
                token.ThrowIfCancellationRequested();
                if (size < LargestTexture)
                {
                    size *= 2;
                    continue;
                }
                texelSize *= 1.1f;
            }
            byte[] pixels = new byte[size * size * 3];
            bool[] covered = new bool[size * size];
            for (int texel = 0; texel < covered.Length; texel++)
            {
                WriteColor(pixels, texel, surfaces[0].Mesh.Color);
            }
            for (int index = 0; index < surfaces.Count; index++)
            {
                ModelingPaintSurface surface = surfaces[index];
                foreach (ModelingChart chart in charts[index])
                {
                    token.ThrowIfCancellationRequested();
                    PaintChart(surface, chart, texelSize, size, pixels, covered);
                }
                meshes[meshes.IndexOf(surface.Mesh)] = AddTexture(surface, charts[index], texelSize, size);
                foreach (string mark in surface.FindUntouchedMarks())
                {
                    notes.Add("On " + surface.Mesh.Name + ", " + mark + " does not reach a surface that it can color. A mark without depth colors only what is visible from its view.");
                }
            }
            return new ModelingAssembly(meshes, new ModelingTexture(size, pixels), notes);
        }

        private static List<ModelingChart> FindPaintedCharts(ModelingPaintSurface surface, float texelSize, CancellationToken token)
        {
            // The first chart is a plain patch. Every area without marks shares it.
            List<ModelingChart> charts = new() { new ModelingChart(ModelingSide.Front, new List<int>(), Vector2.Zero, Vector2.Zero) };
            foreach (ModelingChart chart in ModelingChartBuilder.Build(surface, texelSize, token))
            {
                if (chart.Patches.Any(surface.MayHaveMark) == true)
                {
                    charts.Add(chart);
                }
            }
            return charts;
        }

        private static bool Pack(List<ModelingChart> charts, float texelSize, int textureSize)
        {
            foreach (ModelingChart chart in charts)
            {
                Vector2 extent = (chart.Maximum - chart.Minimum) / texelSize;
                if (MathF.Max(extent.X, extent.Y) > textureSize)
                {
                    return false;
                }
                chart.Width = (int)MathF.Ceiling(extent.X) + 1 + Padding * 2;
                chart.Height = (int)MathF.Ceiling(extent.Y) + 1 + Padding * 2;
            }
            int left = 0;
            int top = 0;
            int rowHeight = 0;
            foreach (ModelingChart chart in charts.OrderByDescending(chart => chart.Height))
            {
                if (left + chart.Width > textureSize)
                {
                    left = 0;
                    top += rowHeight;
                    rowHeight = 0;
                }
                if (chart.Width > textureSize)
                {
                    return false;
                }
                if (top + chart.Height > textureSize)
                {
                    return false;
                }
                chart.X = left;
                chart.Y = top;
                left += chart.Width;
                rowHeight = Math.Max(rowHeight, chart.Height);
            }
            return true;
        }

        private static Vector2 FindTexel(ModelingChart chart, Vector2 point, float texelSize)
        {
            return new Vector2(chart.X + Padding + 0.5f + (point.X - chart.Minimum.X) / texelSize, chart.Y + Padding + 0.5f + (chart.Maximum.Y - point.Y) / texelSize);
        }

        private static void PaintChart(ModelingPaintSurface surface, ModelingChart chart, float texelSize, int size, byte[] pixels, bool[] covered)
        {
            for (int row = chart.Y; row < chart.Y + chart.Height; row++)
            {
                for (int column = chart.X; column < chart.X + chart.Width; column++)
                {
                    WriteColor(pixels, row * size + column, surface.Mesh.Color);
                }
            }
            foreach (int patch in chart.Patches)
            {
                foreach (int triangle in surface.Patches.GetTriangles(patch))
                {
                    Vector2 first = FindTexel(chart, ModelingChartBuilder.Flatten(surface, chart.Side, surface.Mesh.Indices[triangle * 3]), texelSize);
                    Vector2 second = FindTexel(chart, ModelingChartBuilder.Flatten(surface, chart.Side, surface.Mesh.Indices[triangle * 3 + 1]), texelSize);
                    Vector2 third = FindTexel(chart, ModelingChartBuilder.Flatten(surface, chart.Side, surface.Mesh.Indices[triangle * 3 + 2]), texelSize);
                    Vector2 minimum = Vector2.Min(first, Vector2.Min(second, third));
                    Vector2 maximum = Vector2.Max(first, Vector2.Max(second, third));
                    for (int row = (int)minimum.Y; row <= (int)maximum.Y; row++)
                    {
                        for (int column = (int)minimum.X; column <= (int)maximum.X; column++)
                        {
                            if (ModelingProjection.FindWeights(first, second, third, new Vector2(column + 0.5f, row + 0.5f), -0.0001f, out Vector3 weights) == false)
                            {
                                continue;
                            }
                            int texel = row * size + column;
                            covered[texel] = true;
                            WriteColor(pixels, texel, surface.FindColor(patch, triangle, weights, texelSize));
                        }
                    }
                }
            }
            if (chart.Patches.Count > 0)
            {
                SpreadEdges(chart, size, pixels, covered);
            }
        }

        private static void SpreadEdges(ModelingChart chart, int size, byte[] pixels, bool[] covered)
        {
            // Texture filtering reads beyond the chart outline. Continue the edge colors into the padding.
            List<int> added = new();
            for (int pass = 0; pass < Padding; pass++)
            {
                added.Clear();
                for (int row = chart.Y; row < chart.Y + chart.Height; row++)
                {
                    for (int column = chart.X; column < chart.X + chart.Width; column++)
                    {
                        int texel = row * size + column;
                        if (covered[texel] == true)
                        {
                            continue;
                        }
                        int red = 0;
                        int green = 0;
                        int blue = 0;
                        int count = 0;
                        for (int nearRow = Math.Max(row - 1, chart.Y); nearRow <= Math.Min(row + 1, chart.Y + chart.Height - 1); nearRow++)
                        {
                            for (int nearColumn = Math.Max(column - 1, chart.X); nearColumn <= Math.Min(column + 1, chart.X + chart.Width - 1); nearColumn++)
                            {
                                int near = nearRow * size + nearColumn;
                                if (covered[near] == false)
                                {
                                    continue;
                                }
                                red += pixels[near * 3];
                                green += pixels[near * 3 + 1];
                                blue += pixels[near * 3 + 2];
                                count++;
                            }
                        }
                        if (count == 0)
                        {
                            continue;
                        }
                        pixels[texel * 3] = (byte)(red / count);
                        pixels[texel * 3 + 1] = (byte)(green / count);
                        pixels[texel * 3 + 2] = (byte)(blue / count);
                        added.Add(texel);
                    }
                }
                foreach (int texel in added)
                {
                    covered[texel] = true;
                }
            }
        }

        private static void WriteColor(byte[] pixels, int texel, Vector3 color)
        {
            pixels[texel * 3] = (byte)MathF.Round(color.X * 255);
            pixels[texel * 3 + 1] = (byte)MathF.Round(color.Y * 255);
            pixels[texel * 3 + 2] = (byte)MathF.Round(color.Z * 255);
        }

        private static ModelingMesh AddTexture(ModelingPaintSurface surface, List<ModelingChart> charts, float texelSize, int size)
        {
            ModelingMesh mesh = surface.Mesh;
            // Areas outside every painted chart point at the plain patch.
            List<Vector2> coordinates = new() { FindTexel(charts[0], Vector2.Zero, texelSize) / size };
            int[] textureFaces = new int[mesh.Faces.Length];
            int[] textureIndices = new int[mesh.Indices.Length];
            Dictionary<int, int> numbers = new();
            foreach (ModelingChart chart in charts)
            {
                numbers.Clear();
                foreach (int patch in chart.Patches)
                {
                    foreach (int face in surface.Patches.GetFaces(patch))
                    {
                        for (int corner = 0; corner < 4; corner++)
                        {
                            int vertex = mesh.Faces[face * 4 + corner];
                            if (vertex >= 0)
                            {
                                textureFaces[face * 4 + corner] = FindCoordinate(surface, chart, vertex, texelSize, size, numbers, coordinates);
                            }
                        }
                    }
                    foreach (int triangle in surface.Patches.GetTriangles(patch))
                    {
                        for (int corner = triangle * 3; corner < triangle * 3 + 3; corner++)
                        {
                            textureIndices[corner] = FindCoordinate(surface, chart, mesh.Indices[corner], texelSize, size, numbers, coordinates);
                        }
                    }
                }
            }
            return new ModelingMesh(mesh.Name, mesh.Color, mesh.Vertices, mesh.Indices, mesh.Faces, mesh.Normals)
            {
                Gloss = mesh.Gloss,
                IsMetal = mesh.IsMetal,
                TextureCoordinates = coordinates.ToArray(),
                TextureIndices = textureIndices,
                TextureFaces = textureFaces
            };
        }

        private static int FindCoordinate(ModelingPaintSurface surface, ModelingChart chart, int vertex, float texelSize, int size, Dictionary<int, int> numbers, List<Vector2> coordinates)
        {
            if (numbers.TryGetValue(vertex, out int number) == false)
            {
                number = coordinates.Count;
                numbers.Add(vertex, number);
                coordinates.Add(FindTexel(chart, ModelingChartBuilder.Flatten(surface, chart.Side, vertex), texelSize) / size);
            }
            return number;
        }
    }
}
