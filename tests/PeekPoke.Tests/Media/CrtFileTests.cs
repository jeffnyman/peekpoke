using PeekPoke.Media;

namespace PeekPoke.Tests.Media;

public sealed class CrtFileTests
{
    [Fact]
    public void HeaderSaysWhatKindOfCartridgeItIs()
    {
        var bytes = new CrtBuilder(hardwareType: 19, exromLine: false, gameLine: true)
            .Named("MY CARTRIDGE")
            .Chip(0, 0x8000, 0x2000, 0x11)
            .Build();

        var image = CrtFile.Parse(bytes);

        Assert.Equal("MY CARTRIDGE", image.Name);
        Assert.Equal(19, image.HardwareType);
        Assert.False(image.ExromLine);
        Assert.True(image.GameLine);
    }

    // The format stores its numbers high byte first. A hardware type
    // above 255 only comes out right if both bytes are read that way.
    [Fact]
    public void NumbersAreReadHighByteFirst()
    {
        var bytes = new CrtBuilder(hardwareType: 0x0102, exromLine: true, gameLine: false)
            .Chip(0x0304, 0xE000, 0x1000, 0x11)
            .Build();

        var image = CrtFile.Parse(bytes);

        Assert.Equal(0x0102, image.HardwareType);
        Assert.True(image.ExromLine);
        Assert.False(image.GameLine);
        Assert.Equal(0x0304, image.Chips[0].Bank);
        Assert.Equal(0xE000, image.Chips[0].LoadAddress);
        Assert.Equal(0x1000, image.Chips[0].Data.Length);
    }

    [Fact]
    public void ChipsComeOutInOrderWithTheirContents()
    {
        var bytes = new CrtBuilder(hardwareType: 5, exromLine: false, gameLine: false)
            .Chip(0, 0x8000, [1, 2, 3])
            .Chip(1, 0x8000, [4, 5])
            .Chip(2, 0xA000, [6])
            .Build();

        var image = CrtFile.Parse(bytes);

        Assert.Equal(3, image.Chips.Count);
        Assert.Equal([1, 2, 3], image.Chips[0].Data.ToArray());
        Assert.Equal([4, 5], image.Chips[1].Data.ToArray());
        Assert.Equal(1, image.Chips[1].Bank);
        Assert.Equal([6], image.Chips[2].Data.ToArray());
        Assert.Equal(0xA000, image.Chips[2].LoadAddress);
    }

    // Some files say their header is 32 bytes long when it's 64 like
    // everyone else's. Believing them would put the first chip in the
    // middle of the cartridge's name.
    [Theory]
    [InlineData(0x20)]
    [InlineData(0x00)]
    public void HeaderThatUnderstatesItsLengthIsReadAsTheUsualLength(int claimed)
    {
        var bytes = new CrtBuilder(hardwareType: 0, exromLine: false, gameLine: true)
            .ClaimingHeaderLength(claimed)
            .Chip(0, 0x8000, [7, 8, 9])
            .Build();

        var image = CrtFile.Parse(bytes);

        Assert.Equal([7, 8, 9], image.Chips[0].Data.ToArray());
    }

    [Fact]
    public void NameWithNothingInItIsEmpty()
    {
        var bytes = new CrtBuilder(hardwareType: 0, exromLine: false, gameLine: true)
            .Named(string.Empty)
            .Chip(0, 0x8000, [1])
            .Build();

        Assert.Equal(string.Empty, CrtFile.Parse(bytes).Name);
    }

    [Fact]
    public void SomethingThatIsNotACartridgeImageIsTurnedAway()
    {
        var bytes = new byte[0x60];

        var error = Assert.Throws<ArgumentException>(() => CrtFile.Parse(bytes));
        Assert.Contains("C64 CARTRIDGE", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FileTooShortToHaveAHeaderIsTurnedAway()
    {
        var bytes = new CrtBuilder(hardwareType: 0, exromLine: false, gameLine: true).Build()[..0x30];

        Assert.Throws<ArgumentException>(() => CrtFile.Parse(bytes));
    }

    [Fact]
    public void ImageWithNoChipsIsTurnedAway()
    {
        var bytes = new CrtBuilder(hardwareType: 0, exromLine: false, gameLine: true).Build();

        var error = Assert.Throws<ArgumentException>(() => CrtFile.Parse(bytes));
        Assert.Contains("no chips", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ChipThatRunsOffTheEndOfTheFileIsTurnedAway()
    {
        var whole = new CrtBuilder(hardwareType: 0, exromLine: false, gameLine: true)
            .Chip(0, 0x8000, 0x2000, 0x11)
            .Build();

        var error = Assert.Throws<ArgumentException>(() => CrtFile.Parse(whole.AsSpan(0, whole.Length - 1)));
        Assert.Contains("cut short", error.Message, StringComparison.Ordinal);
    }

    // Each chip says what kind of chip it is: ROM, RAM, or flash.
    [Fact]
    public void ChipsSayWhatKindTheyAre()
    {
        var bytes = new CrtBuilder(hardwareType: 32, exromLine: true, gameLine: false)
            .Chip(0, 0x8000, [1])
            .Chip(0, 0xA000, [2])
            .Build();
        bytes[0x40 + 0x08] = 0x01;
        bytes[0x40 + 0x09] = 0x02;

        var image = CrtFile.Parse(bytes);

        Assert.Equal(0x0102, image.Chips[0].Kind);
        Assert.Equal(0, image.Chips[1].Kind);
    }

    // A name field with bytes in it that aren't plain characters still
    // gives a name that can be shown, and written back.
    [Fact]
    public void NameWithOddBytesInItComesOutWithQuestionMarks()
    {
        var bytes = new CrtBuilder(hardwareType: 0, exromLine: false, gameLine: true)
            .Named("AB")
            .Chip(0, 0x8000, [1])
            .Build();
        bytes[0x22] = 0x07;
        bytes[0x23] = 0xC1;
        bytes[0x24] = (byte)'C';

        var image = CrtFile.Parse(bytes);

        Assert.Equal("AB??C", image.Name);
        Assert.Equal("AB??C", CrtFile.Parse(image.ToBytes()).Name);
    }

    // Writing an image out gives, byte for byte, the file these tests
    // have been building by hand all along.
    [Fact]
    public void ImageIsWrittenOutAsTheFileItWasReadFrom()
    {
        var bytes = new CrtBuilder(hardwareType: 0x0102, exromLine: true, gameLine: false)
            .Named("MY CARTRIDGE")
            .Chip(0x0304, 0x8000, [1, 2, 3])
            .Chip(1, 0xA000, 0x2000, 0x55)
            .Chip(2, 0xE000, [])
            .Build();

        Assert.Equal(bytes, CrtFile.Parse(bytes).ToBytes());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void BothLinesAreWrittenOutAsTheyWereRead(bool exromLine, bool gameLine)
    {
        var bytes = new CrtBuilder(hardwareType: 0, exromLine, gameLine).Chip(0, 0x8000, [1]).Build();

        Assert.Equal(bytes, CrtFile.Parse(bytes).ToBytes());
    }

    [Fact]
    public void KindOfChipIsWrittenOutHighByteFirst()
    {
        var image = new CrtFile("X", 32, exromLine: true, gameLine: false, [new CrtChip(0, 0x8000, [9], 0x0102)]);

        var bytes = image.ToBytes();

        Assert.Equal(0x01, bytes[0x48]);
        Assert.Equal(0x02, bytes[0x49]);
        Assert.Equal(0x0102, CrtFile.Parse(bytes).Chips[0].Kind);
    }

    // A file that understated its header length is written back with
    // the length it should have had.
    [Fact]
    public void ImageIsAlwaysWrittenWithTheUsualHeaderLength()
    {
        var builder = new CrtBuilder(hardwareType: 0, exromLine: false, gameLine: true).Chip(0, 0x8000, [7, 8, 9]);
        var right = builder.Build();
        var wrong = builder.ClaimingHeaderLength(0x20).Build();

        Assert.Equal(right, CrtFile.Parse(wrong).ToBytes());
    }

    [Fact]
    public void ImageCanBePutTogetherFromItsParts()
    {
        var image = new CrtFile(
            "HOMEMADE",
            19,
            exromLine: false,
            gameLine: true,
            [new CrtChip(0, 0x8000, [1, 2]), new CrtChip(1, 0x8000, [3])]);

        var expected = new CrtBuilder(hardwareType: 19, exromLine: false, gameLine: true)
            .Named("HOMEMADE")
            .Chip(0, 0x8000, [1, 2])
            .Chip(1, 0x8000, [3])
            .Build();

        Assert.Equal(expected, image.ToBytes());
        Assert.Equal(0, image.Chips[0].Kind);
    }

    [Fact]
    public void NameCanFillItsWholeField()
    {
        var name = new string('N', 32);
        var image = new CrtFile(name, 0, exromLine: false, gameLine: true, [new CrtChip(0, 0x8000, [1])]);

        Assert.Equal(name, CrtFile.Parse(image.ToBytes()).Name);
    }

    [Theory]
    [InlineData("THIS NAME IS ONE CHARACTER TOO LO")]
    [InlineData("CAF\xC9")]
    [InlineData("TAB\tBED")]
    public void NameThatWillNotFitTheFileIsTurnedAway(string name)
    {
        Assert.Throws<ArgumentException>(
            () => new CrtFile(name, 0, exromLine: false, gameLine: true, [new CrtChip(0, 0x8000, [1])]));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0x10000)]
    public void DesignNumberThatWillNotFitTheFileIsTurnedAway(int hardwareType)
    {
        Assert.Throws<ArgumentException>(
            () => new CrtFile("X", hardwareType, exromLine: false, gameLine: true, [new CrtChip(0, 0x8000, [1])]));
    }

    [Fact]
    public void ImagePutTogetherWithNoChipsIsTurnedAway()
    {
        Assert.Throws<ArgumentException>(() => new CrtFile("X", 0, exromLine: false, gameLine: true, []));
    }

    [Theory]
    [InlineData(0x10000, 1, 0)]
    [InlineData(-1, 1, 0)]
    [InlineData(0, 0x10000, 0)]
    [InlineData(0, 1, 0x10000)]
    [InlineData(0, 1, -1)]
    public void ChipThatWillNotFitTheFileStopsTheWrite(int bank, int size, int kind)
    {
        var image = new CrtFile("X", 0, exromLine: false, gameLine: true, [new CrtChip(bank, 0x8000, new byte[size], kind)]);

        Assert.Throws<InvalidOperationException>(() => image.ToBytes());
    }

    [Fact]
    public void JunkWhereAChipShouldBeIsTurnedAway()
    {
        byte[] bytes =
        [
            .. new CrtBuilder(hardwareType: 0, exromLine: false, gameLine: true).Chip(0, 0x8000, [1]).Build(),
            .. new byte[0x20],
        ];

        Assert.Throws<ArgumentException>(() => CrtFile.Parse(bytes));
    }
}
