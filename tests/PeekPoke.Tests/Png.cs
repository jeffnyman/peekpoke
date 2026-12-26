using System.Buffers.Binary;
using System.IO.Compression;

namespace PeekPoke.Tests;

/// <summary>
/// Reads PNG pictures, as far as the reference screenshots that come with
/// test suites need: eight bits a channel, not interlaced, in color, color
/// with transparency, gray, or a palette.
/// </summary>
internal static class Png
{
    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>
    /// Decodes a picture into one <c>0xRRGGBB</c> value per pixel, in rows
    /// from the top. Transparency is dropped.
    /// </summary>
    public static (int Width, int Height, int[] Pixels) Read(ReadOnlySpan<byte> file)
    {
        if (!file.StartsWith(Signature))
        {
            throw new InvalidDataException("Not a PNG file.");
        }

        var width = 0;
        var height = 0;
        var colorType = 0;
        ReadOnlySpan<byte> palette = default;
        using var packed = new MemoryStream();

        for (var at = Signature.Length; at + 12 <= file.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(file[at..]);
            var kind = System.Text.Encoding.ASCII.GetString(file.Slice(at + 4, 4));
            var body = file.Slice(at + 8, length);
            at += length + 12;

            switch (kind)
            {
                case "IHDR":
                    width = BinaryPrimitives.ReadInt32BigEndian(body);
                    height = BinaryPrimitives.ReadInt32BigEndian(body[4..]);
                    colorType = body[9];
                    if (body[8] != 8 || body[12] != 0 || colorType is not (0 or 2 or 3 or 4 or 6))
                    {
                        throw new NotSupportedException(
                            $"Only 8-bit, non-interlaced PNGs are handled (depth {body[8]}, type {colorType}, interlace {body[12]}).");
                    }

                    break;

                case "PLTE":
                    palette = body;
                    break;

                case "IDAT":
                    packed.Write(body);
                    break;
            }
        }

        var channels = colorType switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, _ => 4 };
        var stride = width * channels;
        var raw = new byte[(stride + 1) * height];
        packed.Position = 0;
        using (var unpacked = new ZLibStream(packed, CompressionMode.Decompress))
        {
            unpacked.ReadExactly(raw);
        }

        var pixels = new int[width * height];
        var previous = new byte[stride];
        var row = new byte[stride];
        for (var y = 0; y < height; y++)
        {
            var filter = raw[y * (stride + 1)];
            raw.AsSpan((y * (stride + 1)) + 1, stride).CopyTo(row);
            Unfilter(filter, row, previous, channels);

            for (var x = 0; x < width; x++)
            {
                var p = x * channels;
                pixels[(y * width) + x] = colorType switch
                {
                    0 or 4 => (row[p] << 16) | (row[p] << 8) | row[p],
                    3 => (palette[row[p] * 3] << 16) | (palette[(row[p] * 3) + 1] << 8) | palette[(row[p] * 3) + 2],
                    _ => (row[p] << 16) | (row[p + 1] << 8) | row[p + 2],
                };
            }

            (previous, row) = (row, previous);
        }

        return (width, height, pixels);
    }

    // Each row is stored as differences from its neighbors, in one of five
    // ways the format defines. This puts the real values back.
    private static void Unfilter(byte filter, byte[] row, byte[] previous, int step)
    {
        for (var i = 0; i < row.Length; i++)
        {
            int left = i >= step ? row[i - step] : 0;
            int up = previous[i];
            int upLeft = i >= step ? previous[i - step] : 0;

            row[i] += filter switch
            {
                0 => 0,
                1 => (byte)left,
                2 => (byte)up,
                3 => (byte)((left + up) / 2),
                4 => (byte)Paeth(left, up, upLeft),
                _ => throw new InvalidDataException($"Unknown PNG row filter {filter}."),
            };
        }
    }

    private static int Paeth(int left, int up, int upLeft)
    {
        var guess = left + up - upLeft;
        var byLeft = Math.Abs(guess - left);
        var byUp = Math.Abs(guess - up);
        var byUpLeft = Math.Abs(guess - upLeft);
        return byLeft <= byUp && byLeft <= byUpLeft ? left : byUp <= byUpLeft ? up : upLeft;
    }
}
