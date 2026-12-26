using PeekPoke.Chips;

namespace PeekPoke.Tests.Chips;

/// <summary>
/// What happens when a program changes the video chip's registers partway
/// along a raster line: exactly which pixel a change shows up at, and what
/// the chip does when it's asked to start or stop something at a moment it
/// wasn't built to expect.
/// </summary>
/// <remarks>
/// Every number in here was read off pictures of real machines, the ones
/// that come with the VICE project's test programs. Those programs need the
/// original ROMs, so they can't run in CI. These tests pin the same
/// behavior down with made-up characters in plain RAM.
/// </remarks>
public sealed class VicIIMidLineTests
{
    private const byte Border = 14;
    private const byte Background = 6;
    private const byte Background1 = 2;
    private const byte Background2 = 4;

    private const int Screen = 0x0400;
    private const int Characters = 0x1000;

    // Two made-up characters: a solid block, and a block with only its
    // left column lit.
    private const byte Solid = 2;
    private const byte LeftEdge = 3;

    // A raster line in the middle of the screen that isn't the first line
    // of a text row, and the row of screen memory it falls in. With the
    // usual vertical scroll of 3, text rows start on lines 51, 59, 67 and
    // so on, which makes line 100 the second line of row 6.
    private const int Line = 100;
    private const int Row = 6 * 40;

    [Fact]
    public void HorizontalScrollChangeWaitsForTheNextCycle()
    {
        var (vic, memory) = Create();
        FillRow(memory, LeftEdge, color: 1);

        RunTo(vic, Line, cycle: 30);
        vic.Write(0xD016, 0x08 | 3);
        DrawFrame(vic);

        // The cell that starts in cycle 30 still starts on time.
        Assert.Equal(1, Pixel(vic, X(30, 0), Y(Line)));
        Assert.Equal(Background, Pixel(vic, X(30, 3), Y(Line)));

        // The next one starts three pixels late.
        Assert.Equal(Background, Pixel(vic, X(31, 0), Y(Line)));
        Assert.Equal(1, Pixel(vic, X(31, 3), Y(Line)));
    }

    // The right border of a 40-column screen starts with the first pixel
    // of cycle 57. Switch to 38 columns just before that and the chip
    // never gets the cue, which is how programs open the side border.
    [Fact]
    public void SwitchingToThirtyEightColumnsInCycle56OpensTheSideBorder()
    {
        var (vic, _) = Create();

        RunTo(vic, Line, cycle: 56);
        vic.Write(0xD016, 0x00);
        DrawFrame(vic);

        Assert.Equal(Background, Pixel(vic, X(57, 0), Y(Line)));
    }

    // The column setting takes a pixel to register, so a switch in cycle
    // 57 itself comes too late.
    [Fact]
    public void SwitchingToThirtyEightColumnsInCycle57IsTooLate()
    {
        var (vic, _) = Create();

        RunTo(vic, Line, cycle: 57);
        vic.Write(0xD016, 0x00);
        DrawFrame(vic);

        Assert.Equal(Border, Pixel(vic, X(57, 0), Y(Line)));
    }

    // The chip checks for the top and bottom of the window on every
    // cycle, not once a line. Line 247 is where a 24-row screen ends, so
    // being in 24-row mode for even part of that line closes the border.
    [Fact]
    public void BottomBorderStartsOnWhateverCycleTheRowCountSaysSo()
    {
        var (vic, _) = Create();

        RunTo(vic, 247, cycle: 30);
        vic.Write(0xD011, 0x13);
        RunTo(vic, 247, cycle: 40);
        vic.Write(0xD011, 0x1B);
        DrawFrame(vic);

        Assert.Equal(Background, Pixel(vic, VicII.DisplayLeft + 100, Y(246)));
        Assert.Equal(Border, Pixel(vic, VicII.DisplayLeft + 100, Y(248)));
        Assert.Equal(Border, Pixel(vic, VicII.DisplayLeft + 100, Y(250)));
    }

    // If a line starts out inside the top or bottom border, the chip
    // doesn't load any picture data on it, even if the border is then
    // opened before the line gets to the window.
    [Fact]
    public void LineThatStartsInsideTheVerticalBorderDrawsNoGraphics()
    {
        var (vic, memory) = Create();
        Array.Fill(memory.Video, Solid, Screen, 40);
        Array.Fill(memory.Color, (byte)1, 0, 40);
        vic.Write(0xD011, 0x13);
        DrawFrame(vic);

        // A 24-row window opens at line 55. Asking for 25 rows early on
        // line 51 opens it there and then.
        RunTo(vic, 51, cycle: 5);
        vic.Write(0xD011, 0x1B);
        DrawFrame(vic);

        Assert.Equal(Background, Pixel(vic, VicII.DisplayLeft + 4, Y(51)));
        Assert.Equal(1, Pixel(vic, VicII.DisplayLeft + 4, Y(52)));
    }

    [Fact]
    public void ExtendedColorTakesEffectFourPixelsInAndWearsOffAfterSix()
    {
        var (vic, memory) = Create();

        // Character $40 has no pixels lit either way. In extended color
        // mode its top two bits pick the second background color.
        FillRow(memory, 0x40, color: 1);

        RunTo(vic, Line, cycle: 30);
        vic.Write(0xD011, 0x5B);
        RunTo(vic, Line, cycle: 40);
        vic.Write(0xD011, 0x1B);
        DrawFrame(vic);

        Assert.Equal(Background, Pixel(vic, X(30, 3), Y(Line)));
        Assert.Equal(Background1, Pixel(vic, X(30, 4), Y(Line)));
        Assert.Equal(Background1, Pixel(vic, X(40, 5), Y(Line)));
        Assert.Equal(Background, Pixel(vic, X(40, 6), Y(Line)));
    }

    [Fact]
    public void BitmapModeTakesEffectFourPixelsInAndWearsOffAfterSix()
    {
        // Characters and bitmap both at $2000, where there's nothing but
        // zeros. An unlit bitmap pixel takes its color from the low half
        // of the screen byte.
        var (vic, memory) = Create(memoryPointers: 0x18);
        FillRow(memory, 0x25, color: 1);

        RunTo(vic, Line, cycle: 30);
        vic.Write(0xD011, 0x3B);
        RunTo(vic, Line, cycle: 40);
        vic.Write(0xD011, 0x1B);
        DrawFrame(vic);

        Assert.Equal(Background, Pixel(vic, X(30, 3), Y(Line)));
        Assert.Equal(5, Pixel(vic, X(30, 4), Y(Line)));
        Assert.Equal(5, Pixel(vic, X(40, 5), Y(Line)));
        Assert.Equal(Background, Pixel(vic, X(40, 6), Y(Line)));
    }

    // Multicolor has two parts that don't arrive together. The colors
    // change four pixels in. The pairing of pixels starts two pixels
    // after that, and until the next character comes along, the second
    // bit of each pair is missing. A solid character, which ought to be
    // all "11" pairs, shows as "10" for those four pixels.
    [Fact]
    public void MulticolorChangesColorsBeforeItPairsPixels()
    {
        var (vic, memory) = Create();
        FillRow(memory, Solid, color: 9);

        RunTo(vic, Line, cycle: 30);
        vic.Write(0xD016, 0x18);
        RunTo(vic, Line, cycle: 40);
        vic.Write(0xD016, 0x08);
        DrawFrame(vic);

        Assert.Equal(9, Pixel(vic, X(30, 3), Y(Line)));
        Assert.Equal(Background2, Pixel(vic, X(30, 4), Y(Line)));
        Assert.Equal(Background2, Pixel(vic, X(30, 7), Y(Line)));
        Assert.Equal(1, Pixel(vic, X(31, 0), Y(Line)));

        Assert.Equal(1, Pixel(vic, X(40, 3), Y(Line)));
        Assert.Equal(9, Pixel(vic, X(40, 4), Y(Line)));
    }

    // Leaving bitmap mode, the chip's address lines are slow to follow.
    // The first fetch afterwards starts out with the bitmap's address and
    // only later in the cycle changes to the character's. RAM has taken
    // the address by then, so it's the bitmap that gets read.
    [Fact]
    public void FirstFetchAfterBitmapModeStillReadsTheBitmap()
    {
        var (vic, memory) = Create(memoryPointers: 0x18);
        Array.Fill(memory.Video, (byte)0xFF, 0x2000 + (Solid * 8), 8);
        FillRow(memory, Solid, color: 1);

        RunTo(vic, Line, cycle: 5);
        vic.Write(0xD011, 0x3B);
        RunTo(vic, Line, cycle: 30);
        vic.Write(0xD011, 0x1B);
        DrawFrame(vic);

        // What's fetched in cycle 31 is drawn in cycle 32. The bitmap is
        // empty there. The character, one cycle later, isn't.
        Assert.Equal(Background, Pixel(vic, X(32, 0), Y(Line)));
        Assert.Equal(1, Pixel(vic, X(33, 0), Y(Line)));

        // Cycle 31 fetches for the sixteenth cell of the row, on the
        // second line of the character.
        var bitmapAddress = 0x2000 | ((Row + 15) << 3) | 1;
        var characterAddress = 0x2000 | (Solid << 3) | 1;
        Assert.Equal([((ushort)bitmapAddress, (ushort)characterAddress)], memory.ChangingReads);
    }

    // Extended color holds two address lines low. When it's switched off
    // a ROM goes on seeing them low for one more fetch, which the chip
    // reports as an address that ends the cycle different from how it
    // would for RAM.
    [Fact]
    public void FirstFetchAfterExtendedColorTellsRomTheOldAddress()
    {
        var (vic, memory) = Create();
        FillRow(memory, 0xC1, color: 1);

        RunTo(vic, Line, cycle: 5);
        vic.Write(0xD011, 0x5B);
        RunTo(vic, Line, cycle: 30);
        vic.Write(0xD011, 0x1B);
        DrawFrame(vic);

        var address = Characters | (0xC1 << 3) | 1;
        Assert.Equal([((ushort)address, (ushort)(address & 0x39FF))], memory.ChangingReads);
    }

    // Changing the vertical scroll so that the line the beam is on
    // becomes the first line of a text row makes the chip start fetching
    // the row then and there. The CPU needs three cycles to get out of
    // the way, and for those three the chip reads $FF for the character
    // and, for its color, the low half of whatever the CPU has on the bus.
    [Fact]
    public void RowFetchForcedMidLineReadsThreeCharactersOffTheCpu()
    {
        var (vic, memory) = Create();
        Array.Fill(memory.Video, (byte)0xFF, Characters + (0xFF * 8), 8);
        memory.CpuData = 0xA5;

        RunTo(vic, Line, cycle: 30);
        vic.Write(0xD011, 0x18 | (Line & 7));
        vic.Tick();
        Assert.False(vic.BusAvailable);
        DrawFrame(vic);

        // Cycles 31 to 33 fetch for cells 16 to 18.
        var left = VicII.DisplayLeft;
        Assert.Equal(Background, Pixel(vic, left + (15 * 8) + 7, Y(Line)));
        Assert.Equal(5, Pixel(vic, left + (16 * 8), Y(Line)));
        Assert.Equal(5, Pixel(vic, left + (18 * 8) + 7, Y(Line)));
        Assert.Equal(Background, Pixel(vic, left + (19 * 8), Y(Line)));
    }

    // The same trick played above the first text row, where the chip is
    // idling, makes it start counting off character positions early. It
    // takes one cycle to get going, so a fetch forced from cycle 31 on
    // counts the 24 positions of cycles 32 to 55, and the whole screen
    // starts 24 characters into screen memory.
    [Fact]
    public void RowFetchForcedAboveTheScreenShiftsItByTheCyclesLeftOnTheLine()
    {
        var (vic, memory) = Create();
        memory.Video[Screen + 24] = Solid;
        memory.Color[24] = 1;
        DrawFrame(vic);
        DrawFrame(vic);

        RunTo(vic, 0x30, cycle: 30);
        vic.Write(0xD011, 0x18);
        RunTo(vic, 0x30, cycle: 40);
        vic.Write(0xD011, 0x1B);
        DrawFrame(vic);

        Assert.Equal(1, Pixel(vic, VicII.DisplayLeft, VicII.DisplayTop));
        Assert.Equal(Background, Pixel(vic, VicII.DisplayLeft + (24 * 8), VicII.DisplayTop));
    }

    // Whether the screen is on is settled by whether it was on at any
    // moment of line $30, down to the last cycle.
    [Theory]
    [InlineData(0x30, 63, true)]
    [InlineData(0x31, 1, false)]
    public void DisplayCanBeSwitchedOnAsLateAsTheLastCycleOfLine30(int line, int cycle, bool shows)
    {
        var (vic, memory) = Create();
        memory.Video[Screen] = Solid;
        memory.Color[0] = 1;
        vic.Write(0xD011, 0x0B);
        DrawFrame(vic);

        RunTo(vic, line, cycle);
        vic.Write(0xD011, 0x1B);
        DrawFrame(vic);

        Assert.Equal(shows, Pixel(vic, VicII.DisplayLeft, VicII.DisplayTop) == 1);
    }

    // The raster interrupt fires when the line number starts matching,
    // and the chip looks once a cycle. A program that moves the compare
    // value to the next line in the last cycle of the current one never
    // gives it a cycle in which the two differ.
    [Theory]
    [InlineData(63, false)]
    [InlineData(62, true)]
    public void RasterInterruptNeedsACycleWithoutAMatchBeforeItFiresAgain(int cycle, bool fires)
    {
        var (vic, _) = Create();
        vic.Write(0xD012, Line);
        vic.Write(0xD01A, 0x01);
        RunTo(vic, Line, cycle: 10);
        Assert.True(vic.IrqLine);
        vic.Write(0xD019, 0x01);

        RunTo(vic, Line, cycle);
        vic.Write(0xD012, Line + 1);
        RunTo(vic, Line + 1, cycle: 1);

        Assert.Equal(fires, vic.IrqLine);
    }

    // The light pen input notes where the beam is, with X counted in
    // steps of two pixels. Cycle 20 starts at X = 48, and the pulse takes
    // four pixels to register.
    [Fact]
    public void LightPenPulseLatchesTheBeamPosition()
    {
        var (vic, _) = Create();
        vic.Write(0xD019, 0x0F);

        RunTo(vic, Line, cycle: 20);
        vic.LightPenLow = true;

        Assert.Equal((48 + 4) / 2, vic.Read(0xD013));
        Assert.Equal(Line, vic.Read(0xD014));
        Assert.Equal(0x08, vic.Read(0xD019) & 0x08);
    }

    [Fact]
    public void LightPenLatchesOnlyOncePerFrame()
    {
        var (vic, _) = Create();

        RunTo(vic, Line, cycle: 20);
        vic.LightPenLow = true;
        vic.LightPenLow = false;
        RunTo(vic, Line + 20, cycle: 40);
        vic.LightPenLow = true;
        vic.LightPenLow = false;

        Assert.Equal(Line, vic.Read(0xD014));

        DrawFrame(vic);
        RunTo(vic, 50, cycle: 17);
        vic.LightPenLow = true;

        Assert.Equal((24 + 4) / 2, vic.Read(0xD013));
        Assert.Equal(50, vic.Read(0xD014));
    }

    // A chip set up the way the KERNAL leaves it (40 columns, 25 rows,
    // screen at $0400) over a blank screen, with a frame already drawn so
    // that it's in its normal rhythm.
    private static (VicII Vic, FakeVicMemory Memory) Create(byte memoryPointers = 0x14)
    {
        var memory = new FakeVicMemory();
        for (var line = 0; line < 8; line++)
        {
            memory.Video[Characters + (Solid * 8) + line] = 0xFF;
            memory.Video[Characters + (LeftEdge * 8) + line] = 0x80;
        }

        var vic = new VicII(memory);
        vic.Write(0xD011, 0x1B);
        vic.Write(0xD016, 0x08);
        vic.Write(0xD018, memoryPointers);
        vic.Write(0xD020, Border);
        vic.Write(0xD021, Background);
        vic.Write(0xD022, Background1);
        vic.Write(0xD023, Background2);
        DrawFrame(vic);
        return (vic, memory);
    }

    // Puts the same character, in the same color, in every cell of the
    // text row that the test line runs through.
    private static void FillRow(FakeVicMemory memory, byte character, byte color)
    {
        Array.Fill(memory.Video, character, Screen + Row, 40);
        Array.Fill(memory.Color, color, Row, 40);
    }

    // Runs until the chip has just begun the given cycle of the given
    // line, with cycles numbered from 1 as the chip's documentation does.
    // What a test does next is what the CPU would do in that cycle.
    private static void RunTo(VicII vic, int line, int cycle)
    {
        while (vic.RasterLine != line || vic.RasterCycle != cycle - 1)
        {
            vic.Tick();
        }
    }

    private static void DrawFrame(VicII vic)
    {
        var frame = vic.FrameCount;
        while (vic.FrameCount == frame)
        {
            vic.Tick();
        }
    }

    // Where in the frame a given pixel of a given cycle lands. Cycle 17
    // draws the first eight pixels of the display window.
    private static int X(int cycle, int pixel) => VicII.DisplayLeft + ((cycle - 17) * 8) + pixel;

    // Raster line 51 is the top line of the display window.
    private static int Y(int line) => VicII.DisplayTop + line - 51;

    private static byte Pixel(VicII vic, int x, int y) => vic.Frame[(y * VicII.FrameWidth) + x];
}
