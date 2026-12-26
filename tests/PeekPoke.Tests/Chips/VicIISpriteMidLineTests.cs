using PeekPoke.Chips;

namespace PeekPoke.Tests.Chips;

/// <summary>
/// What sprites do when a program changes their registers while they're
/// being drawn or fetched, and the odd things the chip reads when it goes
/// looking for sprite data at a moment it can't have the bus.
/// </summary>
/// <remarks>
/// Like the mid-line graphics tests, these pin down behavior read off the
/// pictures and notes that come with the VICE project's test programs.
/// </remarks>
public sealed class VicIISpriteMidLineTests
{
    private const byte Background = 6;
    private const byte TextColor = 1;
    private const byte SpriteColor = 7;
    private const byte SharedColor1 = 3;
    private const byte SharedColor2 = 4;

    private const int Screen = 0x0400;
    private const int Characters = 0x1000;
    private const int Pointers = Screen + 0x3F8;
    private const byte SolidCharacter = 2;

    // Where the one sprite shape these tests use lives, as a pointer value
    // and as an address.
    private const byte Shape = 0x80;
    private const int ShapeAddress = Shape * 64;

    // A sprite X coordinate that puts the sprite's left edge on the first
    // pixel of cycle 30, and a Y coordinate that puts its top line on
    // raster line 100.
    private const int SpriteX = 128;
    private const int SpriteY = 99;
    private const int Left = SpriteX + 8;

    // A raster line a few lines into the sprite.
    private const int Line = 105;

    // A sprite pixel that's already being drawn at pixel 6 of the cycle
    // is the first to be stretched. The six before it took one pixel
    // each, and the eighteen from there on take two.
    [Fact]
    public void HorizontalStretchStartsSixPixelsIntoTheCycle()
    {
        var (vic, memory) = Create();
        ShowSolid(vic, memory);

        RunTo(vic, Line, cycle: 30);
        vic.Write(0xD01D, 0x01);
        DrawFrame(vic);

        var width = 6 + (18 * 2);
        Assert.Equal(SpriteColor, Pixel(vic, Left + width - 1, Y(Line)));
        Assert.Equal(Background, Pixel(vic, Left + width, Y(Line)));
    }

    [Fact]
    public void PriorityChangeLandsSixPixelsIntoTheCycle()
    {
        var (vic, memory) = Create();
        ShowSolid(vic, memory);
        Array.Fill(memory.Video, SolidCharacter, Screen + (6 * 40), 40);

        RunTo(vic, Line, cycle: 30);
        vic.Write(0xD01B, 0x01);
        DrawFrame(vic);

        Assert.Equal(SpriteColor, Pixel(vic, Left + 5, Y(Line)));
        Assert.Equal(TextColor, Pixel(vic, Left + 6, Y(Line)));
    }

    // A solid sprite is all "11" pairs once it's multicolor, which is the
    // second shared color. The switch lands on the last pixel of the
    // cycle, and that pixel counts as the back half of a pair that was
    // never read, so it stays as it was.
    [Fact]
    public void MulticolorChangeLandsOnTheLastPixelOfTheCycle()
    {
        var (vic, memory) = Create();
        ShowSolid(vic, memory);

        RunTo(vic, Line, cycle: 30);
        vic.Write(0xD01C, 0x01);
        DrawFrame(vic);

        Assert.Equal(SpriteColor, Pixel(vic, Left + 6, Y(Line)));
        Assert.Equal(SpriteColor, Pixel(vic, Left + 7, Y(Line)));
        Assert.Equal(SharedColor2, Pixel(vic, Left + 8, Y(Line)));
    }

    // The chip decides to fetch a sprite in cycle 55 or 56 and to draw it
    // in cycle 58. Switch the sprite off in between and it still costs
    // the CPU its cycles, but never shows.
    [Fact]
    public void SpriteSwitchedOffBeforeCycle58IsFetchedButNeverDrawn()
    {
        var (vic, memory) = Create();
        ShowSolid(vic, memory);

        RunTo(vic, SpriteY, cycle: 57);
        vic.Write(0xD015, 0x00);
        RunTo(vic, SpriteY, cycle: 58);
        Assert.False(vic.BusAvailable);
        DrawFrame(vic);

        Assert.Equal(0, Count(vic, SpriteColor));
    }

    // Switched on in cycle 55, a sprite is noticed in cycle 56, which
    // gives the CPU one cycle less than the three it needs to get off the
    // bus. The first byte of the first line is read too soon and comes
    // back as $FF. Everything after that is read properly.
    [Fact]
    public void SpriteSwitchedOnAtTheLastMomentReadsItsFirstByteAsAllOnes()
    {
        var (vic, memory) = Create();
        Place(vic, memory);

        RunTo(vic, SpriteY, cycle: 55);
        vic.Write(0xD015, 0x01);
        DrawFrame(vic);

        Assert.Equal(8, Count(vic, SpriteColor));
        Assert.Equal(SpriteColor, Pixel(vic, Left, Y(SpriteY + 1)));
        Assert.Equal(SpriteColor, Pixel(vic, Left + 7, Y(SpriteY + 1)));
    }

    // Every sprite's two cycles load its line of data whether the sprite
    // is active or not. An inactive one gets $FF, then the byte at the
    // top of the chip's window, then $FF. Nobody sees that, except when a
    // sprite far enough to the right starts on the same line it was
    // switched on, before its first real fetch. Sprite 3's cycles are the
    // first two of the line.
    [Fact]
    public void SpriteStartedOnItsOwnLineShowsWhatWasOnTheBus()
    {
        var (vic, memory) = Create();
        Place(vic, memory, sprite: 3, x: 0x164, y: 100);
        vic.Write(0xD015, 0x08);
        OpenRightBorder(vic, line: 100);
        DrawFrame(vic);

        var left = 0x164 + 8;
        Assert.Equal(SpriteColor, Pixel(vic, left, Y(100)));
        Assert.Equal(SpriteColor, Pixel(vic, left + 7, Y(100)));
        Assert.Equal(Background, Pixel(vic, left + 8, Y(100)));
        Assert.Equal(Background, Pixel(vic, left + 15, Y(100)));
        Assert.Equal(SpriteColor, Pixel(vic, left + 16, Y(100)));
    }

    // The $FF is only what the chip's data pins float to. If the CPU is
    // talking to one of the chip's own registers in that cycle, the chip
    // sees that byte.
    [Fact]
    public void RegisterWriteInAnIdleSpriteCycleBecomesItsData()
    {
        var (vic, memory) = Create();
        Place(vic, memory, sprite: 3, x: 0x164, y: 100);
        vic.Write(0xD015, 0x08);

        RunTo(vic, 100, cycle: 1);
        vic.Write(0xD02E, 0x0F);
        OpenRightBorder(vic, line: 100);
        DrawFrame(vic);

        var left = 0x164 + 8;
        Assert.Equal(Background, Pixel(vic, left, Y(100)));
        Assert.Equal(Background, Pixel(vic, left + 3, Y(100)));
        Assert.Equal(SpriteColor, Pixel(vic, left + 4, Y(100)));
        Assert.Equal(SpriteColor, Pixel(vic, left + 7, Y(100)));
    }

    // "Sprite crunch." A vertically stretched sprite that has the
    // stretch switched off in cycle 15 catches the chip adding up where
    // its next line of data starts, and the sum comes out as a mix of
    // two numbers. From the start of the shape the positions go 0, 1,
    // 5, 5, 5: the sprite ends up showing bytes 5 to 7 on every line.
    [Fact]
    public void SwitchingOffVerticalStretchInCycle15ScramblesTheDataPosition()
    {
        var (vic, memory) = Create();
        Place(vic, memory);
        memory.Video[ShapeAddress + 5] = 0xFF;
        vic.Write(0xD017, 0x01);
        vic.Write(0xD015, 0x01);

        for (var line = SpriteY + 1; line <= SpriteY + 5; line++)
        {
            RunTo(vic, line, cycle: 15);
            vic.Write(0xD017, 0x00);
            RunTo(vic, line, cycle: 21);
            vic.Write(0xD017, 0x01);
        }

        DrawFrame(vic);

        // Byte 5 would normally be the right-hand third of the shape's
        // second line. Here it's the left-hand third, line after line.
        Assert.Equal(Background, Pixel(vic, Left, Y(SpriteY + 2)));
        Assert.Equal(SpriteColor, Pixel(vic, Left, Y(SpriteY + 3)));
        Assert.Equal(SpriteColor, Pixel(vic, Left, Y(SpriteY + 5)));
        Assert.Equal(Background, Pixel(vic, Left + 16, Y(SpriteY + 3)));
    }

    // A stretched sprite repeats a line when the chip finds the stretch
    // bit set late in the line. It reads the bit late enough that a
    // write in cycle 55 counts. Clearing the bit earlier on each line
    // and setting it again in cycle 55 makes the sprite repeat its first
    // line for as long as that's kept up.
    [Fact]
    public void VerticalStretchSetInCycle55StillCountsForThatLine()
    {
        var (vic, memory) = Create();
        Place(vic, memory);
        memory.Video[ShapeAddress] = 0xFF;
        vic.Write(0xD017, 0x01);
        vic.Write(0xD015, 0x01);

        for (var line = SpriteY + 1; line <= SpriteY + 6; line++)
        {
            RunTo(vic, line, cycle: 44);
            vic.Write(0xD017, 0x00);
            RunTo(vic, line, cycle: 55);
            vic.Write(0xD017, 0x01);
        }

        DrawFrame(vic);

        Assert.Equal(SpriteColor, Pixel(vic, Left, Y(SpriteY + 1)));
        Assert.Equal(SpriteColor, Pixel(vic, Left, Y(SpriteY + 6)));
    }

    // A chip set up for an empty 40 by 25 text screen, with one made-up
    // solid character, and a frame already drawn.
    private static (VicII Vic, FakeVicMemory Memory) Create()
    {
        var memory = new FakeVicMemory();
        Array.Fill(memory.Video, (byte)0xFF, Characters + (SolidCharacter * 8), 8);
        Array.Fill(memory.Color, TextColor);

        var vic = new VicII(memory);
        vic.Write(0xD011, 0x1B);
        vic.Write(0xD016, 0x08);
        vic.Write(0xD018, 0x14);
        vic.Write(0xD020, 14);
        vic.Write(0xD021, Background);
        vic.Write(0xD025, SharedColor1);
        vic.Write(0xD026, SharedColor2);
        DrawFrame(vic);
        return (vic, memory);
    }

    // Gives a sprite its position, color and (empty) shape without
    // switching it on.
    private static void Place(VicII vic, FakeVicMemory memory, int sprite = 0, int x = SpriteX, int y = SpriteY)
    {
        vic.Write((ushort)(0xD000 + (sprite * 2)), (byte)x);
        vic.Write((ushort)(0xD001 + (sprite * 2)), (byte)y);
        vic.Write(0xD010, (byte)((x >> 8) << sprite));
        vic.Write((ushort)(0xD027 + sprite), SpriteColor);
        memory.Video[Pointers + sprite] = Shape;
    }

    // Sprite 0, every pixel lit, switched on.
    private static void ShowSolid(VicII vic, FakeVicMemory memory)
    {
        Place(vic, memory);
        Array.Fill(memory.Video, (byte)0xFF, ShapeAddress, 63);
        vic.Write(0xD015, 0x01);
    }

    // That far right is border, which covers sprites. Dropping to 38
    // columns just before the border is due keeps it from starting.
    private static void OpenRightBorder(VicII vic, int line)
    {
        RunTo(vic, line, cycle: 56);
        vic.Write(0xD016, 0x00);
        RunTo(vic, line, cycle: 60);
        vic.Write(0xD016, 0x08);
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

    // Raster line 51 is the top line of the display window.
    private static int Y(int line) => VicII.DisplayTop + line - 51;

    private static byte Pixel(VicII vic, int x, int y) => vic.Frame[(y * VicII.FrameWidth) + x];

    private static int Count(VicII vic, byte color)
    {
        var count = 0;
        foreach (var pixel in vic.Frame)
        {
            if (pixel == color)
            {
                count++;
            }
        }

        return count;
    }
}
