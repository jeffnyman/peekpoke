using System.Collections.Concurrent;

using PeekPoke.Machines.C64;
using PeekPoke.Media;

namespace PeekPoke.Tests.Machines.C64;

/// <summary>
/// Runs video and sound chip test programs from the VICE project's
/// collection: small programs, most of them checked against real machines,
/// that each poke at one corner of a chip and report whether it behaved.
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
        "VICII/colorram/test.prg",
        "VICII/phi1timing/phi1timing.prg",
        "VICII/vspbug/vsp_bug.prg",
        "VICII/spritecollisions/sprite-gfx-collision-cycle.prg",
        "VICII/spritecollisions/sprite-sprite-collision-cycle.prg",
        "VICII/spritecollisions/sprite-sprite.prg",
        "VICII/spritecollisions/sprite-sprite-hi-hi.prg",
        "VICII/spritecollisions/sprite-sprite-mc-hi.prg",
        "VICII/spritecollisions/sprite-sprite-hi-mc.prg",
        "VICII/spritecollisions/sprite-sprite-mc-mc.prg",
        "VICII/spritecollisions/sprite-gfx-hi-hi.prg",
        "VICII/spritecollisions/sprite-gfx-mc-hi.prg",
        "VICII/spritecollisions/sprite-gfx-hi-mc.prg",
        "VICII/spritecollisions/sprite-gfx-mc-mc.prg",
        "VICII/spritecollclear/bug2135.prg",
        "VICII/spriterestart/spriterestart.prg",
        "VICII/spritesteal/spritesteal.prg",
        "VICII/spritevssprite/spritevssprite.prg",
        "VICII/spritex/demusinterruptus.prg",
        "VICII/spritex/testsuite.prg",
        "VICII/spritey/spritey.prg",
    ];

    // These scan a whole frame a position at a time. The two at the end
    // try every pair of sprites at every X position, one frame each, which
    // comes to about 280 million cycles apiece. They only run when asked
    // for.
    private static readonly string[] SlowPrograms =
    [
        "VICII/split-tests/bascan/bascan.prg",
        "VICII/split-tests/spritescan/spritescan.prg",
        "VICII/spritegap/spritegap2.prg",
        "VICII/spritegap/spritegap3.prg",
    ];

    // The sound chip's programs. Where a program comes in a version for
    // each of the two kinds of SID, these are the ones for the older kind,
    // the 6581, since that's the one this is.
    private static readonly string[] SoundPrograms =
    [
        "SID/busvalue/busvalue.prg",
        "SID/detect/detect-2-old.prg",
        "SID/detectmirrors/main.prg",
        "SID/env_test/env_test_adra_1.prg",
        "SID/env_test/env_test_adra_2.prg",
        "SID/env_test/env_test_ar_1.prg",
        "SID/env_test/env_test_ar_2.prg",
        "SID/env_test/env_test_ar_3.prg",
        "SID/env_test/env_test_ra_0000.prg",
        "SID/env_test/env_test_ra_0100.prg",
        "SID/env_test/env_test_ra_ff00.prg",
        "SID/envelope/lft-adsr-test.prg",
        "SID/envelope/testADSRDelayBug.prg",
        "SID/envelope/testFlip00toFF.prg",
        "SID/envelope/testFlipFFto00.prg",
        "SID/exp_counter_reset/env_test_exr.prg",
        "SID/osc3-wave0/osc3-wave0.prg",
        "SID/oscinit/allinit.prg",
        "SID/oscinit/noiseinit.prg",
        "SID/oscinit/oscinit.prg",
        "SID/resid-test/envsustain.prg",
        "SID/ringmod/ringmodtest.prg",
        "SID/waveforms/waveforms-10-6581.prg",
        "SID/waveforms/waveforms-20-6581.prg",
        "SID/waveforms/waveforms-40-6581.prg",
        "SID/writedelay/writedelay.prg",
    ];

    // These take their time. Several wait for the noise generator to
    // settle, which on a real chip can take seconds, and the last one
    // does that over and over.
    private static readonly string[] SlowSoundPrograms =
    [
        "SID/noisewriteback/noise_writeback_test1-old.prg",
        "SID/noisewriteback/noise_writeback_test2-old.prg",
        "SID/resid-test/envdelay.prg",
        "SID/resid-test/envrate.prg",
        "SID/resid-test/envtime.prg",
        "SID/resid-test/noisetest.prg",
        "SID/resid-test/oscsample0-6581.prg",
        "SID/resid-test/oscsample1-6581.prg",
        "SID/waveforms/waveforms-80-6581.prg",
    ];

    [Fact]
    public void SoundChipProgramsPass() => RunAll(SoundPrograms, budget: 10_000_000);

    [Fact]
    public void SlowSoundChipProgramsPass()
    {
        if (Environment.GetEnvironmentVariable("PEEKPOKE_SLOW_TESTS") != "1")
        {
            Assert.Skip("Takes a while. Set PEEKPOKE_SLOW_TESTS=1 to run it.");
        }

        RunAll(SlowSoundPrograms, budget: 160_000_000);
    }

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
        PrgFile.Parse(File.ReadAllBytes(TestData.Require(["vice-testprogs", .. name.Split('/')])));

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
