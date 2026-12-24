# PeekPoke

PeekPoke is a Commodore 64 emulator written in C#, with the Commodore 128 on the list for later. The plan is to ship the core as a NuGet package, so you can drop a C64 into your own .NET project and drive it however you like.

Fair warning: this is early days. The CPU is done and well tested, and the machine boots the original ROMs all the way to the `READY.` prompt. The video chip draws that screen into a frame buffer, along with every graphics mode and all eight sprites, the cursor blinks, and there's a keyboard, so you can type in a BASIC program and run it, or hand the machine a `.prg` file or a `.d64` disk image and `LOAD` from it. But there's no sound yet, no true disk drive, and nothing here puts the picture in a window. For now it's a C64 you drive entirely from code.

## What I'm going for

- **A library first.** The core is headless and deterministic. It doesn't open a window, start a thread, or look at the clock. You ask it to run, and it hands you back a frame and some audio. That makes it easy to embed and, just as important to me, easy to test.
- **Cycle-stepped.** Every chip moves forward one cycle at a time. A lot of what makes C64 software interesting depends on exact timing, and that's painful to bolt on afterward.
- **Cleanroom.** I'm building this from datasheets, public hardware documentation, and watching how the real thing behaves. I'm not reading the source of other emulators to get there.

## About the ROMs

PeekPoke doesn't include any Commodore ROMs, and it never will. Those are still under copyright. Instead, the library asks you for them through a ROM provider, so you point it at ROM images you already have.

## Building

You'll need the .NET 10 SDK.

```
dotnet build
dotnet test
```

## Testing

A good chunk of the test suite leans on third-party test data, and that data is big. The CPU tests alone are about a gigabyte: ten thousand cases for every opcode, each one checked cycle by cycle. None of that lives in this repo. You fetch it once:

```
./scripts/fetch-test-data.ps1
```

That drops everything into `testdata/`, which git ignores. If you skip this step, the tests that need the data are reported as skipped rather than failed. CI doesn't get that courtesy: there, missing data is a failure.

The CPU test data comes from the [SingleStepTests](https://github.com/SingleStepTests/65x02) project.

The same script fetches Wolfgang Lorenz's C64 emulator test suite, which is public domain: a couple of hundred small programs, written and checked on a real C64, that each test one detail of the machine. They're how I know the interrupt timing and the CIA timers match real hardware and not just my reading of the documentation. The part of the suite that covers the machine and its timing runs with everything else. The part that grinds through every opcode takes a good while longer, so it only runs if you set `PEEKPOKE_SLOW_TESTS=1`.

The video chip gets the same treatment from a different source: a couple of dozen test programs out of the [VICE project's collection](https://sourceforge.net/p/vice-emu/code/HEAD/tree/testprogs/), fetched by the same script. These are programs that run on a C64, not emulator code, and several carry results measured on real machines. They cover sprite timing, collisions, and what the chip does with the bus cycle by cycle. A few of them take a long while and sit behind `PEEKPOKE_SLOW_TESTS=1` as well.

A few tests boot the machine with the original Commodore ROMs, and both of those suites are among them, since their programs lean on the KERNAL and BASIC to print and load. Those aren't in the repo either, for a different reason: they're under copyright. If you have the BASIC, KERNAL, and character ROM images, drop them into a `roms/` directory at the top of the repo, which git also ignores, or point the `PEEKPOKE_ROMS` environment variable at wherever you keep them. Without them, those tests are skipped. CI never has them, so those tests only ever run on a developer's machine.

## License

PeekPoke is released under the [MIT License](LICENSE).
