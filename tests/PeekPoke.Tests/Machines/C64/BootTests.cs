using PeekPoke.Chips;
using PeekPoke.Machines.C64;

namespace PeekPoke.Tests.Machines.C64;

/// <summary>
/// Boots the machine with the original ROMs. These are skipped wherever the
/// ROMs aren't available, which includes CI.
/// </summary>
public sealed class BootTests
{
    // A real C64 takes two to three seconds to get to its prompt, and a PAL
    // machine runs just under a million cycles a second. This is generous.
    private const long BootBudget = 5_000_000;

    private const int CyclesPerSecond = 985_248;

    [Fact]
    public void BootsToTheReadyPrompt()
    {
        var c64 = new Commodore64(LocalRoms.RequireC64());

        RunUntil(c64, () => Screen.Row(c64.Memory, 5) == "READY.");

        Assert.Equal(
            [
                string.Empty,
                "    **** COMMODORE 64 BASIC V2 ****",
                string.Empty,
                " 64K RAM SYSTEM  38911 BASIC BYTES FREE",
                string.Empty,
                "READY.",
            ],
            Screen.AllRows(c64.Memory).Take(6));
    }

    [Fact]
    public void BootLeavesTheProcessorPortTheWayTheKernalSetsIt()
    {
        var c64 = new Commodore64(LocalRoms.RequireC64());

        RunUntil(c64, () => Screen.Row(c64.Memory, 5) == "READY.");

        Assert.Equal(0x2F, c64.Memory.Port.Direction);
        Assert.Equal(0x37, c64.Memory.Port.Data);
    }

    [Fact]
    public void ResetBootsTheMachineAgain()
    {
        var c64 = new Commodore64(LocalRoms.RequireC64());
        RunUntil(c64, () => Screen.Row(c64.Memory, 5) == "READY.");
        c64.Memory.Ram.Slice(0x0400, Screen.Columns * Screen.Rows).Clear();

        c64.Reset();
        RunUntil(c64, () => Screen.Row(c64.Memory, 5) == "READY.");

        Assert.Equal("    **** COMMODORE 64 BASIC V2 ****", Screen.Row(c64.Memory, 1));
    }

    // The KERNAL sets a timer on the first CIA to interrupt sixty times a
    // second, and uses it to count time in three bytes at $A0-$A2.
    [Fact]
    public void JiffyClockCountsSixtiethsOfASecond()
    {
        var c64 = new Commodore64(LocalRoms.RequireC64());
        RunUntil(c64, () => Screen.Row(c64.Memory, 5) == "READY.");
        var before = Jiffies(c64);

        c64.Run(CyclesPerSecond);

        Assert.InRange(Jiffies(c64) - before, 59, 61);
    }

    // The same interrupt blinks the cursor: every twenty of them, the
    // character under it flips between itself and its reverse. Under the
    // prompt that's a space (32) and a solid block (160).
    [Fact]
    public void CursorBlinksUnderThePrompt()
    {
        var c64 = new Commodore64(LocalRoms.RequireC64());
        RunUntil(c64, () => Screen.Row(c64.Memory, 5) == "READY.");
        const int CursorCell = 0x0400 + (6 * Screen.Columns);

        var seen = new List<byte>();
        for (var frame = 0; frame < 100; frame++)
        {
            c64.RunFrame();
            var code = c64.Memory.Ram[CursorCell];
            if (seen.Count == 0 || seen[^1] != code)
            {
                seen.Add(code);
            }
        }

        // A hundred PAL frames is two seconds, or 120 interrupts, which is
        // six flips. Count the state it started in and that's seven, or
        // eight if a flip lands right at the edge.
        Assert.InRange(seen.Count, 7, 8);
        Assert.All(seen, code => Assert.True(code is 32 or 160, $"Unexpected screen code {code} under the cursor."));
    }

    [Fact]
    public void KernalLeavesTheVideoChipLookingAtTheBottomOfMemory()
    {
        var c64 = new Commodore64(LocalRoms.RequireC64());

        RunUntil(c64, () => Screen.Row(c64.Memory, 5) == "READY.");

        Assert.Equal(0x03, c64.Cia2.PortA & 0x03);
        Assert.Equal(0x3F, c64.Cia2.Read(0xDD02));
    }

    // Compares the picture against screen memory, one character cell at a
    // time: every cell should show the shape the character ROM holds for
    // that screen code, in that cell's color, on the background color.
    [Fact]
    public void PictureShowsWhatIsInScreenMemory()
    {
        var c64 = new Commodore64(LocalRoms.RequireC64());
        RunUntil(c64, () => Screen.Row(c64.Memory, 5) == "READY.");
        c64.RunFrame();
        c64.RunFrame();

        const byte LightBlue = 14;
        const byte Blue = 6;
        var frame = c64.Vic.Frame;

        Assert.Equal(LightBlue, frame[0]);
        Assert.Equal(LightBlue, frame[^1]);

        // The cursor sits just under the prompt and blinks on its own
        // schedule. If it flips partway through a frame, the picture and
        // screen memory rightly disagree about that one cell, so it's left
        // out.
        const int CursorCell = 6 * Screen.Columns;

        for (var cell = 0; cell < Screen.Columns * Screen.Rows; cell++)
        {
            if (cell == CursorCell)
            {
                continue;
            }

            var code = c64.Memory.Ram[0x0400 + cell];
            var color = c64.Memory.ReadColor((ushort)cell);
            var left = VicII.DisplayLeft + (cell % Screen.Columns * 8);
            var top = VicII.DisplayTop + (cell / Screen.Columns * 8);

            for (var y = 0; y < 8; y++)
            {
                var shape = c64.Memory.ReadVideo((ushort)(0x1000 + (code * 8) + y));
                for (var x = 0; x < 8; x++)
                {
                    var expected = (shape & (0x80 >> x)) != 0 ? color : Blue;
                    var actual = frame[((top + y) * VicII.FrameWidth) + left + x];
                    if (expected != actual)
                    {
                        Assert.Fail(
                            $"Cell {cell} (screen code {code}), pixel ({x}, {y}): expected color {expected} but the picture has {actual}.");
                    }
                }
            }
        }
    }

    private static int Jiffies(Commodore64 c64) =>
        (c64.Memory.Ram[0xA0] << 16) | (c64.Memory.Ram[0xA1] << 8) | c64.Memory.Ram[0xA2];

    private static void RunUntil(Commodore64 c64, Func<bool> done)
    {
        var deadline = c64.Cycles + BootBudget;
        while (!done())
        {
            if (c64.Cycles >= deadline)
            {
                Assert.Fail(
                    $"Gave up after {BootBudget:N0} cycles with the CPU at ${c64.Cpu.PC:X4}"
                    + $"{(c64.Cpu.IsJammed ? " (jammed)" : string.Empty)}. The screen showed:"
                    + Environment.NewLine
                    + string.Join(Environment.NewLine, Screen.AllRows(c64.Memory)));
            }

            c64.Run(1000);
        }
    }
}
