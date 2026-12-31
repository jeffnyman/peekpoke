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
}
