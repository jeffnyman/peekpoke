using PeekPoke.Media;

namespace PeekPoke.Tests.Media;

public sealed class T64ImageTests
{
    private static readonly byte[] First = [0x0B, 0x08, 0x0A, 0x00, 0x9E];
    private static readonly byte[] Second = [0xA9, 0x02, 0x8D, 0x20, 0xD0, 0x60];

    [Fact]
    public void ReadsTheArchivesNameAndItsFiles()
    {
        var image = T64Image.Parse(new T64Builder()
            .Named("TWO GAMES")
            .WithFile("FIRST", 0x0801, First)
            .WithFile("SECOND ONE", 0xC000, Second)
            .Build());

        Assert.Equal("TWO GAMES"u8.ToArray(), image.Name.ToArray());
        Assert.Equal(2, image.Entries.Count);
        Assert.Equal("FIRST"u8.ToArray(), image.Entries[0].Name.ToArray());
        Assert.Equal(0x0801, image.Entries[0].LoadAddress);
        Assert.Equal(5, image.Entries[0].Length);
        Assert.Equal("SECOND ONE"u8.ToArray(), image.Entries[1].Name.ToArray());
        Assert.Equal(0xC000, image.Entries[1].LoadAddress);
        Assert.Equal(6, image.Entries[1].Length);
    }

    [Fact]
    public void FindsAFileByNameWithItsAddressAndBytes()
    {
        var image = T64Image.Parse(new T64Builder()
            .WithFile("FIRST", 0x0801, First)
            .WithFile("SECOND ONE", 0xC000, Second)
            .Build());

        var found = image.Find("SECOND ONE"u8);

        Assert.NotNull(found);
        Assert.Equal(0xC000, found.LoadAddress);
        Assert.Equal(Second, found.Data.ToArray());
    }

    [Theory]
    [InlineData("*", 0x0801)]
    [InlineData("", 0)]
    [InlineData("F*", 0x0801)]
    [InlineData("S*", 0xC000)]
    [InlineData("SECOND ?NE", 0xC000)]
    [InlineData("?????", 0x0801)]
    [InlineData("0:SECOND ONE", 0xC000)]
    [InlineData("SECOND", 0)]
    [InlineData("FIRSTS", 0)]
    [InlineData("NOPE", 0)]
    [InlineData("$", 0)]
    public void WildcardsWorkTheWayADrivesDo(string name, int loadAddress)
    {
        var image = T64Image.Parse(new T64Builder()
            .WithFile("FIRST", 0x0801, First)
            .WithFile("SECOND ONE", 0xC000, Second)
            .Build());

        var found = image.Find(System.Text.Encoding.ASCII.GetBytes(name));

        Assert.Equal(loadAddress, found?.LoadAddress ?? 0);
    }

    [Fact]
    public void AFileIsStillFoundWhenTheHeaderSaysNoSlotsAreUsed()
    {
        var image = T64Image.Parse(new T64Builder()
            .WithFile("GAME", 0x0801, First)
            .ClaimingSlots(slots: 1, used: 0)
            .Build());

        Assert.Equal(First, image.Find("*"u8)!.Data.ToArray());
    }

    [Fact]
    public void AFileIsStillFoundWhenTheHeaderSaysThereAreNoSlotsAtAll()
    {
        var image = T64Image.Parse(new T64Builder()
            .WithFile("GAME", 0x0801, First)
            .ClaimingSlots(slots: 0, used: 0)
            .Build());

        Assert.Equal(First, image.Find("*"u8)!.Data.ToArray());
    }

    [Theory]
    [InlineData(0xC3C6)]
    [InlineData(0xFFFF)]
    [InlineData(0x0801)]
    [InlineData(0x0400)]
    public void AnEndAddressThatCannotBeRightIsIgnoredAndTheFileRunsToTheEnd(int end)
    {
        var image = T64Image.Parse(new T64Builder().WithFile("GAME", 0x0801, First, end).Build());

        Assert.Equal(First, image.Find("*"u8)!.Data.ToArray());
    }

    // The broken tool's end address can land inside the file by chance.
    // It's still not to be believed.
    [Fact]
    public void TheWellKnownWrongEndAddressIsIgnoredEvenWhenItWouldFit()
    {
        var data = new byte[0x400];
        new Random(64).NextBytes(data);
        var image = T64Image.Parse(new T64Builder().WithFile("GAME", 0xC100, data, end: 0xC3C6).Build());

        Assert.Equal(data, image.Find("*"u8)!.Data.ToArray());
    }

    [Fact]
    public void AFileWithAWrongEndAddressStopsWhereTheNextOneStarts()
    {
        var image = T64Image.Parse(new T64Builder()
            .WithFile("FIRST", 0x0801, First, end: 0xC3C6)
            .WithFile("SECOND", 0xC000, Second)
            .Build());

        Assert.Equal(First, image.Find("FIRST"u8)!.Data.ToArray());
        Assert.Equal(Second, image.Find("SECOND"u8)!.Data.ToArray());
    }

    [Fact]
    public void AnEndAddressThatFitsIsBelievedEvenIfBytesAreLeftOver()
    {
        var image = T64Image.Parse(new T64Builder().WithFile("GAME", 0x0801, First, end: 0x0804).Build());

        Assert.Equal(First[..3], image.Find("*"u8)!.Data.ToArray());
    }

    [Fact]
    public void SlotsThatAreNotProgramsAreLeftOut()
    {
        var image = T64Image.Parse(new T64Builder()
            .WithFile("EMPTY", 0x0801, [], type: 0)
            .WithFile("SNAPSHOT", 0x0801, First, type: 3)
            .WithFile("GAME", 0xC000, Second)
            .Build());

        Assert.Single(image.Entries);
        Assert.Equal(0xC000, image.Find("*"u8)!.LoadAddress);
    }

    [Fact]
    public void ASlotThatPointsOutsideTheFileOrIntoTheDirectoryIsLeftOut()
    {
        var bytes = new T64Builder().WithFile("FIRST", 0x0801, First).WithFile("SECOND", 0xC000, Second).Build();
        BitConverter.GetBytes(bytes.Length).CopyTo(bytes, 64 + 8);
        BitConverter.GetBytes(70).CopyTo(bytes, 64 + 32 + 8);

        var image = T64Image.Parse(bytes);

        Assert.Empty(image.Entries);
        Assert.Null(image.Find("*"u8));
    }

    [Fact]
    public void AnArchiveWithNothingInItFindsNothing()
    {
        var image = T64Image.Parse(new T64Builder().Build());

        Assert.Empty(image.Entries);
        Assert.Null(image.Find("*"u8));
    }

    [Theory]
    [InlineData("C64S tape file")]
    [InlineData("C64S tape image file")]
    [InlineData("C64 tape image file")]
    public void TakesAnyOfTheSignaturesInUse(string signature)
    {
        var bytes = new T64Builder().WithFile("GAME", 0x0801, First).Build();
        bytes.AsSpan(0, 32).Clear();
        System.Text.Encoding.ASCII.GetBytes(signature).CopyTo(bytes, 0);

        Assert.Single(T64Image.Parse(bytes).Entries);
    }

    [Fact]
    public void RejectsAFileThatIsNotAnArchive()
    {
        var bytes = new T64Builder().WithFile("GAME", 0x0801, First).Build();
        bytes[0] = (byte)'X';

        Assert.Throws<ArgumentException>(() => T64Image.Parse(bytes));
        Assert.Throws<ArgumentException>(() => T64Image.Parse("C64"u8));
    }

    [Fact]
    public void RejectsAnArchiveThatEndsInsideItsDirectory()
    {
        var bytes = new T64Builder().WithFile("FIRST", 0x0801, First).WithFile("SECOND", 0xC000, Second).Build();

        Assert.Throws<ArgumentException>(() => T64Image.Parse(bytes.AsSpan(0, 64 + 40)));
    }

    [Fact]
    public void ChangingTheBytesAfterwardsDoesNotChangeTheArchive()
    {
        var bytes = new T64Builder().WithFile("GAME", 0x0801, First).Build();
        var image = T64Image.Parse(bytes);

        Array.Clear(bytes);

        Assert.Equal(First, image.Find("GAME"u8)!.Data.ToArray());
    }
}
