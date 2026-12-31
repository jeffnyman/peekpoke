using PeekPoke.Machines.C64;
using PeekPoke.Media;
using PeekPoke.Peripherals;
using PeekPoke.Tests.Media;

namespace PeekPoke.Tests.Machines.C64;

// Cartridges plugged into a whole machine and left to start it.
public sealed class Commodore64CartridgeTests
{
    // LDA #$05, STA $D020, JMP to itself: turns the border green and
    // stops. The address of the JMP is filled in by whoever uses it.
    private static readonly byte[] GreenBorder = [0xA9, 0x05, 0x8D, 0x20, 0xD0, 0x4C];

    // An Ultimax cartridge sits where the KERNAL would be, reset vector
    // and all, so the machine starts straight into it. Nothing in the
    // machine's own ROMs gets a look in, which is why this can run with
    // stand-ins for them.
    [Fact]
    public void UltimaxCartridgeStartsInPlaceOfTheKernal()
    {
        var rom = new byte[0x2000];
        GreenBorder.CopyTo(rom, 0);
        rom[0x0006] = 0x05;
        rom[0x0007] = 0xE0;
        rom[0x1FFC] = 0x00;
        rom[0x1FFD] = 0xE0;
        var image = new CrtBuilder(0, exromLine: true, gameLine: false).Chip(0, 0xE000, rom).Build();

        var c64 = new Commodore64(TestRoms.Create()) { Cartridge = Cartridge.FromCrt(CrtFile.Parse(image)) };
        c64.Reset();
        c64.Run(100);

        Assert.Equal(0x05, c64.Vic.Read(0xD020) & 0x0F);
        Assert.InRange(c64.Cpu.PC, 0xE005, 0xE008);
    }

    // An EasyFlash starts the same way, from the top of its second
    // chip's first bank, and then switches banks under its own feet.
    // Here bank 0 asks for bank 1 and falls through into it, and bank 1
    // fetches a border color from the first chip. Bank 0 has a red
    // border waiting at the same spot in case the switch never happens.
    [Fact]
    public void EasyFlashStartsFromItsFirstBankAndSwitchesToAnother()
    {
        var first = new byte[0x2000];
        byte[] askForBankOne = [0xA9, 0x01, 0x8D, 0x00, 0xDE];
        byte[] redBorder = [0xA9, 0x02, 0x8D, 0x20, 0xD0, 0x4C, 0x0A, 0xE0];
        askForBankOne.CopyTo(first, 0);
        redBorder.CopyTo(first, 5);
        first[0x1FFC] = 0x00;
        first[0x1FFD] = 0xE0;

        var second = new byte[0x2000];
        byte[] borderFromTheFirstChip = [0xAD, 0x00, 0x80, 0x8D, 0x20, 0xD0, 0x4C, 0x0B, 0xE0];
        borderFromTheFirstChip.CopyTo(second, 5);

        var image = new CrtBuilder(32, exromLine: true, gameLine: false)
            .Chip(0, 0xA000, first)
            .Chip(0, 0x8000, 0x2000, 0x02)
            .Chip(1, 0xA000, second)
            .Chip(1, 0x8000, 0x2000, 0x05)
            .Build();

        var c64 = new Commodore64(TestRoms.Create()) { Cartridge = Cartridge.FromCrt(CrtFile.Parse(image)) };
        c64.Reset();
        c64.Run(100);

        Assert.Equal(0x05, c64.Vic.Read(0xD020) & 0x0F);
        Assert.InRange(c64.Cpu.PC, 0xE00B, 0xE00E);
    }

    // A program storing a byte in an EasyFlash's flash memory, the way
    // one would save a high score: from the Ultimax arrangement it
    // gives the first chip the unlock writes and the program command,
    // writes a 5 into a bank that was never written, and reads it back
    // as the border color. The program itself runs from the second
    // chip, which is no part of the conversation.
    [Fact]
    public void EasyFlashStoresAByteWhenAProgramGoesThroughTheCommand()
    {
        var rom = new byte[0x2000];
        byte[] program =
        [
            0xA9, 0xAA, 0x8D, 0x55, 0x85,
            0xA9, 0x55, 0x8D, 0xAA, 0x82,
            0xA9, 0xA0, 0x8D, 0x55, 0x85,
            0xA9, 0x05, 0x8D, 0x00, 0x90,
            0xAD, 0x00, 0x90, 0x8D, 0x20, 0xD0,
            0x4C, 0x1A, 0xE0,
        ];
        program.CopyTo(rom, 0);
        rom[0x1FFC] = 0x00;
        rom[0x1FFD] = 0xE0;
        var image = new CrtBuilder(32, exromLine: true, gameLine: false).Chip(0, 0xA000, rom).Build();

        var c64 = new Commodore64(TestRoms.Create()) { Cartridge = Cartridge.FromCrt(CrtFile.Parse(image)) };
        c64.Reset();
        c64.Run(200);

        Assert.Equal(0x05, c64.Vic.Read(0xD020) & 0x0F);
        Assert.Equal(0x05, c64.Cartridge!.ReadRomLow(0x1000));
    }

    // The shortcut that serves files to LOAD works by watching for the
    // CPU to arrive at the KERNAL's LOAD entry. With an Ultimax
    // cartridge in, that address is the cartridge's, and whatever is
    // there is none of the shortcut's business. Here the cartridge has
    // a routine of its own at that spot which sets the background, and
    // it has to be left to run.
    [Fact]
    public void LoadShortcutStandsAsideWhenTheKernalIsNotThere()
    {
        var rom = new byte[0x2000];
        byte[] start = [0x20, 0xD5, 0xFF, 0x4C, 0x03, 0xE0];
        byte[] routine = [0xA9, 0x02, 0x8D, 0x21, 0xD0, 0x60];
        start.CopyTo(rom, 0);
        routine.CopyTo(rom, 0x1FD5);
        rom[0x1FFC] = 0x00;
        rom[0x1FFD] = 0xE0;
        var image = new CrtBuilder(0, exromLine: true, gameLine: false).Chip(0, 0xE000, rom).Build();

        var c64 = new Commodore64(TestRoms.Create())
        {
            Cartridge = Cartridge.FromCrt(CrtFile.Parse(image)),
            FileSource = new SingleFileSource(new PrgFile(0x0801, [1, 2, 3])),
        };
        c64.Memory.Ram[0xBA] = 8;
        c64.Reset();
        c64.Run(100);

        Assert.Equal(0x02, c64.Vic.Read(0xD021) & 0x0F);
    }

    // The same machine with the port empty goes nowhere near that code.
    [Fact]
    public void WithoutTheCartridgeTheMachineStartsFromItsOwnRom()
    {
        var c64 = new Commodore64(TestRoms.Create());
        c64.Run(100);

        Assert.NotEqual(0x05, c64.Vic.Read(0xD020) & 0x0F);
    }

    // A cartridge plugged into a running machine doesn't take over
    // until the machine is reset.
    [Fact]
    public void ResetIsWhatHandsTheMachineToANewCartridge()
    {
        var cartridge = new TestCartridge().WithLines(exromLine: false, gameLine: true);
        var c64 = new Commodore64(TestRoms.Create());
        c64.Run(100);

        c64.Cartridge = cartridge;
        Assert.Equal(0, cartridge.Resets);

        c64.Reset();
        Assert.Equal(1, cartridge.Resets);
        Assert.Same(cartridge, c64.Memory.Cartridge);
    }

    // The DMA line is how something on the port takes the bus for
    // itself. The CPU stops where it is, mid-instruction if need be,
    // and carries on when the line is let go.
    [Fact]
    public void CartridgePullingTheDmaLineStopsTheCpu()
    {
        var cartridge = new TestCartridge();
        var c64 = new Commodore64(CountingKernal()) { Cartridge = cartridge };
        c64.Reset();
        c64.Run(1_000);
        var before = c64.Memory.Ram[0x0002];
        Assert.NotEqual(0, before);

        cartridge.PullsDma = true;
        c64.Run(1_000);

        Assert.InRange(c64.Memory.Ram[0x0002], before, before + 1);
        var stopped = c64.Memory.Ram[0x0002];
        var at = c64.Cpu.PC;
        c64.Run(1_000);
        Assert.Equal(stopped, c64.Memory.Ram[0x0002]);
        Assert.Equal(at, c64.Cpu.PC);

        cartridge.PullsDma = false;
        c64.Run(1_000);

        Assert.NotEqual(stopped, c64.Memory.Ram[0x0002]);
    }

    // A CPU that's been cut off mid-write doesn't get its byte onto
    // the bus. Whatever cycle the line comes down on, the count in
    // memory never skips or lands somewhere else.
    [Fact]
    public void CpuCutOffFromTheBusWritesNothing()
    {
        for (var delay = 0; delay < 8; delay++)
        {
            var cartridge = new TestCartridge();
            var c64 = new Commodore64(CountingKernal()) { Cartridge = cartridge };
            c64.Reset();
            c64.Run(500 + delay);
            var ram = c64.Memory.Ram.ToArray();
            cartridge.PullsDma = true;

            c64.Run(100);

            Assert.Equal(ram, c64.Memory.Ram.ToArray());
        }
    }

    [Fact]
    public void CartridgePullingTheIrqLineInterruptsTheCpu()
    {
        var cartridge = new TestCartridge();
        var c64 = new Commodore64(CountingKernal()) { Cartridge = cartridge };
        c64.Reset();
        c64.Run(1_000);
        Assert.Equal(0, c64.Memory.Ram[0x0003]);

        cartridge.PullsIrq = true;
        c64.Run(100);
        cartridge.PullsIrq = false;
        c64.Run(100);

        Assert.NotEqual(0, c64.Memory.Ram[0x0003]);
    }

    // Every write the CPU makes goes past the port, wherever in memory
    // it's aimed. That's how a RAM expansion spots a write to $FF00.
    [Fact]
    public void CartridgeSeesEveryWriteTheCpuMakes()
    {
        var cartridge = new TestCartridge();
        var c64 = new Commodore64(RomsWithProgram(
            0xA9, 0x42,        // LDA #$42
            0x85, 0x02,        // STA $02
            0x8D, 0x00, 0xFF,  // STA $FF00
            0x8D, 0x20, 0xD0,  // STA $D020
            0x4C, 0x0A, 0xE0)) // JMP *
        {
            Cartridge = cartridge,
        };
        c64.Reset();
        cartridge.Seen.Clear();

        c64.Run(100);

        Assert.Equal(["0002=42", "FF00=42", "D020=42"], cartridge.Seen);
    }

    // What the port can reach is the machine's memory as the CPU has it
    // arranged, with one exception: the two addresses of the processor
    // port. The port's registers live inside the CPU, so from outside
    // there's only the RAM that sits behind them.
    [Fact]
    public void PortReachesMemoryButNotTheProcessorPort()
    {
        IExpansionPort? port = null;
        var cartridge = new TestCartridge { EachCycle = seen => port = seen };
        var c64 = new Commodore64(RomsWithProgram(0x4C, 0x00, 0xE0)) { Cartridge = cartridge };
        c64.Reset();
        c64.Run(10);
        Assert.NotNull(port);
        c64.Memory.Ram[0x0001] = 0x99;
        c64.Memory.Ram[0x0400] = 0x12;
        var direction = c64.Memory.Port.Direction;

        Assert.Equal(0x99, port.Read(0x0001));
        Assert.NotEqual(0x99, c64.Memory.Read(0x0001));
        Assert.Equal(0x12, port.Read(0x0400));
        Assert.Equal(0x4C, port.Read(0xE000));

        port.Write(0x0000, 0x55);
        port.Write(0x0400, 0x34);
        port.Write(0xD020, 0x07);

        Assert.Equal(0x55, c64.Memory.Ram[0x0000]);
        Assert.Equal(direction, c64.Memory.Port.Direction);
        Assert.Equal(0x34, c64.Memory.Ram[0x0400]);
        Assert.Equal(0x07, c64.Vic.Read(0xD020) & 0x0F);
    }

    // The video chip pulls its own line three cycles before it takes
    // the bus on a bad line, and the port can tell the two apart: 43
    // cycles with the line down, 40 of them with the bus really gone.
    [Fact]
    public void PortShowsTheVideoChipsNoticeAndWhenItReallyHasTheBus()
    {
        var down = new int[312];
        var gone = new int[312];
        Commodore64? c64 = null;
        var cartridge = new TestCartridge
        {
            EachCycle = port =>
            {
                down[c64!.Vic.RasterLine] += port.BusAvailable ? 0 : 1;
                gone[c64.Vic.RasterLine] += port.BusTaken ? 1 : 0;
            },
        };
        c64 = new Commodore64(RomsWithProgram(
            0xA9, 0x1B,        // LDA #$1B
            0x8D, 0x11, 0xD0,  // STA $D011   (display on)
            0x4C, 0x05, 0xE0)) // JMP *
        {
            Cartridge = cartridge,
        };
        c64.Reset();
        c64.RunFrame();
        Array.Clear(down);
        Array.Clear(gone);

        c64.RunFrame();

        Assert.Equal((43, 40), (down[51], gone[51]));
        Assert.Equal((0, 0), (down[52], gone[52]));
        Assert.Equal((43, 40), (down[59], gone[59]));
        Assert.Equal(25 * 43, down.Sum());
        Assert.Equal(25 * 40, gone.Sum());
    }

    // The port looks at the video chip's line at the very start of a
    // cycle, before the chip has made up its mind about sprites. For
    // the first sprite that decision and the start of its notice share
    // a cycle, so on the sprite's first line the port sees the line go
    // down one cycle later than the CPU does. Sprite 0 costs the CPU
    // five cycles a line for its 21 lines.
    [Fact]
    public void PortSeesTheFirstSpritesNoticeOneCycleLateOnItsFirstLine()
    {
        var forPort = 0;
        var forCpu = 0;
        var taken = 0;
        var firstForPort = -1;
        var firstForCpu = -1;
        var cycle = 0;
        Commodore64? c64 = null;
        var cartridge = new TestCartridge
        {
            EachCycle = port =>
            {
                cycle++;
                taken += port.BusTaken ? 1 : 0;
                if (!port.BusAvailable)
                {
                    forPort++;
                    firstForPort = firstForPort < 0 ? cycle : firstForPort;
                }

                if (!c64!.Vic.BusAvailable)
                {
                    forCpu++;
                    firstForCpu = firstForCpu < 0 ? cycle : firstForCpu;
                }
            },
        };
        c64 = new Commodore64(RomsWithProgram(
            0xA9, 0x64,        // LDA #100
            0x8D, 0x01, 0xD0,  // STA $D001   (sprite 0 at line 100)
            0xA9, 0x01,        // LDA #$01
            0x8D, 0x15, 0xD0,  // STA $D015   (sprite 0 on)
            0x4C, 0x0A, 0xE0)) // JMP *
        {
            Cartridge = cartridge,
        };
        c64.Reset();
        c64.RunFrame();
        (forPort, forCpu, taken, firstForPort, firstForCpu, cycle) = (0, 0, 0, -1, -1, 0);

        c64.RunFrame();

        Assert.Equal(21 * 5, forCpu);
        Assert.Equal((21 * 5) - 1, forPort);
        Assert.Equal(firstForCpu + 1, firstForPort);
        Assert.Equal(21 * 2, taken);
    }

    // The whole arrangement at once: a program sets up the registers at
    // $DF00, the unit takes the bus and copies the program's own first
    // sixteen bytes out of the KERNAL area, and the CPU carries on
    // afterwards exactly sixteen cycles late.
    [Fact]
    public void RamExpansionUnitCopiesABlockWhileTheCpuWaits()
    {
        byte[] program =
        [
            0xA9, 0x00,        // LDA #$00
            0x8D, 0x02, 0xDF,  // STA $DF02
            0x8D, 0x04, 0xDF,  // STA $DF04
            0x8D, 0x05, 0xDF,  // STA $DF05
            0x8D, 0x08, 0xDF,  // STA $DF08
            0xA9, 0xE0,        // LDA #$E0
            0x8D, 0x03, 0xDF,  // STA $DF03   (from $E000)
            0xA9, 0x02,        // LDA #$02
            0x8D, 0x06, 0xDF,  // STA $DF06   (to bank 2)
            0xA9, 0x10,        // LDA #$10
            0x8D, 0x07, 0xDF,  // STA $DF07   (16 bytes)
            0xA9, 0x90,        // LDA #$90
            0x8D, 0x01, 0xDF,  // STA $DF01   (go)
            0xAD, 0x00, 0xDF,  // LDA $DF00
            0x85, 0x03,        // STA $03
            0xA9, 0x01,        // LDA #$01
            0x85, 0x02,        // STA $02
            0x4C, 0x2B, 0xE0,  // JMP *
        ];
        var unit = new RamExpansionUnit(512);
        var with = new Commodore64(RomsWithProgram(program)) { Cartridge = unit };
        var without = new Commodore64(RomsWithProgram(program));
        with.Reset();
        without.Reset();

        with.Memory.Ram[0x0002] = 0;
        without.Memory.Ram[0x0002] = 0;

        var cycles = 0;
        while (with.Memory.Ram[0x0002] == 0 && cycles < 1_000)
        {
            with.Tick();
            cycles++;
        }

        var cyclesWithout = 0;
        while (without.Memory.Ram[0x0002] == 0 && cyclesWithout < 1_000)
        {
            without.Tick();
            cyclesWithout++;
        }

        Assert.Equal(program[..16], unit.Memory.Slice(0x20000, 16).ToArray());
        Assert.Equal(0x50, with.Memory.Ram[0x0003]);
        Assert.Equal(cyclesWithout + 16, cycles);
    }

    // With nothing plugged in, $DF00 is an empty address like any other
    // in that page.
    [Fact]
    public void UnpluggingTheUnitTakesItsRegistersAway()
    {
        var c64 = new Commodore64(RomsWithProgram(0x4C, 0x00, 0xE0)) { Cartridge = new RamExpansionUnit(512) };
        c64.Reset();
        c64.Run(10);
        Assert.Equal(0xF8, c64.Memory.Read(0xDF06));

        c64.Cartridge = null;
        c64.Reset();
        c64.Run(10);

        Assert.NotEqual(0xF8, c64.Memory.Read(0xDF06));
    }

    // An ordinary cartridge leaves the KERNAL in charge. Early in its
    // startup the KERNAL looks at $8004 for the letters CBM80, and if
    // they're there it jumps to wherever the two bytes at $8000 say
    // instead of starting BASIC. This needs the real KERNAL to do the
    // looking.
    [Fact]
    public void KernalHandsOverToACartridgeThatSignsItself()
    {
        var roms = LocalRoms.RequireC64();
        var rom = new byte[0x2000];
        byte[] header = [0x09, 0x80, 0x09, 0x80, 0xC3, 0xC2, 0xCD, 0x38, 0x30];
        header.CopyTo(rom, 0);
        GreenBorder.CopyTo(rom, 0x0009);
        rom[0x000F] = 0x0E;
        rom[0x0010] = 0x80;
        var image = new CrtBuilder(0, exromLine: false, gameLine: true).Chip(0, 0x8000, rom).Build();

        var c64 = new Commodore64(roms) { Cartridge = Cartridge.FromCrt(CrtFile.Parse(image)) };
        c64.Reset();
        c64.Run(200_000);

        Assert.Equal(0x05, c64.Vic.Read(0xD020) & 0x0F);
        Assert.InRange(c64.Cpu.PC, 0x800E, 0x8011);
    }

    // Without the signature the same cartridge is ignored and BASIC
    // starts as usual, with 8K less memory to its name.
    [Fact]
    public void KernalIgnoresACartridgeThatDoesNotSignItself()
    {
        var roms = LocalRoms.RequireC64();
        var image = new CrtBuilder(0, exromLine: false, gameLine: true).Chip(0, 0x8000, 0x2000, 0x00).Build();

        var c64 = new Commodore64(roms) { Cartridge = Cartridge.FromCrt(CrtFile.Parse(image)) };
        c64.Reset();
        c64.Run(3_000_000);

        Assert.Equal("READY.", Screen.Row(c64.Memory, 5));
        Assert.Contains("30719 BASIC BYTES FREE", Screen.Row(c64.Memory, 3), StringComparison.Ordinal);
    }

    // A stand-in KERNAL that counts in $02 forever, with an interrupt
    // handler that leaves a mark in $03 and never returns to be
    // interrupted again.
    private static C64RomSet CountingKernal() => RomsWithProgram(
        [
            0x58,              // CLI
            0xE6, 0x02,        // INC $02
            0x4C, 0x01, 0xE0,  // JMP back to the INC
        ],
        irqHandler:
        [
            0xE6, 0x03,        // INC $03
            0x4C, 0x02, 0xF0,  // JMP *
        ]);

    private static C64RomSet RomsWithProgram(params byte[] program) => RomsWithProgram(program, irqHandler: []);

    // The program goes at $E000, where the reset vector points, and the
    // interrupt handler at $F000.
    private static C64RomSet RomsWithProgram(byte[] program, byte[] irqHandler)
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
