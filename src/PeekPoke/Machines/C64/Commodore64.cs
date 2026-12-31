using PeekPoke.Chips;
using PeekPoke.Cpu;
using PeekPoke.Media;
using PeekPoke.Peripherals;

namespace PeekPoke.Machines.C64;

/// <summary>
/// A Commodore 64: the CPU, the memory, and the chips, wired together and
/// driven one clock cycle at a time.
/// </summary>
/// <remarks>
/// <para>
/// The machine does nothing on its own. It has no thread and no sense of
/// real time. It moves only when you call <see cref="Tick"/> or
/// <see cref="Run"/>, and given the same ROMs and the same inputs it will do
/// exactly the same thing every time.
/// </para>
/// <para>
/// This is a PAL machine, and it's still being built. So far it has a CPU,
/// memory, the video chip, the sound chip, the two CIAs with their timers,
/// a keyboard, two joysticks, a cartridge port, and a place on the serial
/// bus for a disk drive.
/// </para>
/// </remarks>
public sealed class Commodore64
{
    // The time-of-day clocks count mains cycles, and PAL countries run on
    // 50 Hz. A PAL machine's clock is 985,248 Hz, so that's one mains cycle
    // about every 19,705 clock cycles.
    private const int CyclesPerMainsCycle = 19_705;

    private readonly KernalLoadTrap _loadTrap;

    // A PAL machine's clock, in cycles per second. The disk drive has a
    // clock of its own that runs a little faster.
    private const int ClockFrequency = 985_248;

    // How long a change on the serial bus takes to get from one end to
    // the other, in millionths of a machine cycle. The chips at each end
    // take a while to drive their pins, and a line that's let go only
    // drifts back up. Measured from the computer, out to a 1541 and back,
    // it comes to a little under a microsecond more than the two
    // programs account for, so this is half of that each way.
    private const int BusDelay = 450_000;

    private const int CycleParts = 1_000_000;

    private int _cyclesToMainsCycle = CyclesPerMainsCycle;
    private int _driveClock;

    // What the machine is doing to the bus now and what it was doing a
    // cycle ago, as bits 3 to 5 of the CIA's port, and what the drive is
    // doing to clock and data: what has had time to arrive, and what's
    // still on its way.
    private int _busOut;
    private int _busOutBefore;
    private (bool Clock, bool Data) _drivePulls;
    private (bool Clock, bool Data) _drivePullsComing;

    /// <summary>
    /// Creates a machine with the given ROMs, as if it had just been switched
    /// on. The first seven cycles it runs will be the CPU's reset sequence.
    /// </summary>
    /// <param name="roms">The ROM images for the machine to use.</param>
    public Commodore64(C64RomSet roms)
    {
        ArgumentNullException.ThrowIfNull(roms);
        Memory = new C64Memory(roms);
        Vic = new VicII(Memory);
        Memory.Attach(Vic, Sid, Cia1, Cia2);
        Cpu = new Mos6502(Memory);
        _loadTrap = new KernalLoadTrap(Cpu, Memory);
        Reset();
    }

    /// <summary>The CPU.</summary>
    public Mos6502 Cpu { get; }

    /// <summary>The machine's memory, including its ROMs and banking.</summary>
    public C64Memory Memory { get; }

    /// <summary>The video chip.</summary>
    public VicII Vic { get; }

    /// <summary>
    /// The sound chip, at $D400. Take the sound it makes from here, with
    /// <see cref="Sid.ReadSamples"/>.
    /// </summary>
    public Sid Sid { get; } = new(Sid.PalClockFrequency);

    /// <summary>
    /// The first CIA, at $DC00. Its ports go to the keyboard and joysticks,
    /// and its interrupt line goes to the CPU's IRQ.
    /// </summary>
    public Cia Cia1 { get; } = new();

    /// <summary>
    /// The second CIA, at $DD00. Its ports go to the serial bus and the user
    /// port and choose the video chip's window on memory, and its interrupt
    /// line goes to the CPU's NMI.
    /// </summary>
    public Cia Cia2 { get; } = new();

    /// <summary>The keyboard. Press and release keys here.</summary>
    public C64Keyboard Keyboard { get; } = new();

    /// <summary>
    /// The joystick in control port 1. Its wires are shared with one side
    /// of the keyboard.
    /// </summary>
    /// <remarks>
    /// Because of that sharing, this joystick looks like keys being
    /// pressed to anything reading the keyboard: wiggle it at the BASIC
    /// prompt and characters appear. That's what a real C64 does, and it's
    /// why most games ask for port 2.
    /// </remarks>
    public C64Joystick Joystick1 { get; } = new();

    /// <summary>
    /// The joystick in control port 2, the one most games want. Its wires
    /// are shared with the other side of the keyboard.
    /// </summary>
    public C64Joystick Joystick2 { get; } = new();

    /// <summary>
    /// Where files come from when a program loads from device 8, the usual
    /// disk drive. Leave it <see langword="null"/> and loading is left to
    /// the KERNAL, which will find no drive there.
    /// </summary>
    /// <remarks>
    /// <para>
    /// With a source set, typing <c>LOAD"NAME",8</c> gets the file at once.
    /// There's no drive being emulated and no time passes: the machine
    /// catches the call to the KERNAL's LOAD routine and fills memory
    /// itself. That's fine for most programs. It won't do for ones that
    /// talk to the drive on their own, such as anything with a fast loader.
    /// </para>
    /// <para>
    /// This relies on the KERNAL's published LOAD entry point and on the
    /// five documented memory locations where it keeps the file name and
    /// device, and on nothing else, so it works with any KERNAL that keeps
    /// to those. It stands aside whenever the KERNAL ROM is switched out.
    /// </para>
    /// </remarks>
    public IFileSource? FileSource
    {
        get => _loadTrap.Source;
        set => _loadTrap.Source = value;
    }

    /// <summary>
    /// The cassette deck plugged into the back of the machine. It's
    /// always there. Put a tape in it with <see cref="Peripherals.Datasette.Tape"/>
    /// and press its PLAY button with <see cref="Peripherals.Datasette.Play"/>
    /// when the KERNAL asks.
    /// </summary>
    /// <remarks>
    /// Its buttons show up on the processor port's sense line, the port's
    /// motor line runs its motor, the port's write line is what it
    /// records, and its read line goes to the FLAG pin of the first CIA. Loading from tape is done by the program on the
    /// machine timing those pulses, so it takes as long as it really did.
    /// </remarks>
    public Datasette Datasette { get; } = new();

    /// <summary>
    /// The disk drive on the serial bus, or <see langword="null"/> for
    /// none. This is a whole 1541, running its own program on its own
    /// CPU, in step with the machine.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Put a disk in it with <see cref="Drive1541.Disk"/>. Loading then
    /// takes as long as it really did, and the drive needs a second or
    /// so after a reset before it will answer at all.
    /// </para>
    /// <para>
    /// A <see cref="FileSource"/> gets in ahead of the drive for a plain
    /// <c>LOAD</c> from device 8, so set that to <see langword="null"/>
    /// to have loads go to the drive.
    /// </para>
    /// </remarks>
    public Drive1541? Drive { get; set; }

    /// <summary>
    /// The cartridge in the expansion port, or <see langword="null"/>
    /// for an empty port.
    /// </summary>
    /// <remarks>
    /// Plugging a cartridge in or pulling it out doesn't reset the
    /// machine, and a cartridge only takes over when the machine starts.
    /// So follow a change here with <see cref="Reset"/>, which is the
    /// equivalent of doing it with the power off, the way the manual
    /// tells you to. Get a cartridge from a <c>.crt</c> image with
    /// <see cref="Peripherals.Cartridge.FromCrt"/>.
    /// </remarks>
    public Cartridge? Cartridge
    {
        get => Memory.Cartridge;
        set => Memory.Cartridge = value;
    }

    /// <summary>How many clock cycles the machine has run since it was created.</summary>
    public long Cycles { get; private set; }

    /// <summary>
    /// Presses the reset button. The CPU restarts from the reset vector and
    /// the ROMs are switched back in, and the sound chip and both CIAs are
    /// reset. RAM keeps its
    /// contents, and so does the video chip, which has no reset line of its
    /// own. The reset line also runs down the serial bus, so a disk drive
    /// is reset along with the machine.
    /// </summary>
    public void Reset()
    {
        Memory.Reset();
        Sid.Reset();
        Cia1.Reset();
        Cia2.Reset();
        Cpu.Reset();
        Drive?.Reset();
    }

    /// <summary>Runs the whole machine for exactly one clock cycle.</summary>
    public void Tick()
    {
        // The video chip owns the first half of every cycle and the CPU owns
        // the second, so the chip goes first and the CPU sees the result.
        Vic.Tick();
        Sid.Tick();
        Cia1.Tick();
        Cia2.Tick();

        if (--_cyclesToMainsCycle == 0)
        {
            _cyclesToMainsCycle = CyclesPerMainsCycle;
            Cia1.TickTimeOfDay();
            Cia2.TickTimeOfDay();
        }

        RunDrive();
        UpdateSerialBus();
        UpdateKeyboardAndJoysticks();
        RunDatasette();

        // The video chip and the first CIA share the IRQ line. Either one
        // can pull it. NMI is shared the same way, between the second CIA
        // and the RESTORE key.
        var irq = Vic.IrqLine || Cia1.InterruptLine;

        // Something on the expansion port gets a look in every cycle. It
        // can pull the IRQ line with the others, and it can take the bus:
        // its DMA line stops the CPU the way the video chip does, and
        // also cuts the CPU off from the bus on the spot.
        var cutOff = false;
        if (Memory.Cartridge is { } cartridge)
        {
            cartridge.Tick(Memory.Expansion);
            cutOff = !cartridge.DmaLine;
            irq |= !cartridge.IrqLine;
        }

        Memory.CpuCutOff = cutOff;
        Cpu.IrqLine = irq;
        Cpu.NmiLine = Cia2.InterruptLine || Keyboard.RestoreDown;

        // When the video chip needs the bus for itself, the CPU waits.
        Cpu.RdyLine = Vic.BusAvailable && !cutOff;
        _loadTrap.Check();
        Cpu.Tick();
        Cycles++;
    }

    /// <summary>
    /// Runs the machine until the video chip finishes the frame it's
    /// drawing, which leaves a complete picture in its frame buffer.
    /// </summary>
    /// <remarks>
    /// A PAL frame is 19,656 cycles, so that's how many this runs when it's
    /// called at a frame boundary. Called partway through a frame, it runs
    /// only what's left of it.
    /// </remarks>
    public void RunFrame()
    {
        var frame = Vic.FrameCount;
        do
        {
            Tick();
        }
        while (Vic.FrameCount == frame);
    }

    // The cassette port: sense and motor on the processor port, and the
    // read line on the first CIA's FLAG pin.
    private void RunDatasette()
    {
        Memory.Port.CassetteSense = !Datasette.PlayPressed;
        Datasette.MotorOn = Memory.Port.CassetteMotor;
        Datasette.WriteLine = Memory.Port.CassetteWrite;
        Datasette.Tick();
        Cia1.Flag = Datasette.ReadLine;
    }

    // The keyboard's sixteen wires run to the first CIA, and the two
    // control ports are soldered onto ten of them: port 2 onto the low
    // five of port A, port 1 onto the low five of port B. A joystick
    // switch grounds its wire no matter what the CIA is driving. From
    // there the keyboard takes over: a grounded wire drags down any wire
    // it's joined to through a held key, just as one driven low would.
    private void UpdateKeyboardAndJoysticks()
    {
        var portA = (byte)(Cia1.PortAOutput & ~(int)Joystick2.Closed);
        var portB = (byte)(Cia1.PortBOutput & ~(int)Joystick1.Closed);
        (Cia1.PortAInput, Cia1.PortBInput) = Keyboard.Scan(portA, portB);

        // The fire button wire of control port 1 doubles as the light pen
        // input of the video chip.
        Vic.LightPenLow = (Cia1.PortB & 0x10) == 0;
    }

    // The serial bus has an attention line, a clock line and a data line,
    // and any device can pull clock or data low. The C64 drives all three
    // from port A of the second CIA through inverters, so a 1 on bit 3, 4
    // or 5 pulls the line low, and it reads clock and data back, not
    // inverted, on bits 6 and 7. With nothing else on the bus, what it
    // reads is just its own doing.
    private void UpdateSerialBus()
    {
        var driven = Cia2.PortAOutput;
        var clockLow = (driven & 0x10) != 0;
        var dataLow = (driven & 0x20) != 0;
        if (Drive is not null)
        {
            clockLow |= _drivePulls.Clock;
            dataLow |= _drivePulls.Data;
        }

        Cia2.PortAInput = (byte)(0x3F | (clockLow ? 0x00 : 0x40) | (dataLow ? 0x00 : 0x80));
    }

    // The drive's clock is a flat million cycles a second against the
    // machine's 985,248, so most machine cycles it gets one of its own
    // and every so often it gets two. The two clocks aren't in step, so
    // each of the drive's cycles ends somewhere inside one of the
    // machine's, and that's what decides who has heard from whom: a
    // change only counts once it has had time to cross the bus.
    private void RunDrive()
    {
        if (Drive is null)
        {
            return;
        }

        // Whatever the machine's program last wrote, it wrote at the end
        // of the cycle before this one. Anything the drive did during
        // that cycle has arrived by the end of this one.
        _busOutBefore = _busOut;
        _busOut = Cia2.PortAOutput & 0x38;
        _drivePulls = _drivePullsComing;

        _driveClock += Drive1541.ClockFrequency;
        while (_driveClock >= ClockFrequency)
        {
            _driveClock -= ClockFrequency;

            // What's left on the counter is how long before the end of
            // this machine cycle the drive's cycle ends, in millionths
            // of a machine cycle, so the rest is how long after the
            // machine's last write.
            var left = _driveClock;
            var heard = CycleParts - left >= BusDelay ? _busOut : _busOutBefore;
            Drive.UpdateBus((heard & 0x08) != 0, (heard & 0x10) != 0, (heard & 0x20) != 0);
            Drive.Tick();

            // The drive may have changed its mind during that cycle, and
            // the gate that answers attention follows the line directly.
            _drivePullsComing = (Drive.PullsClock, Drive.PullsData);
            if (left >= BusDelay)
            {
                _drivePulls = _drivePullsComing;
            }
        }
    }

    /// <summary>Runs the machine for a number of clock cycles.</summary>
    /// <param name="cycles">How many cycles to run.</param>
    public void Run(long cycles)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cycles);
        for (var cycle = 0L; cycle < cycles; cycle++)
        {
            Tick();
        }
    }
}
