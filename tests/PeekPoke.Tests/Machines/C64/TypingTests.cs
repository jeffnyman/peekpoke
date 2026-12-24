using PeekPoke.Machines.C64;

namespace PeekPoke.Tests.Machines.C64;

/// <summary>
/// Sits down at the booted machine and types. These need the original ROMs,
/// so they're skipped wherever those aren't available, which includes CI.
/// </summary>
public sealed class TypingTests
{
    private const long Budget = 5_000_000;

    [Fact]
    public void TypedTextShowsUpAtTheCursor()
    {
        var c64 = Booted();

        Typist.Type(c64, "HELLO, WORLD 123");

        Assert.Equal("HELLO, WORLD 123", Screen.Row(c64.Memory, 6));
    }

    [Fact]
    public void ShiftedKeysTypeTheSymbolsPrintedOnTheKeys()
    {
        var c64 = Booted();

        Typist.Type(c64, "!\"#$%&'()<>?");

        Assert.Equal("!\"#$%&'()<>?", Screen.Row(c64.Memory, 6));
    }

    [Fact]
    public void BasicWorksOutASumTypedAtThePrompt()
    {
        var c64 = Booted();

        Typist.Type(c64, "PRINT 6*7\n");
        RunUntil(c64, () => Screen.Row(c64.Memory, 9) == "READY.");

        Assert.Equal("PRINT 6*7", Screen.Row(c64.Memory, 6));
        Assert.Equal(" 42", Screen.Row(c64.Memory, 7));
    }

    [Fact]
    public void ProgramCanBeTypedInAndRun()
    {
        var c64 = Booted();

        Typist.Type(c64, "10 FOR I=1 TO 3\n");
        Typist.Type(c64, "20 PRINT \"LINE\";I\n");
        Typist.Type(c64, "30 NEXT\n");
        Typist.Type(c64, "RUN\n");
        RunUntil(c64, () => Screen.Row(c64.Memory, 14) == "READY.");

        Assert.Equal(
            ["RUN", "LINE 1", "LINE 2", "LINE 3", string.Empty, "READY."],
            Screen.AllRows(c64.Memory).Skip(9).Take(6));
    }

    // The way everybody's first sprite got made: fill the cassette buffer
    // with a solid block, point sprite 0 at it, and switch it on.
    [Fact]
    public void SpriteCanBeSwitchedOnFromBasic()
    {
        const byte Yellow = 7;
        var c64 = Booted();

        Typist.Type(c64, "FOR I=832 TO 894:POKE I,255:NEXT\n");
        c64.Run(1_000_000);
        Typist.Type(c64, "POKE 2040,13:POKE 53287,7\n");
        Typist.Type(c64, "POKE 53248,200:POKE 53249,200:POKE 53269,1\n");
        c64.Run(200_000);
        c64.RunFrame();
        c64.RunFrame();

        var frame = c64.Vic.Frame;
        var left = PeekPoke.Chips.VicII.DisplayLeft + 200 - 24;
        var top = PeekPoke.Chips.VicII.DisplayTop + 200 - 50;
        var lit = 0;
        foreach (var pixel in frame)
        {
            if (pixel == Yellow)
            {
                lit++;
            }
        }

        Assert.Equal(24 * 21, lit);
        Assert.Equal(Yellow, frame[(top * PeekPoke.Chips.VicII.FrameWidth) + left]);
        Assert.Equal(Yellow, frame[((top + 20) * PeekPoke.Chips.VicII.FrameWidth) + left + 23]);
    }

    [Fact]
    public void DeleteKeyRubsOutTheLastCharacter()
    {
        var c64 = Booted();

        Typist.Type(c64, "ABCD");
        Typist.Tap(c64, C64Key.Delete);
        Typist.Tap(c64, C64Key.Delete);

        Assert.Equal("AB", Screen.Row(c64.Memory, 6));
    }

    [Fact]
    public void RunStopBreaksIntoARunningProgram()
    {
        var c64 = Booted();
        Typist.Type(c64, "10 GOTO 10\n");
        Typist.Type(c64, "RUN\n");
        c64.Run(200_000);

        Typist.Tap(c64, C64Key.RunStop);
        RunUntil(c64, () => Screen.Row(c64.Memory, 10) == "READY.");

        Assert.Equal("BREAK IN 10", Screen.Row(c64.Memory, 9));
    }

    // RESTORE goes straight to NMI. The KERNAL's NMI handler checks whether
    // RUN/STOP is down too, and if so it puts the machine back to its
    // start-up state without losing the program: screen cleared, colors
    // reset, and a fresh prompt.
    [Fact]
    public void RunStopAndRestoreTogetherClearTheScreenAndGiveAFreshPrompt()
    {
        var c64 = Booted();
        Typist.Type(c64, "10 GOTO 10\n");
        Typist.Type(c64, "RUN\n");
        c64.Run(200_000);

        Typist.Tap(c64, C64Key.RunStop, C64Key.Restore);
        RunUntil(c64, () => Screen.Row(c64.Memory, 1) == "READY.");

        Assert.Equal(string.Empty, Screen.Row(c64.Memory, 0));
        Assert.All(Screen.AllRows(c64.Memory).Skip(2), row => Assert.Equal(string.Empty, row));

        // The program is still there.
        Typist.Type(c64, "LIST\n");
        RunUntil(c64, () => Screen.Row(c64.Memory, 5) == "READY.");

        Assert.Equal("10 GOTO 10", Screen.Row(c64.Memory, 4));
    }

    [Fact]
    public void RestoreOnItsOwnDoesNothing()
    {
        var c64 = Booted();
        Typist.Type(c64, "ABC");

        Typist.Tap(c64, C64Key.Restore);
        Typist.Type(c64, "DEF");

        Assert.Equal("ABCDEF", Screen.Row(c64.Memory, 6));
    }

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
}
