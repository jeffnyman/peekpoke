using System.Collections.Concurrent;

using PeekPoke.Machines.C64;
using PeekPoke.Media;

namespace PeekPoke.Tests.Machines.C64;

/// <summary>
/// Runs Wolfgang Lorenz's C64 emulator test suite: a couple of hundred small
/// programs, written and checked on a real C64, that each test one detail
/// of the machine and stop if it's wrong.
/// </summary>
/// <remarks>
/// <para>
/// The suite is public domain. It isn't in this repo. The fetch script
/// pulls it into the test data directory. The programs call into the
/// KERNAL and BASIC to print and to load, so they need the original ROMs
/// as well, which means none of this runs in CI.
/// </para>
/// <para>
/// A program that's satisfied loads the next one in the chain. One that
/// isn't prints what it found and waits for a key. So the test here is
/// simple: load a program, run it, and see whether it goes on to ask for
/// another.
/// </para>
/// </remarks>
public sealed class LorenzSuiteTests
{
    // The slowest program in the suite needs about 62 million cycles, which
    // is a little over a minute on a real machine.
    private const long Budget = 80_000_000;

    private const string TypedName = "*";

    // The programs are named here, not discovered on disk, on purpose. If
    // one went missing from the download, a test should fail, not quietly
    // get shorter.
    private static readonly string[] OpcodePrograms =
        ("adca adcax adcay adcb adcix adciy adcz adczx alrb ancb anda andax anday andb andix andiy andz andzx aneb "
        + "arrb asla aslax asln aslz aslzx asoa asoax asoay asoix asoiy asoz asozx axsa axsix axsz axszy bccr bcsr "
        + "beqr bita bitz bmir bner bplr brkn bvcr bvsr clcn cldn clin clvn cmpa cmpax cmpay cmpb cmpix cmpiy cmpz "
        + "cmpzx cpxa cpxb cpxz cpya cpyb cpyz dcma dcmax dcmay dcmix dcmiy dcmz dcmzx deca decax decz deczx dexn "
        + "deyn eora eorax eoray eorb eorix eoriy eorz eorzx inca incax incz inczx insa insax insay insix insiy insz "
        + "inszx inxn inyn jmpi jmpw jsrw lasay laxa laxay laxix laxiy laxz laxzy ldaa ldaax ldaay ldab ldaix ldaiy "
        + "ldaz ldazx ldxa ldxay ldxb ldxz ldxzy ldya ldyax ldyb ldyz ldyzx lsea lseax lseay lseix lseiy lsez lsezx "
        + "lsra lsrax lsrn lsrz lsrzx lxab nopa nopax nopb nopn nopz nopzx oraa oraax oraay orab oraix oraiy oraz "
        + "orazx phan phpn plan plpn rlaa rlaax rlaay rlaix rlaiy rlaz rlazx rola rolax roln rolz rolzx rora rorax "
        + "rorn rorz rorzx rraa rraax rraay rraix rraiy rraz rrazx rtin rtsn sbca sbcax sbcay sbcb sbcb_eb sbcix "
        + "sbciy sbcz sbczx sbxb secn sedn sein shaay shaiy shsay shxay shyax staa staax staay staix staiy staz "
        + "stazx stxa stxz stxzy stya styz styzx taxn tayn tsxn txan txsn tyan").Split(' ');

    // Everything in the suite that isn't a single opcode: memory banking,
    // the processor port, how long instructions take, exactly when
    // interrupts are taken, and the CIA timers.
    private static readonly string[] MachineAndTimingPrograms =
        ("_start trap1 trap2 trap3 trap4 trap5 trap6 trap7 trap8 trap9 trap10 trap11 trap12 trap13 trap14 trap15 "
        + "trap16 trap17 branchwrap mmufetch mmu cpuport cputiming irq nmi cia1tb123 cia2tb123 cia1pb6 cia1pb7 "
        + "cia2pb6 cia2pb7 cia1tab loadth cnto2 icr01 imr flipos oneshot cntdef cia1ta cia1tb cia2ta cia2tb").Split(' ');

    [Fact]
    public void MachineAndTimingProgramsPass() => RunAll(MachineAndTimingPrograms);

    // One program per opcode and addressing mode, each trying every
    // combination of operand and flags. Together they come to nearly four
    // billion cycles, and they cover the same ground as the single-step CPU
    // tests, so they only run when asked for.
    [Fact]
    public void OpcodeProgramsPass()
    {
        if (Environment.GetEnvironmentVariable("PEEKPOKE_SLOW_TESTS") != "1")
        {
            Assert.Skip("Takes a while. Set PEEKPOKE_SLOW_TESTS=1 to run it.");
        }

        RunAll(OpcodePrograms);
    }

    private static void RunAll(string[] names)
    {
        var roms = LocalRoms.RequireC64();
        var programs = names.ToDictionary(name => name, LoadProgram);
        var complaints = new ConcurrentDictionary<string, string>();

        // Every machine is its own little world, so they can run side by
        // side.
        Parallel.ForEach(programs, program =>
        {
            if (Run(roms, program.Value) is { } complaint)
            {
                complaints[program.Key] = complaint;
            }
        });

        Assert.True(
            complaints.IsEmpty,
            $"{complaints.Count} of {names.Length} programs stopped with a complaint."
            + Environment.NewLine
            + string.Join(
                Environment.NewLine,
                complaints.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}:{Environment.NewLine}{pair.Value}")));
    }

    private static PrgFile LoadProgram(string name) =>
        PrgFile.Parse(File.ReadAllBytes(TestData.Require("lorenz", "tests", "testsuite-2.15", "bin", name)));

    // Returns nothing if the program was satisfied, or what was on the
    // screen when time ran out if it wasn't.
    private static string? Run(C64RomSet roms, PrgFile program)
    {
        var c64 = new Commodore64(roms);
        var chain = new ChainOfOne(program);
        c64.FileSource = chain;

        while (Screen.Row(c64.Memory, 5) != "READY.")
        {
            if (c64.Cycles > 5_000_000)
            {
                return "The machine never got to its prompt.";
            }

            c64.Run(10_000);
        }

        Typist.Type(c64, $"LOAD\"{TypedName}\",8\n");
        c64.Run(200_000);
        Typist.Type(c64, "RUN\n");

        var deadline = c64.Cycles + Budget;
        while (!chain.AskedForTheNext)
        {
            if (c64.Cycles >= deadline)
            {
                return string.Join(
                    Environment.NewLine,
                    Screen.AllRows(c64.Memory).Where(row => row.Length > 0).Select(row => "    " + row));
            }

            c64.Run(20_000);
        }

        // Each program sets the next one's name by writing it straight into
        // the KERNAL's variables. Being asked for the name that was typed
        // would mean the load was seen but the name wasn't.
        if (chain.NextName == TypedName)
        {
            return "The program went on to load the next one, but the name it asked for never arrived.";
        }

        return null;
    }

    // Hands over one program, then takes note of being asked for another.
    // It never has another to give. Being asked is all the test needs.
    private sealed class ChainOfOne(PrgFile program) : IFileSource
    {
        private bool _served;

        public bool AskedForTheNext => NextName is not null;

        public string? NextName { get; private set; }

        public PrgFile? Find(ReadOnlySpan<byte> name)
        {
            if (!_served)
            {
                _served = true;
                return program;
            }

            NextName = System.Text.Encoding.ASCII.GetString(name);
            return null;
        }
    }
}
