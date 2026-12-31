# PeekPoke

PeekPoke is a Commodore 64 emulator core for .NET. It's a library, not an app: it doesn't open a window, start a thread, or look at the clock. You tell it to run, and it hands you back a picture and some sound. What you do with those is up to you.

This is an early version. It works, and a good deal of real software runs on it, but until it reaches 1.0 the API can still change from one version to the next.

## You bring the ROMs

PeekPoke doesn't include any Commodore ROMs, and it never will, since those are still under copyright. You need the BASIC, KERNAL, and character ROM images from somewhere else, and you hand them over through a ROM provider. One that reads them from a directory comes in the box.

## Running a machine

```csharp
using PeekPoke.Chips;
using PeekPoke.Machines.C64;
using PeekPoke.Roms;

var roms = C64RomSet.Load(new DirectoryRomProvider("roms"));
var c64 = new Commodore64(roms);

var pixels = new int[VicII.FrameWidth * VicII.FrameHeight];
var sound = new float[4096];

while (true)
{
    // One PAL frame, a fiftieth of a second of C64 time.
    c64.RunFrame();

    // The picture, as 32-bit ARGB, 384 by 272.
    VicIIPalette.ToArgb(c64.Vic.Frame, pixels);

    // The sound made along the way: mono, 44,100 samples a second.
    var count = c64.Sid.ReadSamples(sound);

    // Draw the pixels, play the samples, and wait for the next frame.
}
```

The machine never waits for anything, so pacing is yours to do. Run a frame fifty times a second and it's a C64. Run them as fast as you can and it's a test rig.

## Keys and joysticks

```csharp
c64.Keyboard.Press(C64Key.A);
c64.Keyboard.Release(C64Key.A);

c64.Joystick2.Press(JoystickSwitches.Fire);
c64.Joystick2.Release(JoystickSwitches.Fire);
```

The keyboard is the C64's own, key for key. A C64 types `"` with shift and 2, so that's what you press.

## Programs, disks, tapes, and cartridges

```csharp
using PeekPoke.Media;
using PeekPoke.Peripherals;

// A disk image in the drive. LOAD"*",8 takes it from there.
c64.FileSource = D64Image.Parse(File.ReadAllBytes("disk.d64"));

// A .t64, which is a few programs kept in one file. Usually one.
c64.FileSource = T64Image.Parse(File.ReadAllBytes("game.t64"));

// Or one program on its own.
c64.FileSource = new SingleFileSource(PrgFile.Parse(File.ReadAllBytes("game.prg")));

// A cartridge goes in with the power off, so reset after plugging it in.
c64.Cartridge = Cartridge.FromCrt(CrtFile.Parse(File.ReadAllBytes("game.crt")));
c64.Reset();
```

Most cartridges are plain ROM, and the file you plugged in is all there ever is to them. An EasyFlash is flash memory, which games write to for high scores and saved positions, so that one can change while it runs. The cartridge says when it has, and gives itself back as an image to save:

```csharp
if (c64.Cartridge is { Changed: true } cartridge && cartridge.ToCrt() is { } image)
{
    File.WriteAllBytes("game-with-scores.crt", image.ToBytes());
    cartridge.Changed = false;
}
```

The other thing that goes in that port is a RAM Expansion Unit: Commodore's 1700, 1764 and 1750, with 128K, 256K or 512K of extra memory that programs reach through a controller at `$DF00`. It isn't an image, so you just make one. Sizes up to 16 MB work too, for software written for the expanded units.

```csharp
var unit = new RamExpansionUnit(512);
c64.Cartridge = unit;
c64.Reset();

// Its memory is yours to fill beforehand or keep afterwards.
File.WriteAllBytes("expansion.reu", unit.Memory.ToArray());
```

Loading through a `FileSource` is instant, because no drive is involved: the machine catches the C64 asking for a file and hands it over. Software that talks to the drive itself, such as a fast loader, needs the real thing, and that's here too. It wants the 1541's own ROM, and it's as slow as a 1541 was.

```csharp
// A whole 1541 on the serial bus, running its own program.
var drive = Drive1541.Load(new DirectoryRomProvider("roms"));
drive.Disk = GcrDisk.FromD64(D64Image.Parse(File.ReadAllBytes("disk.d64")));

c64.FileSource = null;
c64.Drive = drive;
```

The drive writes, too: `SAVE`, scratching files, formatting, whatever the software asks of it. A disk made from a file starts out write-protected, so nothing changes it by accident. Take the sticker off, and when something has been written, turn the disk back into a file yourself. The library never touches the file system on its own.

```csharp
// Let the drive write to the disk that's in it.
drive.Disk.WriteProtected = false;

// ...later, after a SAVE"NAME",8 has run its course:
if (drive.Disk.Changed)
{
    File.WriteAllBytes("disk.d64", drive.Disk.ToD64());
    drive.Disk.Changed = false;
}

// Or start from a blank disk and format it the way you always did:
// OPEN15,8,15,"N:NAME,ID":CLOSE15
drive.Disk = GcrDisk.Blank();
```

A `.g64` goes back out with `ToG64()`, which keeps the disk's raw bit stream as it is.

Then there's tape. Every machine has a cassette deck plugged in, and a `.tap` file is a tape for it. Nothing is caught and nothing is skipped here: the C64 times the pulses coming off the tape itself, so a fast loader works as well as the KERNAL's own slow one, and a load takes the minutes it always took. The one thing the C64 can't do is press the button, so that's your job.

```csharp
c64.Datasette.Tape = TapFile.Parse(File.ReadAllBytes("game.tap"));

// Type LOAD, and once the screen says PRESS PLAY ON TAPE:
c64.Datasette.Play();
```

`Stop()` lets the button back up and `Rewind()` winds the tape back to the start.

The deck records, too. Put in a blank tape, and when the screen says `PRESS RECORD & PLAY ON TAPE`, do that. Whatever the C64 writes goes onto the tape, and as with disks, turning it back into a file is up to you.

```csharp
c64.Datasette.Tape = TapFile.Blank();

// Type SAVE"NAME", and once the screen says PRESS RECORD & PLAY ON TAPE:
c64.Datasette.Record();

// ...later, when the screen says READY. again:
c64.Datasette.Stop();
if (c64.Datasette.Changed)
{
    File.WriteAllBytes("mine.tap", c64.Datasette.Tape.ToBytes());
    c64.Datasette.Changed = false;
}
```

Recording starts where the tape is and wipes everything after that point, which is cruder than real tape, so record onto a blank one or onto the end.

## What's in it, and what isn't

In: the 6510 with every opcode, documented or not, the VIC-II with all its graphics modes and sprites, cycle for cycle, the SID with its filter, both CIAs, the keyboard, two joysticks, `.prg`, `.t64` and `.d64` loading, `.crt` cartridges of the common kinds, the RAM Expansion Unit, a true 1541 disk drive that reads and writes `.d64` and `.g64` disks, and a cassette deck that plays and records `.tap` tapes.

Not yet: NTSC and the Commodore 128.

The source, the tests, and a small desktop app that puts all of this in a window are at https://github.com/jeffnyman/peekpoke.
