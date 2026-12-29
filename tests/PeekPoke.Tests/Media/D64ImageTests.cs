using System.Text;

using PeekPoke.Media;

namespace PeekPoke.Tests.Media;

public sealed class D64ImageTests
{
    [Theory]
    [InlineData(174_848)]
    [InlineData(175_531)]
    [InlineData(196_608)]
    [InlineData(197_376)]
    [InlineData(205_312)]
    [InlineData(206_114)]
    public void AcceptsTheSizesADiskImageCanBe(int size)
    {
        var bytes = new byte[size];
        new D64Builder().Build().CopyTo(bytes, 0);

        var disk = D64Image.Parse(bytes);

        Assert.Equal("TEST DISK", Text(disk.Name));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(174_847)]
    [InlineData(174_849)]
    [InlineData(200_000)]
    public void RejectsAnyOtherSize(int size)
    {
        Assert.Throws<ArgumentException>(() => D64Image.Parse(new byte[size]));
    }

    [Fact]
    public void ReadsTheDiskNameAndId()
    {
        var disk = D64Image.Parse(new D64Builder().Named("SIXTEEN CHARS OK", "X7").Build());

        Assert.Equal("SIXTEEN CHARS OK", Text(disk.Name));
        Assert.Equal("X7", Text(disk.Id));
    }

    [Fact]
    public void BlankDiskHasSixHundredSixtyFourBlocksFree()
    {
        var disk = D64Image.Parse(new D64Builder().Build());

        Assert.Equal(664, disk.BlocksFree);
        Assert.Empty(disk.Entries);
    }

    [Fact]
    public void FilesTakeBlocksAwayFromTheFreeCount()
    {
        var disk = D64Image.Parse(new D64Builder()
            .WithFile("A", new byte[254])
            .WithFile("B", new byte[255])
            .Build());

        Assert.Equal(664 - 3, disk.BlocksFree);
    }

    [Fact]
    public void ListsTheDirectoryInDiskOrder()
    {
        var disk = D64Image.Parse(new D64Builder()
            .WithFile("FIRST", [1, 2, 3])
            .WithFile("SECOND", new byte[600], type: 0x81)
            .WithFile("LOCKED", [1], type: 0xC2)
            .WithFile("UNCLOSED", [1], type: 0x02)
            .WithFile("USER", [1], type: 0x83)
            .WithFile("REL", [1], type: 0x84)
            .Build());

        Assert.Equal(
            ["FIRST", "SECOND", "LOCKED", "UNCLOSED", "USER", "REL"],
            disk.Entries.Select(entry => Text(entry.Name)));
        Assert.Equal(
            [
                D64FileType.Program, D64FileType.Sequential, D64FileType.Program,
                D64FileType.Program, D64FileType.User, D64FileType.Relative,
            ],
            disk.Entries.Select(entry => entry.Type));
        Assert.Equal([1, 3, 1, 1, 1, 1], disk.Entries.Select(entry => entry.Blocks));
        Assert.Equal([false, false, true, false, false, false], disk.Entries.Select(entry => entry.IsLocked));
        Assert.Equal([true, true, true, false, true, true], disk.Entries.Select(entry => entry.IsClosed));
    }

    [Fact]
    public void DirectoryCanRunToMoreThanOneSector()
    {
        var builder = new D64Builder();
        for (var index = 0; index < 20; index++)
        {
            builder.WithFile($"FILE{index:D2}", [(byte)index]);
        }

        var disk = D64Image.Parse(builder.Build());

        Assert.Equal(20, disk.Entries.Count);
        Assert.Equal("FILE19", Text(disk.Entries[19].Name));
        Assert.Equal([19], disk.ReadFile(disk.Entries[19]));
    }

    // 254 bytes fill a sector exactly, so the lengths either side of that
    // and its multiples are where an off-by-one would show.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(253)]
    [InlineData(254)]
    [InlineData(255)]
    [InlineData(508)]
    [InlineData(509)]
    [InlineData(10_000)]
    public void ReadsAFileBackByteForByte(int length)
    {
        var contents = Pattern(length);
        var disk = D64Image.Parse(new D64Builder().WithFile("DATA", contents).Build());

        Assert.Equal(contents, disk.ReadFile(disk.Entries[0]));
    }

    [Fact]
    public void FileCanCrossFromOneTrackToTheNext()
    {
        // Track 1 has 21 sectors, so the second file starts near its end
        // and has to carry on into track 2.
        var contents = Pattern(254 * 5);
        var disk = D64Image.Parse(new D64Builder()
            .WithFile("FILLER", new byte[254 * 19])
            .WithFile("DATA", contents)
            .Build());

        Assert.Equal(contents, disk.ReadFile(disk.Entries[1]));
    }

    [Fact]
    public void FindReturnsTheProgramWithItsLoadAddressSplitOff()
    {
        var disk = D64Image.Parse(new D64Builder()
            .WithFile("OTHER", [0x00, 0xC0, 0x99])
            .WithFile("GAME", [0x01, 0x08, 0xAA, 0xBB])
            .Build());

        var file = disk.Find("GAME"u8);

        Assert.NotNull(file);
        Assert.Equal(0x0801, file.LoadAddress);
        Assert.Equal([0xAA, 0xBB], file.Data.ToArray());
    }

    [Theory]
    [InlineData("GAME", "GAME")]
    [InlineData("*", "ALPHA")]
    [InlineData("G*", "GAME")]
    [InlineData("GAME*", "GAME")]
    [InlineData("GAMES*", "GAMES TWO")]
    [InlineData("G?ME", "GAME")]
    [InlineData("?????", "ALPHA")]
    [InlineData("????", "GAME")]
    [InlineData("?A*", "GAME")]
    [InlineData("0:GAME", "GAME")]
    [InlineData("0:G*", "GAME")]
    public void FindUnderstandsWildcardsAndTakesTheFirstFileThatFits(string asked, string found)
    {
        var disk = DiskWithNamedFiles("ALPHA", "GAME", "GAMES TWO");

        var file = disk.Find(Encoding.ASCII.GetBytes(asked));

        Assert.NotNull(file);
        Assert.Equal(found, Encoding.ASCII.GetString(file.Data));
    }

    [Theory]
    [InlineData("GAM")]
    [InlineData("GAMEX")]
    [InlineData("NOPE")]
    [InlineData("G?")]
    [InlineData("")]
    [InlineData("X*")]
    public void FindReturnsNothingWhenNoNameFits(string asked)
    {
        var disk = DiskWithNamedFiles("ALPHA", "GAME", "GAMES TWO");

        Assert.Null(disk.Find(Encoding.ASCII.GetBytes(asked)));
    }

    [Fact]
    public void FindPassesOverFilesThatWereNeverClosed()
    {
        var disk = D64Image.Parse(new D64Builder()
            .WithFile("GAME", [0x01, 0x08, 0x11], type: 0x02)
            .WithFile("GAME", [0x01, 0x08, 0x22])
            .Build());

        Assert.Equal([0x22], disk.Find("GAME"u8)!.Data.ToArray());
    }

    [Fact]
    public void FileTooShortToBeAProgramIsNotFound()
    {
        var disk = D64Image.Parse(new D64Builder().WithFile("TINY", [0x01]).Build());

        Assert.Null(disk.Find("TINY"u8));
    }

    [Fact]
    public void ChainThatLoopsBackOnItselfEndsTheFile()
    {
        var bytes = new D64Builder().WithFile("LOOP", Pattern(254 * 3)).Build();

        // Point the third sector back at the first.
        bytes[D64Builder.Offset(1, 2)] = 1;
        bytes[D64Builder.Offset(1, 2) + 1] = 0;
        var disk = D64Image.Parse(bytes);

        Assert.Equal(254 * 3, disk.ReadFile(disk.Entries[0]).Length);
    }

    [Theory]
    [InlineData(36, 0)]
    [InlineData(1, 21)]
    [InlineData(255, 255)]
    public void ChainThatPointsOffTheDiskEndsTheFile(byte track, byte sector)
    {
        var bytes = new D64Builder().WithFile("BAD", Pattern(254 * 3)).Build();
        bytes[D64Builder.Offset(1, 0)] = track;
        bytes[D64Builder.Offset(1, 0) + 1] = sector;
        var disk = D64Image.Parse(bytes);

        Assert.Equal(254, disk.ReadFile(disk.Entries[0]).Length);
    }

    [Fact]
    public void KeepsItsOwnCopyOfTheImage()
    {
        var bytes = new D64Builder().WithFile("GAME", [0x01, 0x08, 0x11]).Build();
        var disk = D64Image.Parse(bytes);

        Array.Clear(bytes);

        Assert.Equal([0x11], disk.Find("GAME"u8)!.Data.ToArray());
    }

    // The directory comes back shaped like a BASIC program. Spelled out in
    // full here: every line is a dummy link, a line number, text, and a
    // zero, and two more zeros end it.
    [Fact]
    public void DollarSignReturnsTheDirectoryAsABasicListing()
    {
        var disk = D64Image.Parse(new D64Builder()
            .Named("MY DISK", "JN")
            .WithFile("HELLO", new byte[10])
            .WithFile("BIG DATA FILE", new byte[254 * 12], type: 0xC1)
            .WithFile("HALF DONE", new byte[10], type: 0x02, blocks: 120)
            .Build());

        var listing = disk.Find("$"u8);

        Assert.NotNull(listing);
        Assert.Equal(0x0401, listing.LoadAddress);

        const string ReverseOn = "\x12";
        byte[] expected =
        [
            .. Line(0, ReverseOn + "\"MY DISK         \" JN 2A"),
            .. Line(1, "   \"HELLO\"            PRG "),
            .. Line(12, "  \"BIG DATA FILE\"    SEQ<"),
            .. Line(120, " \"HALF DONE\"       *PRG "),
            .. Line(664 - 14, "BLOCKS FREE."),
            0x00, 0x00,
        ];

        Assert.Equal(expected, listing.Data.ToArray());
    }

    [Fact]
    public void AnythingStartingWithADollarSignIsTheDirectory()
    {
        var disk = D64Image.Parse(new D64Builder().Build());

        Assert.NotNull(disk.Find("$0"u8));
        Assert.NotNull(disk.Find("$*=P"u8));
    }

    private static byte[] Line(int number, string text) =>
        [0x01, 0x01, (byte)number, (byte)(number >> 8), .. Encoding.Latin1.GetBytes(text), 0x00];

    // Files whose contents, after the load address, are their own names.
    private static D64Image DiskWithNamedFiles(params string[] names)
    {
        var builder = new D64Builder();
        foreach (var name in names)
        {
            builder.WithFile(name, [0x01, 0x08, .. Encoding.ASCII.GetBytes(name)]);
        }

        return D64Image.Parse(builder.Build());
    }

    private static byte[] Pattern(int length)
    {
        var bytes = new byte[length];
        for (var index = 0; index < length; index++)
        {
            bytes[index] = (byte)((index * 7) + (index >> 8));
        }

        return bytes;
    }

    private static string Text(ReadOnlySpan<byte> petscii) => Encoding.ASCII.GetString(petscii);
}
