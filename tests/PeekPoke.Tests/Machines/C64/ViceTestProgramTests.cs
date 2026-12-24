using System.Collections.Concurrent;

using PeekPoke.Machines.C64;
using PeekPoke.Media;

namespace PeekPoke.Tests.Machines.C64;

/// <summary>
/// Runs video chip test programs from the VICE project's collection: small
/// programs, most of them checked against real machines, that each poke at
/// one corner of the chip's timing and report whether it behaved.
/// </summary>
/// <remarks>
/// <para>
/// These are test programs, not emulator code, and they're used here the
/// way any C64 program would be: loaded and run. The collection doesn't
/// state a license, so none of it is in this repo. The fetch script pulls
/// the handful of directories used here into the test data directory. The
/// programs start from BASIC, so they need the original ROMs too, which
/// means none of this runs in CI.
/// </para>
/// <para>
/// The collection has a convention for reporting a result without anyone
/// having to look at the screen: the program writes to $D7FF, an address
/// nothing in a stock machine listens to. Zero means it passed.
/// </para>
/// </remarks>
public sealed class ViceTestProgramTests
{
    private const ushort ResultRegister = 0xD7FF;

    // The programs are named here, not discovered on disk, on purpose. If
    // one went missing from the download, a test should fail, not quietly
    // get shorter.
    private static readonly string[] Programs =
    [
        "colorram/test.prg",
        "phi1timing/phi1timing.prg",
        "vspbug/vsp_bug.prg",
        "spritecollisions/sprite-gfx-collision-cycle.prg",
        "spritecollisions/sprite-sprite-collision-cycle.prg",
        "spritecollisions/sprite-sprite.prg",
        "spritecollisions/sprite-sprite-hi-hi.prg",
        "spritecollisions/sprite-sprite-mc-hi.prg",
        "spritecollisions/sprite-sprite-hi-mc.prg",
        "spritecollisions/sprite-sprite-mc-mc.prg",
        "spritecollisions/sprite-gfx-hi-hi.prg",
        "spritecollisions/sprite-gfx-mc-hi.prg",
        "spritecollisions/sprite-gfx-hi-mc.prg",
        "spritecollisions/sprite-gfx-mc-mc.prg",
        "spritecollclear/bug2135.prg",
        "spriterestart/spriterestart.prg",
        "spritesteal/spritesteal.prg",
        "spritevssprite/spritevssprite.prg",
        "spritex/demusinterruptus.prg",
        "spritex/testsuite.prg",
        "spritey/spritey.prg",
    ];

    // These scan a whole frame a position at a time. The two at the end
    // try every pair of sprites at every X position, one frame each, which
    // comes to about 280 million cycles apiece. They only run when asked
    // for.
    private static readonly string[] SlowPrograms =
    [
        "split-tests/bascan/bascan.prg",
        "split-tests/spritescan/spritescan.prg",
        "spritegap/spritegap2.prg",
        "spritegap/spritegap3.prg",
    ];

    [Fact]
    public void VideoChipProgramsPass() => RunAll(Programs, budget: 40_000_000);

    [Fact]
    public void SlowVideoChipProgramsPass()
    {
        if (Environment.GetEnvironmentVariable("PEEKPOKE_SLOW_TESTS") != "1")
        {
            Assert.Skip("Takes a while. Set PEEKPOKE_SLOW_TESTS=1 to run it.");
        }

        RunAll(SlowPrograms, budget: 320_000_000);
    }

    private static void RunAll(string[] names, long budget)
    {
        var roms = LocalRoms.RequireC64();
        var programs = names.ToDictionary(name => name, LoadProgram);
        var complaints = new ConcurrentDictionary<string, string>();

        Parallel.ForEach(programs, program =>
        {
            if (Run(roms, program.Value, budget) is { } complaint)
            {
                complaints[program.Key] = complaint;
            }
        });

        Assert.True(
            complaints.IsEmpty,
            $"{complaints.Count} of {names.Length} programs didn't pass."
            + Environment.NewLine
            + string.Join(
                Environment.NewLine,
                complaints.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}:{Environment.NewLine}{pair.Value}")));
    }

    private static PrgFile LoadProgram(string name) =>
        PrgFile.Parse(File.ReadAllBytes(TestData.Require(["vice-testprogs", "VICII", .. name.Split('/')])));

    // Returns nothing if the program reported success, or what it reported
    // and what was on the screen if it didn't.
    private static string? Run(C64RomSet roms, PrgFile program, long budget)
    {
        var c64 = new Commodore64(roms) { FileSource = new SingleFileSource(program) };

        int? result = null;
        c64.Memory.IoWritten = (address, value) =>
        {
            if (address == ResultRegister)
            {
                result ??= value;
            }
        };

        while (Screen.Row(c64.Memory, 5) != "READY.")
        {
            if (c64.Cycles > 5_000_000)
            {
                return "The machine never got to its prompt.";
            }

            c64.Run(10_000);
        }

        Typist.Type(c64, "LOAD\"*\",8\n");
        c64.Run(200_000);
        Typist.Type(c64, "RUN\n");

        var deadline = c64.Cycles + budget;
        while (result is null && c64.Cycles < deadline)
        {
            c64.Run(20_000);
        }

        if (result == 0)
        {
            return null;
        }

        var verdict = result is null ? "It never reported a result." : $"It reported {result:X2} (hex).";
        return string.Join(
            Environment.NewLine,
            Screen.AllRows(c64.Memory).Where(row => row.Length > 0).Select(row => "    " + row).Prepend("    " + verdict));
    }
}
