using System.Numerics;

namespace Eidolon.Modeling
{
    internal static class ModelingPreview
    {
        private const int Size = 512;
        private const int Samples = 2;
        private const int SampledSize = Size * Samples;

        public static void Write(string path, ModelingAssembly assembly, Vector3 direction, Vector3 up, CancellationToken token)
        {
            IReadOnlyList<ModelingMesh> meshes = assembly.Meshes;
            Vector3 towardCamera = Vector3.Normalize(direction);
            Vector3 right = Vector3.Normalize(Vector3.Cross(up, towardCamera));
            Vector3 vertical = Vector3.Cross(towardCamera, right);
            List<Vector3[]> projected = new(meshes.Count);
            Vector3 minimum = new(float.PositiveInfinity);
            Vector3 maximum = new(float.NegativeInfinity);
            foreach (ModelingMesh mesh in meshes)
            {
                token.ThrowIfCancellationRequested();
                Vector3[] points = new Vector3[mesh.Vertices.Length];
                for (int index = 0; index < points.Length; index++)
                {
                    Vector3 point = mesh.Vertices[index];
                    points[index] = new Vector3(Vector3.Dot(point, right), Vector3.Dot(point, vertical), Vector3.Dot(point, towardCamera));
                    minimum = Vector3.Min(minimum, points[index]);
                    maximum = Vector3.Max(maximum, points[index]);
                }
                projected.Add(points);
            }
            Vector3 center = (minimum + maximum) / 2;
            Vector3 span = maximum - minimum;
            float scale = (SampledSize * 0.86f) / MathF.Max(span.X, span.Y);
            Vector3 light = Vector3.Normalize(towardCamera - 0.45f * right + 0.75f * vertical);
            Vector3 halfway = Vector3.Normalize(light + towardCamera);
            float[] depth = new float[SampledSize * SampledSize];
            Array.Fill(depth, float.NegativeInfinity);
            byte[] pixels = new byte[SampledSize * SampledSize * 4];
            for (int meshIndex = 0; meshIndex < meshes.Count; meshIndex++)
            {
                ModelingMesh mesh = meshes[meshIndex];
                Vector3[] points = projected[meshIndex];
                for (int index = 0; index < points.Length; index++)
                {
                    Vector3 relative = points[index] - center;
                    points[index] = new Vector3(SampledSize / 2f + relative.X * scale, SampledSize / 2f - relative.Y * scale, relative.Z);
                }
                for (int triangle = 0; triangle < mesh.Indices.Length; triangle += 3)
                {
                    if (triangle % 1536 == 0)
                    {
                        token.ThrowIfCancellationRequested();
                    }
                    Rasterize(mesh, assembly.Texture, triangle, points, light, halfway, depth, pixels);
                }
            }
            using FileStream output = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            ModelingPng.Write(output, Size, 4, Shrink(pixels));
        }

        private static void Rasterize(ModelingMesh mesh, ModelingTexture texture, int triangle, Vector3[] points, Vector3 light, Vector3 halfway, float[] depth, byte[] pixels)
        {
            int firstVertex = mesh.Indices[triangle];
            int secondVertex = mesh.Indices[triangle + 1];
            int thirdVertex = mesh.Indices[triangle + 2];
            Vector3 first = points[firstVertex];
            Vector3 second = points[secondVertex];
            Vector3 third = points[thirdVertex];
            float area = Edge(first, second, third.X, third.Y);
            if (MathF.Abs(area) < 0.00001f)
            {
                return;
            }
            Vector3 faceNormal = Vector3.Normalize(Vector3.Cross(mesh.Vertices[secondVertex] - mesh.Vertices[firstVertex], mesh.Vertices[thirdVertex] - mesh.Vertices[firstVertex]));
            int left = Math.Max(0, (int)MathF.Floor(MathF.Min(first.X, MathF.Min(second.X, third.X))));
            int right = Math.Min(SampledSize - 1, (int)MathF.Ceiling(MathF.Max(first.X, MathF.Max(second.X, third.X))));
            int top = Math.Max(0, (int)MathF.Floor(MathF.Min(first.Y, MathF.Min(second.Y, third.Y))));
            int bottom = Math.Min(SampledSize - 1, (int)MathF.Ceiling(MathF.Max(first.Y, MathF.Max(second.Y, third.Y))));
            for (int row = top; row <= bottom; row++)
            {
                for (int column = left; column <= right; column++)
                {
                    float firstWeight = Edge(second, third, column + 0.5f, row + 0.5f) / area;
                    if (firstWeight < -0.000001f)
                    {
                        continue;
                    }
                    float secondWeight = Edge(third, first, column + 0.5f, row + 0.5f) / area;
                    if (secondWeight < -0.000001f)
                    {
                        continue;
                    }
                    float thirdWeight = 1 - firstWeight - secondWeight;
                    if (thirdWeight < -0.000001f)
                    {
                        continue;
                    }
                    int pixel = row * SampledSize + column;
                    float level = first.Z * firstWeight + second.Z * secondWeight + third.Z * thirdWeight;
                    if (level <= depth[pixel])
                    {
                        continue;
                    }
                    depth[pixel] = level;
                    Vector3 normal = faceNormal;
                    if (mesh.Normals.Length > 0)
                    {
                        Vector3 blended = mesh.Normals[firstVertex] * firstWeight + mesh.Normals[secondVertex] * secondWeight + mesh.Normals[thirdVertex] * thirdWeight;
                        if (blended.LengthSquared() > 0)
                        {
                            normal = Vector3.Normalize(blended);
                        }
                    }
                    Vector3 color = mesh.Color;
                    if (mesh.TextureCoordinates.Length > 0)
                    {
                        Vector2 place = mesh.TextureCoordinates[mesh.TextureIndices[triangle]] * firstWeight + mesh.TextureCoordinates[mesh.TextureIndices[triangle + 1]] * secondWeight + mesh.TextureCoordinates[mesh.TextureIndices[triangle + 2]] * thirdWeight;
                        color = ReadTexture(texture, place);
                    }
                    color = Shade(color, mesh.Gloss, mesh.IsMetal, Vector3.Dot(normal, light), Vector3.Dot(normal, halfway));
                    int position = pixel * 4;
                    pixels[position] = (byte)(255 * color.X);
                    pixels[position + 1] = (byte)(255 * color.Y);
                    pixels[position + 2] = (byte)(255 * color.Z);
                    pixels[position + 3] = 255;
                }
            }
        }

        private static Vector3 Shade(Vector3 color, float gloss, bool isMetal, float facing, float highlight)
        {
            // Let the light wrap around so that surfaces turned away from it still show their form.
            float wrapped = Math.Clamp(facing * 0.5f + 0.5f, 0, 1);
            Vector3 shaded = color * (0.55f + 0.45f * wrapped * MathF.Sqrt(wrapped));
            // The default finish stays matte so that colors remain comparable with the references.
            float strength = MathF.Max(0, gloss - ModelingMesh.DefaultGloss) / (1 - ModelingMesh.DefaultGloss);
            // The 3D view of the app shades with the same formula.
            float exponent = 8 * MathF.Pow(16, strength);
            float amount = 0.6f * strength * MathF.Pow(Math.Clamp(highlight, 0, 1), exponent);
            Vector3 reflected = Vector3.One;
            if (isMetal == true)
            {
                // Metal without gloss still reflects its own color broadly.
                float metalStrength = 0.4f + 0.6f * strength;
                reflected = Vector3.Lerp(color, Vector3.One, 0.5f);
                shaded *= 1 - 0.25f * metalStrength;
                amount = MathF.Min(1, amount * 1.5f + 0.4f * metalStrength * MathF.Pow(Math.Clamp(highlight, 0, 1), 4));
            }
            return Vector3.Clamp(Vector3.Lerp(shaded, reflected, amount), Vector3.Zero, Vector3.One);
        }

        private static Vector3 ReadTexture(ModelingTexture texture, Vector2 place)
        {
            float x = Math.Clamp(place.X * texture.Size - 0.5f, 0, texture.Size - 1);
            float y = Math.Clamp(place.Y * texture.Size - 0.5f, 0, texture.Size - 1);
            int left = (int)x;
            int top = (int)y;
            int right = Math.Min(left + 1, texture.Size - 1);
            int bottom = Math.Min(top + 1, texture.Size - 1);
            Vector3 upper = Vector3.Lerp(ReadTexel(texture, left, top), ReadTexel(texture, right, top), x - left);
            Vector3 lower = Vector3.Lerp(ReadTexel(texture, left, bottom), ReadTexel(texture, right, bottom), x - left);
            return Vector3.Lerp(upper, lower, y - top);
        }

        private static Vector3 ReadTexel(ModelingTexture texture, int column, int row)
        {
            int position = (row * texture.Size + column) * 3;
            return new Vector3(texture.Pixels[position], texture.Pixels[position + 1], texture.Pixels[position + 2]) / 255;
        }

        private static byte[] Shrink(byte[] sampled)
        {
            // Average the samples of each pixel. Uncovered samples only lower its opacity.
            byte[] pixels = new byte[Size * Size * 4];
            for (int row = 0; row < Size; row++)
            {
                for (int column = 0; column < Size; column++)
                {
                    int red = 0;
                    int green = 0;
                    int blue = 0;
                    int count = 0;
                    for (int sample = 0; sample < Samples * Samples; sample++)
                    {
                        int position = ((row * Samples + sample / Samples) * SampledSize + column * Samples + sample % Samples) * 4;
                        if (sampled[position + 3] == 0)
                        {
                            continue;
                        }
                        red += sampled[position];
                        green += sampled[position + 1];
                        blue += sampled[position + 2];
                        count++;
                    }
                    if (count == 0)
                    {
                        continue;
                    }
                    int pixel = (row * Size + column) * 4;
                    pixels[pixel] = (byte)(red / count);
                    pixels[pixel + 1] = (byte)(green / count);
                    pixels[pixel + 2] = (byte)(blue / count);
                    pixels[pixel + 3] = (byte)(255 * count / (Samples * Samples));
                }
            }
            return pixels;
        }

        private static float Edge(Vector3 first, Vector3 second, float x, float y)
        {
            return (second.X - first.X) * (y - first.Y) - (second.Y - first.Y) * (x - first.X);
        }
    }
}
