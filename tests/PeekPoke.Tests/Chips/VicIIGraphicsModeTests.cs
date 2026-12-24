using PeekPoke.Chips;

namespace PeekPoke.Tests.Chips;

/// <summary>
/// Checks the graphics modes beyond plain text: multicolor text, extended
/// color text, the two bitmap modes, and the combinations that draw black.
/// </summary>
public sealed class VicIIGraphicsModeTests
{
    private const byte Border = 14;
    private const byte Background = 6;
    private const byte Background1 = 2;
    private const byte Background2 = 5;
    private const byte Background3 = 9;

    private const int Screen = 0x0400;
    private const int Characters = 0x1000;
    private const int BitmapData = 0x2000;

    private const byte ExtendedColor = 0x40;
    private const byte Bitmap = 0x20;
    private const byte Multicolor = 0x10;

    // One made-up character whose top row has each of the four bit pairs in
    // turn: 00, 01, 10, 11.
    private const byte Pairs = 1;
    private const byte PairsShape = 0b00_01_10_11;

    [Fact]
    public void MulticolorTextDrawsDoubleWidePixelsInFourColors()
    {
        var (vic, memory) = Create(control2: Multicolor);
        memory.Video[Screen] = Pairs;
        memory.Color[0] = 0x08 | 3;

        DrawFrame(vic);

        Assert.Equal(
            [Background, Background, Background1, Background1, Background2, Background2, 3, 3],
            TopRowOfCell(vic, 0));
    }

    // The top bit of a cell's color is what makes it multicolor. Without
    // it the cell is drawn the ordinary way, even in multicolor mode.
    [Fact]
    public void MulticolorTextLeavesACellAloneWhenItsColorIsBelowEight()
    {
        var (vic, memory) = Create(control2: Multicolor);
        memory.Video[Screen] = Pairs;
        memory.Color[0] = 3;

        DrawFrame(vic);

        Assert.Equal(
            [Background, Background, Background, 3, 3, Background, 3, 3],
            TopRowOfCell(vic, 0));
    }

    [Fact]
    public void MulticolorCellsAndOrdinaryCellsCanSitSideBySide()
    {
        var (vic, memory) = Create(control2: Multicolor);
        memory.Video[Screen] = Pairs;
        memory.Video[Screen + 1] = Pairs;
        memory.Color[0] = 0x08 | 3;
        memory.Color[1] = 7;

        DrawFrame(vic);

        Assert.Equal(
            [Background, Background, Background1, Background1, Background2, Background2, 3, 3],
            TopRowOfCell(vic, 0));
        Assert.Equal(
            [Background, Background, Background, 7, 7, Background, 7, 7],
            TopRowOfCell(vic, 1));
    }

    // Scrolling by an odd number of pixels must not split the pairs: they
    // are counted from where the cell starts, not from the edge of the
    // screen.
    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(7)]
    public void MulticolorPixelPairsMoveWithTheHorizontalScroll(int scroll)
    {
        var (vic, memory) = Create(control2: (byte)(Multicolor | scroll));
        memory.Video[Screen] = Pairs;
        memory.Color[0] = 0x08 | 3;

        DrawFrame(vic);

        var pixels = new byte[8];
        for (var x = 0; x < 8; x++)
        {
            pixels[x] = Pixel(vic, VicII.DisplayLeft + scroll + x, VicII.DisplayTop);
        }

        Assert.Equal(
            [Background, Background, Background1, Background1, Background2, Background2, 3, 3],
            pixels);
    }

    [Theory]
    [InlineData(0x00, Background)]
    [InlineData(0x40, Background1)]
    [InlineData(0x80, Background2)]
    [InlineData(0xC0, Background3)]
    public void ExtendedColorTextPicksTheBackgroundFromTheTopTwoBitsOfTheCharacter(
        byte topBits, byte expectedBackground)
    {
        var (vic, memory) = Create(control1: ExtendedColor);

        // Whatever shape sits where the full character code would point
        // must not be used: only the low six bits pick the shape.
        var code = (byte)(topBits | Pairs);
        if (topBits != 0)
        {
            memory.Video[Characters + (code * 8)] = 0xFF;
        }

        memory.Video[Screen] = code;
        memory.Color[0] = 13;

        DrawFrame(vic);

        var b = expectedBackground;
        Assert.Equal([b, b, b, 13, 13, b, 13, 13], TopRowOfCell(vic, 0));
    }

    [Fact]
    public void BitmapModeTakesBothColorsOfACellFromScreenMemory()
    {
        var (vic, memory) = Create(control1: Bitmap, memoryPointers: 0x18);
        memory.Video[BitmapData] = 0b1010_0011;
        memory.Video[Screen] = 0x71;

        DrawFrame(vic);

        Assert.Equal([7, 1, 7, 1, 1, 1, 7, 7], TopRowOfCell(vic, 0));
    }

    // The bitmap is 8000 bytes, eight to a cell, laid out cell after cell.
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 0, 8)]
    [InlineData(0, 3, 3)]
    [InlineData(40, 0, 320)]
    [InlineData(999, 7, 7999)]
    public void BitmapModeReadsEachCellsLinesFromTheRightPlace(int cell, int line, int offset)
    {
        var (vic, memory) = Create(control1: Bitmap, memoryPointers: 0x18);
        memory.Video[BitmapData + offset] = 0xFF;
        Array.Fill(memory.Video, (byte)0x10, Screen, 1000);

        DrawFrame(vic);

        var lit = 0;
        for (var y = 0; y < 200; y++)
        {
            for (var x = 0; x < 320; x++)
            {
                if (Pixel(vic, VicII.DisplayLeft + x, VicII.DisplayTop + y) == 1)
                {
                    lit++;
                }
            }
        }

        var left = VicII.DisplayLeft + (cell % 40 * 8);
        var top = VicII.DisplayTop + (cell / 40 * 8) + line;
        Assert.Equal(8, lit);
        Assert.Equal(1, Pixel(vic, left, top));
        Assert.Equal(1, Pixel(vic, left + 7, top));
    }

    [Fact]
    public void BitmapCanSitInTheLowerHalfOfTheChipsWindowToo()
    {
        var (vic, memory) = Create(control1: Bitmap, memoryPointers: 0x10);
        memory.Video[0x0000] = 0xFF;
        memory.Video[Screen] = 0x10;

        DrawFrame(vic);

        Assert.Equal(1, Pixel(vic, VicII.DisplayLeft, VicII.DisplayTop));
    }

    [Fact]
    public void MulticolorBitmapDrawsDoubleWidePixelsInFourColors()
    {
        var (vic, memory) = Create(control1: Bitmap, control2: Multicolor, memoryPointers: 0x18);
        memory.Video[BitmapData] = PairsShape;
        memory.Video[Screen] = 0x71;
        memory.Color[0] = 12;

        DrawFrame(vic);

        Assert.Equal([Background, Background, 7, 7, 1, 1, 12, 12], TopRowOfCell(vic, 0));
    }

    // Extended color doesn't combine with the other two mode bits. Set it
    // alongside either and the chip draws black where the picture would be.
    [Theory]
    [InlineData(ExtendedColor, Multicolor)]
    [InlineData(ExtendedColor | Bitmap, 0)]
    [InlineData(ExtendedColor | Bitmap, Multicolor)]
    public void ModeCombinationsThatMakeNoSenseDrawBlack(byte control1, byte control2)
    {
        var (vic, memory) = Create(control1, control2, memoryPointers: 0x18);
        Array.Fill(memory.Video, (byte)0xA5, 0, 0x4000);
        Array.Fill(memory.Color, (byte)0x0F);

        DrawFrame(vic);

        for (var y = 0; y < 200; y += 7)
        {
            for (var x = 0; x < 320; x++)
            {
                Assert.Equal(0, Pixel(vic, VicII.DisplayLeft + x, VicII.DisplayTop + y));
            }
        }

        Assert.Equal(Border, Pixel(vic, VicII.DisplayLeft - 1, VicII.DisplayTop));
    }

    [Fact]
    public void ModeChangedPartwayDownTheFrameOnlyAffectsWhatIsDrawnAfter()
    {
        var (vic, memory) = Create();
        Array.Fill(memory.Video, Pairs, Screen, 1000);
        Array.Fill(memory.Color, (byte)(0x08 | 3));
        for (var line = 1; line < 8; line++)
        {
            memory.Video[Characters + (Pairs * 8) + line] = PairsShape;
        }

        while (vic.RasterLine != 150)
        {
            vic.Tick();
        }

        vic.Write(0xD016, 0x08 | Multicolor);
        DrawFrame(vic);

        // Up top it's plain text in color 11. Lower down the same cells
        // have become multicolor.
        Assert.Equal(11, Pixel(vic, VicII.DisplayLeft + 3, VicII.DisplayTop));
        Assert.Equal(Background1, Pixel(vic, VicII.DisplayLeft + 3, VicII.DisplayTop + 199));
    }

    // A chip set up with the screen at $0400 and four different background
    // colors, in whichever mode the control bits ask for.
    private static (VicII Vic, FakeVicMemory Memory) Create(
        byte control1 = 0, byte control2 = 0, byte memoryPointers = 0x14)
    {
        var memory = new FakeVicMemory();
        memory.Video[Characters + (Pairs * 8)] = PairsShape;

        var vic = new VicII(memory);
        vic.Write(0xD011, (byte)(0x1B | control1));
        vic.Write(0xD016, (byte)(0x08 | control2));
        vic.Write(0xD018, memoryPointers);
        vic.Write(0xD020, Border);
        vic.Write(0xD021, Background);
        vic.Write(0xD022, Background1);
        vic.Write(0xD023, Background2);
        vic.Write(0xD024, Background3);
        return (vic, memory);
    }

    private static void DrawFrame(VicII vic)
    {
        var frame = vic.FrameCount;
        while (vic.FrameCount == frame)
        {
            vic.Tick();
        }
    }

    private static byte Pixel(VicII vic, int x, int y) => vic.Frame[(y * VicII.FrameWidth) + x];

    private static byte[] TopRowOfCell(VicII vic, int cell)
    {
        var pixels = new byte[8];
        for (var x = 0; x < 8; x++)
        {
            pixels[x] = Pixel(vic, VicII.DisplayLeft + (cell % 40 * 8) + x, VicII.DisplayTop + (cell / 40 * 8));
        }

        return pixels;
    }
}
