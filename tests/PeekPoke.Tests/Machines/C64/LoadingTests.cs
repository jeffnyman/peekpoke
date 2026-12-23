using PeekPoke.Machines.C64;
using PeekPoke.Media;

namespace PeekPoke.Tests.Machines.C64;

/// <summary>
/// Loads programs into the booted machine by typing LOAD, the way a person
/// would. These need the original ROMs, so they're skipped wherever those
/// aren't available, which includes CI.
/// </summary>
public sealed class LoadingTests
{
    private const long Budget = 5_000_000;

    // 10 PRINT "LOADED", as BASIC stores it: a pointer to the next line, the
    // line number, the token for PRINT, the text, and a zero to end the
    // line. Two more zeros end the program.
    private static readonly PrgFile BasicProgram = new(
        0x0801,
        [
            0x0F, 0x08,             // next line is at $080F
            0x0A, 0x00,             // line 10
            0x99,                   // PRINT
            0x22, 0x4C, 0x4F, 0x41, 0x44, 0x45, 0x44, 0x22, // "LOADED"
            0x00,
            0x00, 0x00,
        ]);

    // Turns the border red and returns.
    private static readonly PrgFile MachineCode = new(
        0xC000,
        [
            0xA9, 0x02,        // LDA #$02
            0x8D, 0x20, 0xD0,  // STA $D020
            0x60,              // RTS
        ]);

    [Fact]
    public void BasicProgramCanBeLoadedListedAndRun()
    {
        var c64 = Booted();
        c64.FileSource = new SingleFileSource(BasicProgram);

        Typist.Type(c64, "LOAD\"*\",8\n");
        RunUntil(c64, () => LastPromptRow(c64) > 5);
        Typist.Type(c64, "LIST\n");
        RunUntil(c64, () => OnScreen(c64, "10 PRINT\"LOADED\""));
        Typist.Type(c64, "RUN\n");
        RunUntil(c64, () => OnScreen(c64, "LOADED"));

        Assert.DoesNotContain(Screen.AllRows(c64.Memory), row => row.Contains("ERROR", StringComparison.Ordinal));
    }

    [Fact]
    public void BasicProgramLoadsToTheStartOfBasicEvenIfSavedFromSomewhereElse()
    {
        // Without the ",1" BASIC asks for the file to be put at the start of
        // its own memory, whatever address the file carries.
        var c64 = Booted();
        c64.FileSource = new SingleFileSource(new PrgFile(0x1001, BasicProgram.Data));

        Typist.Type(c64, "LOAD\"*\",8\n");
        RunUntil(c64, () => LastPromptRow(c64) > 5);
        Typist.Type(c64, "RUN\n");
        RunUntil(c64, () => OnScreen(c64, "LOADED"));

        Assert.Equal(0x99, c64.Memory.Ram[0x0805]);
    }

    [Fact]
    public void MachineCodeLoadsWhereItWasSavedFromAndCanBeCalled()
    {
        var c64 = Booted();
        c64.FileSource = new SingleFileSource(MachineCode);

        Typist.Type(c64, "LOAD\"CODE\",8,1\n");
        RunUntil(c64, () => LastPromptRow(c64) > 5);

        Assert.Equal(MachineCode.Data.ToArray(), c64.Memory.Ram.Slice(0xC000, MachineCode.Data.Length).ToArray());

        Typist.Type(c64, "NEW\n");
        Typist.Type(c64, "SYS 49152\n");
        RunUntil(c64, () => (c64.Vic.Read(0xD020) & 0x0F) == 0x02);
    }

    [Fact]
    public void MissingFileGetsTheUsualError()
    {
        var c64 = Booted();
        c64.FileSource = new NoFiles();

        Typist.Type(c64, "LOAD\"NOPE\",8\n");

        RunUntil(c64, () => OnScreen(c64, "?FILE NOT FOUND  ERROR"));
    }

    [Fact]
    public void WithNoSourceTheKernalFindsNoDrive()
    {
        var c64 = Booted();

        Typist.Type(c64, "LOAD\"*\",8\n");

        RunUntil(c64, () => OnScreen(c64, "?DEVICE NOT PRESENT  ERROR"));
    }

    [Fact]
    public void DiskDirectoryCanBeLoadedAndListed()
    {
        var c64 = Booted();
        c64.FileSource = TestDisk();

        Typist.Type(c64, "LOAD\"$\",8\n");
        RunUntil(c64, () => LastPromptRow(c64) > 5);
        Typist.Type(c64, "LIST\n");
        RunUntil(c64, () => OnScreen(c64, "662 BLOCKS FREE."));

        Assert.Contains("1    \"HELLO\"            PRG", Screen.AllRows(c64.Memory));
        Assert.Contains("1    \"BORDER\"           PRG", Screen.AllRows(c64.Memory));
    }

    [Fact]
    public void ProgramCanBeLoadedFromADiskByNameAndRun()
    {
        var c64 = Booted();
        c64.FileSource = TestDisk();

        Typist.Type(c64, "LOAD\"HEL*\",8\n");
        RunUntil(c64, () => LastPromptRow(c64) > 5);
        Typist.Type(c64, "RUN\n");

        RunUntil(c64, () => OnScreen(c64, "LOADED"));
    }

    [Fact]
    public void SecondFileOnADiskLoadsToItsOwnAddress()
    {
        var c64 = Booted();
        c64.FileSource = TestDisk();

        Typist.Type(c64, "LOAD\"BORDER\",8,1\n");
        RunUntil(c64, () => LastPromptRow(c64) > 5);

        Assert.Equal(MachineCode.Data.ToArray(), c64.Memory.Ram.Slice(0xC000, MachineCode.Data.Length).ToArray());
    }

    private static D64Image TestDisk() =>
        D64Image.Parse(new Media.D64Builder()
            .WithFile("HELLO", ToBytes(BasicProgram))
            .WithFile("BORDER", ToBytes(MachineCode))
            .Build());

    private static byte[] ToBytes(PrgFile file) =>
        [(byte)file.LoadAddress, (byte)(file.LoadAddress >> 8), .. file.Data];

    private static bool OnScreen(Commodore64 c64, string text) =>
        Screen.AllRows(c64.Memory).Contains(text);

    private static int LastPromptRow(Commodore64 c64) =>
        Screen.AllRows(c64.Memory).ToList().LastIndexOf("READY.");

    private static Commodore64 Booted()
    {
        var c64 = new Commodore64(LocalRoms.RequireC64());
        RunUntil(c64, () => Screen.Row(c64.Memory, 5) == "READY.");
        return c64;
    }

    private static void RunUntil(Commodore64 c64, Func<bool> done)
    {
        var deadline = c64.Cycles + Budget;
        while (!done())
        {
            if (c64.Cycles >= deadline)
            {
                Assert.Fail(
                    $"Gave up after {Budget:N0} cycles with the CPU at ${c64.Cpu.PC:X4}. The screen showed:"
                    + Environment.NewLine
                    + string.Join(Environment.NewLine, Screen.AllRows(c64.Memory)));
            }

            c64.Run(1000);
        }
    }

    private sealed class NoFiles : IFileSource
    {
        public PrgFile? Find(ReadOnlySpan<byte> name) => null;
    }
}
