using PeekPoke.Machines.C64;
using PeekPoke.Media;
using PeekPoke.Tests.Media;

namespace PeekPoke.Tests.Machines.C64;

/// <summary>
/// Loads from tape the way it was always done: the KERNAL asks for PLAY,
/// then sits timing pulses off the cassette deck. These need the original
/// C64 ROMs, so they're skipped wherever those aren't available, which
/// includes CI.
/// </summary>
public sealed class TapeLoadTests
{
    // Two minutes of machine time. Tape is slower than disk.
    private const long Budget = 120_000_000;

    // 10 PRINT"FROM TAPE", as BASIC keeps it in memory at $0801.
    private static readonly byte[] Listing =
    [
        0x12, 0x08, 0x0A, 0x00, 0x99, 0x22, .. "FROM TAPE"u8, 0x22, 0x00, 0x00, 0x00,
    ];

    [Fact]
    public void ABasicProgramLoadsFromTapeAndRuns()
    {
        var c64 = Booted(new TapBuilder().Program("HELLO", 0x0801, Listing).Build());

        Typist.Type(c64, "LOAD\n");
        RunUntil(c64, () => OnScreen(c64, "PRESS PLAY ON TAPE"));
        Assert.False(c64.Datasette.Turning);

        c64.Datasette.Play();
        RunUntil(c64, () => c64.Datasette.Turning);
        var started = c64.Cycles;
        RunUntil(c64, () => LastPromptRow(c64) > 5);

        Assert.True(OnScreen(c64, "FOUND HELLO"));
        Assert.True(OnScreen(c64, "LOADING"));
        Assert.False(OnScreen(c64, "ERROR"));
        Assert.Equal(Listing, c64.Memory.Ram.Slice(0x0801, Listing.Length).ToArray());

        // The header's leader alone is ten seconds of tape.
        Assert.True(c64.Cycles - started > 15_000_000, "The load was too quick to have come off a tape.");

        // The KERNAL stops the motor when it's done. PLAY is still down.
        Assert.False(c64.Datasette.Turning);
        Assert.True(c64.Datasette.PlayPressed);

        Typist.Type(c64, "RUN\n");
        RunUntil(c64, () => Screen.AllRows(c64.Memory).Contains("FROM TAPE"));
    }

    [Fact]
    public void ACodeFileLoadsToItsOwnAddress()
    {
        var c64 = Booted(new TapBuilder().Program("CODE", 0xC000, [0xA9, 0x02, 0x60], type: 3).Build());

        Typist.Type(c64, "LOAD\"CODE\",1,1\n");
        RunUntil(c64, () => OnScreen(c64, "PRESS PLAY ON TAPE"));
        c64.Datasette.Play();
        RunUntil(c64, () => LastPromptRow(c64) > 5);

        Assert.False(OnScreen(c64, "ERROR"));
        Assert.Equal([0xA9, 0x02, 0x60], c64.Memory.Ram.Slice(0xC000, 3).ToArray());
    }

    [Fact]
    public void TheSecondProgramOnATapeIsFoundByName()
    {
        var c64 = Booted(new TapBuilder()
            .Program("FIRST", 0xC000, [0x11, 0x22], type: 3)
            .Program("SECOND", 0xC100, [0x33, 0x44, 0x55], type: 3)
            .Build());

        Typist.Type(c64, "LOAD\"SECOND\",1,1\n");
        RunUntil(c64, () => OnScreen(c64, "PRESS PLAY ON TAPE"));
        c64.Datasette.Play();
        RunUntil(c64, () => LastPromptRow(c64) > 5);

        Assert.True(OnScreen(c64, "FOUND FIRST"));
        Assert.True(OnScreen(c64, "FOUND SECOND"));
        Assert.Equal([0x33, 0x44, 0x55], c64.Memory.Ram.Slice(0xC100, 3).ToArray());
        Assert.Equal(0x00, c64.Memory.Ram[0xC000]);
    }

    [Fact]
    public void WithPlayAlreadyDownTheKernalDoesNotAsk()
    {
        var c64 = Booted(new TapBuilder().Program("CODE", 0xC000, [0xA9, 0x02, 0x60], type: 3).Build());
        c64.Datasette.Play();

        Typist.Type(c64, "LOAD\"CODE\",1,1\n");
        RunUntil(c64, () => LastPromptRow(c64) > 5);

        Assert.False(OnScreen(c64, "PRESS PLAY ON TAPE"));
        Assert.Equal([0xA9, 0x02, 0x60], c64.Memory.Ram.Slice(0xC000, 3).ToArray());
    }

    private static bool OnScreen(Commodore64 c64, string text) =>
        Screen.AllRows(c64.Memory).Any(row => row.Contains(text, StringComparison.Ordinal));

    private static int LastPromptRow(Commodore64 c64) =>
        Screen.AllRows(c64.Memory).ToList().LastIndexOf("READY.");

    private static Commodore64 Booted(byte[] tape)
    {
        var c64 = new Commodore64(LocalRoms.RequireC64());
        c64.Datasette.Tape = TapFile.Parse(tape);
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
                    $"Gave up with the CPU at {c64.Cpu.PC:X4} and the tape at pulse {c64.Datasette.Position}. The screen showed:"
                    + Environment.NewLine
                    + string.Join(Environment.NewLine, Screen.AllRows(c64.Memory).Where(row => row.Length > 0)));
            }

            c64.Run(10_000);
        }
    }
}
