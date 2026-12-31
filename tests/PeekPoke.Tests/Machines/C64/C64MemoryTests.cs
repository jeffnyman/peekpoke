using PeekPoke.Cpu;
using PeekPoke.Machines.C64;

namespace PeekPoke.Tests.Machines.C64;

public sealed class C64MemoryTests
{
    private const byte RamFill = 0x55;

    public enum Showing
    {
        Ram,
        Basic,
        Kernal,
        Character,
        Io,
    }

    [Fact]
    public void FreshMachineShowsBasicIoAndKernal()
    {
        var memory = Create();

        Assert.Equal(TestRoms.BasicFill, memory.Read(0xA000));
        Assert.Equal(TestRoms.BasicFill, memory.Read(0xBFFF));
        Assert.Equal(TestRoms.KernalFill, memory.Read(0xE000));
        Assert.Equal(TestRoms.KernalFill, memory.Read(0xFFFF));
        Assert.Equal(Showing.Io, WhatShowsAtD000(memory));
    }

    // Every combination of the three banking lines, as a value written to
    // $0001 with all three lines set to outputs. Bit 0 is LORAM, bit 1 is
    // HIRAM, and bit 2 is CHAREN.
    [Theory]
    [InlineData(0b111, Showing.Basic, Showing.Io, Showing.Kernal)]
    [InlineData(0b110, Showing.Ram, Showing.Io, Showing.Kernal)]
    [InlineData(0b101, Showing.Ram, Showing.Io, Showing.Ram)]
    [InlineData(0b100, Showing.Ram, Showing.Ram, Showing.Ram)]
    [InlineData(0b011, Showing.Basic, Showing.Character, Showing.Kernal)]
    [InlineData(0b010, Showing.Ram, Showing.Character, Showing.Kernal)]
    [InlineData(0b001, Showing.Ram, Showing.Character, Showing.Ram)]
    [InlineData(0b000, Showing.Ram, Showing.Ram, Showing.Ram)]
    public void BankingLinesChooseWhatShowsInEachRegion(byte lines, Showing atA000, Showing atD000, Showing atE000)
    {
        var memory = Create();

        memory.Write(0x0000, 0b111);
        memory.Write(0x0001, lines);

        Assert.Equal(atA000, memory.Read(0xA000) == TestRoms.BasicFill ? Showing.Basic : Showing.Ram);
        Assert.Equal(atD000, WhatShowsAtD000(memory));
        Assert.Equal(atE000, memory.Read(0xE000) == TestRoms.KernalFill ? Showing.Kernal : Showing.Ram);
    }

    [Theory]
    [InlineData(0x0002)]
    [InlineData(0x0400)]
    [InlineData(0x7FFF)]
    [InlineData(0x8000)]
    [InlineData(0x9FFF)]
    [InlineData(0xC000)]
    [InlineData(0xCFFF)]
    public void AddressesOutsideTheBankedRegionsAreAlwaysRam(ushort address)
    {
        var memory = Create();

        for (byte lines = 0; lines < 8; lines++)
        {
            memory.Write(0x0000, 0b111);
            memory.Write(0x0001, lines);

            Assert.Equal(RamFill, memory.Read(address));
        }
    }

    [Fact]
    public void WritingWhereRomIsShowingGoesToTheRamUnderneath()
    {
        var memory = Create();

        memory.Write(0xA000, 0x11);
        memory.Write(0xE000, 0x22);

        Assert.Equal(TestRoms.BasicFill, memory.Read(0xA000));
        Assert.Equal(TestRoms.KernalFill, memory.Read(0xE000));
        Assert.Equal(0x11, memory.Ram[0xA000]);
        Assert.Equal(0x22, memory.Ram[0xE000]);

        SwitchEverythingToRam(memory);

        Assert.Equal(0x11, memory.Read(0xA000));
        Assert.Equal(0x22, memory.Read(0xE000));
    }

    [Fact]
    public void WritingWhereTheCharacterRomIsShowingGoesToTheRamUnderneath()
    {
        var memory = Create();
        memory.Write(0x0000, 0b111);
        memory.Write(0x0001, 0b011);

        memory.Write(0xD000, 0x33);

        Assert.Equal(TestRoms.CharacterFill, memory.Read(0xD000));
        Assert.Equal(0x33, memory.Ram[0xD000]);
    }

    [Fact]
    public void WritingToIoDoesNotTouchTheRamUnderneath()
    {
        var memory = Create();

        memory.Write(0xD800, 0x07);
        memory.Write(0xD020, 0x0E);

        Assert.Equal(RamFill, memory.Ram[0xD800]);
        Assert.Equal(RamFill, memory.Ram[0xD020]);
    }

    [Fact]
    public void ColorRamKeepsOnlyTheLowFourBits()
    {
        var memory = Create();

        memory.Write(0xD800, 0xFE);
        memory.Write(0xDBFF, 0x13);

        Assert.Equal(0x0E, memory.ColorRam[0x000]);
        Assert.Equal(0x03, memory.ColorRam[0x3FF]);
        Assert.Equal(0x0E, memory.Read(0xD800) & 0x0F);
        Assert.Equal(0x03, memory.Read(0xDBFF) & 0x0F);
    }

    [Fact]
    public void TopHalfOfAColorRamReadIsWhateverWasLeftOnTheBus()
    {
        var memory = Create();
        memory.Write(0xD800, 0x05);

        memory.Write(0x0400, 0xA0);

        Assert.Equal(0xA5, memory.Read(0xD800));

        memory.Write(0x0400, 0x30);

        Assert.Equal(0x35, memory.Read(0xD800));
    }

    [Fact]
    public void ProcessorPortRegistersReadBackThroughMemory()
    {
        var memory = Create();

        memory.Write(0x0000, 0x2F);
        memory.Write(0x0001, 0x37);

        Assert.Equal(0x2F, memory.Read(0x0000));
        Assert.Equal(0x37, memory.Read(0x0001));
        Assert.Equal(0x2F, memory.Port.Direction);
    }

    // The port is inside the CPU, so a write to it never reaches the
    // data bus. The RAM at the same address is told to store something
    // all the same, and what it stores is whatever was on the bus
    // already. With no video chip here to put anything there, that's
    // the last byte the CPU moved.
    [Fact]
    public void WritingToTheProcessorPortLeavesTheRamBehindItWithWhatWasOnTheBus()
    {
        var memory = Create();
        memory.Write(0x1000, 0x99);

        memory.Write(0x0000, 0x2F);
        memory.Write(0x0001, 0x37);

        Assert.Equal(0x99, memory.Ram[0x0000]);
        Assert.Equal(0x99, memory.Ram[0x0001]);
        Assert.Equal(0x2F, memory.Port.Direction);
    }

    [Fact]
    public void ResetSwitchesTheRomsBackInAndLeavesRamAlone()
    {
        var memory = Create();
        SwitchEverythingToRam(memory);
        memory.Write(0xA000, 0x11);

        memory.Reset();

        Assert.Equal(TestRoms.BasicFill, memory.Read(0xA000));
        Assert.Equal(0x11, memory.Ram[0xA000]);
    }

    [Fact]
    public void RomSetIsCopiedSoLaterChangesToTheSourceDoNotLeakIn()
    {
        var basic = TestRoms.Filled(C64RomSet.BasicSize, TestRoms.BasicFill);
        var roms = new C64RomSet(
            basic,
            TestRoms.Filled(C64RomSet.KernalSize, TestRoms.KernalFill),
            TestRoms.Filled(C64RomSet.CharacterSize, TestRoms.CharacterFill));
        var memory = new C64Memory(roms);

        basic[0] = 0x00;

        Assert.Equal(TestRoms.BasicFill, memory.Read(0xA000));
    }

    [Fact]
    public void VideoChipSeesTheCharacterRomInItsOwnPlace()
    {
        var memory = Create();

        Assert.Equal(TestRoms.CharacterFill, memory.ReadVideo(0x1000));
        Assert.Equal(TestRoms.CharacterFill, memory.ReadVideo(0x1FFF));
        Assert.Equal(RamFill, memory.ReadVideo(0x0FFF));
        Assert.Equal(RamFill, memory.ReadVideo(0x2000));
    }

    [Fact]
    public void VideoChipIgnoresTheCpuBanking()
    {
        var memory = Create();
        memory.Ram[0x0400] = 0x12;

        SwitchEverythingToRam(memory);

        Assert.Equal(TestRoms.CharacterFill, memory.ReadVideo(0x1000));
        Assert.Equal(0x12, memory.ReadVideo(0x0400));
    }

    [Fact]
    public void VideoChipReadsColorRamDirectly()
    {
        var memory = Create();

        memory.Write(0xD800 + 5, 0x0A);

        Assert.Equal(0x0A, memory.ReadColor(5));
    }

    // The classic trick, run on the real CPU: copy a byte of BASIC ROM into
    // the RAM underneath it, switch BASIC out, and read the copy back.
    [Fact]
    public void ProgramCanCopyRomToRamAndThenSwitchTheRomOut()
    {
        var memory = Create();
        byte[] program =
        [
            0xAD, 0x00, 0xA0, // LDA $A000   (reads BASIC ROM)
            0x8D, 0x00, 0xA0, // STA $A000   (lands in the RAM below)
            0xA9, 0x07,       // LDA #$07
            0x85, 0x00,       // STA $00     (banking lines become outputs)
            0xA9, 0x06,       // LDA #$06
            0x85, 0x01,       // STA $01     (LORAM low: BASIC out)
            0xAE, 0x00, 0xA0, // LDX $A000   (reads RAM this time)
        ];
        program.CopyTo(memory.Ram[0x0800..]);
        var cpu = new Mos6502(memory) { PC = 0x0800 };

        for (var instruction = 0; instruction < 7; instruction++)
        {
            do
            {
                cpu.Tick();
            }
            while (!cpu.AtInstructionBoundary);
        }

        Assert.Equal(TestRoms.BasicFill, cpu.X);
        Assert.False(memory.Port.LoRam);
        Assert.Equal(TestRoms.KernalFill, memory.Read(0xE000));
    }

    [Fact]
    public void VideoChipCanSeeTheLastByteTheCpuMoved()
    {
        var memory = Create();

        memory.Write(0x1234, 0xA7);
        Assert.Equal(0xA7, memory.CpuData);

        memory.Ram[0x2000] = 0x3C;
        memory.Read(0x2000);
        Assert.Equal(0x3C, memory.CpuData);
    }

    // RAM takes its whole address early in the cycle, so an address that
    // changes later doesn't reach it.
    [Fact]
    public void RamAnswersForTheAddressTheCycleStartedWith()
    {
        var memory = Create();
        memory.Ram[0x2345] = 0x11;
        memory.Ram[0x2ABC] = 0x22;

        Assert.Equal(0x11, memory.ReadVideoChanging(0x2345, 0x2ABC));
    }

    // The character ROM is picked by where the address ends up. It gets
    // the low eight bits from early in the cycle and the rest from late.
    [Fact]
    public void CharacterRomAnswersForAMixOfTheTwoAddresses()
    {
        var character = new byte[C64RomSet.CharacterSize];
        character[0x0A45] = 0x33;
        var memory = new C64Memory(new C64RomSet(
            TestRoms.Filled(C64RomSet.BasicSize, TestRoms.BasicFill),
            TestRoms.Filled(C64RomSet.KernalSize, TestRoms.KernalFill),
            character));

        Assert.Equal(0x33, memory.ReadVideoChanging(0x2345, 0x1ABC));
    }

    private static C64Memory Create()
    {
        var memory = new C64Memory(TestRoms.Create());
        memory.Ram.Fill(RamFill);
        return memory;
    }

    private static void SwitchEverythingToRam(C64Memory memory)
    {
        memory.Write(0x0000, 0b111);
        memory.Write(0x0001, 0b000);
    }

    // Works out what's at $D000 without relying on any one chip being there:
    // color RAM is the tell for I/O, since a write to it sticks in its low
    // four bits and never reaches the RAM below.
    private static Showing WhatShowsAtD000(C64Memory memory)
    {
        var value = memory.Read(0xD000);
        if (value == TestRoms.CharacterFill)
        {
            return Showing.Character;
        }

        var underneath = memory.Ram[0xD800];
        memory.Write(0xD800, 0x09);
        var reachedRam = memory.Ram[0xD800] != underneath || underneath == 0x09;
        memory.Ram[0xD800] = underneath;

        return reachedRam ? Showing.Ram : Showing.Io;
    }
}
