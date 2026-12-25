using PeekPoke.Chips;

namespace PeekPoke.Tests.Chips;

public sealed class VicIIPaletteTests
{
    [Fact]
    public void ThereAreSixteenColorsAndNoTwoAreAlike()
    {
        var colors = VicIIPalette.Colors.ToArray();

        Assert.Equal(16, colors.Length);
        Assert.Equal(16, colors.Distinct().Count());
    }

    [Fact]
    public void BlackIsBlackAndWhiteIsWhite()
    {
        Assert.Equal(0x000000, VicIIPalette.Colors[0]);
        Assert.Equal(0xFFFFFF, VicIIPalette.Colors[1]);
    }

    // The chip gives these five no color signal at all, only brightness.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(15)]
    public void ColorsWithNoColorSignalAreGray(int color)
    {
        var rgb = VicIIPalette.Colors[color];

        Assert.Equal(rgb >> 16, (rgb >> 8) & 0xFF);
        Assert.Equal(rgb >> 16, rgb & 0xFF);
    }

    [Fact]
    public void FrameBecomesOpaquePixels()
    {
        var pixels = new int[3];

        VicIIPalette.ToArgb([6, 14, 1], pixels);

        Assert.Equal([unchecked((int)0xFF352879), unchecked((int)0xFF6C5EB5), unchecked((int)0xFFFFFFFF)], pixels);
    }

    // Only the low four bits of a frame byte mean anything.
    [Fact]
    public void HighBitsOfAColorNumberAreIgnored()
    {
        var pixels = new int[1];

        VicIIPalette.ToArgb([0xF2], pixels);

        Assert.Equal(unchecked((int)0xFF68372B), pixels[0]);
    }

    [Fact]
    public void TooLittleRoomForThePixelsIsAnError()
    {
        Assert.Throws<ArgumentException>(() => VicIIPalette.ToArgb(new byte[4], new int[3]));
    }
}
