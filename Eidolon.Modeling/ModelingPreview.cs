using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;

namespace Eidolon.Modeling
{
    internal static class ModelingPreview
    {
        private const int Size = 384;

        public static void Write(string path, IReadOnlyList<ModelingMesh> meshes, Vector3 direction, Vector3 up, CancellationToken token)
        {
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
            float scale = (Size * 0.86f) / MathF.Max(span.X, span.Y);
            Vector3 light = Vector3.Normalize(towardCamera - 0.45f * right + 0.75f * vertical);
            float[] depth = new float[Size * Size];
            Array.Fill(depth, float.NegativeInfinity);
            byte[] pixels = new byte[Size * (1 + Size * 4)];
            for (int meshIndex = 0; meshIndex < meshes.Count; meshIndex++)
            {
                ModelingMesh mesh = meshes[meshIndex];
                Vector3[] points = projected[meshIndex];
                for (int index = 0; index < points.Length; index++)
                {
                    Vector3 relative = points[index] - center;
                    points[index] = new Vector3(Size / 2f + relative.X * scale, Size / 2f - relative.Y * scale, relative.Z);
                }
                for (int index = 0; index < mesh.Indices.Length; index += 3)
                {
                    if (index % 1536 == 0)
                    {
                        token.ThrowIfCancellationRequested();
                    }
                    int first = mesh.Indices[index];
                    int second = mesh.Indices[index + 1];
                    int third = mesh.Indices[index + 2];
                    Vector3 normal = Vector3.Normalize(Vector3.Cross(mesh.Vertices[second] - mesh.Vertices[first], mesh.Vertices[third] - mesh.Vertices[first]));
                    Vector3 shading = new(Vector3.Dot(normal, light));
                    if (mesh.Normals.Length > 0)
                    {
                        shading = new Vector3(Vector3.Dot(mesh.Normals[first], light), Vector3.Dot(mesh.Normals[second], light), Vector3.Dot(mesh.Normals[third], light));
                    }
                    Rasterize(points[first], points[second], points[third], mesh.Color, shading, depth, pixels);
                }
            }
            using FileStream output = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            output.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            Span<byte> header = stackalloc byte[13];
            header.Clear();
            BinaryPrimitives.WriteInt32BigEndian(header, Size);
            BinaryPrimitives.WriteInt32BigEndian(header[4..], Size);
            header[8] = 8;
            header[9] = 6;
            WriteChunk(output, "IHDR"u8, header);
            using MemoryStream compressed = new();
            using (ZLibStream compressor = new(compressed, CompressionLevel.Fastest, true))
            {
                compressor.Write(pixels);
            }
            WriteChunk(output, "IDAT"u8, compressed.GetBuffer().AsSpan(0, (int)compressed.Length));
            WriteChunk(output, "IEND"u8, ReadOnlySpan<byte>.Empty);
        }

        private static void Rasterize(Vector3 first, Vector3 second, Vector3 third, Vector3 color, Vector3 shading, float[] depth, byte[] pixels)
        {
            float area = Edge(first, second, third.X, third.Y);
            if (MathF.Abs(area) < 0.00001f)
            {
                return;
            }
            int left = Math.Max(0, (int)MathF.Floor(MathF.Min(first.X, MathF.Min(second.X, third.X))));
            int right = Math.Min(Size - 1, (int)MathF.Ceiling(MathF.Max(first.X, MathF.Max(second.X, third.X))));
            int top = Math.Max(0, (int)MathF.Floor(MathF.Min(first.Y, MathF.Min(second.Y, third.Y))));
            int bottom = Math.Min(Size - 1, (int)MathF.Ceiling(MathF.Max(first.Y, MathF.Max(second.Y, third.Y))));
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
                    int pixel = row * Size + column;
                    float level = first.Z * firstWeight + second.Z * secondWeight + third.Z * thirdWeight;
                    if (level <= depth[pixel])
                    {
                        continue;
                    }
                    depth[pixel] = level;
                    float intensity = 0.55f + 0.45f * Math.Clamp(Vector3.Dot(shading, new Vector3(firstWeight, secondWeight, thirdWeight)), 0, 1);
                    int position = pixel * 4 + row + 1;
                    pixels[position] = (byte)(255 * intensity * color.X);
                    pixels[position + 1] = (byte)(255 * intensity * color.Y);
                    pixels[position + 2] = (byte)(255 * intensity * color.Z);
                    pixels[position + 3] = 255;
                }
            }
        }

        private static float Edge(Vector3 first, Vector3 second, float x, float y)
        {
            return (second.X - first.X) * (y - first.Y) - (second.Y - first.Y) * (x - first.X);
        }

        private static void WriteChunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
        {
            Span<byte> number = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
            output.Write(number);
            output.Write(type);
            output.Write(data);
            uint crc = AddCrc(AddCrc(uint.MaxValue, type), data);
            BinaryPrimitives.WriteUInt32BigEndian(number, ~crc);
            output.Write(number);
        }

        private static uint AddCrc(uint crc, ReadOnlySpan<byte> data)
        {
            foreach (byte value in data)
            {
                crc ^= value;
                for (int bit = 0; bit < 8; bit++)
                {
                    uint mask = 0u - (crc & 1u);
                    crc = (crc >> 1) ^ (0xedb88320u & mask);
                }
            }
            return crc;
        }
    }
}
