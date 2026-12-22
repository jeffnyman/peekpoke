# PeekPoke

PeekPoke is a Commodore 64 emulator written in C#, with the Commodore 128 on the list for later. The plan is to ship the core as a NuGet package, so you can drop a C64 into your own .NET project and drive it however you like.

Fair warning: this is the very beginning. Right now the repo is scaffolding and intent. There's nothing to run yet.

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

## License

PeekPoke is released under the [MIT License](LICENSE).
