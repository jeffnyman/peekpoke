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
