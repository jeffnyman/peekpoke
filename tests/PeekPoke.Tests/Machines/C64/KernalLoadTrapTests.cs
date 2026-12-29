using PeekPoke.Machines.C64;
using PeekPoke.Media;

namespace PeekPoke.Tests.Machines.C64;

/// <summary>
/// Checks the quick-load trap against a made-up KERNAL that has nothing in
/// it but three entry points, two of which only write down what they're
/// told in the documented places. That's the point: the trap should need
/// nothing else.
/// </summary>
public sealed class KernalLoadTrapTests
{
    private const ushort NameAddress = 0xC100;
    private const ushort CallerAddress = 0x4000;

    // Where the test program leaves its results.
    private const int EndLow = 0x02;
    private const int EndHigh = 0x03;
    private const int KernalRan = 0x04;
    private const int ResultA = 0x05;
    private const int ResultFlags = 0x06;
    private const int Finished = 0x07;

    private static readonly PrgFile Program = new(0x6000, [0x11, 0x22, 0x33, 0x44]);

    [Fact]
    public void LoadWithANonzeroSecondaryAddressGoesWhereTheFileSays()
    {
        var c64 = MachineThatLoads(device: 8, secondaryAddress: 1);
        c64.FileSource = new SingleFileSource(Program);

        c64.Run(200);

        Assert.Equal(1, c64.Memory.Ram[Finished]);
        Assert.Equal([0x11, 0x22, 0x33, 0x44], c64.Memory.Ram.Slice(0x6000, 4).ToArray());
        Assert.Equal(0, c64.Memory.Ram[KernalRan]);
    }

    [Fact]
    public void LoadWithASecondaryAddressOfZeroGoesWhereTheCallerSays()
    {
        var c64 = MachineThatLoads(device: 8, secondaryAddress: 0);
        c64.FileSource = new SingleFileSource(Program);

        c64.Run(200);

        Assert.Equal([0x11, 0x22, 0x33, 0x44], c64.Memory.Ram.Slice(CallerAddress, 4).ToArray());
        Assert.Equal(0x00, c64.Memory.Ram[0x6000]);
    }

    [Theory]
    [InlineData(1, 0x6004)]
    [InlineData(0, CallerAddress + 4)]
    public void SuccessfulLoadReturnsCarryClearAndTheAddressPastTheEnd(byte secondaryAddress, int expectedEnd)
    {
        var c64 = MachineThatLoads(device: 8, secondaryAddress);
        c64.FileSource = new SingleFileSource(Program);

        c64.Run(200);

        Assert.Equal(expectedEnd, c64.Memory.Ram[EndLow] | (c64.Memory.Ram[EndHigh] << 8));
        Assert.Equal(0, c64.Memory.Ram[ResultFlags] & 0x01);
    }

    // A program that unpacks itself when it starts often finds its own
    // end by looking where the KERNAL left it rather than asking.
    [Theory]
    [InlineData(1, false, 0x6004)]
    [InlineData(0, false, CallerAddress + 4)]
    [InlineData(1, true, 0x6004)]
    public void TheAddressPastTheEndIsLeftWhereTheKernalLeavesIt(byte secondaryAddress, bool verify, int expectedEnd)
    {
        var c64 = MachineThatLoads(device: 8, secondaryAddress, verify: verify);
        c64.FileSource = new SingleFileSource(Program);

        c64.Run(200);

        Assert.Equal(expectedEnd, c64.Memory.Ram[0xAE] | (c64.Memory.Ram[0xAF] << 8));
    }

    [Fact]
    public void AFileThatIsNotFoundLeavesTheEndAddressAlone()
    {
        var c64 = MachineThatLoads(device: 8, secondaryAddress: 1);
        c64.FileSource = new RecordingSource(null);
        c64.Memory.Ram[0xAE] = 0x34;
        c64.Memory.Ram[0xAF] = 0x12;

        c64.Run(200);

        Assert.Equal(1, c64.Memory.Ram[Finished]);
        Assert.Equal(0x1234, c64.Memory.Ram[0xAE] | (c64.Memory.Ram[0xAF] << 8));
    }

    [Fact]
    public void SourceIsAskedForTheNameTheProgramGave()
    {
        var c64 = MachineThatLoads(device: 8, secondaryAddress: 1, name: "GAME*");
        var source = new RecordingSource(Program);
        c64.FileSource = source;

        c64.Run(200);

        Assert.Equal(["GAME*"], source.Asked);
    }

    // Plenty of programs skip SETLFS and SETNAM and write the device and
    // file name straight into the places the KERNAL keeps them.
    [Fact]
    public void ProgramThatWritesTheKernalVariablesItselfGetsTheFileItNamed()
    {
        var c64 = MachineThatLoads(device: 8, secondaryAddress: 1, name: "NEXT PART", writeVariablesDirectly: true);
        var source = new RecordingSource(Program);
        c64.FileSource = source;

        c64.Run(200);

        Assert.Equal(["NEXT PART"], source.Asked);
        Assert.Equal(1, c64.Memory.Ram[Finished]);
        Assert.Equal([0x11, 0x22, 0x33, 0x44], c64.Memory.Ram.Slice(0x6000, 4).ToArray());
    }

    [Fact]
    public void MissingFileReturnsCarrySetAndTheFileNotFoundError()
    {
        var c64 = MachineThatLoads(device: 8, secondaryAddress: 1);
        c64.FileSource = new RecordingSource(null);

        c64.Run(200);

        Assert.Equal(1, c64.Memory.Ram[Finished]);
        Assert.Equal(1, c64.Memory.Ram[ResultFlags] & 0x01);
        Assert.Equal(4, c64.Memory.Ram[ResultA]);
        Assert.Equal(0, c64.Memory.Ram[KernalRan]);
    }

    [Fact]
    public void VerifyChangesNothingInMemory()
    {
        var c64 = MachineThatLoads(device: 8, secondaryAddress: 1, verify: true);
        c64.FileSource = new SingleFileSource(Program);

        c64.Run(200);

        Assert.Equal(1, c64.Memory.Ram[Finished]);
        Assert.Equal(0x00, c64.Memory.Ram[0x6000]);
        Assert.Equal(0x6004, c64.Memory.Ram[EndLow] | (c64.Memory.Ram[EndHigh] << 8));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(9)]
    public void LoadFromAnotherDeviceIsLeftToTheKernal(byte device)
    {
        var c64 = MachineThatLoads(device, secondaryAddress: 1);
        var source = new RecordingSource(Program);
        c64.FileSource = source;

        c64.Run(200);

        Assert.Equal(1, c64.Memory.Ram[KernalRan]);
        Assert.Empty(source.Asked);
        Assert.Equal(0x00, c64.Memory.Ram[0x6000]);
    }

    [Fact]
    public void WithNoSourceEveryLoadIsLeftToTheKernal()
    {
        var c64 = MachineThatLoads(device: 8, secondaryAddress: 1);

        c64.Run(200);

        Assert.Equal(1, c64.Memory.Ram[KernalRan]);
        Assert.Equal(1, c64.Memory.Ram[Finished]);
    }

    [Fact]
    public void ProgramRunningItsOwnCodeWhereTheKernalWasIsLeftAlone()
    {
        // Copies the fake KERNAL's top page into the RAM under it, switches
        // the KERNAL out, and then makes the same calls. Now it's the
        // program's own code at $FFD5, not the KERNAL's.
        var c64 = MachineThatLoads(device: 8, secondaryAddress: 1, switchKernalOut: true);
        var source = new RecordingSource(Program);
        c64.FileSource = source;

        c64.Run(20_000);

        Assert.Equal(1, c64.Memory.Ram[Finished]);
        Assert.Equal(1, c64.Memory.Ram[KernalRan]);
        Assert.Empty(source.Asked);
    }

    [Fact]
    public void LongFileLoadsAllTheWayToItsEnd()
    {
        var big = new PrgFile(0x6000, Enumerable.Repeat((byte)0x5A, 0x2000).ToArray());
        var c64 = MachineThatLoads(device: 8, secondaryAddress: 1);
        c64.FileSource = new SingleFileSource(big);

        c64.Run(200);

        Assert.Equal(1, c64.Memory.Ram[Finished]);
        Assert.Equal(0x5A, c64.Memory.Ram[0x7FFF]);
        Assert.Equal(0x8000, c64.Memory.Ram[EndLow] | (c64.Memory.Ram[EndHigh] << 8));
    }

    // Builds a machine whose "KERNAL" sets the device and name, calls LOAD,
    // and writes down what came back. The entry points themselves do almost
    // nothing: the first two just return, and LOAD leaves a mark to show it
    // ran and then reports failure.
    private static Commodore64 MachineThatLoads(
        byte device,
        byte secondaryAddress,
        string name = "FILE",
        bool verify = false,
        bool switchKernalOut = false,
        bool writeVariablesDirectly = false)
    {
        var kernal = new byte[C64RomSet.KernalSize];

        byte[] setUpThroughTheKernal =
        [
            0xA9, 0x01,                    // LDA #1        (file number)
            0xA2, device,                  // LDX #device
            0xA0, secondaryAddress,        // LDY #secondary
            0x20, 0xBA, 0xFF,              // JSR SETLFS
            0xA9, (byte)name.Length,       // LDA #length
            0xA2, NameAddress & 0xFF,      // LDX #<name
            0xA0, NameAddress >> 8,        // LDY #>name
            0x20, 0xBD, 0xFF,              // JSR SETNAM
        ];

        byte[] setUpDirectly =
        [
            0xA9, device,                  // LDA #device
            0x85, 0xBA,                    // STA $BA
            0xA9, secondaryAddress,        // LDA #secondary
            0x85, 0xB9,                    // STA $B9
            0xA9, (byte)name.Length,       // LDA #length
            0x85, 0xB7,                    // STA $B7
            0xA9, NameAddress & 0xFF,      // LDA #<name
            0x85, 0xBB,                    // STA $BB
            0xA9, NameAddress >> 8,        // LDA #>name
            0x85, 0xBC,                    // STA $BC
        ];

        byte[] calls =
        [
            .. writeVariablesDirectly ? setUpDirectly : setUpThroughTheKernal,
            0xA9, (byte)(verify ? 1 : 0),  // LDA #0 or #1  (load or verify)
            0xA2, CallerAddress & 0xFF,    // LDX #<address
            0xA0, CallerAddress >> 8,      // LDY #>address
            0x20, 0xD5, 0xFF,              // JSR LOAD
            0x85, ResultA,                 // STA result
            0x86, EndLow,                  // STX end
            0x84, EndHigh,                 // STY end + 1
            0x08,                          // PHP
            0x68,                          // PLA
            0x85, ResultFlags,             // STA flags
            0xE6, Finished,                // INC finished
            0x4C, 0x00, 0xF2,              // JMP $F200     (spin)
        ];

        byte[] copyKernalToRamAndSwitchItOut =
        [
            0xA2, 0x00,                    // LDX #0
            0xBD, 0x00, 0xE0,              // LDA $E000,X   (this routine itself)
            0x9D, 0x00, 0xE0,              // STA $E000,X
            0xBD, 0x00, 0xF1,              // LDA $F100,X   (the LOAD stand-in)
            0x9D, 0x00, 0xF1,              // STA $F100,X
            0xBD, 0x00, 0xF2,              // LDA $F200,X   (the spin)
            0x9D, 0x00, 0xF2,              // STA $F200,X
            0xBD, 0x00, 0xF3,              // LDA $F300,X   (SETLFS and SETNAM)
            0x9D, 0x00, 0xF3,              // STA $F300,X
            0xBD, 0x00, 0xFF,              // LDA $FF00,X   (the entry points)
            0x9D, 0x00, 0xFF,              // STA $FF00,X
            0xE8,                          // INX
            0xD0, 0xDF,                    // BNE back to the first LDA
            0xA9, 0x35,                    // LDA #$35
            0x85, 0x01,                    // STA $01       (KERNAL out, I/O in)
            0xA9, 0x07,                    // LDA #$07
            0x85, 0x00,                    // STA $00       (and make it stick)
            0x4C, 0x00, 0x50,              // JMP $5000     (the calls, in RAM)
        ];

        if (switchKernalOut)
        {
            copyKernalToRamAndSwitchItOut.CopyTo(kernal, 0x0000);
        }
        else
        {
            calls.CopyTo(kernal, 0x0000);
        }

        byte[] loadStandIn = [0xE6, KernalRan, 0x38, 0x60]; // INC mark, SEC, RTS
        loadStandIn.CopyTo(kernal, 0x1100);
        kernal[0x1200] = 0x4C;  // JMP $F200
        kernal[0x1201] = 0x00;
        kernal[0x1202] = 0xF2;
        // SETLFS and SETNAM do what the real ones do and no more: store
        // their registers where the memory map says they go.
        byte[] setLfs = [0x85, 0xB8, 0x86, 0xBA, 0x84, 0xB9, 0x60]; // STA $B8, STX $BA, STY $B9, RTS
        byte[] setNam = [0x85, 0xB7, 0x86, 0xBB, 0x84, 0xBC, 0x60]; // STA $B7, STX $BB, STY $BC, RTS
        setLfs.CopyTo(kernal, 0x1300);
        setNam.CopyTo(kernal, 0x1310);
        byte[] jumpToSetLfs = [0x4C, 0x00, 0xF3];
        byte[] jumpToSetNam = [0x4C, 0x10, 0xF3];
        jumpToSetLfs.CopyTo(kernal, 0x1FBA);
        jumpToSetNam.CopyTo(kernal, 0x1FBD);
        kernal[0x1FD5] = 0x4C;  // LOAD: JMP $F100
        kernal[0x1FD6] = 0x00;
        kernal[0x1FD7] = 0xF1;
        kernal[0x1FFC] = 0x00;  // Reset vector: $E000
        kernal[0x1FFD] = 0xE0;

        var c64 = new Commodore64(new C64RomSet(
            TestRoms.Filled(C64RomSet.BasicSize, TestRoms.BasicFill),
            kernal,
            TestRoms.Filled(C64RomSet.CharacterSize, TestRoms.CharacterFill)));

        System.Text.Encoding.ASCII.GetBytes(name).CopyTo(c64.Memory.Ram[NameAddress..]);
        if (switchKernalOut)
        {
            calls.CopyTo(c64.Memory.Ram[0x5000..]);
        }

        return c64;
    }

    private sealed class RecordingSource(PrgFile? file) : IFileSource
    {
        public List<string> Asked { get; } = [];

        public PrgFile? Find(ReadOnlySpan<byte> name)
        {
            Asked.Add(System.Text.Encoding.ASCII.GetString(name));
            return file;
        }
    }
}
