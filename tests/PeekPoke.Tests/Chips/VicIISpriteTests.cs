using PeekPoke.Chips;

namespace PeekPoke.Tests.Chips;

/// <summary>
/// Checks the sprites: where they're drawn, their stretching and color
/// options, what goes in front of what, collisions, and the cycles they
/// cost the CPU.
/// </summary>
public sealed class VicIISpriteTests
{
    private const byte Border = 14;
    private const byte Background = 6;
    private const byte TextColor = 1;

    private const int Screen = 0x0400;
    private const int Characters = 0x1000;
    private const int Pointers = Screen + 0x3F8;

    // Sprite shapes live in 64-byte blocks, and a pointer is a block number.
    private const byte FirstShape = 0x80;

    // The sprite coordinates that put a sprite's top-left corner exactly on
    // the top-left corner of the display window.
    private const int WindowX = 24;
    private const int WindowY = 50;

    private const byte SolidCharacter = 2;

    // The raster line that the top row of the frame buffer shows.
    // The display window's first line is raster line 51.
    private const int FirstFrameLine = 51 - VicII.DisplayTop;

    [Fact]
    public void SpriteIsTwentyFourPixelsWideAndTwentyOneTall()
    {
        var (vic, memory) = Create();
        ShowSolid(vic, memory, sprite: 0, WindowX, WindowY, color: 7);

        DrawFrames(vic);

        Assert.Equal(new Box(VicII.DisplayLeft, VicII.DisplayTop, 24, 21), BoundsOf(vic, 7));
        Assert.Equal(24 * 21, Count(vic, 7));
    }

    [Fact]
    public void SpriteIsDrawnPixelForPixel()
    {
        var (vic, memory) = Create();
        Show(vic, sprite: 0, WindowX, WindowY, color: 7);
        memory.Video[Pointers] = FirstShape;

        // A different pattern on each of three lines, so that a line drawn
        // in the wrong place or a byte in the wrong order shows up.
        memory.Video[Address(FirstShape)] = 0x80;
        memory.Video[Address(FirstShape) + 5] = 0x01;
        memory.Video[Address(FirstShape) + (20 * 3) + 1] = 0x18;

        DrawFrames(vic);

        Assert.Equal(4, Count(vic, 7));
        Assert.Equal(7, Pixel(vic, VicII.DisplayLeft, VicII.DisplayTop));
        Assert.Equal(7, Pixel(vic, VicII.DisplayLeft + 23, VicII.DisplayTop + 1));
        Assert.Equal(7, Pixel(vic, VicII.DisplayLeft + 11, VicII.DisplayTop + 20));
        Assert.Equal(7, Pixel(vic, VicII.DisplayLeft + 12, VicII.DisplayTop + 20));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void EachSpriteHasItsOwnPositionShapeAndColor(int sprite)
    {
        var (vic, memory) = Create();
        var x = 40 + (sprite * 30);
        var y = 60 + (sprite * 23);

        // Any colors will do, as long as they aren't on the screen already.
        byte[] colors = [2, 3, 4, 5, 7, 8, 9, 10];
        ShowSolid(vic, memory, sprite, x, y, colors[sprite]);

        DrawFrames(vic);

        var expected = new Box(VicII.DisplayLeft + x - WindowX, VicII.DisplayTop + y - WindowY, 24, 21);
        Assert.Equal(expected, BoundsOf(vic, colors[sprite]));
        Assert.Equal(24 * 21, Count(vic, colors[sprite]));
    }

    // X coordinates run past 255, so each sprite has a ninth bit, and all
    // eight of those share one register.
    [Fact]
    public void NinthBitOfTheXCoordinateReachesTheRightSideOfTheScreen()
    {
        var (vic, memory) = Create();
        ShowSolid(vic, memory, sprite: 2, x: 300, WindowY, color: 7);

        DrawFrames(vic);

        Assert.Equal(new Box(VicII.DisplayLeft + 300 - WindowX, VicII.DisplayTop, 24, 21), BoundsOf(vic, 7));
    }

    [Fact]
    public void SpriteThatIsNotSwitchedOnIsNotDrawn()
    {
        var (vic, memory) = Create();
        ShowSolid(vic, memory, sprite: 0, WindowX, WindowY, color: 7);
        vic.Write(0xD015, 0x00);

        DrawFrames(vic);

        Assert.Equal(0, Count(vic, 7));
    }

    [Fact]
    public void StretchedSidewaysEveryPixelIsTwoWide()
    {
        var (vic, memory) = Create();
        Show(vic, sprite: 0, WindowX, WindowY, color: 7);
        memory.Video[Pointers] = FirstShape;
        memory.Video[Address(FirstShape)] = 0b1010_0000;
        memory.Video[Address(FirstShape) + 2] = 0x01;
        vic.Write(0xD01D, 0x01);

        DrawFrames(vic);

        byte b = Background;
        Assert.Equal([7, 7, b, b, 7, 7, b, b], Row(vic, VicII.DisplayLeft, VicII.DisplayTop, 8));
        Assert.Equal([b, 7, 7, b], Row(vic, VicII.DisplayLeft + 45, VicII.DisplayTop, 4));
    }

    [Fact]
    public void StretchedVerticallyEveryLineIsShownTwice()
    {
        var (vic, memory) = Create();
        Show(vic, sprite: 0, WindowX, WindowY, color: 7);
        memory.Video[Pointers] = FirstShape;
        memory.Video[Address(FirstShape)] = 0x80;
        memory.Video[Address(FirstShape) + 3] = 0x40;
        memory.Video[Address(FirstShape) + (20 * 3)] = 0x20;
        vic.Write(0xD017, 0x01);

        DrawFrames(vic);

        Assert.Equal(6, Count(vic, 7));
        Assert.Equal(7, Pixel(vic, VicII.DisplayLeft, VicII.DisplayTop));
        Assert.Equal(7, Pixel(vic, VicII.DisplayLeft, VicII.DisplayTop + 1));
        Assert.Equal(7, Pixel(vic, VicII.DisplayLeft + 1, VicII.DisplayTop + 2));
        Assert.Equal(7, Pixel(vic, VicII.DisplayLeft + 1, VicII.DisplayTop + 3));
        Assert.Equal(7, Pixel(vic, VicII.DisplayLeft + 2, VicII.DisplayTop + 40));
        Assert.Equal(7, Pixel(vic, VicII.DisplayLeft + 2, VicII.DisplayTop + 41));
    }

    [Fact]
    public void MulticolorSpriteDrawsDoubleWidePixelsInThreeColorsAndClear()
    {
        var (vic, memory) = Create();
        Show(vic, sprite: 0, WindowX, WindowY, color: 7);
        memory.Video[Pointers] = FirstShape;
        memory.Video[Address(FirstShape)] = 0b00_01_10_11;
        vic.Write(0xD01C, 0x01);
        vic.Write(0xD025, 3);
        vic.Write(0xD026, 4);

        DrawFrames(vic);

        Assert.Equal(
            [Background, Background, 3, 3, 7, 7, 4, 4],
            Row(vic, VicII.DisplayLeft, VicII.DisplayTop, 8));
    }

    [Fact]
    public void ShapeCanBeSwappedByChangingThePointer()
    {
        var (vic, memory) = Create();
        ShowSolid(vic, memory, sprite: 0, WindowX, WindowY, color: 7);
        memory.Video[Pointers] = FirstShape + 1;
        memory.Video[Address(FirstShape + 1)] = 0x01;

        DrawFrames(vic);

        Assert.Equal(1, Count(vic, 7));
        Assert.Equal(7, Pixel(vic, VicII.DisplayLeft + 7, VicII.DisplayTop));
    }

    // The pointers sit at the end of screen memory, wherever that is.
    [Fact]
    public void PointersMoveWithScreenMemory()
    {
        var (vic, memory) = Create();
        Show(vic, sprite: 0, WindowX, WindowY, color: 7);
        vic.Write(0xD018, 0x24);
        memory.Video[0x0800 + 0x3F8] = FirstShape;
        Array.Fill(memory.Video, (byte)0xFF, Address(FirstShape), 63);

        DrawFrames(vic);

        Assert.Equal(24 * 21, Count(vic, 7));
    }

    [Fact]
    public void LowerNumberedSpriteGoesInFront()
    {
        var (vic, memory) = Create();
        ShowSolid(vic, memory, sprite: 3, WindowX, WindowY, color: 7);
        ShowSolid(vic, memory, sprite: 1, WindowX + 12, WindowY, color: 8);

        DrawFrames(vic);

        Assert.Equal(7, Pixel(vic, VicII.DisplayLeft + 11, VicII.DisplayTop));
        Assert.Equal(8, Pixel(vic, VicII.DisplayLeft + 12, VicII.DisplayTop));
        Assert.Equal(8, Pixel(vic, VicII.DisplayLeft + 35, VicII.DisplayTop));
    }

    [Fact]
    public void SpriteNormallyCoversTheTextUnderIt()
    {
        var (vic, memory) = Create();
        memory.Video[Screen] = SolidCharacter;
        ShowSolid(vic, memory, sprite: 0, WindowX, WindowY, color: 7);

        DrawFrames(vic);

        Assert.Equal(7, Pixel(vic, VicII.DisplayLeft, VicII.DisplayTop));
    }

    [Fact]
    public void SpriteSentBehindShowsOverTheBackgroundButNotOverText()
    {
        var (vic, memory) = Create();
        memory.Video[Screen] = SolidCharacter;
        ShowSolid(vic, memory, sprite: 0, WindowX, WindowY, color: 7);
        vic.Write(0xD01B, 0x01);

        DrawFrames(vic);

        Assert.Equal(TextColor, Pixel(vic, VicII.DisplayLeft, VicII.DisplayTop));
        Assert.Equal(TextColor, Pixel(vic, VicII.DisplayLeft + 7, VicII.DisplayTop + 7));
        Assert.Equal(7, Pixel(vic, VicII.DisplayLeft + 8, VicII.DisplayTop));
        Assert.Equal(7, Pixel(vic, VicII.DisplayLeft, VicII.DisplayTop + 8));
    }

    // The sprites settle among themselves who is on top before the text
    // gets a say. So a sprite behind the text, if it outranks another
    // sprite, hides that one even where the text then hides it in turn.
    [Fact]
    public void SpriteBehindTextStillHidesALowerRankedSpriteThatIsInFront()
    {
        var (vic, memory) = Create();
        memory.Video[Screen] = SolidCharacter;
        ShowSolid(vic, memory, sprite: 0, WindowX, WindowY, color: 7);
        ShowSolid(vic, memory, sprite: 1, WindowX, WindowY, color: 8);
        vic.Write(0xD01B, 0x01);

        DrawFrames(vic);

        Assert.Equal(TextColor, Pixel(vic, VicII.DisplayLeft, VicII.DisplayTop));
        Assert.Equal(0, Count(vic, 8));
    }

    [Fact]
    public void BorderCoversSprites()
    {
        var (vic, memory) = Create();
        ShowSolid(vic, memory, sprite: 0, WindowX - 10, WindowY - 5, color: 7);

        DrawFrames(vic);

        Assert.Equal(new Box(VicII.DisplayLeft, VicII.DisplayTop, 14, 16), BoundsOf(vic, 7));
    }

    [Fact]
    public void OverlappingSpritesAreReportedAsACollision()
    {
        var (vic, memory) = Create();
        ShowSolid(vic, memory, sprite: 1, 100, 100, color: 7);
        ShowSolid(vic, memory, sprite: 4, 110, 110, color: 8);
        ShowSolid(vic, memory, sprite: 6, 200, 100, color: 9);

        DrawFrames(vic);

        Assert.Equal(0b0001_0010, vic.Read(0xD01E));
    }

    [Fact]
    public void SpritesThatOnlyTouchAtClearPixelsDoNotCollide()
    {
        var (vic, memory) = Create();
        Show(vic, sprite: 0, 100, 100, color: 7);
        Show(vic, sprite: 1, 100, 100, color: 8);
        memory.Video[Pointers] = FirstShape;
        memory.Video[Pointers + 1] = FirstShape + 1;
        memory.Video[Address(FirstShape)] = 0xAA;
        memory.Video[Address(FirstShape + 1)] = 0x55;

        DrawFrames(vic);

        Assert.Equal(0, vic.Read(0xD01E));
    }

    [Fact]
    public void ReadingACollisionRegisterEmptiesIt()
    {
        var (vic, memory) = Create();
        memory.Video[Screen] = SolidCharacter;
        ShowSolid(vic, memory, sprite: 0, WindowX, WindowY, color: 7);
        ShowSolid(vic, memory, sprite: 1, WindowX, WindowY, color: 8);
        DrawFrames(vic);

        // Stop where the beam is well clear of the sprites, so nothing new
        // arrives between the two reads.
        Assert.Equal(0x03, vic.Read(0xD01E));
        Assert.Equal(0x00, vic.Read(0xD01E));
        Assert.Equal(0x03, vic.Read(0xD01F));
        Assert.Equal(0x00, vic.Read(0xD01F));
    }

    [Fact]
    public void SpriteOverTextIsReportedAsACollisionWithThePicture()
    {
        var (vic, memory) = Create();
        memory.Video[Screen + 41] = SolidCharacter;
        ShowSolid(vic, memory, sprite: 5, WindowX, WindowY, color: 7);
        ShowSolid(vic, memory, sprite: 6, 200, 200, color: 8);

        DrawFrames(vic);

        Assert.Equal(0b0010_0000, vic.Read(0xD01F));
        Assert.Equal(0, vic.Read(0xD01E));
    }

    [Fact]
    public void SpriteOverNothingButBackgroundDoesNotCollide()
    {
        var (vic, memory) = Create();
        ShowSolid(vic, memory, sprite: 0, WindowX, WindowY, color: 7);

        DrawFrames(vic);

        Assert.Equal(0, vic.Read(0xD01F));
    }

    // In the double-wide modes, two of the four colors count as picture
    // and the other two as background.
    [Theory]
    [InlineData(0b00_00_00_00, false)]
    [InlineData(0b01_01_01_01, false)]
    [InlineData(0b10_10_10_10, true)]
    [InlineData(0b11_11_11_11, true)]
    public void OnlyTwoOfTheFourMulticolorPairsCountAsPicture(byte shape, bool collides)
    {
        var (vic, memory) = Create();
        vic.Write(0xD016, 0x18);
        memory.Video[Characters + (5 * 8)] = shape;
        memory.Video[Screen] = 5;
        memory.Color[0] = 0x08 | 3;
        ShowSolid(vic, memory, sprite: 0, WindowX, WindowY, color: 7);

        DrawFrames(vic);

        Assert.Equal(collides ? 0x01 : 0x00, vic.Read(0xD01F));
    }

    [Theory]
    [InlineData(0xD01E, 0x04)]
    [InlineData(0xD01F, 0x02)]
    public void CollisionRaisesItsInterruptWhenEnabled(ushort register, byte source)
    {
        var (vic, memory) = Create();
        memory.Video[Screen] = SolidCharacter;
        ShowSolid(vic, memory, sprite: 0, WindowX, WindowY, color: 7);
        ShowSolid(vic, memory, sprite: 1, WindowX, WindowY, color: 8);
        vic.Write(0xD01A, source);

        Assert.False(vic.IrqLine);
        DrawFrames(vic);

        Assert.True(vic.IrqLine);
        Assert.Equal(source, vic.Read(0xD019) & source);

        // Acknowledge it, and it doesn't come back until the register has
        // been read: only the first collision since then counts.
        vic.Write(0xD019, source);
        DrawFrames(vic);
        Assert.False(vic.IrqLine);

        vic.Read(register);
        DrawFrames(vic);
        Assert.True(vic.IrqLine);
    }

    // Sprite 0's two cycles are 58 and 59, and the bus is taken three
    // cycles ahead of that.
    [Fact]
    public void OneSpriteHoldsTheBusForFiveCyclesOfEachOfItsLines()
    {
        var (vic, memory) = Create(displayOn: false);
        ShowSolid(vic, memory, sprite: 0, WindowX, y: 100, color: 7);
        DrawFrames(vic);

        Assert.Equal([], CyclesHeld(vic, line: 99));
        Assert.Equal([55, 56, 57, 58, 59], CyclesHeld(vic, line: 100));
        Assert.Equal([55, 56, 57, 58, 59], CyclesHeld(vic, line: 120));
        Assert.Equal([], CyclesHeld(vic, line: 121));
    }

    // Sprites 3 and up have their cycles at the start of the following
    // line, so their notice runs around the end of this one.
    [Fact]
    public void SpriteThreeHoldsTheBusAcrossTheEndOfTheLine()
    {
        var (vic, memory) = Create(displayOn: false);
        ShowSolid(vic, memory, sprite: 3, WindowX, y: 100, color: 7);
        DrawFrames(vic);

        Assert.Equal([61, 62, 63], CyclesHeld(vic, line: 100));
        Assert.Equal([1, 2, 61, 62, 63], CyclesHeld(vic, line: 101));
        Assert.Equal([1, 2], CyclesHeld(vic, line: 121));
    }

    [Fact]
    public void AllEightSpritesHoldTheBusForNineteenCyclesALine()
    {
        var (vic, memory) = Create(displayOn: false);
        for (var sprite = 0; sprite < 8; sprite++)
        {
            ShowSolid(vic, memory, sprite, WindowX + (sprite * 30), y: 100, color: 7);
        }

        DrawFrames(vic);

        var expected = Enumerable.Range(1, 10).Concat(Enumerable.Range(55, 9));
        Assert.Equal(expected, CyclesHeld(vic, line: 110));
    }

    [Fact]
    public void StretchedVerticallyASpriteHoldsTheBusForTwiceAsManyLines()
    {
        var (vic, memory) = Create(displayOn: false);
        ShowSolid(vic, memory, sprite: 0, WindowX, y: 100, color: 7);
        vic.Write(0xD017, 0x01);
        DrawFrames(vic);

        Assert.Equal([55, 56, 57, 58, 59], CyclesHeld(vic, line: 141));
        Assert.Equal([], CyclesHeld(vic, line: 142));
    }

    // The CPU gets its turn at the bus before the pixels that share its
    // cycle are drawn, so a collision among those pixels isn't there for
    // it to read until the cycle after.
    [Theory]
    [InlineData(25, 0x00)]
    [InlineData(26, 0x03)]
    public void CollisionCanBeReadTheCycleAfterItsPixelsNotTheSameCycle(int cycleOfTheRead, byte collisions)
    {
        var (vic, memory) = Create();

        // X of 88 is the first pixel of cycle 25.
        ShowSolid(vic, memory, sprite: 0, x: 88, y: 100, color: 7);
        ShowSolid(vic, memory, sprite: 1, x: 88, y: 100, color: 8);
        DrawFrames(vic);
        RunTo(vic, line: 50, cycle: 1);
        vic.Read(0xD01E);

        RunTo(vic, line: 101, cycle: cycleOfTheRead);

        Assert.Equal(collisions, vic.Read(0xD01E));
    }

    // Emptying a collision register isn't instant. A collision in the
    // dozen pixels after the read is lost: it isn't in what was read, and
    // it isn't there afterwards either. Cycle 23 starts at X of 72.
    [Theory]
    [InlineData(71, 0x03, 0x00)]
    [InlineData(72, 0x00, 0x00)]
    [InlineData(83, 0x00, 0x00)]
    [InlineData(84, 0x00, 0x03)]
    public void CollisionsJustAfterARegisterIsReadAreLost(int x, byte readAtTheTime, byte readLater)
    {
        var (vic, memory) = Create();
        ShowOnePixel(vic, memory, sprite: 0, pixel: 0, x, y: 100);
        ShowOnePixel(vic, memory, sprite: 1, pixel: 0, x, y: 100);
        DrawFrames(vic);
        RunTo(vic, line: 110, cycle: 1);
        vic.Read(0xD01E);

        RunTo(vic, line: 110, cycle: 23);
        Assert.Equal(readAtTheTime, vic.Read(0xD01E));

        RunTo(vic, line: 110, cycle: 50);
        Assert.Equal(readLater, vic.Read(0xD01E));
    }

    // Cycle 39 draws X of 200 to 207. A new X coordinate written during
    // cycle 38 is in time to stop a sprite starting at 200. Written during
    // cycle 39 it's too late, and the sprite is drawn where it was.
    [Theory]
    [InlineData(38, 250)]
    [InlineData(39, 200)]
    public void NewXCoordinateTakesACycleToCount(int cycleOfTheWrite, int whereTheSpriteIsDrawn)
    {
        var (vic, memory) = Create();
        ShowSolid(vic, memory, sprite: 0, x: 200, y: 100, color: 7);
        DrawFrames(vic);

        RunTo(vic, line: 110, cycle: cycleOfTheWrite);
        vic.Write(0xD000, 250);
        RunTo(vic, line: 111, cycle: 1);

        var row = Row(vic, 0, 110 - FirstFrameLine, VicII.FrameWidth);
        Assert.Equal(VicII.DisplayLeft + whereTheSpriteIsDrawn - WindowX, Array.IndexOf(row, (byte)7));
    }

    // While the chip is fetching a sprite's data, that sprite stands
    // still: whatever pixel it was showing stays on screen. Sprite 0's
    // data is fetched at the right-hand edge, where X is 355.
    //
    // Here sprite 0 has only its 23rd pixel lit and sprite 1 only its
    // 24th, so they never overlap. But put them where the 23rd pixel is
    // the one sprite 0 freezes on, and it's still there when sprite 1's
    // 24th arrives.
    [Theory]
    [InlineData(331, 0x00)]
    [InlineData(332, 0x03)]
    [InlineData(333, 0x00)]
    public void SpriteFreezesOnItsCurrentPixelWhileItsOwnDataIsFetched(int x, byte collisions)
    {
        var (vic, memory) = Create();
        ShowOnePixel(vic, memory, sprite: 0, pixel: 22, x, y: 100);
        ShowOnePixel(vic, memory, sprite: 1, pixel: 23, x, y: 100);
        DrawFrames(vic);
        vic.Read(0xD01E);

        DrawFrames(vic);

        Assert.Equal(collisions, vic.Read(0xD01E));
    }

    // Out past the right-hand edge, a sprite's position decides which side
    // of its own data fetch it falls on. Before the fetch it shows the
    // line it was given a raster line ago, as usual. After the fetch it
    // shows the new line straight away, one raster line early. In between
    // it shows nothing.
    //
    // Two sprites with one lit pixel each, on their last line only, lined
    // up to collide. They do, as long as both are on the same side. The
    // numbers are what a real 6569 was measured to do.
    [Theory]
    [InlineData(0, 1, 354, true)]
    [InlineData(0, 1, 355, false)]
    [InlineData(0, 1, 382, false)]
    [InlineData(0, 1, 383, true)]
    [InlineData(1, 2, 355, true)]
    [InlineData(1, 2, 356, false)]
    [InlineData(1, 2, 398, false)]
    [InlineData(1, 2, 399, true)]
    [InlineData(6, 7, 355, true)]
    [InlineData(6, 7, 478, false)]
    [InlineData(6, 7, 479, true)]
    public void SpritesAtTheRightEdgeDropOutAroundTheirOwnDataFetch(int first, int second, int x, bool collide)
    {
        var (vic, memory) = Create();
        Show(vic, first, x - 1, y: 128, color: 7);
        Show(vic, second, x, y: 128, color: 8);
        memory.Video[Pointers + first] = FirstShape;
        memory.Video[Pointers + second] = FirstShape + 1;
        memory.Video[Address(FirstShape) + 60] = 0x40;
        memory.Video[Address(FirstShape + 1) + 60] = 0x80;
        DrawFrames(vic);
        RunTo(vic, line: 144, cycle: 1);
        vic.Read(0xD01E);

        RunTo(vic, line: 160, cycle: 1);

        var expected = collide ? (1 << first) | (1 << second) : 0;
        Assert.Equal(expected, vic.Read(0xD01E));
    }

    // A chip set up for an empty 40 by 25 text screen, with one made-up
    // solid character for sprites to run into.
    private static (VicII Vic, FakeVicMemory Memory) Create(bool displayOn = true)
    {
        var memory = new FakeVicMemory();
        Array.Fill(memory.Video, (byte)0xFF, Characters + (SolidCharacter * 8), 8);
        Array.Fill(memory.Color, TextColor);

        var vic = new VicII(memory);
        vic.Write(0xD011, (byte)(displayOn ? 0x1B : 0x0B));
        vic.Write(0xD016, 0x08);
        vic.Write(0xD018, 0x14);
        vic.Write(0xD020, Border);
        vic.Write(0xD021, Background);
        return (vic, memory);
    }

    private static int Address(int shape) => shape * 64;

    private static void Show(VicII vic, int sprite, int x, int y, byte color)
    {
        vic.Write((ushort)(0xD000 + (sprite * 2)), (byte)x);
        vic.Write((ushort)(0xD001 + (sprite * 2)), (byte)y);
        var highBits = vic.Read(0xD010) & ~(1 << sprite);
        vic.Write(0xD010, (byte)(highBits | ((x >> 8) << sprite)));
        vic.Write(0xD015, (byte)(vic.Read(0xD015) | (1 << sprite)));
        vic.Write((ushort)(0xD027 + sprite), color);
    }

    // Gives the sprite a shape block of its own with every pixel lit.
    private static void ShowSolid(VicII vic, FakeVicMemory memory, int sprite, int x, int y, byte color)
    {
        Show(vic, sprite, x, y, color);
        memory.Video[Pointers + sprite] = (byte)(FirstShape + 8 + sprite);
        Array.Fill(memory.Video, (byte)0xFF, Address(FirstShape + 8 + sprite), 63);
    }

    // Gives the sprite a shape block of its own with one pixel lit, the
    // same one on every line.
    private static void ShowOnePixel(VicII vic, FakeVicMemory memory, int sprite, int pixel, int x, int y)
    {
        Show(vic, sprite, x, y, color: (byte)(7 + sprite));
        memory.Video[Pointers + sprite] = (byte)(FirstShape + 8 + sprite);
        for (var line = 0; line < 21; line++)
        {
            memory.Video[Address(FirstShape + 8 + sprite) + (line * 3) + (pixel / 8)] = (byte)(0x80 >> (pixel % 8));
        }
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

    // Two frames: the first may have been joined partway down, so it's the
    // second that's sure to be whole.
    private static void DrawFrames(VicII vic)
    {
        var frame = vic.FrameCount;
        while (vic.FrameCount < frame + 2)
        {
            vic.Tick();
        }
    }

    // The cycles of a line, numbered from 1, on which the chip is holding
    // the bus.
    private static List<int> CyclesHeld(VicII vic, int line)
    {
        while (vic.RasterLine != line || vic.RasterCycle != 0)
        {
            vic.Tick();
        }

        var held = new List<int>();
        for (var cycle = 1; cycle <= VicII.CyclesPerLine; cycle++)
        {
            if (!vic.BusAvailable)
            {
                held.Add(cycle);
            }

            vic.Tick();
        }

        return held;
    }

    private static byte Pixel(VicII vic, int x, int y) => vic.Frame[(y * VicII.FrameWidth) + x];

    private static byte[] Row(VicII vic, int x, int y, int length)
    {
        var pixels = new byte[length];
        for (var index = 0; index < length; index++)
        {
            pixels[index] = Pixel(vic, x + index, y);
        }

        return pixels;
    }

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

    // The smallest box that holds every pixel of the given color.
    private static Box BoundsOf(VicII vic, byte color)
    {
        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
        for (var y = 0; y < VicII.FrameHeight; y++)
        {
            for (var x = 0; x < VicII.FrameWidth; x++)
            {
                if (Pixel(vic, x, y) == color)
                {
                    left = Math.Min(left, x);
                    top = Math.Min(top, y);
                    right = Math.Max(right, x);
                    bottom = Math.Max(bottom, y);
                }
            }
        }

        return right < 0 ? default : new Box(left, top, right - left + 1, bottom - top + 1);
    }

    private readonly record struct Box(int Left, int Top, int Width, int Height);
}
