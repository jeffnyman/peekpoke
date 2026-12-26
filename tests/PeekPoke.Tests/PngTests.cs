using System.Buffers.Binary;
using System.IO.Compression;

namespace PeekPoke.Tests;

/// <summary>
/// Checks the little PNG reader the picture-comparing tests lean on. If it
/// misread a file, those tests would be comparing against the wrong thing.
/// </summary>
public sealed class PngTests
{
    // One row for each of the five ways the format can store a row. The
    // stored bytes were worked out by hand from the format's definition.
    [Fact]
    public void UndoesEachOfTheFiveRowFilters()
    {
        byte[] stored =
        [
            0, 10, 20, 30, // as is
            1, 5, 2, 5,    // difference from the pixel to the left
            2, 1, 2, 3,    // difference from the pixel above
            3, 17, 16, 18, // difference from the average of those two
            4, 5, 5, 60,   // difference from whichever neighbor the Paeth rule picks
        ];

        var (width, height, pixels) = Png.Read(File(width: 3, height: 5, colorType: 0, stored));

        Assert.Equal(3, width);
        Assert.Equal(5, height);
        int[] expected =
        [
            10, 20, 30,
            5, 7, 12,
            6, 9, 15,
            20, 30, 40,
            25, 35, 100,
        ];
        Assert.Equal(expected.Select(gray => gray * 0x010101), pixels);
    }

    [Fact]
    public void ReadsColorAsRedGreenBlue()
    {
        var (_, _, pixels) = Png.Read(File(width: 2, height: 1, colorType: 2, [0, 0x12, 0x34, 0x56, 0xAB, 0xCD, 0xEF]));

        Assert.Equal([0x123456, 0xABCDEF], pixels);
    }

    [Fact]
    public void DropsTransparency()
    {
        var (_, _, pixels) = Png.Read(File(width: 1, height: 1, colorType: 6, [0, 0x12, 0x34, 0x56, 0x80]));

        Assert.Equal([0x123456], pixels);
    }

    [Fact]
    public void LooksPaletteColorsUp()
    {
        byte[] palette = [0x11, 0x22, 0x33, 0xAA, 0xBB, 0xCC];

        var (_, _, pixels) = Png.Read(File(width: 2, height: 1, colorType: 3, [0, 1, 0], palette));

        Assert.Equal([0xAABBCC, 0x112233], pixels);
    }

    [Fact]
    public void PictureDataSplitAcrossChunksIsJoinedBackUp()
    {
        var whole = File(width: 2, height: 1, colorType: 0, [0, 7, 9]);
        var split = File(width: 2, height: 1, colorType: 0, [0, 7, 9], splitData: true);

        Assert.NotEqual(whole.Length, split.Length);
        Assert.Equal(Png.Read(whole).Pixels, Png.Read(split).Pixels);
    }

    [Fact]
    public void SaysSoWhenTheFileIsNotAPng()
    {
        Assert.Throws<InvalidDataException>(() => Png.Read([0x47, 0x49, 0x46, 0x38, 0x39, 0x61, 0, 0]));
    }

    [Fact]
    public void SaysSoWhenThePictureIsAKindItDoesNotHandle()
    {
        var sixteenBit = File(width: 1, height: 1, colorType: 0, [0, 0, 0], depth: 16);

        Assert.Throws<NotSupportedException>(() => Png.Read(sixteenBit));
    }

    // Puts a PNG file together from rows that are already in stored form:
    // each one a filter number followed by its bytes.
    private static byte[] File(
        int width, int height, byte colorType, byte[] stored, byte[]? palette = null, byte depth = 8, bool splitData = false)
    {
        using var file = new MemoryStream();
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = depth;
        header[9] = colorType;
        Chunk(file, "IHDR", header);

        if (palette is not null)
        {
            Chunk(file, "PLTE", palette);
        }

        using var packed = new MemoryStream();
        using (var packer = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
        {
            packer.Write(stored);
        }

        var data = packed.ToArray();
        if (splitData)
        {
            Chunk(file, "IDAT", data[..3]);
            Chunk(file, "IDAT", data[3..]);
        }
        else
        {
            Chunk(file, "IDAT", data);
        }

        Chunk(file, "IEND", []);
        return file.ToArray();
    }

    // A chunk is a length, a four-letter name, the data, and a checksum.
    // The reader doesn't look at the checksum, so it's left as zeros.
    private static void Chunk(MemoryStream file, string name, byte[] data)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        file.Write(length);
        file.Write(System.Text.Encoding.ASCII.GetBytes(name));
        file.Write(data);
        file.Write([0, 0, 0, 0]);
    }
}
