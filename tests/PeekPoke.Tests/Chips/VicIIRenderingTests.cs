using PeekPoke.Chips;

namespace PeekPoke.Tests.Chips;

/// <summary>
/// Checks what the video chip draws. Everything here uses made-up character
/// shapes in plain RAM, so no ROM is involved.
/// </summary>
public sealed class VicIIRenderingTests
{
    private const byte Border = 14;
    private const byte Background = 6;

    private const int Screen = 0x0400;
    private const int Characters = 0x1000;

    // Three made-up characters: a diagonal line, a solid block, and a block
    // with only its left column lit.
    private const byte Diagonal = 1;
    private const byte Solid = 2;
    private const byte LeftEdge = 3;

    [Fact]
    public void BorderSurroundsTheDisplayWindow()
    {
        var (vic, _) = Create();

        DrawFrame(vic);

        var left = VicII.DisplayLeft;
        var top = VicII.DisplayTop;
        Assert.Equal(Border, Pixel(vic, 0, 0));
        Assert.Equal(Border, Pixel(vic, VicII.FrameWidth - 1, VicII.FrameHeight - 1));

        Assert.Equal(Border, Pixel(vic, left - 1, top));
        Assert.Equal(Background, Pixel(vic, left, top));
        Assert.Equal(Background, Pixel(vic, left + 319, top));
        Assert.Equal(Border, Pixel(vic, left + 320, top));

        Assert.Equal(Border, Pixel(vic, left, top - 1));
        Assert.Equal(Background, Pixel(vic, left, top + 199));
        Assert.Equal(Border, Pixel(vic, left, top + 200));
    }

    [Fact]
    public void DrawsACharacterPixelForPixelInItsColor()
    {
        var (vic, memory) = Create();
        memory.Video[Screen] = Diagonal;
        memory.Color[0] = 1;

        DrawFrame(vic);

        for (var y = 0; y < 8; y++)
        {
            for (var x = 0; x < 8; x++)
            {
                var expected = x == y ? (byte)1 : Background;
                Assert.Equal(expected, Pixel(vic, VicII.DisplayLeft + x, VicII.DisplayTop + y));
            }
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(39, 0)]
    [InlineData(0, 24)]
    [InlineData(39, 24)]
    [InlineData(17, 11)]
    public void DrawsEachCellWhereItBelongs(int column, int row)
    {
        var (vic, memory) = Create();
        var cell = (row * 40) + column;
        memory.Video[Screen + cell] = Solid;
        memory.Color[cell] = 7;

        DrawFrame(vic);

        var x = VicII.DisplayLeft + (column * 8);
        var y = VicII.DisplayTop + (row * 8);
        Assert.Equal(7, Pixel(vic, x, y));
        Assert.Equal(7, Pixel(vic, x + 7, y + 7));
        Assert.Equal(1, CountCellsLit(vic, 7));
    }

    [Fact]
    public void NeighboringCellsKeepTheirOwnColors()
    {
        var (vic, memory) = Create();
        memory.Video[Screen] = Solid;
        memory.Video[Screen + 1] = Solid;
        memory.Color[0] = 2;
        memory.Color[1] = 5;

        DrawFrame(vic);

        Assert.Equal(2, Pixel(vic, VicII.DisplayLeft + 7, VicII.DisplayTop));
        Assert.Equal(5, Pixel(vic, VicII.DisplayLeft + 8, VicII.DisplayTop));
    }

    [Fact]
    public void OnlyTheLowFourBitsOfColorRamCount()
    {
        var (vic, memory) = Create();
        memory.Video[Screen] = Solid;
        memory.Color[0] = 0xF3;

        DrawFrame(vic);

        Assert.Equal(3, Pixel(vic, VicII.DisplayLeft, VicII.DisplayTop));
    }

    [Fact]
    public void ThirtyEightColumnModeWidensTheSideBorders()
    {
        var (vic, memory) = Create();
        Array.Fill(memory.Video, Solid, Screen, 1000);
        vic.Write(0xD016, 0x00);

        DrawFrame(vic);

        var left = VicII.DisplayLeft;
        var top = VicII.DisplayTop;
        Assert.Equal(Border, Pixel(vic, left + 6, top));
        Assert.NotEqual(Border, Pixel(vic, left + 7, top));
        Assert.NotEqual(Border, Pixel(vic, left + 310, top));
        Assert.Equal(Border, Pixel(vic, left + 311, top));
    }

    [Fact]
    public void TwentyFourRowModeWidensTheTopAndBottomBorders()
    {
        var (vic, memory) = Create();
        Array.Fill(memory.Video, Solid, Screen, 1000);
        vic.Write(0xD011, 0x13);

        DrawFrame(vic);

        var left = VicII.DisplayLeft;
        var top = VicII.DisplayTop;
        Assert.Equal(Border, Pixel(vic, left, top + 3));
        Assert.NotEqual(Border, Pixel(vic, left, top + 4));
        Assert.NotEqual(Border, Pixel(vic, left, top + 195));
        Assert.Equal(Border, Pixel(vic, left, top + 196));
    }

    [Fact]
    public void SwitchingTheDisplayOffFillsTheScreenWithBorder()
    {
        var (vic, memory) = Create();
        Array.Fill(memory.Video, Solid, Screen, 1000);
        vic.Write(0xD011, 0x0B);

        DrawFrame(vic);

        Assert.All(vic.Frame.ToArray(), color => Assert.Equal(Border, color));
    }

    [Fact]
    public void HorizontalScrollShiftsTheTextRight()
    {
        var (vic, memory) = Create();
        memory.Video[Screen] = LeftEdge;
        memory.Color[0] = 1;
        vic.Write(0xD016, 0x08 | 3);

        DrawFrame(vic);

        var left = VicII.DisplayLeft;
        var top = VicII.DisplayTop;
        Assert.Equal(Background, Pixel(vic, left, top));
        Assert.Equal(Background, Pixel(vic, left + 2, top));
        Assert.Equal(1, Pixel(vic, left + 3, top));
        Assert.Equal(Background, Pixel(vic, left + 4, top));
    }

    [Fact]
    public void VerticalScrollShiftsTheTextDown()
    {
        var (vic, memory) = Create();
        memory.Video[Screen] = Solid;
        memory.Color[0] = 1;
        vic.Write(0xD011, 0x18 | 5);

        DrawFrame(vic);

        var left = VicII.DisplayLeft;
        var top = VicII.DisplayTop;
        Assert.Equal(Background, Pixel(vic, left, top));
        Assert.Equal(Background, Pixel(vic, left, top + 1));
        Assert.Equal(1, Pixel(vic, left, top + 2));
        Assert.Equal(1, Pixel(vic, left, top + 9));
        Assert.Equal(Background, Pixel(vic, left, top + 10));
    }

    [Fact]
    public void ScreenMemoryCanBeMoved()
    {
        var (vic, memory) = Create();
        memory.Video[0x0800] = Solid;
        memory.Color[0] = 1;
        vic.Write(0xD018, 0x24);

        DrawFrame(vic);

        Assert.Equal(1, Pixel(vic, VicII.DisplayLeft, VicII.DisplayTop));
    }

    [Fact]
    public void CharacterShapesCanBeMoved()
    {
        var (vic, memory) = Create();
        Array.Fill(memory.Video, (byte)0xFF, 0x2000 + (5 * 8), 8);
        memory.Video[Screen] = 5;
        memory.Color[0] = 1;
        vic.Write(0xD018, 0x18);

        DrawFrame(vic);

        Assert.Equal(1, Pixel(vic, VicII.DisplayLeft, VicII.DisplayTop));
    }

    [Fact]
    public void ColorChangedPartwayDownTheFrameOnlyAffectsWhatIsDrawnAfter()
    {
        var (vic, _) = Create();
        DrawFrame(vic);

        while (vic.RasterLine != 150)
        {
            vic.Tick();
        }

        vic.Write(0xD020, 2);
        DrawFrame(vic);

        Assert.Equal(Border, Pixel(vic, 0, 100));
        Assert.Equal(2, Pixel(vic, 0, 200));
    }

    // The CPU gets its turn at the bus before the pixels that share its
    // cycle are drawn. Cycle 30 draws the 105th to 112th pixels of the
    // display window, and a color written during cycle 30 shows up one
    // pixel into those.
    [Fact]
    public void ColorWrittenDuringACycleShowsOnePixelIntoIt()
    {
        var (vic, _) = Create();
        DrawFrame(vic);
        while (vic.RasterLine != 100 || vic.RasterCycle != 29)
        {
            vic.Tick();
        }

        vic.Write(0xD021, 2);
        DrawFrame(vic);

        var y = 100 - (51 - VicII.DisplayTop);
        Assert.Equal(Background, Pixel(vic, VicII.DisplayLeft + 104, y));
        Assert.Equal(2, Pixel(vic, VicII.DisplayLeft + 105, y));
    }

    [Fact]
    public void FrameIsNineteenThousandSixHundredFiftySixCyclesLong()
    {
        var (vic, _) = Create();
        DrawFrame(vic);

        var cycles = 0;
        var frame = vic.FrameCount;
        while (vic.FrameCount == frame)
        {
            vic.Tick();
            cycles++;
        }

        Assert.Equal(63 * 312, cycles);
    }

    // A chip set up the way the KERNAL leaves it (40 columns, 25 rows, screen
    // at $0400, characters at $1000) over memory holding a blank screen and
    // the made-up characters.
    private static (VicII Vic, FakeVicMemory Memory) Create()
    {
        var memory = new FakeVicMemory();
        for (var line = 0; line < 8; line++)
        {
            memory.Video[Characters + (Diagonal * 8) + line] = (byte)(0x80 >> line);
            memory.Video[Characters + (Solid * 8) + line] = 0xFF;
            memory.Video[Characters + (LeftEdge * 8) + line] = 0x80;
        }

        var vic = new VicII(memory);
        vic.Write(0xD011, 0x1B);
        vic.Write(0xD016, 0x08);
        vic.Write(0xD018, 0x14);
        vic.Write(0xD020, Border);
        vic.Write(0xD021, Background);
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

    // Counts the character cells that have at least one pixel of the given
    // color, to catch a character being drawn in more than one place.
    private static int CountCellsLit(VicII vic, byte color)
    {
        var count = 0;
        for (var row = 0; row < 25; row++)
        {
            for (var column = 0; column < 40; column++)
            {
                if (Pixel(vic, VicII.DisplayLeft + (column * 8), VicII.DisplayTop + (row * 8)) == color)
                {
                    count++;
                }
            }
        }

        return count;
    }
}
