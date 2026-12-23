using PeekPoke.Chips;
using PeekPoke.Machines.C64;

namespace PeekPoke.Tests.Machines.C64;

/// <summary>
/// Checks the wiring of the machine using small hand-assembled programs in
/// place of the KERNAL, so none of this needs real ROMs.
/// </summary>
public sealed class Commodore64Tests
{
    private const int CyclesPerFrame = VicII.CyclesPerLine * VicII.LinesPerFrame;

    [Fact]
    public void NewMachineStartsRunningFromTheResetVector()
    {
        var c64 = new Commodore64(RomsWithKernalProgram(
            0xA9, 0x42,  // LDA #$42
            0x85, 0x02,  // STA $02
            0x4C, 0x04, 0xE0)); // JMP * (spin here)

        c64.Run(7 + 2 + 3);

        Assert.Equal(0x42, c64.Memory.Ram[0x0002]);
    }

    [Fact]
    public void CountsTheCyclesItHasRun()
    {
        var c64 = new Commodore64(RomsWithKernalProgram(0x4C, 0x00, 0xE0));

        c64.Tick();
        c64.Run(99);

        Assert.Equal(100, c64.Cycles);
    }

    [Fact]
    public void VideoChipAdvancesInStepWithTheCpu()
    {
        var c64 = new Commodore64(RomsWithKernalProgram(0x4C, 0x00, 0xE0));

        c64.Run(CyclesPerFrame + (5 * VicII.CyclesPerLine) + 10);

        Assert.Equal(5, c64.Vic.RasterLine);
        Assert.Equal(9, c64.Vic.RasterCycle);
    }

    [Fact]
    public void ProgramCanReadTheRasterPositionThroughMemory()
    {
        // Waits for raster line $80, then records that it got there.
        var c64 = new Commodore64(RomsWithKernalProgram(
            0xAD, 0x12, 0xD0,  // LDA $D012
            0xC9, 0x80,        // CMP #$80
            0xD0, 0xF9,        // BNE back to the LDA
            0x85, 0x02,        // STA $02
            0x4C, 0x09, 0xE0)); // JMP *

        c64.Run(CyclesPerFrame);

        Assert.Equal(0x80, c64.Memory.Ram[0x0002]);
    }

    [Fact]
    public void RasterInterruptReachesTheCpuOncePerFrame()
    {
        var c64 = new Commodore64(RomsWithKernalProgram(
            [
                0xA9, 0x64,        // LDA #100
                0x8D, 0x12, 0xD0,  // STA $D012   (interrupt on line 100)
                0xA9, 0x01,        // LDA #$01
                0x8D, 0x19, 0xD0,  // STA $D019   (clear anything already latched)
                0x8D, 0x1A, 0xD0,  // STA $D01A   (enable the raster interrupt)
                0x58,              // CLI
                0x4C, 0x0E, 0xE0,  // JMP *
            ],
            irqHandler:
            [
                0xE6, 0x02,        // INC $02
                0xA9, 0x01,        // LDA #$01
                0x8D, 0x19, 0xD0,  // STA $D019   (acknowledge)
                0x40,              // RTI
            ]));

        c64.Run(CyclesPerFrame * 3);

        Assert.Equal(3, c64.Memory.Ram[0x0002]);
    }

    [Fact]
    public void RunFrameStopsExactlyOnAFrameBoundary()
    {
        var c64 = new Commodore64(RomsWithKernalProgram(0x4C, 0x00, 0xE0));
        c64.RunFrame();
        var before = c64.Cycles;

        c64.RunFrame();

        Assert.Equal(CyclesPerFrame, c64.Cycles - before);
        Assert.Equal(0, c64.Vic.RasterLine);
        Assert.Equal(0, c64.Vic.RasterCycle);
    }

    [Fact]
    public void RunFrameFromPartwayThroughRunsOnlyTheRestOfTheFrame()
    {
        var c64 = new Commodore64(RomsWithKernalProgram(0x4C, 0x00, 0xE0));
        c64.RunFrame();
        c64.Run(1000);
        var before = c64.Cycles;

        c64.RunFrame();

        Assert.Equal(CyclesPerFrame - 1000, c64.Cycles - before);
    }

    [Fact]
    public void ResetStartsTheProgramOverButKeepsRam()
    {
        var c64 = new Commodore64(RomsWithKernalProgram(
            0xE6, 0x02,  // INC $02
            0x4C, 0x02, 0xE0)); // JMP *
        c64.Run(100);

        c64.Reset();
        c64.Run(100);

        Assert.Equal(2, c64.Memory.Ram[0x0002]);
    }

    private static C64RomSet RomsWithKernalProgram(params byte[] program) =>
        RomsWithKernalProgram(program, irqHandler: []);

    // Builds a fake KERNAL: the program goes at $E000 where the reset vector
    // points, and the interrupt handler goes at $F000.
    private static C64RomSet RomsWithKernalProgram(byte[] program, byte[] irqHandler)
    {
        var kernal = new byte[C64RomSet.KernalSize];
        program.CopyTo(kernal, 0x0000);
        irqHandler.CopyTo(kernal, 0x1000);
        kernal[0x1FFC] = 0x00;
        kernal[0x1FFD] = 0xE0;
        kernal[0x1FFE] = 0x00;
        kernal[0x1FFF] = 0xF0;

        return new C64RomSet(
            TestRoms.Filled(C64RomSet.BasicSize, TestRoms.BasicFill),
            kernal,
            TestRoms.Filled(C64RomSet.CharacterSize, TestRoms.CharacterFill));
    }
}
