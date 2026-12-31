using System.Collections.Concurrent;

using PeekPoke.Chips;
using PeekPoke.Machines.C64;
using PeekPoke.Media;
using PeekPoke.Peripherals;

namespace PeekPoke.Tests.Machines.C64;

/// <summary>
/// Runs video chip, sound chip and disk drive test programs from the VICE
/// project's collection: small programs, most of them checked against real
/// machines, that each poke at one corner of the hardware and report
/// whether it behaved.
/// </summary>
/// <remarks>
/// <para>
/// These are test programs, not emulator code, and they're used here the
/// way any C64 program would be: loaded and run. The collection doesn't
/// state a license, so none of it is in this repo. The fetch script pulls
/// the directories used here into the test data directory. The programs
/// start from BASIC, so they need the original ROMs too, which means none
/// of this runs in CI.
/// </para>
/// <para>
/// The collection has a convention for reporting a result without anyone
/// having to look at the screen: the program writes to $D7FF, an address
/// nothing in a stock machine listens to. Zero means it passed.
/// </para>
/// <para>
/// Plenty of the video programs can't judge themselves, because what
/// they test is what ends up on the screen. Those write to $D7FF only to
/// say they're done, and the collection keeps a picture of what the screen
/// should look like at that moment. Most of the pictures were made by
/// people comparing against real machines. They're PNG files, 384 by 272
/// pixels, which happens to be the same crop of the raster this chip
/// draws, so the comparison is pixel for pixel with no fiddling.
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
        "VICII/lp-trigger/test2.prg",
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

    // The programs that are checked by picture. The collection has 139 of
    // these for the PAL chip modeled here (the 6569). The eight that
    // aren't in this list don't match yet:
    //
    //   split-tests/modesplit      108 pixels, all in the one character
    //                              cell fetched right after a switch from
    //                              extended color text to multicolor
    //                              bitmap.
    //   spritefetchbug/test-136-2a A sprite caught mid-draw by its own
    //                              fetch. The program's notes say real
    //                              chips disagree with each other here.
    //   vicii_timing (3 programs)  6 pixels of a full-screen picture, in
    //                              the right border.
    //   videomode-v, -w and -x     A handful of pixels each. The notes
    //                              say the pictures were put together by
    //                              hand and may be a pixel off, and the
    //                              one for -w shows colors its program
    //                              never sets.
    private static readonly string[] PicturePrograms =
    [
        "VICII/D011Test/disable-bad.prg",
        "VICII/banking/banking.prg",
        "VICII/border/border-250.prg",
        "VICII/border/border-251.prg",
        "VICII/border/border-252.prg",
        "VICII/border/border-bm-idle.prg",
        "VICII/border/border-bm-ysh.prg",
        "VICII/border/border-bm-ysh2.prg",
        "VICII/border/border-mcbm.prg",
        "VICII/border/hvborder1.prg",
        "VICII/border/hvborder2.prg",
        "VICII/border/vborder-32-08.prg",
        "VICII/border/vborder-32-09.prg",
        "VICII/border/vborder-33-08.prg",
        "VICII/border/vborder-33-09.prg",
        "VICII/border/vborder2-21.prg",
        "VICII/border/vborder2-22.prg",
        "VICII/border/vborder2-35.prg",
        "VICII/border/vborder2-36.prg",
        "VICII/border/vborder2-63.prg",
        "VICII/border/vborder2-64.prg",
        "VICII/colorfetchbug/bitmap.prg",
        "VICII/colorfetchbug/main.prg",
        "VICII/colorfetchbug/main2.prg",
        "VICII/colorfetchbug/main3.prg",
        "VICII/colorfetchbug/main4.prg",
        "VICII/colorsplit/colorsplit.prg",
        "VICII/dentest/den01-48-0.prg",
        "VICII/dentest/den01-48-1.prg",
        "VICII/dentest/den01-48-2.prg",
        "VICII/dentest/den01-49-0.prg",
        "VICII/dentest/den01-49-1.prg",
        "VICII/dentest/den01-49-2.prg",
        "VICII/dentest/den10-48-0.prg",
        "VICII/dentest/den10-48-1.prg",
        "VICII/dentest/den10-48-2.prg",
        "VICII/dentest/den10-51-0.prg",
        "VICII/dentest/den10-51-1.prg",
        "VICII/dentest/den10-51-2.prg",
        "VICII/dentest/den10-51-3.prg",
        "VICII/dentest/denrsel-0.prg",
        "VICII/dentest/denrsel-1.prg",
        "VICII/dentest/denrsel-2.prg",
        "VICII/dentest/denrsel-63.prg",
        "VICII/dentest/denrsel-s0.prg",
        "VICII/dentest/denrsel-s1.prg",
        "VICII/dentest/denrsel-s2.prg",
        "VICII/dentest/denrsel55.prg",
        "VICII/dmadelay/test1-2a-03.prg",
        "VICII/dmadelay/test1-2a-04.prg",
        "VICII/dmadelay/test1-2a-10.prg",
        "VICII/dmadelay/test1-2a-11.prg",
        "VICII/dmadelay/test1-2a-16.prg",
        "VICII/dmadelay/test1-2a-17.prg",
        "VICII/dmadelay/test1-2a-18.prg",
        "VICII/dmadelay/test2-28-05.prg",
        "VICII/dmadelay/test2-28-06.prg",
        "VICII/dmadelay/test2-28-11.prg",
        "VICII/dmadelay/test2-28-12.prg",
        "VICII/dmadelay/test2-28-16.prg",
        "VICII/dmadelay/test2-28-17.prg",
        "VICII/dmadelay/test2-28-18.prg",
        "VICII/dmadelay/test3-28-07.prg",
        "VICII/dmadelay/test3-28-08.prg",
        "VICII/dmadelay/test3-28-13.prg",
        "VICII/dmadelay/test3-28-14.prg",
        "VICII/dmadelay/test3-28-18.prg",
        "VICII/dmadelay/test3-28-19.prg",
        "VICII/dmadelay/test3-28-1a.prg",
        "VICII/fldscroll/fldscroll-20-60.prg",
        "VICII/fldscroll/fldscroll-21-60.prg",
        "VICII/fldscroll/fldscroll-22-60.prg",
        "VICII/fldscroll/fldscroll-29-60.prg",
        "VICII/fldscroll/fldscroll-2A-60.prg",
        "VICII/fldscroll/fldscroll-2B-60.prg",
        "VICII/flibug/blackmail-ee.prg",
        "VICII/flibug/blackmail-fixed.prg",
        "VICII/frodotests/text26.prg",
        "VICII/gfxfetch/gfxfetch.prg",
        "VICII/greydot/greydot.prg",
        "VICII/lp-trigger/test1.prg",
        "VICII/rasterirq/rasterirq_hold.prg",
        "VICII/sb_sprite_fetch/sbsprf24-163.prg",
        "VICII/sb_sprite_fetch/sbsprf24-164.prg",
        "VICII/screenpos/screenpos.prg",
        "VICII/sequencer-bug/bug.prg",
        "VICII/split-tests/fetchsplit/fetchsplit.prg",
        "VICII/spritebug/spritebug-104.prg",
        "VICII/spritebug/spritebug-105.prg",
        "VICII/spritebug/spritebug-106.prg",
        "VICII/spritecrunch/spritecrunch-3b-00.prg",
        "VICII/spritecrunch/spritecrunch-3c-00.prg",
        "VICII/spritecrunch/spritecrunch-3d-00.prg",
        "VICII/spritecrunch/spritecrunch2-07.prg",
        "VICII/spritecrunch/spritecrunch2-08.prg",
        "VICII/spritecrunch/spritecrunch2-09.prg",
        "VICII/spritecrunch/spritecrunch2-25.prg",
        "VICII/spritecrunch/spritecrunch2-26.prg",
        "VICII/spritecrunch/spritecrunch2-27.prg",
        "VICII/spritecrunch/spritecrunch2-28.prg",
        "VICII/spritecrunch/spritecrunch2-29.prg",
        "VICII/spritedma/d017-54.prg",
        "VICII/spritedma/d017-57.prg",
        "VICII/spriteenable/spriteenable1.prg",
        "VICII/spriteenable/spriteenable2.prg",
        "VICII/spriteenable/spriteenable3.prg",
        "VICII/spriteenable/spriteenable4.prg",
        "VICII/spriteenable/spriteenable5.prg",
        "VICII/spritepriorities/test1.prg",
        "VICII/spritesplit/ss-exp-unexp-hires.prg",
        "VICII/spritesplit/ss-exp-unexp-mc.prg",
        "VICII/spritesplit/ss-hires-color.prg",
        "VICII/spritesplit/ss-hires-mc-exp.prg",
        "VICII/spritesplit/ss-hires-mc.prg",
        "VICII/spritesplit/ss-mc-color0.prg",
        "VICII/spritesplit/ss-mc-color1.prg",
        "VICII/spritesplit/ss-mc-color2.prg",
        "VICII/spritesplit/ss-mc-hires-exp.prg",
        "VICII/spritesplit/ss-mc-hires.prg",
        "VICII/spritesplit/ss-pri-exp.prg",
        "VICII/spritesplit/ss-pri-mc-exp.prg",
        "VICII/spritesplit/ss-pri-mc.prg",
        "VICII/spritesplit/ss-pri.prg",
        "VICII/spritesplit/ss-unexp-exp-hires.prg",
        "VICII/spritesplit/ss-unexp-exp-mc.prg",
        "VICII/spritesplit/ss-xpos.prg",
        "VICII/videomode/rmwtest.prg",
        "VICII/videomode/videomode-y.prg",
        "VICII/videomode/videomode-z.prg",
        "VICII/videomode/videomode1.prg",
        "VICII/videomode/videomode2.prg",
    ];

    // The collection's cartridge images that check themselves, and what
    // each should report. Two of them map out what the CPU can see with
    // an 8K and a 16K cartridge plugged in, for every setting of the
    // processor port. The third does the same for an EasyFlash, for every
    // setting of its control register and a few of its banks. The last
    // two are the collection's own check that whatever runs it can tell
    // a pass from a failure.
    private static readonly (string Name, byte Result)[] Cartridges =
    [
        ("C64/carts/8kgame.crt", 0x00),
        ("C64/carts/16kgame.crt", 0x00),
        ("C64/carts/ef-test/ef_test.crt", 0x00),
        ("testbench/selftest/c64-pass.crt", 0x00),
        ("testbench/selftest/c64-fail.crt", 0xFF),
    ];

    // The sound chip's programs. Where a program comes in a version for
    // each of the two kinds of SID, these are the ones for the older kind,
    // the 6581, since that's the one this is.
    //
    // The long run of "check" programs is one suite. Each selects noise
    // along with other waveforms in a different order and checks what
    // that leaves in the noise generator, against what real chips gave.
    // The collection has an older version of the same suite in another
    // directory, which its own test list has retired, and that one isn't
    // run here. Its results agree with these, all but one that its
    // source marks as unstable from chip to chip.
    private static readonly string[] SoundPrograms =
    [
        "SID/busvalue/busvalue.prg",
        "SID/detect/detect-1-old.prg",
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
        "SID/wb_testsuite/noise_writeback_check_8_to_8_old.prg",
        "SID/wb_testsuite/noise_writeback_check_8_to_9_old.prg",
        "SID/wb_testsuite/noise_writeback_check_8_to_A_old.prg",
        "SID/wb_testsuite/noise_writeback_check_8_to_B_old.prg",
        "SID/wb_testsuite/noise_writeback_check_8_to_C_old.prg",
        "SID/wb_testsuite/noise_writeback_check_8_to_D_old.prg",
        "SID/wb_testsuite/noise_writeback_check_8_to_E_old.prg",
        "SID/wb_testsuite/noise_writeback_check_8_to_F_old.prg",
        "SID/wb_testsuite/noise_writeback_check_9_to_8_old.prg",
        "SID/wb_testsuite/noise_writeback_check_9_to_9_old.prg",
        "SID/wb_testsuite/noise_writeback_check_9_to_A_old.prg",
        "SID/wb_testsuite/noise_writeback_check_9_to_B_old.prg",
        "SID/wb_testsuite/noise_writeback_check_9_to_C_old.prg",
        "SID/wb_testsuite/noise_writeback_check_9_to_D_old.prg",
        "SID/wb_testsuite/noise_writeback_check_9_to_E_old.prg",
        "SID/wb_testsuite/noise_writeback_check_9_to_F_old.prg",
        "SID/wb_testsuite/noise_writeback_check_A_to_8_old.prg",
        "SID/wb_testsuite/noise_writeback_check_A_to_9_old.prg",
        "SID/wb_testsuite/noise_writeback_check_A_to_A_old.prg",
        "SID/wb_testsuite/noise_writeback_check_A_to_B_old.prg",
        "SID/wb_testsuite/noise_writeback_check_A_to_C_old.prg",
        "SID/wb_testsuite/noise_writeback_check_A_to_D_old.prg",
        "SID/wb_testsuite/noise_writeback_check_A_to_E_old.prg",
        "SID/wb_testsuite/noise_writeback_check_A_to_F_old.prg",
        "SID/wb_testsuite/noise_writeback_check_B_to_8_old.prg",
        "SID/wb_testsuite/noise_writeback_check_B_to_9_old.prg",
        "SID/wb_testsuite/noise_writeback_check_B_to_A_old.prg",
        "SID/wb_testsuite/noise_writeback_check_B_to_B_old.prg",
        "SID/wb_testsuite/noise_writeback_check_B_to_D_old.prg",
        "SID/wb_testsuite/noise_writeback_check_B_to_E_old.prg",
        "SID/wb_testsuite/noise_writeback_check_B_to_F_old.prg",
        "SID/wb_testsuite/noise_writeback_check_C_to_8_old.prg",
        "SID/wb_testsuite/noise_writeback_check_C_to_9_old.prg",
        "SID/wb_testsuite/noise_writeback_check_C_to_A_old.prg",
        "SID/wb_testsuite/noise_writeback_check_C_to_B_old.prg",
        "SID/wb_testsuite/noise_writeback_check_C_to_C_old.prg",
        "SID/wb_testsuite/noise_writeback_check_C_to_D_old.prg",
        "SID/wb_testsuite/noise_writeback_check_C_to_E_old.prg",
        "SID/wb_testsuite/noise_writeback_check_C_to_F_old.prg",
        "SID/wb_testsuite/noise_writeback_check_D_to_8_old.prg",
        "SID/wb_testsuite/noise_writeback_check_D_to_9_old.prg",
        "SID/wb_testsuite/noise_writeback_check_D_to_A_old.prg",
        "SID/wb_testsuite/noise_writeback_check_D_to_B_old.prg",
        "SID/wb_testsuite/noise_writeback_check_D_to_C_old.prg",
        "SID/wb_testsuite/noise_writeback_check_D_to_D_old.prg",
        "SID/wb_testsuite/noise_writeback_check_D_to_E_old.prg",
        "SID/wb_testsuite/noise_writeback_check_D_to_F_old.prg",
        "SID/wb_testsuite/noise_writeback_check_E_to_8_old.prg",
        "SID/wb_testsuite/noise_writeback_check_E_to_9_old.prg",
        "SID/wb_testsuite/noise_writeback_check_E_to_A_old.prg",
        "SID/wb_testsuite/noise_writeback_check_E_to_B_old.prg",
        "SID/wb_testsuite/noise_writeback_check_E_to_C_old.prg",
        "SID/wb_testsuite/noise_writeback_check_E_to_E_old.prg",
        "SID/wb_testsuite/noise_writeback_check_E_to_F_old.prg",
        "SID/wb_testsuite/noise_writeback_check_F_to_8_old.prg",
        "SID/wb_testsuite/noise_writeback_check_F_to_9_old.prg",
        "SID/wb_testsuite/noise_writeback_check_F_to_A_old.prg",
        "SID/wb_testsuite/noise_writeback_check_F_to_B_old.prg",
        "SID/wb_testsuite/noise_writeback_check_F_to_C_old.prg",
        "SID/wb_testsuite/noise_writeback_check_F_to_D_old.prg",
        "SID/wb_testsuite/noise_writeback_check_F_to_E_old.prg",
        "SID/wb_testsuite/noise_writeback_check_F_to_F_old.prg",
        "SID/writedelay/writedelay.prg",
    ];


    // These take their time. Several wait for the noise generator to
    // settle, which on a real chip can take seconds, some of them over
    // and over, and three wait for a slow oscillator to count halfway
    // around.
    private static readonly string[] SlowSoundPrograms =
    [
        "SID/noisewriteback/noise_writeback_test1-old.prg",
        "SID/noisewriteback/noise_writeback_test2-old.prg",
        "SID/osc_topbit/osc_topbit_test_noise_old.prg",
        "SID/osc_topbit/osc_topbit_test_pulse_old.prg",
        "SID/osc_topbit/osc_topbit_test_triangle_old.prg",
        "SID/resid-test/envdelay.prg",
        "SID/resid-test/envrate.prg",
        "SID/resid-test/envtime.prg",
        "SID/resid-test/noisetest.prg",
        "SID/resid-test/oscsample0-6581.prg",
        "SID/resid-test/oscsample1-6581.prg",
        "SID/waveforms/waveforms-80-6581.prg",
        "SID/wf12nsr/wf12nsr.prg",
    ];

    // Programs for the RAM Expansion Unit, each with the size of unit
    // the collection's own list says to give it. Most of the timing
    // ones carry tables measured on a real unit and compare byte for
    // byte. Left out:
    //
    //   detectsize/detectreu       Loads at $0800 and isn't BASIC, so
    //                              the runner here can't start it.
    //   reutiming2/e, e3, e4, e5,  Their tables are from a machine with
    //   e6, f3, f4, g3, g4         the later video chip, which leaves
    //                              something different on the bus in a
    //                              few places. The same programs with
    //                              tables from the earlier chip, the
    //                              one modeled here, are the -m2 ones,
    //                              and all of those pass.
    private static readonly (string Name, int Kilobytes)[] RamExpansionPrograms =
    [
        ("REU/64ktransfer/toc64.prg", 512),
        ("REU/64ktransfer/toreu.prg", 512),
        ("REU/bonzai/spritetiming.prg", 512),
        ("REU/bonzai/checkchar.prg", 512),
        ("REU/bonzai/reudetect.prg", 512),
        ("REU/colorram/colorram.prg", 512),
        ("REU/cpuport/cpuport.prg", 512),
        ("REU/floatingbus/floating.prg", 256),
        ("REU/floatingbus/floating-a.prg", 256),
        ("REU/floatingbus/floating-b.prg", 256),
        ("REU/floatingbus/floating3a.prg", 256),
        ("REU/floatingbus/floating4a.prg", 256),
        ("REU/floatingbus/floating4b.prg", 256),
        ("REU/floatingbus/floating4c.prg", 256),
        ("REU/floatingbus/floating4d.prg", 256),
        ("REU/ioglitch/ioglitch.prg", 512),
        ("REU/mirrors/mirrors128k.prg", 128),
        ("REU/mirrors/mirrors256k.prg", 256),
        ("REU/mirrors/mirrors512k.prg", 512),
        ("REU/mirrors/mirrors1m.prg", 1024),
        ("REU/mirrors/mirrors2m.prg", 2048),
        ("REU/mirrors/mirrors4m.prg", 4096),
        ("REU/mirrors/mirrors8m.prg", 8192),
        ("REU/mirrors/mirrors16m.prg", 16384),
        ("REU/misc/bitfill-auto.prg", 512),
        ("REU/misc/twoblocks-auto.prg", 512),
        ("REU/misc/twoblocks-ff00-auto.prg", 512),
        ("REU/misc/wheels.prg", 512),
        ("REU/QuickReuTest-1.1.1/quickreu-test1.prg", 512),
        ("REU/QuickReuTest-1.1.1/quickreu-test1-timing.prg", 512),
        ("REU/QuickReuTest-1.1.1/quickreu-test2.prg", 512),
        ("REU/QuickReuTest-1.1.1/quickreu-test2-timing.prg", 512),
        ("REU/QuickReuTest-1.1.1/quickreu-test3.prg", 512),
        ("REU/QuickReuTest-1.1.1/quickreu-test3-timing.prg", 512),
        ("REU/QuickReuTest-1.1.1/quickreu-test4.prg", 512),
        ("REU/QuickReuTest-1.1.1/quickreu-test4-timing.prg", 512),
        ("REU/QuickReuTest-1.1.1/quickreu-test5.prg", 512),
        ("REU/QuickReuTest-1.1.1/quickreu-test5-timing.prg", 512),
        ("REU/QuickReuTest-1.1.1/quickreu-test6.prg", 512),
        ("REU/QuickReuTest-1.1.1/quickreu-test6-timing.prg", 512),
        ("REU/QuickReuTest-1.1.1/quickreu-test7.prg", 512),
        ("REU/QuickReuTest-1.1.1/quickreu-test7-timing.prg", 512),
        ("REU/QuickReuTest-1.1.1/quickreu-test8.prg", 512),
        ("REU/QuickReuTest-1.1.1/quickreu-test8-timing.prg", 512),
        ("REU/reutiming/reutiming.prg", 512),
        ("REU/reutiming2/e2.prg", 512),
        ("REU/reutiming2/f.prg", 512),
        ("REU/reutiming2/f2.prg", 512),
        ("REU/reutiming2/g.prg", 512),
        ("REU/reutiming2/g2.prg", 512),
        ("REU/reutiming2/e-m2.prg", 512),
        ("REU/reutiming2/e2-m2.prg", 512),
        ("REU/reutiming2/e3-m2.prg", 512),
        ("REU/reutiming2/e4-m2.prg", 512),
        ("REU/reutiming2/e5-m2.prg", 512),
        ("REU/reutiming2/e6-m2.prg", 512),
        ("REU/reutiming2/f-m2.prg", 512),
        ("REU/reutiming2/f2-m2.prg", 512),
        ("REU/reutiming2/f3-m2.prg", 512),
        ("REU/reutiming2/f4-m2.prg", 512),
        ("REU/reutiming2/g-m2.prg", 512),
        ("REU/reutiming2/g2-m2.prg", 512),
        ("REU/reutiming2/g3-m2.prg", 512),
        ("REU/reutiming2/g4-m2.prg", 512),
        ("REU/rmw-trigger/rmwtrigger-rom.prg", 512),
        ("REU/rmw-trigger/rmwtrigger-ram.prg", 512),
    ];

    // The ones judged by what's on the screen. The pictures show the
    // frame after the one the program finishes in. Left out:
    //
    //   reutiming2/c               One line of the picture has a pause
    //                              in the transfer where no bad line
    //                              or sprite explains one. The
    //                              collection's list has it down as
    //                              failing elsewhere too.
    private static readonly string[] RamExpansionPicturePrograms =
    [
        "REU/badoublewrite/badoublewrite.prg",
        "REU/reutiming2/a.prg",
        "REU/reutiming2/a2.prg",
        "REU/reutiming2/b.prg",
        "REU/reutiming2/b2.prg",
        "REU/reutiming2/b3.prg",
        "REU/reutiming2/c2.prg",
        "REU/reutiming2/d.prg",
        "REU/reutiming2/d2.prg",
        "REU/xfertiming/xfertiming-cmp.prg",
        "REU/xfertiming/xfertiming-swap.prg",
        "REU/xfertiming/xfertiming-swap2.prg",
        "REU/xfertiming/xfertiming-toc64.prg",
        "REU/xfertiming/xfertiming-toreu.prg",
    ];

    // Programs that hand the disk drive a program of its own and judge
    // what comes back. The machine's half of each still loads the quick
    // way. It's the drive's half that needs a true drive on the bus, with
    // the named disk in it where one is named. Left out:
    //
    //   inertia/drive-emu-check    Tells an emulator from a real drive by
    //                              how the head settles after a step, and
    //                              it's right about this one.
    //   skew/skew1                 Wants the tracks of a .d64 offset from
    //                              each other the way formatting leaves
    //                              them. Here they all start at the same
    //                              angle.
    //   rpm/rpm3, format,          They write to the disk, and this drive
    //   writeprotect               doesn't yet.
    //   1541-testsuite             Hours of machine time.
    //   interrupts/watchdog, pwm,  Nothing to report without someone at
    //   diskchange                 the keyboard.
    private static readonly (string Program, string? Disk)[] DrivePrograms =
    [
        ("drive/selftest/selftest.prg", null),
        ("drive/openbus/openbus.prg", null),
        ("drive/openbus/openbus2.prg", null),
        ("drive/interrupts/timera.prg", null),
        ("drive/defaults/defaults.prg", "drive/defaults/defaults.d64"),
        ("drive/diskid/diskid1.prg", "drive/diskid/diskid.d64"),
        ("drive/hls-protection/hlstest.prg", "drive/hls-protection/hlstest.g64"),
        ("drive/rpm/rpm1.prg", "drive/rpm/rpm.d64"),
        ("drive/rpm/rpm1.prg", "drive/rpm/rpm.g64"),
        ("drive/rpm/rpm2.prg", "drive/rpm/rpm.d64"),
        ("drive/rpm/rpm2.prg", "drive/rpm/rpm.g64"),
        ("drive/scanner/scanner35.prg", "drive/scanner/scan35.d64"),
        ("drive/scanner/scanner35.prg", "drive/scanner/scan35.g64"),
        ("drive/scanner/scanner35e.prg", "drive/scanner/scan35err.d64"),
        ("drive/scanner/scanner40.prg", "drive/scanner/scan40.d64"),
        ("drive/scanner/scanner40.prg", "drive/scanner/scan40.g64"),
        ("drive/scanner/scanner40e.prg", "drive/scanner/scan40err.d64"),
        ("drive/scanner/scanner42.prg", "drive/scanner/scan42.d64"),
        ("drive/scanner/scanner42.prg", "drive/scanner/scan42.g64"),
        ("drive/scanner/scanner42e.prg", "drive/scanner/scan42err.d64"),
        ("drive/skew/skew2.prg", "drive/skew/skew.g64"),
    ];

    // The ones that take a while. The first measures how long a signal
    // takes to cross the serial bus and back, ten thousand times at each
    // of ten delays for each of four cases, in BASIC. The rest put the
    // drive's two interface chips through their paces, 256 samples at a
    // time, and wait a few seconds between runs for the drive to reset.
    private static readonly (string Program, string? Disk)[] SlowDrivePrograms =
    [
        ("drive/iecdelay/iec-bus-delay-auto.prg", null),
        ("drive/viavarious/via1.prg", null),
        ("drive/viavarious/via2.prg", null),
        ("drive/viavarious/via3.prg", null),
        ("drive/viavarious/via3a.prg", null),
        ("drive/viavarious/via4.prg", null),
        ("drive/viavarious/via5.prg", null),
        ("drive/viavarious/via9.prg", null),
        ("drive/viavarious/via10.prg", null),
        ("drive/viavarious/via11.prg", null),
        ("drive/viavarious/via12.prg", null),
        ("drive/viavarious/via13.prg", null),
        ("drive/viavarious/via14.prg", null),
        ("drive/viavarious/via20.prg", null),
        ("drive/viavarious/via21.prg", null),
        ("drive/viavarious/via10-2.prg", null),
        ("drive/viavarious/via11-2.prg", null),
        ("drive/viavarious/via12-2.prg", null),
        ("drive/viavarious/via13-2.prg", null),
        ("drive/viavarious/via14-2.prg", null),
    ];

    // These write to the disk, so the copy they get has its notch open.
    // The first two lay down a track of their own past the end of the
    // disk and time it going around. The third formats the disk and
    // saves itself to it, in BASIC.
    private static readonly (string Program, string? Disk)[] WritingDrivePrograms =
    [
        ("drive/rpm/rpm3.prg", "drive/rpm/rpm.d64"),
        ("drive/rpm/rpm3.prg", "drive/rpm/rpm.g64"),
        ("drive/format/format.prg", "drive/format/format.d64"),
        ("drive/skew/skew1.prg", "drive/skew/skew.d64"),    ];

    [Fact]
    public void DriveProgramsPass() => RunAllWithADrive(DrivePrograms, budget: 60_000_000);

    [Fact]
    public void DriveProgramsThatWriteToTheDiskPass() =>
        RunAllWithADrive(WritingDrivePrograms, budget: 200_000_000, writable: true);

    // This one has no verdict of its own. It writes garbage over track 18
    // with drive code of its own, which never looks at the write-protect
    // sensor the way the drive's program does. On a protected disk the
    // garbage must go nowhere all the same.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WritingBehindTheDrivesBackOnlyWorksOnADiskThatIsNotProtected(bool writeProtected)
    {
        var roms = LocalRoms.RequireC64();
        var drive = LocalRoms.RequireDrive1541();
        var disk = LoadDisk("drive/writeprotect/writer.d64");
        disk.WriteProtected = writeProtected;
        var before = disk.Track(34).ToArray();
        drive.Disk = disk;

        var (c64, _) = Start(roms, LoadProgram("drive/writeprotect/writer.prg"), budget: 15_000_000, step: 20_000, drive);

        Assert.NotNull(c64);
        Assert.Equal(!writeProtected, disk.Changed);
        Assert.Equal(writeProtected, before.AsSpan().SequenceEqual(disk.Track(34)));
        Assert.Equal(writeProtected, disk.ReadSector(18, 0) is not null);
    }

    [Fact]
    public void SlowDriveProgramsPass()
    {
        if (Environment.GetEnvironmentVariable("PEEKPOKE_SLOW_TESTS") != "1")
        {
            Assert.Skip("Takes a while. Set PEEKPOKE_SLOW_TESTS=1 to run it.");
        }

        RunAllWithADrive(SlowDrivePrograms, budget: 400_000_000);
    }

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
    public void RamExpansionProgramsPass()
    {
        var roms = LocalRoms.RequireC64();
        var programs = RamExpansionPrograms.ToDictionary(program => program.Name, program => (Program: LoadProgram(program.Name), program.Kilobytes));
        var complaints = new ConcurrentDictionary<string, string>();

        Parallel.ForEach(programs, program =>
        {
            var unit = new RamExpansionUnit(program.Value.Kilobytes);
            if (Run(roms, program.Value.Program, budget: 100_000_000, cartridge: unit) is { } complaint)
            {
                complaints[program.Key] = complaint;
            }
        });

        Assert.True(
            complaints.IsEmpty,
            $"{complaints.Count} of {RamExpansionPrograms.Length} programs didn't pass."
            + Environment.NewLine
            + string.Join(
                Environment.NewLine,
                complaints.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}:{Environment.NewLine}{pair.Value}")));
    }

    [Fact]
    public void RamExpansionProgramsDrawTheRightPicture()
    {
        var roms = LocalRoms.RequireC64();
        var programs = RamExpansionPicturePrograms.ToDictionary(name => name, name => (Program: LoadProgram(name), Picture: LoadPicture(name)));
        var complaints = new ConcurrentDictionary<string, string>();

        Parallel.ForEach(programs, program =>
        {
            var unit = new RamExpansionUnit(512);
            if (ComparePicture(roms, program.Value.Program, program.Value.Picture, unit, frames: 2) is { } complaint)
            {
                complaints[program.Key] = complaint;
            }
        });

        Assert.True(
            complaints.IsEmpty,
            $"{complaints.Count} of {RamExpansionPicturePrograms.Length} pictures didn't match."
            + Environment.NewLine
            + string.Join(Environment.NewLine, complaints.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}: {pair.Value}")));
    }

    [Fact]
    public void VideoChipProgramsPass() => RunAll(Programs, budget: 40_000_000);

    // The collection's EasyFlash image is one made by somebody else's
    // tool, which makes it a fair check of the way back out: plugged in
    // and turned into an image again, it has to have the same chips in
    // the same order with the same contents, less the ones that are
    // blank.
    [Fact]
    public void EasyFlashImageComesBackOutWithTheChipsItCameInWith()
    {
        var original = CrtFile.Parse(File.ReadAllBytes(TestData.Require(["vice-testprogs", "C64", "carts", "ef-test", "ef_test.crt"])));

        var copy = Cartridge.FromCrt(original).ToCrt();

        Assert.NotNull(copy);
        Assert.Equal(original.HardwareType, copy.HardwareType);
        Assert.Equal(original.Name, copy.Name);
        var written = original.Chips.Where(chip => chip.Data.ContainsAnyExcept((byte)0xFF)).ToList();
        Assert.NotEmpty(written);
        Assert.Equal(written.Count, copy.Chips.Count);
        foreach (var (was, now) in written.Zip(copy.Chips))
        {
            Assert.Equal(was.Bank, now.Bank);
            Assert.Equal(was.LoadAddress, now.LoadAddress);
            Assert.Equal(was.Kind, now.Kind);
            Assert.True(was.Data.SequenceEqual(now.Data), $"Bank {was.Bank} at {was.LoadAddress:X4} came back different.");
        }
    }

    // Cartridge images start themselves, so there's nothing to load or
    // type: plug one in, reset, and wait for its verdict.
    [Fact]
    public void CartridgeProgramsReportWhatTheyShould()
    {
        var roms = LocalRoms.RequireC64();
        var complaints = new List<string>();

        foreach (var (name, expected) in Cartridges)
        {
            var image = CrtFile.Parse(File.ReadAllBytes(TestData.Require(["vice-testprogs", .. name.Split('/')])));
            var c64 = new Commodore64(roms) { Cartridge = Cartridge.FromCrt(image) };

            int? result = null;
            c64.Memory.IoWritten = (address, value) =>
            {
                if (address == ResultRegister)
                {
                    result ??= value;
                }
            };

            c64.Reset();
            while (result is null && c64.Cycles < 10_000_000)
            {
                c64.Run(20_000);
            }

            if (result != expected)
            {
                var verdict = result is null ? "It never reported a result." : $"It reported {result:X2} (hex), not {expected:X2}.";
                complaints.Add(string.Join(
                    Environment.NewLine,
                    Screen.AllRows(c64.Memory).Where(row => row.Length > 0).Select(row => "    " + row).Prepend($"{name}: {verdict}")));
            }
        }

        Assert.True(complaints.Count == 0, string.Join(Environment.NewLine, complaints));
    }

    [Fact]
    public void VideoChipProgramsDrawTheRightPicture()
    {
        var roms = LocalRoms.RequireC64();
        var programs = PicturePrograms.ToDictionary(name => name, name => (Program: LoadProgram(name), Picture: LoadPicture(name)));
        var complaints = new ConcurrentDictionary<string, string>();

        Parallel.ForEach(programs, program =>
        {
            if (ComparePicture(roms, program.Value.Program, program.Value.Picture) is { } complaint)
            {
                complaints[program.Key] = complaint;
            }
        });

        Assert.True(
            complaints.IsEmpty,
            $"{complaints.Count} of {PicturePrograms.Length} pictures didn't match."
            + Environment.NewLine
            + string.Join(Environment.NewLine, complaints.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}: {pair.Value}")));
    }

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

    // The same, with a true drive on the bus for each program and a disk
    // in it where one is named. A drive can't be shared, so each program
    // gets one of its own.
    private static void RunAllWithADrive((string Program, string? Disk)[] programs, long budget, bool writable = false)
    {
        var roms = LocalRoms.RequireC64();
        LocalRoms.RequireDrive1541();
        var loaded = programs.ToDictionary(
            program => program.Disk is null ? program.Program : $"{program.Program} with {program.Disk}",
            program => (Program: LoadProgram(program.Program), Disk: program.Disk is null ? null : LoadDisk(program.Disk)));
        var complaints = new ConcurrentDictionary<string, string>();

        Parallel.ForEach(loaded, program =>
        {
            var drive = LocalRoms.RequireDrive1541();
            drive.Disk = program.Value.Disk;
            if (drive.Disk is not null)
            {
                drive.Disk.WriteProtected = !writable;
            }

            if (Run(roms, program.Value.Program, budget, drive) is { } complaint)
            {
                complaints[program.Key] = complaint;
            }
        });

        Assert.True(
            complaints.IsEmpty,
            $"{complaints.Count} of {programs.Length} programs didn't pass."
            + Environment.NewLine
            + string.Join(
                Environment.NewLine,
                complaints.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}:{Environment.NewLine}{pair.Value}")));
    }

    private static GcrDisk LoadDisk(string name)
    {
        var bytes = File.ReadAllBytes(TestData.Require(["vice-testprogs", .. name.Split('/')]));
        return name.EndsWith(".g64", StringComparison.Ordinal) ? GcrDisk.FromG64(bytes) : GcrDisk.FromD64(D64Image.Parse(bytes));
    }

    private static PrgFile LoadProgram(string name) =>
        PrgFile.Parse(File.ReadAllBytes(TestData.Require(["vice-testprogs", .. name.Split('/')])));

    // A program's picture sits next to it, in a directory of its own, and
    // is named after it. What comes back is the picture as the chip would
    // have drawn it: one color number per pixel.
    private static byte[] LoadPicture(string name)
    {
        var parts = name.Split('/');
        var path = TestData.Require(["vice-testprogs", .. parts[..^1], "references", parts[^1] + ".png"]);
        var (width, height, pixels) = Png.Read(File.ReadAllBytes(path));

        Assert.True(
            width == VicII.FrameWidth && height == VicII.FrameHeight,
            $"The picture for {name} is {width} by {height}.");

        // The pictures use the same sixteen colors the palette has, to the
        // bit, so each pixel can be looked up rather than matched by eye.
        var picture = new byte[pixels.Length];
        for (var index = 0; index < pixels.Length; index++)
        {
            var color = VicIIPalette.Colors.IndexOf(pixels[index]);
            Assert.True(color >= 0, $"The picture for {name} has a color that isn't in the palette: {pixels[index]:X6}.");
            picture[index] = (byte)color;
        }

        return picture;
    }

    // Returns nothing if the screen matched the picture once the program
    // said it was done, or a description of how it didn't.
    private static string? ComparePicture(
        C64RomSet roms, PrgFile program, byte[] picture, Cartridge? cartridge = null, int frames = 1)
    {
        var (c64, result) = Start(roms, program, budget: 100_000_000, step: 1, cartridge: cartridge);
        if (c64 is null)
        {
            return "The machine never got to its prompt.";
        }

        if (result is null)
        {
            return "It never said it was done.";
        }

        // The program stops partway down a frame. Finishing that frame
        // gives the picture, for a program that draws the same thing
        // every frame. One that says it's done before it has drawn a
        // whole frame needs the frame after as well.
        for (var frame = 0; frame < frames; frame++)
        {
            c64.RunFrame();
        }

        var shown = c64.Vic.Frame;
        var differing = 0;
        var first = -1;
        for (var index = 0; index < picture.Length; index++)
        {
            if (shown[index] != picture[index])
            {
                differing++;
                if (first < 0)
                {
                    first = index;
                }
            }
        }

        return differing == 0
            ? null
            : $"{differing} pixels differ, the first at column {first % VicII.FrameWidth}, row {first / VicII.FrameWidth}.";
    }

    // Returns nothing if the program reported success, or what it reported
    // and what was on the screen if it didn't.
    private static string? Run(
        C64RomSet roms, PrgFile program, long budget, Drive1541? drive = null, Cartridge? cartridge = null)
    {
        var (c64, result) = Start(roms, program, budget, step: 20_000, drive, cartridge);
        if (c64 is null)
        {
            return "The machine never got to its prompt.";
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

    // Boots a machine, loads the program, runs it, and keeps going until
    // it writes to the result register or the budget runs out, looking
    // every so many cycles. Comes back with the machine and what was
    // written, or with no machine if it never booted. A drive, if there
    // is one, goes on the bus, but the program itself still loads the
    // quick way.
    private static (Commodore64? Machine, int? Result) Start(
        C64RomSet roms, PrgFile program, long budget, int step, Drive1541? drive = null, Cartridge? cartridge = null)
    {
        var c64 = new Commodore64(roms) { FileSource = new SingleFileSource(program), Drive = drive, Cartridge = cartridge };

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
                return (null, null);
            }

            c64.Run(10_000);
        }

        Typist.Type(c64, "LOAD\"*\",8\n");
        c64.Run(200_000);
        Typist.Type(c64, "RUN\n");

        var deadline = c64.Cycles + budget;
        while (result is null && c64.Cycles < deadline)
        {
            c64.Run(step);
        }

        return (c64, result);
    }
}
