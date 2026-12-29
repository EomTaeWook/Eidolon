using System.Buffers.Binary;
using System.IO.Compression;

namespace Eidolon.Modeling
{
    internal static class ModelingPng
    {
        // Channels is 3 for RGB or 4 for RGBA. The top row comes first.
        public static void Write(Stream output, int size, int channels, byte[] pixels)
        {
            output.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            Span<byte> header = stackalloc byte[13];
            header.Clear();
            BinaryPrimitives.WriteInt32BigEndian(header, size);
            BinaryPrimitives.WriteInt32BigEndian(header[4..], size);
            header[8] = 8;
            header[9] = 2;
            if (channels == 4)
            {
                header[9] = 6;
            }
            WriteChunk(output, "IHDR"u8, header);
            using MemoryStream compressed = new();
            using (ZLibStream compressor = new(compressed, CompressionLevel.Fastest, true))
            {
                int stride = size * channels;
                for (int row = 0; row < size; row++)
                {
                    compressor.WriteByte(0);
                    compressor.Write(pixels, row * stride, stride);
                }
            }
            WriteChunk(output, "IDAT"u8, compressed.GetBuffer().AsSpan(0, (int)compressed.Length));
            WriteChunk(output, "IEND"u8, ReadOnlySpan<byte>.Empty);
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
