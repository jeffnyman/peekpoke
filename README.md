# PeekPoke

PeekPoke is a Commodore 64 emulator written in C#, with the Commodore 128 on the list for later. The plan is to ship the core as a NuGet package, so you can drop a C64 into your own .NET project and drive it however you like.

Fair warning: this is early days. The CPU is done and well tested, and the machine boots the original ROMs all the way to the `READY.` prompt. The video chip draws that screen into a frame buffer, along with every graphics mode and all eight sprites, the cursor blinks, and there's a keyboard, so you can type in a BASIC program and run it, or hand the machine a `.prg` file or a `.d64` disk image and `LOAD` from it. There's a small desktop app in the repo that puts all of that in a window. There are two joystick ports as well, the sound chip makes sound, filter and all, and the expansion port takes cartridges and Commodore's RAM Expansion Unit. And there's a true 1541 disk drive, if you have its ROM: a second little computer running Commodore's own drive software, slow loading and all. It saves to disks and formats them as well as reading them.

## What I'm going for

- **A library first.** The core is headless and deterministic. It doesn't open a window, start a thread, or look at the clock. You ask it to run, and it hands you back a frame and some audio. That makes it easy to embed and, just as important to me, easy to test.
- **Cycle-stepped.** Every chip moves forward one cycle at a time. A lot of what makes C64 software interesting depends on exact timing, and that's painful to bolt on afterward.
- **Cleanroom.** I'm building this from datasheets, public hardware documentation, and watching how the real thing behaves. I'm not reading the source of other emulators to get there.

## About the ROMs

PeekPoke doesn't include any Commodore ROMs, and it never will. Those are still under copyright. Instead, the library asks you for them through a ROM provider, so you point it at ROM images you already have.

## Using the library

The package is `PeekPoke`:

```
dotnet add package PeekPoke
```

Then a machine is a few lines. You run it a frame at a time and take the picture and the sound from it:

```csharp
using PeekPoke.Chips;
using PeekPoke.Machines.C64;
using PeekPoke.Roms;

var roms = C64RomSet.Load(new DirectoryRomProvider("roms"));
var c64 = new Commodore64(roms);

var pixels = new int[VicII.FrameWidth * VicII.FrameHeight];
var sound = new float[4096];

c64.RunFrame();
VicIIPalette.ToArgb(c64.Vic.Frame, pixels);
var count = c64.Sid.ReadSamples(sound);
```

There's more in [the package's own readme](src/PeekPoke/PACKAGE.md): keys, joysticks, disks, tapes, and cartridges.

## Building

You'll need the .NET 10 SDK.

```
dotnet build
dotnet test
```

## Running it

The library is the point, but a C64 you can't see isn't much fun, so there's a desktop app under `hosts/`. It's a thin thing: a window, the picture, the sound, and your keyboard. It isn't part of the NuGet package.

```
dotnet run --project hosts/PeekPoke.Desktop
```

It needs the ROMs. It looks for them in a `roms/` directory (in the working directory, next to the app, or anywhere above it, so the top of this repo works), or wherever the `PEEKPOKE_ROMS` environment variable points, or wherever you tell it with `--roms`. If it can't find them, it says so and tells you where it looked.

To run something off a disk, open a `.prg`, `.t64`, `.d64`, or `.g64` from the File menu, drop one on the window, or name one on the command line. That puts it in the drive. Loading it is up to you, the way it always was:

```
LOAD"*",8
RUN
```

That loads at once, because by default there's no drive involved at all: the app catches the C64 asking for a file and hands it over. That's what you want nearly all the time. But some software talks to the drive directly (fast loaders, copy protection), and for that there's the real thing. Pick **True 1541** from the Drive menu and the app plugs in a whole emulated drive, which loads at the speed a 1541 really did, which is to say you can go make coffee. A little light at the bottom of the window shows what the drive's own light is doing and which track the head is over. The true drive needs the 1541's ROM image (16K, named `dos1541` or one of its usual longer names) in with the other ROMs; without it that menu item is grayed out. A `.g64` image, which is a copy of the disk's raw bit stream, only works in the true drive, so opening one switches it on. The true drive writes, too, so `SAVE` works, and so does a game that keeps its high scores on the disk. What it writes stays in memory: the file you opened is never touched. When the drive has written something, the title bar says the disk has changed, and **Save disk as** on the Drive menu writes it out as a `.d64` (or a `.g64`, if that's what it came from or what you name it). **New blank disk** puts an unformatted disk in the drive, which you format the way you always did, with `OPEN15,8,15,"N:NAME,ID":CLOSE15`, and then wait a minute and a half. If you'd rather the drive refused to write, tick **Write-protect the disk**. And if you go to eject, replace, or close the window on a disk or a tape with something on it you haven't saved, the app asks first.

A `.tap` is a tape, and it goes in the cassette deck instead, which is always plugged in. There's no quick way for tape. The C64 reads the tape itself, pulse by pulse, so the tape's own fast loader works and a load takes the minutes it always took. The order matters. First type `LOAD` (or hold Shift and press Esc, which is the C64's SHIFT+RUN/STOP and does the same and runs it). Then, when the screen says `PRESS PLAY ON TAPE`, press F11. Press PLAY at the `READY.` prompt instead and the tape just runs past with nothing reading it, the way it did on the real thing; the app says so if you do, and the cure is Stop, Rewind, and start over. That's the PLAY button, and it's on the Tape menu too, along with Stop, Rewind, and Eject. If the tape loads a short first part and stops at `READY.`, type `RUN` and leave PLAY down: the rest comes off the tape by itself. A counter at the bottom of the window shows how far through the tape you are, and lights up while the tape is moving.

The deck records as well, so `SAVE` to tape works. Pick **New blank tape** from the Tape menu, type `SAVE"NAME"`, and when the screen says `PRESS RECORD & PLAY ON TAPE`, pick **Record**. The screen blanks while it writes, the same as when it reads. When `READY.` comes back, pick **Stop**. As with disks, what was recorded is only in memory until you pick **Save tape as**, which writes a `.tap`. One way this is cruder than real tape: recording wipes everything on the tape after the point it starts from, so record onto a blank tape or onto the end of one.

A `.crt` cartridge image opens the same three ways, and that one does start by itself: the machine resets with the cartridge plugged in, as if you'd pushed it in with the power off. Unplug it again from the Machine menu. Plain 8K and 16K cartridges work, and so do the common designs that switch between banks of ROM (Ocean, Magic Desk, the C64 Game System, Dinamic, and Simons' BASIC). EasyFlash images work too, and a game that saves its high scores into the cartridge can. What it writes stays in memory, the same as with disks and tapes: the file you opened is never touched, the title bar says "(changed)", and Save cartridge as on the Machine menu writes a new `.crt` with the scores in it. Unplug the cartridge, plug in another, or close the window with unsaved scores and the app asks first. Freezer cartridges don't work yet, and the app will tell you if you hand it one of those. The RAM Expansion Unit is in the library, but the app has no way to plug one in yet.

The keyboard works one of two ways, and the Keyboard menu switches between them.

**Keys type what's printed on them.** This is how it starts. Press the key that says `"` and the C64 gets a `"`, even though a C64 types that with shift and 2. The app works out which C64 key it takes and does whatever it has to with shift. This is the one you want for typing BASIC. Two characters have stand-ins, since a PC has no key for them: `^` types the C64's `↑`, and `_` types its `←`.

**Keys are where a C64 has them.** Every key stands for the C64 key in the same spot, whatever its keycap says. This is how the C64 itself thinks about its keyboard, and it's the one you want for games, which care about which keys are down, not which characters they make. Letters and digits are where you'd expect. The rest takes a minute to get used to:

| On the C64 | On your keyboard |
| --- | --- |
| `"` | Shift+2 |
| `+` and `-` | `-` and `=` |
| `@` and `*` | `[` and `]` |
| `:` and `;` | `;` and `'` |
| `=` | `\` |
| `←` | the backquote key |

Some keys don't type a character at all, and those are the same either way:

| On the C64 | On your keyboard |
| --- | --- |
| `↑` | Delete |
| `£` | Insert |
| CLR/HOME | Home |
| INST/DEL | Backspace |
| RUN/STOP | Esc |
| RESTORE | Page Up |
| CTRL | Tab |
| The Commodore key | Left Ctrl |

The arrow keys and F1 through F8 all work. A C64 only has half of those and gets the rest with shift, and the app holds shift down for you.

A real joystick or gamepad works if you have one: plug it in and it steers, before or after the app starts. On a gamepad that's the direction pad or the left stick, with any of the four face buttons to fire. On a joystick it's the stick or the hat switch on top, and every button fires.

Without one, the numeric keypad is the joystick: 8, 4, 6, and 2 for the directions, the corners for diagonals, and 0, 5, or the right Ctrl key to fire. If your keyboard has no keypad, the Joystick menu can hand the job to the arrow keys instead.

The same menu says which port the joystick is plugged into, whichever way you're steering it. It starts in port 2, which is the one most games want. Some want port 1, and the only way to find out is to try, so F12 swaps it to the other port without a trip through the menu.

One thing that will look like a bug and isn't: on a C64 the joystick ports share their wires with the keyboard. Hold the stick over while you type, or plug it into port 1 and wiggle it at the BASIC prompt, and you get garbage characters. The real machine does exactly that.

Sound comes out of whatever your computer plays sound through, and the Sound menu can mute it. It goes through [SDL](https://www.libsdl.org/), which comes along with the app, so there's nothing to install.

## Testing

A good chunk of the test suite leans on third-party test data, and that data is big. The CPU tests alone are about a gigabyte: ten thousand cases for every opcode, each one checked cycle by cycle. None of that lives in this repo. You fetch it once:

```
./scripts/fetch-test-data.ps1
```

That drops everything into `testdata/`, which git ignores. If you skip this step, the tests that need the data are reported as skipped rather than failed. CI doesn't get that courtesy: there, missing data is a failure.

The CPU test data comes from the [SingleStepTests](https://github.com/SingleStepTests/65x02) project.

The same script fetches Wolfgang Lorenz's C64 emulator test suite, which is public domain: a couple of hundred small programs, written and checked on a real C64, that each test one detail of the machine. They're how I know the interrupt timing and the CIA timers match real hardware and not just my reading of the documentation. The part of the suite that covers the machine and its timing runs with everything else. The part that grinds through every opcode takes a good while longer, so it only runs if you set `PEEKPOKE_SLOW_TESTS=1`.

The video chip gets the same treatment from a different source: test programs out of the [VICE project's collection](https://sourceforge.net/p/vice-emu/code/HEAD/tree/testprogs/), fetched by the same script. These are programs that run on a C64, not emulator code, and many carry results measured on real machines. A couple of dozen of them check themselves. They cover sprite timing, collisions, and what the chip does with the bus cycle by cycle. A few of those take a long while and sit behind `PEEKPOKE_SLOW_TESTS=1` as well.

Another 131 can't check themselves, because what they test is what ends up on the screen: split screens, opened borders, scrolling tricks, sprites stretched or recolored halfway across. For those the collection keeps a picture of what a real machine shows, and the test compares the frame PeekPoke drew against it, pixel for pixel. The collection has eight more like that for this chip that don't match yet. They're off by anywhere from six pixels to a few hundred, and the test file says which they are and what's known about why.

The sound chip has its own section of that collection, and 102 of its programs run here too. They can't hear anything, so they stick to what a program can read back from the chip: the third voice's oscillator and envelope. Within that they're thorough, down to which cycle an envelope step lands on. More than half of them are about one strange corner: what happens when you select the noise waveform together with another one, which on a real chip reaches back and changes the noise generator itself.

A few cartridge images in that collection check themselves too. Two of them map out everything the CPU can see with a cartridge in, for every setting of the banking lines, and those pass.

The RAM Expansion Unit has a section there as well, and it's the reason I trust the timing. The unit moves a byte every cycle and has to stop whenever the video chip wants the bus, and exactly which cycle it stops on, and what happens to the byte it was holding, differs between copying in, copying out, swapping, and comparing. The programs carry tables measured on real units, and 66 of them check themselves here, with another 14 compared against pictures. Nine more have tables from a machine with the later video chip, which isn't the one modeled here, and one picture has a line I can't explain. The test file names them.

Selecting several waveforms at once is the one place where the chip stops being digital, and no formula for it exists. What's here is a small model with a handful of numbers fitted to samples of a real chip that ship with those test programs. Against those samples it gets the oscillator's readback right for all but a few values in a few thousand, and for the worst combination (triangle with pulse) about 97 in 100. Real chips don't agree with each other any better than that.

A few tests boot the machine with the original Commodore ROMs, and both of those suites are among them, since their programs lean on the KERNAL and BASIC to print and load. Those aren't in the repo either, for a different reason: they're under copyright. If you have the BASIC, KERNAL, and character ROM images, drop them into a `roms/` directory at the top of the repo, which git also ignores, or point the `PEEKPOKE_ROMS` environment variable at wherever you keep them. Without them, those tests are skipped. CI never has them, so those tests only ever run on a developer's machine.

## License

PeekPoke is released under the [MIT License](LICENSE).
