using PeekPoke.Machines.C64;

namespace PeekPoke.Tests.Machines.C64;

// What the CPU and the video chip see with something in the expansion
// port. The expected answers are the machine's published memory map: the
// table of what each combination of the five banking lines brings in.
public sealed class C64MemoryCartridgeTests
{
    private const byte RamFill = 0x55;

    public enum Showing
    {
        Ram,
        Basic,
        Kernal,
        Character,
        Io,
        RomLow,
        RomHigh,
        Nothing,
    }

    // A cartridge that pulls only EXROM low: the 8K kind. Its ROM takes
    // $8000 whenever BASIC would be showing, and otherwise the machine
    // is as it was. The first number is the processor port: bit 0 is
    // LORAM, bit 1 is HIRAM, and bit 2 is CHAREN.
    [Theory]
    [InlineData(0b111, Showing.RomLow, Showing.Basic, Showing.Io, Showing.Kernal)]
    [InlineData(0b110, Showing.Ram, Showing.Ram, Showing.Io, Showing.Kernal)]
    [InlineData(0b101, Showing.Ram, Showing.Ram, Showing.Io, Showing.Ram)]
    [InlineData(0b100, Showing.Ram, Showing.Ram, Showing.Ram, Showing.Ram)]
    [InlineData(0b011, Showing.RomLow, Showing.Basic, Showing.Character, Showing.Kernal)]
    [InlineData(0b010, Showing.Ram, Showing.Ram, Showing.Character, Showing.Kernal)]
    [InlineData(0b001, Showing.Ram, Showing.Ram, Showing.Character, Showing.Ram)]
    [InlineData(0b000, Showing.Ram, Showing.Ram, Showing.Ram, Showing.Ram)]
    public void EightKCartridgeTakesTheSpaceBelowBasic(
        byte lines, Showing at8000, Showing atA000, Showing atD000, Showing atE000)
    {
        var memory = Create(exromLine: false, gameLine: true);

        SetLines(memory, lines);

        Assert.Equal((at8000, atA000, atD000, atE000), WhatShows(memory));
    }

    // A cartridge that pulls both lines low: the 16K kind. Its second
    // half takes BASIC's place and stays for as long as the KERNAL does.
    // There's one surprise in this table, on the second to last row:
    // with a cartridge like this plugged in, LORAM alone no longer
    // brings in the character ROM.
    [Theory]
    [InlineData(0b111, Showing.RomLow, Showing.RomHigh, Showing.Io, Showing.Kernal)]
    [InlineData(0b110, Showing.Ram, Showing.RomHigh, Showing.Io, Showing.Kernal)]
    [InlineData(0b101, Showing.Ram, Showing.Ram, Showing.Io, Showing.Ram)]
    [InlineData(0b100, Showing.Ram, Showing.Ram, Showing.Ram, Showing.Ram)]
    [InlineData(0b011, Showing.RomLow, Showing.RomHigh, Showing.Character, Showing.Kernal)]
    [InlineData(0b010, Showing.Ram, Showing.RomHigh, Showing.Character, Showing.Kernal)]
    [InlineData(0b001, Showing.Ram, Showing.Ram, Showing.Ram, Showing.Ram)]
    [InlineData(0b000, Showing.Ram, Showing.Ram, Showing.Ram, Showing.Ram)]
    public void SixteenKCartridgeTakesBasicsPlaceToo(
        byte lines, Showing at8000, Showing atA000, Showing atD000, Showing atE000)
    {
        var memory = Create(exromLine: false, gameLine: false);

        SetLines(memory, lines);

        Assert.Equal((at8000, atA000, atD000, atE000), WhatShows(memory));
    }

    // A cartridge that pulls only GAME low turns the machine into an
    // Ultimax, and the processor port has no say in it.
    [Theory]
    [InlineData(0b111)]
    [InlineData(0b110)]
    [InlineData(0b101)]
    [InlineData(0b100)]
    [InlineData(0b011)]
    [InlineData(0b010)]
    [InlineData(0b001)]
    [InlineData(0b000)]
    public void UltimaxCartridgeTakesOverWhateverTheProcessorPortSays(byte lines)
    {
        var memory = Create(exromLine: true, gameLine: false);

        SetLines(memory, lines);

        Assert.Equal((Showing.RomLow, Showing.Nothing, Showing.Io, Showing.RomHigh), WhatShows(memory));
    }

    [Fact]
    public void CartridgeThatPullsNeitherLineChangesNothing()
    {
        var memory = Create(exromLine: true, gameLine: true);

        Assert.Equal((Showing.Ram, Showing.Basic, Showing.Io, Showing.Kernal), WhatShows(memory));
    }

    // An Ultimax had 4K of RAM. The rest of the C64's is cut off: a read
    // finds nothing there, and a write doesn't land.
    [Theory]
    [InlineData(0x0002, true)]
    [InlineData(0x0FFF, true)]
    [InlineData(0x1000, false)]
    [InlineData(0x7FFF, false)]
    [InlineData(0xA000, false)]
    [InlineData(0xC000, false)]
    [InlineData(0xCFFF, false)]
    public void UltimaxCartridgeLeavesOnlyTheFirstFourKOfRam(ushort address, bool ram)
    {
        var memory = Create(exromLine: true, gameLine: false);

        memory.Write(address, 0x77);

        Assert.Equal(ram ? 0x77 : RamFill, memory.Ram[address]);
        if (ram)
        {
            Assert.Equal(0x77, memory.Read(address));
        }
    }

    // What a read finds in the cut-off part isn't the RAM that's still
    // physically there. It's whatever was last on the bus.
    [Theory]
    [InlineData(0x1000)]
    [InlineData(0x4000)]
    [InlineData(0xBFFF)]
    [InlineData(0xC800)]
    public void ReadingTheCutOffPartOfAnUltimaxFindsOnlyWhatWasOnTheBus(ushort address)
    {
        var memory = Create(exromLine: true, gameLine: false);

        memory.Write(0x0002, 0x99);

        Assert.Equal(0x99, memory.Read(address));
    }

    // Writing where cartridge ROM is showing lands in the RAM
    // underneath, the same as with the machine's own ROMs.
    [Fact]
    public void WritingWhereCartridgeRomIsShowingGoesToTheRamUnderneath()
    {
        var memory = Create(exromLine: false, gameLine: false);

        memory.Write(0x8000, 0x11);
        memory.Write(0xA000, 0x22);

        Assert.Equal(TestCartridge.RomLowFill, memory.Read(0x8000));
        Assert.Equal(TestCartridge.RomHighFill, memory.Read(0xA000));
        Assert.Equal(0x11, memory.Ram[0x8000]);
        Assert.Equal(0x22, memory.Ram[0xA000]);
    }

    // The one time the machine selects a cartridge for a write is in
    // the Ultimax arrangement, in the two areas where the cartridge is.
    // A cartridge with memory that can be written depends on it.
    [Fact]
    public void UltimaxCartridgeIsHandedWritesToItsTwoAreas()
    {
        var cartridge = new TestCartridge().WithLines(exromLine: true, gameLine: false);
        var memory = Create(cartridge);

        memory.Write(0x8000, 0x11);
        memory.Write(0x9FFF, 0x22);
        memory.Write(0xE000, 0x33);
        memory.Write(0xFFFF, 0x44);
        memory.Write(0x7FFF, 0x55);
        memory.Write(0xA000, 0x66);
        memory.Write(0xCFFF, 0x77);

        Assert.Equal(
            ["write low:0000=11", "write low:1FFF=22", "write high:0000=33", "write high:1FFF=44"],
            cartridge.Touched);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void OtherCartridgesAreNotHandedWrites(bool exromLine, bool gameLine)
    {
        var cartridge = new TestCartridge().WithLines(exromLine, gameLine);
        var memory = Create(cartridge);

        memory.Write(0x8000, 0x11);
        memory.Write(0xA000, 0x22);
        memory.Write(0xE000, 0x33);

        Assert.Empty(cartridge.Touched);
    }

    // The video chip normally never sees a cartridge. The Ultimax case
    // is the exception: the top half of the cartridge's second area
    // shows in the top quarter of the chip's window, and the character
    // ROM is gone.
    [Fact]
    public void VideoChipSeesAnUltimaxCartridgesRomAtTheTopOfItsWindow()
    {
        var memory = Create(exromLine: true, gameLine: false);

        Assert.Equal(0x10, memory.ReadVideo(0x3000));
        Assert.Equal(0x1F, memory.ReadVideo(0x3FFF));
        Assert.Equal(RamFill, memory.ReadVideo(0x2FFF));
        Assert.Equal(RamFill, memory.ReadVideo(0x1000));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void VideoChipSeesNothingOfOtherCartridges(bool exromLine, bool gameLine)
    {
        var memory = Create(exromLine, gameLine);

        Assert.Equal(RamFill, memory.ReadVideo(0x3000));
        Assert.Equal(TestRoms.CharacterFill, memory.ReadVideo(0x1000));
    }

    [Fact]
    public void LastTwoPagesOfTheIoAreaBelongToTheCartridge()
    {
        var cartridge = new TestCartridge { Io1Answer = 0x12, Io2Answer = 0x34 };
        var memory = Create(cartridge);

        memory.Write(0xDE05, 0xAA);
        memory.Write(0xDFFF, 0xBB);
        var first = memory.Read(0xDE00);
        var second = memory.Read(0xDF80);

        Assert.Equal(0x12, first);
        Assert.Equal(0x34, second);
        Assert.Equal(["write 1:05=AA", "write 2:FF=BB", "read 1:00", "read 2:80"], cartridge.Touched);
    }

    // A cartridge with nothing at an address doesn't answer, and the
    // CPU gets whatever was last on the bus.
    [Fact]
    public void IoPageTheCartridgeDoesNotAnswerForReadsAsWhateverWasOnTheBus()
    {
        var memory = Create(new TestCartridge());

        memory.Write(0x0400, 0x5A);

        Assert.Equal(0x5A, memory.Read(0xDE00));
    }

    [Fact]
    public void CartridgeIsNotBotheredWhileTheIoAreaIsSwitchedOut()
    {
        var cartridge = new TestCartridge { Io1Answer = 0x12 };
        var memory = Create(cartridge);
        SetLines(memory, 0b000);

        memory.Write(0xDE00, 0xAA);
        _ = memory.Read(0xDE00);

        Assert.Empty(cartridge.Touched);
        Assert.Equal(0xAA, memory.Ram[0xDE00]);
    }

    [Fact]
    public void ResettingTheMemoryResetsTheCartridge()
    {
        var cartridge = new TestCartridge();
        var memory = Create(cartridge);

        memory.Reset();

        Assert.Equal(1, cartridge.Resets);
    }

    [Fact]
    public void PullingTheCartridgeOutGivesTheMachineItsMemoryBack()
    {
        var memory = Create(exromLine: false, gameLine: false);

        memory.Cartridge = null;

        Assert.Equal((Showing.Ram, Showing.Basic, Showing.Io, Showing.Kernal), WhatShows(memory));
    }

    private static C64Memory Create(bool exromLine, bool gameLine) =>
        Create(new TestCartridge().WithLines(exromLine, gameLine));

    private static C64Memory Create(TestCartridge cartridge)
    {
        var memory = new C64Memory(TestRoms.Create()) { Cartridge = cartridge };
        memory.Ram.Fill(RamFill);
        return memory;
    }

    private static void SetLines(C64Memory memory, byte lines)
    {
        memory.Write(0x0000, 0b111);
        memory.Write(0x0001, lines);
    }

    private static (Showing At8000, Showing AtA000, Showing AtD000, Showing AtE000) WhatShows(C64Memory memory) =>
        (WhatShowsAt(memory, 0x8000), WhatShowsAt(memory, 0xA000), WhatShowsAtD000(memory), WhatShowsAt(memory, 0xE000));

    // Tells the possibilities apart by their fill bytes. An address with
    // nothing behind it is the one that doesn't read as any of them and
    // doesn't take a write either.
    private static Showing WhatShowsAt(C64Memory memory, ushort address)
    {
        memory.Ram[address] = RamFill;
        _ = memory.Read(0x0002);

        switch (memory.Read(address))
        {
            case TestCartridge.RomLowFill:
                return Showing.RomLow;

            case TestCartridge.RomHighFill:
                return Showing.RomHigh;

            case TestRoms.BasicFill:
                return Showing.Basic;

            case TestRoms.KernalFill:
                return Showing.Kernal;
        }

        memory.Write(address, 0x77);
        var landed = memory.Ram[address] == 0x77;
        memory.Ram[address] = RamFill;
        return landed ? Showing.Ram : Showing.Nothing;
    }

    // Color RAM is the tell for I/O: a write to it never reaches the
    // RAM below.
    private static Showing WhatShowsAtD000(C64Memory memory)
    {
        if (memory.Read(0xD000) == TestRoms.CharacterFill)
        {
            return Showing.Character;
        }

        memory.Ram[0xD800] = RamFill;
        memory.Write(0xD800, 0x09);
        var reachedRam = memory.Ram[0xD800] == 0x09;
        memory.Ram[0xD800] = RamFill;

        return reachedRam ? Showing.Ram : Showing.Io;
    }
}
