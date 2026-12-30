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

    [Fact]
    public void AProgramSavedToABlankTapeLoadsBackFromIt()
    {
        var c64 = Booted(TapFile.Blank().ToBytes());
        Typist.Type(c64, "10 PRINT\"KEPT ON TAPE\"\n");

        Typist.Type(c64, "SAVE\"KEEPER\"\n");
        RunUntil(c64, () => OnScreen(c64, "PRESS RECORD & PLAY ON TAPE"));
        c64.Datasette.Record();
        RunUntil(c64, () => OnScreen(c64, "SAVING KEEPER") && LastPromptRow(c64) > 8);
        c64.Datasette.Stop();

        Assert.True(c64.Datasette.Changed);

        // The KERNAL only ever writes three lengths of pulse, give or
        // take a few cycles, apart from the gaps where it stops to
        // think. The tape should hold those three and nothing in
        // between, which it wouldn't if the pulses were being timed from
        // the wrong edge: then they come out around $38 and $4B.
        var tape = c64.Datasette.Tape!;
        var odd = 0;
        foreach (var pulse in tape.Pulses)
        {
            var units = pulse / 8;
            if (units is not ((>= 0x2A and <= 0x33) or (>= 0x3E and <= 0x46) or (>= 0x52 and <= 0x5A)))
            {
                odd++;
            }
        }

        Assert.True(tape.Pulses.Length > 30_000, $"Only {tape.Pulses.Length} pulses were recorded.");
        Assert.True(odd < 10, $"{odd} of {tape.Pulses.Length} pulses weren't one of the KERNAL's three lengths.");

        // Now a fresh machine, and the tape by way of a file.
        var other = Booted(tape.ToBytes());
        Typist.Type(other, "LOAD\n");
        RunUntil(other, () => OnScreen(other, "PRESS PLAY ON TAPE"));
        other.Datasette.Play();
        RunUntil(other, () => LastPromptRow(other) > 5);

        Assert.True(OnScreen(other, "FOUND KEEPER"));
        Assert.False(OnScreen(other, "ERROR"));

        Typist.Type(other, "RUN\n");
        RunUntil(other, () => Screen.AllRows(other.Memory).Contains("KEPT ON TAPE"));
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
