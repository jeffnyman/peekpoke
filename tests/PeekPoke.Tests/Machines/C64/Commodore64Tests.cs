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
    public void TimerInterruptFromTheFirstCiaReachesTheCpuAsIrq()
    {
        var c64 = new Commodore64(RomsWithKernalProgram(
            [
                0xA9, 0xE7,        // LDA #$E7
                0x8D, 0x04, 0xDC,  // STA $DC04
                0xA9, 0x03,        // LDA #$03
                0x8D, 0x05, 0xDC,  // STA $DC05   (timer A: 999, so every 1,000 cycles)
                0xA9, 0x81,        // LDA #$81
                0x8D, 0x0D, 0xDC,  // STA $DC0D   (enable the timer A interrupt)
                0xA9, 0x11,        // LDA #$11
                0x8D, 0x0E, 0xDC,  // STA $DC0E   (load and start)
                0x58,              // CLI
                0x4C, 0x15, 0xE0,  // JMP *
            ],
            irqHandler:
            [
                0xE6, 0x02,        // INC $02
                0xAD, 0x0D, 0xDC,  // LDA $DC0D   (acknowledge)
                0x40,              // RTI
            ]));

        c64.Run(50_500);

        Assert.Equal(50, c64.Memory.Ram[0x0002]);
    }

    [Fact]
    public void TimerInterruptFromTheSecondCiaReachesTheCpuAsNmi()
    {
        // Interrupts stay masked the whole time, which stops IRQ but not NMI.
        var c64 = new Commodore64(RomsWithKernalProgram(
            [
                0xA9, 0xE7,        // LDA #$E7
                0x8D, 0x04, 0xDD,  // STA $DD04
                0xA9, 0x03,        // LDA #$03
                0x8D, 0x05, 0xDD,  // STA $DD05   (timer A: every 1,000 cycles)
                0xA9, 0x81,        // LDA #$81
                0x8D, 0x0D, 0xDD,  // STA $DD0D   (enable the timer A interrupt)
                0xA9, 0x11,        // LDA #$11
                0x8D, 0x0E, 0xDD,  // STA $DD0E   (load and start)
                0x4C, 0x14, 0xE0,  // JMP *
            ],
            irqHandler: [],
            nmiHandler:
            [
                0xE6, 0x02,        // INC $02
                0xAD, 0x0D, 0xDD,  // LDA $DD0D   (acknowledge)
                0x40,              // RTI
            ]));

        c64.Run(50_500);

        Assert.Equal(50, c64.Memory.Ram[0x0002]);
    }

    [Fact]
    public void ResetStopsTheCiaTimers()
    {
        var c64 = new Commodore64(RomsWithKernalProgram(0x4C, 0x00, 0xE0));
        c64.Cia1.Write(0xDC0D, 0x81);
        c64.Cia1.Write(0xDC0E, 0x11);
        c64.Run(100);

        c64.Reset();
        c64.Run(100);

        Assert.Equal(0x00, c64.Cia1.Read(0xDC0E));
        Assert.False(c64.Cia1.InterruptLine);
    }

    // The two low pins of the second CIA's port A pick the quarter of memory
    // the video chip looks at, and they're inverted: 3 is the bottom quarter
    // and 0 is the top.
    [Theory]
    [InlineData(0b11, 0x0000)]
    [InlineData(0b10, 0x4000)]
    [InlineData(0b01, 0x8000)]
    [InlineData(0b00, 0xC000)]
    public void SecondCiaChoosesWhichQuarterOfMemoryTheVideoChipSees(byte pins, int start)
    {
        var c64 = new Commodore64(RomsWithKernalProgram(0x4C, 0x00, 0xE0));
        c64.Memory.Ram[start + 0x0400] = 0x99;
        c64.Memory.Ram[start + 0x3FFF] = 0x77;

        c64.Memory.Write(0xDD02, 0x03);
        c64.Memory.Write(0xDD00, pins);

        Assert.Equal(0x99, c64.Memory.ReadVideo(0x0400));
        Assert.Equal(0x77, c64.Memory.ReadVideo(0x3FFF));
    }

    [Theory]
    [InlineData(0b11, true)]
    [InlineData(0b10, false)]
    [InlineData(0b01, true)]
    [InlineData(0b00, false)]
    public void CharacterRomShowsInOnlyTwoOfTheFourQuarters(byte pins, bool showsRom)
    {
        var c64 = new Commodore64(RomsWithKernalProgram(0x4C, 0x00, 0xE0));
        c64.Memory.Ram.Fill(0x33);

        c64.Memory.Write(0xDD02, 0x03);
        c64.Memory.Write(0xDD00, pins);

        Assert.Equal(showsRom ? TestRoms.CharacterFill : (byte)0x33, c64.Memory.ReadVideo(0x1000));
        Assert.Equal(showsRom ? TestRoms.CharacterFill : (byte)0x33, c64.Memory.ReadVideo(0x1FFF));
    }

    [Fact]
    public void VideoChipSeesTheBottomQuarterWhileThePinsAreStillInputs()
    {
        var c64 = new Commodore64(RomsWithKernalProgram(0x4C, 0x00, 0xE0));
        c64.Memory.Ram[0x0400] = 0x99;

        c64.Memory.Write(0xDD00, 0x00);

        Assert.Equal(0x99, c64.Memory.ReadVideo(0x0400));
    }

    // With nothing plugged into the serial bus, the clock and data lines the
    // machine reads on bits 6 and 7 are the opposite of what it drives on
    // bits 4 and 5.
    [Theory]
    [InlineData(0x00, 0xC0)]
    [InlineData(0x10, 0x80)]
    [InlineData(0x20, 0x40)]
    [InlineData(0x30, 0x00)]
    public void SerialBusLinesReadBackInvertedWithNothingConnected(byte driven, byte expectedInputs)
    {
        var c64 = new Commodore64(RomsWithKernalProgram(0x4C, 0x00, 0xE0));

        c64.Memory.Write(0xDD02, 0x3F);
        c64.Memory.Write(0xDD00, driven);
        c64.Tick();

        Assert.Equal(expectedInputs, c64.Memory.Read(0xDD00) & 0xC0);
    }

    [Fact]
    public void ProgramCanScanTheKeyboardThroughTheFirstCia()
    {
        // Pulls the port A wire for the A key low and stores what comes
        // back on port B, over and over.
        var c64 = new Commodore64(RomsWithKernalProgram(
            0xA9, 0xFF,        // LDA #$FF
            0x8D, 0x02, 0xDC,  // STA $DC02   (port A: all outputs)
            0xA9, 0xFD,        // LDA #$FD
            0x8D, 0x00, 0xDC,  // STA $DC00   (wire 1 low)
            0xAD, 0x01, 0xDC,  // LDA $DC01
            0x85, 0x02,        // STA $02
            0x4C, 0x0A, 0xE0)); // JMP back to the LDA $DC01

        c64.Run(100);

        Assert.Equal(0xFF, c64.Memory.Ram[0x0002]);

        c64.Keyboard.Press(C64Key.A);
        c64.Run(100);

        Assert.Equal(0xFB, c64.Memory.Ram[0x0002]);

        c64.Keyboard.Release(C64Key.A);
        c64.Run(100);

        Assert.Equal(0xFF, c64.Memory.Ram[0x0002]);
    }

    [Fact]
    public void ProgramCanReachTheSoundChip()
    {
        // Sets voice 3 going as a sawtooth and keeps copying its
        // oscillator to memory.
        var c64 = new Commodore64(RomsWithKernalProgram(
            0xA9, 0x80,        // LDA #$80
            0x8D, 0x0F, 0xD4,  // STA $D40F   (voice 3 frequency, high byte)
            0xA9, 0x20,        // LDA #$20
            0x8D, 0x12, 0xD4,  // STA $D412   (sawtooth)
            0xAD, 0x1B, 0xD4,  // LDA $D41B
            0x85, 0x02,        // STA $02
            0x4C, 0x0A, 0xE0)); // JMP back to the LDA $D41B

        var seen = new HashSet<byte>();
        for (var step = 0; step < 200; step++)
        {
            c64.Run(13);
            seen.Add(c64.Memory.Ram[0x0002]);
        }

        Assert.InRange(seen.Count, 100, 256);
    }

    [Fact]
    public void MachineMakesAFramesWorthOfSoundEveryFrame()
    {
        var c64 = new Commodore64(RomsWithKernalProgram(0x4C, 0x00, 0xE0));
        c64.RunFrame();
        c64.Sid.ReadSamples(new float[44_100]);

        c64.RunFrame();

        // 44,100 samples a second at a shade over 50 frames a second.
        Assert.InRange(c64.Sid.SamplesAvailable, 879, 880);
    }

    // Port 2 is on port A of the first CIA and port 1 is on port B. A
    // closed switch reads as a 0.
    [Theory]
    [InlineData(JoystickSwitches.Up, 0xFE)]
    [InlineData(JoystickSwitches.Down, 0xFD)]
    [InlineData(JoystickSwitches.Left, 0xFB)]
    [InlineData(JoystickSwitches.Right, 0xF7)]
    [InlineData(JoystickSwitches.Fire, 0xEF)]
    [InlineData(JoystickSwitches.Up | JoystickSwitches.Right | JoystickSwitches.Fire, 0xE6)]
    public void EachJoystickShowsUpOnItsOwnPort(JoystickSwitches switches, byte expected)
    {
        var two = new Commodore64(RomsWithKernalProgram(0x4C, 0x00, 0xE0));
        two.Joystick2.Closed = switches;
        two.Tick();

        Assert.Equal(expected, two.Memory.Read(0xDC00));
        Assert.Equal(0xFF, two.Memory.Read(0xDC01));

        var one = new Commodore64(RomsWithKernalProgram(0x4C, 0x00, 0xE0));
        one.Joystick1.Closed = switches;
        one.Tick();

        Assert.Equal(0xFF, one.Memory.Read(0xDC00));
        Assert.Equal(expected, one.Memory.Read(0xDC01));
    }

    [Fact]
    public void LettingGoOfTheJoystickLetsTheWiresBackUp()
    {
        var c64 = new Commodore64(RomsWithKernalProgram(0x4C, 0x00, 0xE0));
        c64.Joystick2.Press(JoystickSwitches.Fire);
        c64.Tick();
        c64.Joystick2.Release(JoystickSwitches.Fire);
        c64.Tick();

        Assert.Equal(0xFF, c64.Memory.Read(0xDC00));
    }

    // A switch connects its wire straight to ground, which wins over the
    // CIA trying to hold that wire high.
    [Fact]
    public void JoystickPullsItsWireLowEvenWhenTheCiaDrivesItHigh()
    {
        var c64 = new Commodore64(RomsWithKernalProgram(0x4C, 0x00, 0xE0));
        c64.Memory.Write(0xDC02, 0xFF);
        c64.Memory.Write(0xDC00, 0xFF);
        c64.Joystick2.Press(JoystickSwitches.Fire);
        c64.Tick();

        Assert.Equal(0xEF, c64.Memory.Read(0xDC00));
    }

    // The fire button of port 1 is also wired to the video chip's light
    // pen input, which is where a light pen or a light gun plugs in.
    [Fact]
    public void FireButtonInPortOneTriggersTheLightPen()
    {
        var c64 = new Commodore64(RomsWithKernalProgram(0x4C, 0x00, 0xE0));
        c64.Run(1000);
        c64.Memory.Write(0xD019, 0x0F);
        var line = c64.Vic.RasterLine;

        c64.Joystick1.Press(JoystickSwitches.Fire);
        c64.Tick();

        Assert.Equal(0x08, c64.Memory.Read(0xD019) & 0x08);
        Assert.Equal(line, c64.Memory.Read(0xD014));
    }

    // A program can pull the same wire low itself, through the CIA, which
    // is a cheap way to find out where the beam is.
    [Fact]
    public void DrivingThePortOneFireWireLowTriggersTheLightPenToo()
    {
        var c64 = new Commodore64(RomsWithKernalProgram(0x4C, 0x00, 0xE0));
        c64.Run(1000);
        c64.Memory.Write(0xD019, 0x0F);
        c64.Memory.Write(0xDC03, 0xFF);
        c64.Memory.Write(0xDC01, 0xFF);
        c64.Tick();
        Assert.Equal(0x00, c64.Memory.Read(0xD019) & 0x08);

        c64.Memory.Write(0xDC01, 0xEF);
        c64.Tick();

        Assert.Equal(0x08, c64.Memory.Read(0xD019) & 0x08);
    }

    // Port 1's fire button is on the same port B wire as the space bar.
    // To a program scanning the keyboard, the two look exactly alike.
    [Fact]
    public void JoystickInPortOneLooksLikeKeysBeingPressed()
    {
        var withSpace = new Commodore64(RomsWithKernalProgram(0x4C, 0x00, 0xE0));
        var withFire = new Commodore64(RomsWithKernalProgram(0x4C, 0x00, 0xE0));
        withSpace.Keyboard.Press(C64Key.Space);
        withFire.Joystick1.Press(JoystickSwitches.Fire);

        foreach (var c64 in new[] { withSpace, withFire })
        {
            // Pull the space bar's port A wire low, as a scan would.
            c64.Memory.Write(0xDC02, 0xFF);
            c64.Memory.Write(0xDC00, 0x7F);
            c64.Tick();
        }

        Assert.Equal(0xEF, withSpace.Memory.Read(0xDC01));
        Assert.Equal(0xEF, withFire.Memory.Read(0xDC01));
    }

    // The joystick's ground gets through a held key to the wire on the
    // other side of it, which is how a joystick and a key together can
    // look like the other joystick.
    [Fact]
    public void JoystickGroundsWhateverAHeldKeyJoinsItsWireTo()
    {
        var c64 = new Commodore64(RomsWithKernalProgram(0x4C, 0x00, 0xE0));
        c64.Keyboard.Press(C64Key.Space);
        c64.Joystick1.Press(JoystickSwitches.Fire);
        c64.Tick();

        Assert.Equal(0x7F, c64.Memory.Read(0xDC00));
        Assert.Equal(0xEF, c64.Memory.Read(0xDC01));
    }

    [Fact]
    public void RestoreKeyReachesTheCpuAsNmiOncePerPress()
    {
        var c64 = new Commodore64(RomsWithKernalProgram(
            [0x4C, 0x00, 0xE0],  // JMP *
            irqHandler: [],
            nmiHandler:
            [
                0xE6, 0x02,      // INC $02
                0x40,            // RTI
            ]));
        c64.Run(100);

        c64.Keyboard.Press(C64Key.Restore);
        c64.Run(1000);

        // Held down is still just the one interrupt.
        Assert.Equal(1, c64.Memory.Ram[0x0002]);

        c64.Keyboard.Release(C64Key.Restore);
        c64.Run(100);
        c64.Keyboard.Press(C64Key.Restore);
        c64.Run(100);

        Assert.Equal(2, c64.Memory.Ram[0x0002]);
    }

    [Fact]
    public void TimeOfDayClocksRunOffFiftyHertzMains()
    {
        var c64 = new Commodore64(RomsWithKernalProgram(0x4C, 0x00, 0xE0));
        c64.Cia1.Write(0xDC0E, 0x80);

        // Ten seconds, give or take the rounding of the mains period.
        c64.Run(9_852_480 + 20_000);

        Assert.Equal(0x10, c64.Cia1.Read(0xDC09));
    }

    // A program that never writes loses all 43 cycles of every bad line,
    // and there are 25 bad lines in a frame.
    [Fact]
    public void CpuLosesFortyThreeCyclesOnEveryBadLine()
    {
        var withDisplay = CyclesTheCpuGetsInAFrame(displayOn: true);
        var without = CyclesTheCpuGetsInAFrame(displayOn: false);

        // The count is only good to within an instruction or so.
        Assert.InRange(without - withDisplay, (25 * 43) - 8, (25 * 43) + 8);
        Assert.InRange(without, CyclesPerFrame - 8, CyclesPerFrame + 8);
    }

    // $DE00 is one of the addresses set aside for cartridges. With no
    // cartridge there, nothing answers a read, and the CPU gets whatever
    // the video chip left on the bus in its half of the cycle.
    [Fact]
    public void ReadingAnAddressWhereNothingAnswersGivesWhatTheVideoChipLastRead()
    {
        var c64 = new Commodore64(RomsWithKernalProgram(
            0xAD, 0x00, 0xDE,   // LDA $DE00
            0x85, 0x02,         // STA $02
            0x4C, 0x05, 0xE0)); // JMP to itself

        // Make everything the chip could be reading at that moment the
        // same value: the top page of its window, and the sprite pointers.
        c64.Memory.Ram.Slice(0x3F00, 0x100).Fill(0x5A);
        c64.Memory.Ram.Slice(0x03F8, 8).Fill(0x5A);
        c64.Run(30);

        Assert.Equal(0x5A, c64.Memory.Ram[0x02]);
    }

    [Fact]
    public void HostCanWatchWritesToTheInputOutputArea()
    {
        var c64 = new Commodore64(RomsWithKernalProgram(
            0xA9, 0x42,         // LDA #$42
            0x8D, 0xFF, 0xD7,   // STA $D7FF
            0x8D, 0x00, 0x20,   // STA $2000
            0x4C, 0x08, 0xE0)); // JMP to itself
        var seen = new List<(ushort Address, byte Value)>();
        c64.Memory.IoWritten = (address, value) => seen.Add((address, value));

        c64.Run(30);

        Assert.Equal([((ushort)0xD7FF, (byte)0x42)], seen);
    }

    // Each sprite costs two cycles a line plus the notice, and with all
    // eight on that comes to 19 cycles on each of a sprite's 21 lines.
    [Fact]
    public void CpuLosesNineteenCyclesALineToEightSprites()
    {
        var withSprites = CyclesTheCpuGetsInAFrame(displayOn: false, sprites: 0xFF);
        var without = CyclesTheCpuGetsInAFrame(displayOn: false);

        Assert.InRange(without - withSprites, (21 * 19) - 8, (21 * 19) + 8);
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

    // Runs a loop that does nothing but count in X and Y, and works out
    // from how far it got how many cycles the CPU was given.
    private static int CyclesTheCpuGetsInAFrame(bool displayOn, byte sprites = 0)
    {
        var c64 = new Commodore64(RomsWithKernalProgram(
            0xE8,               // INX
            0xD0, 0xFD,         // BNE back to the INX
            0xC8,               // INY
            0x4C, 0x00, 0xE0)); // JMP to the INX
        c64.Vic.Write(0xD011, (byte)(displayOn ? 0x1B : 0x0B));
        for (var sprite = 0; sprite < 8; sprite++)
        {
            c64.Vic.Write((ushort)(0xD001 + (sprite * 2)), 100);
        }

        c64.Vic.Write(0xD015, sprites);
        c64.RunFrame();
        c64.RunFrame();
        var before = Progress(c64);

        c64.RunFrame();

        return Progress(c64) - before;

        // Each trip around the inner loop is five cycles. Every 256th trip
        // the branch falls through, which saves a cycle, and then the INY
        // and JMP cost five more.
        static int Progress(Commodore64 c64) => (c64.Cpu.Y * ((256 * 5) + 4)) + (c64.Cpu.X * 5);
    }

    private static C64RomSet RomsWithKernalProgram(params byte[] program) =>
        RomsWithKernalProgram(program, irqHandler: []);

    private static C64RomSet RomsWithKernalProgram(byte[] program, byte[] irqHandler) =>
        RomsWithKernalProgram(program, irqHandler, nmiHandler: []);

    // Builds a fake KERNAL: the program goes at $E000 where the reset vector
    // points, the IRQ handler goes at $F000, and the NMI handler at $F800.
    private static C64RomSet RomsWithKernalProgram(byte[] program, byte[] irqHandler, byte[] nmiHandler)
    {
        var kernal = new byte[C64RomSet.KernalSize];
        program.CopyTo(kernal, 0x0000);
        irqHandler.CopyTo(kernal, 0x1000);
        nmiHandler.CopyTo(kernal, 0x1800);
        kernal[0x1FFA] = 0x00;
        kernal[0x1FFB] = 0xF8;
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
