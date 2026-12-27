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
