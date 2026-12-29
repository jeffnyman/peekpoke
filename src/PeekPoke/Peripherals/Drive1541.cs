using PeekPoke.Chips;
using PeekPoke.Cpu;
using PeekPoke.Media;
using PeekPoke.Roms;

namespace PeekPoke.Peripherals;

/// <summary>
/// A 1541 disk drive, the real thing: its own 6502, its own memory and ROM,
/// two VIA chips, and a disk turning under a read head.
/// </summary>
/// <remarks>
/// <para>
/// A 1541 is a computer in its own right. The C64 doesn't read the disk.
/// It asks the drive for a file over the serial bus, and the program in
/// the drive's ROM steps the head, watches the bits go by, finds the
/// sectors, and sends the bytes back one bit at a time. Emulating all of
/// that is slow (a file takes as long to load as it did in 1983), but it's
/// the only way to run software that reprograms the drive, which fast
/// loaders and copy protection both do.
/// </para>
/// <para>
/// Like everything else here, the drive does nothing on its own. Whoever
/// owns it calls <see cref="Tick"/> once for each cycle of the drive's own
/// one-megahertz clock and <see cref="UpdateBus"/> to connect it to the
/// serial bus. A <see cref="Machines.C64.Commodore64"/> does both for a
/// drive that's plugged into it.
/// </para>
/// <para>
/// The drive writes as well as reads, to any disk that isn't
/// write-protected, so saving, scratching and formatting all work. The
/// changes are made to the <see cref="GcrDisk"/> in memory. The head has
/// it easy both ways, though: it gets and leaves clean bits at whatever
/// speed the drive is set to, where a real one has to pull them out of a
/// wobbly signal and reads garbage at the wrong speed.
/// </para>
/// </remarks>
public sealed class Drive1541
{
    /// <summary>The size of the drive's ROM: 16K.</summary>
    public const int RomSize = 0x4000;

    /// <summary>How fast the drive's own clock runs, in cycles per second.</summary>
    public const int ClockFrequency = 1_000_000;

    // The read electronics run off a 16 MHz crystal. A bit on the disk
    // lasts 52, 56, 60 or 64 ticks of it depending on the speed setting,
    // and the CPU's cycle is 16 ticks.
    private const int TicksPerCycle = 16;

    // The disk turns 300 times a minute, so once around is this many of
    // the drive's cycles.
    private const int CyclesPerTurn = ClockFrequency / 5;

    // How long the write-protect sensor sees daylight while one disk is
    // pulled out and another pushed in. The drive's program watches for
    // that to know the disk has changed.
    private const int DiskChangeCycles = 300_000;

    private const int DirectoryHalfTrack = 34;

    private readonly byte[] _rom;
    private readonly byte[] _ram = new byte[0x800];
    private readonly Bus _bus;

    private GcrDisk? _disk;
    private int _diskChangeLeft;
    private int _deviceNumber = 8;

    private bool _attentionLow;
    private bool _clockLow;
    private bool _dataLow;

    // Where the head is along the track, in bits, and how far into the
    // current bit the disk has turned, in 16 MHz ticks.
    private int _bitPosition;
    private int _bitPositionOf;
    private int _bitTicks;
    private int _blankTicks;
    private bool _byteReady;

    // The byte on its way out to the disk, top bit next, and whether the
    // head was writing when the last bit went by.
    private byte _writeByte;
    private bool _wasWriting;

    // The last ten bits read, and how many of them have gone by since the
    // last byte boundary.
    private int _shifter;
    private int _bitCount;
    private bool _sync;
    private byte _openBus;

    /// <summary>Creates a drive with the given ROM, as if it had just been switched on.</summary>
    /// <param name="rom">The drive's DOS ROM. Has to be exactly 16K.</param>
    /// <exception cref="ArgumentException">The ROM is the wrong size.</exception>
    /// <remarks>
    /// The image is copied, so changing the array afterward doesn't change
    /// the drive.
    /// </remarks>
    public Drive1541(ReadOnlySpan<byte> rom)
    {
        if (rom.Length != RomSize)
        {
            throw new ArgumentException(
                $"The 1541 ROM has to be exactly {RomSize} bytes, but this one is {rom.Length}.", nameof(rom));
        }

        _rom = rom.ToArray();
        _bus = new Bus(this);
        Cpu = new Mos6502(_bus);

        // Until someone says otherwise, the bus is idle.
        UpdateBus(attentionLow: false, clockLow: false, dataLow: false);
        Reset();
    }

    /// <summary>The drive's CPU.</summary>
    public Mos6502 Cpu { get; }

    /// <summary>
    /// The first VIA, at $1800 in the drive. Its port B is the drive's
    /// end of the serial bus.
    /// </summary>
    public Via Via1 { get; } = new();

    /// <summary>
    /// The second VIA, at $1C00 in the drive. It runs the mechanics: the
    /// stepper motor, the spindle motor, the light on the front, and the
    /// bytes coming off the read head.
    /// </summary>
    public Via Via2 { get; } = new();

    /// <summary>The drive's 2K of RAM.</summary>
    public Span<byte> Ram => _ram;

    /// <summary>
    /// The disk in the drive, or <see langword="null"/> for none. Changing
    /// it is seen by the drive the way a real swap is: the slot is empty
    /// for a moment and then there's a disk in it again.
    /// </summary>
    public GcrDisk? Disk
    {
        get => _disk;
        set
        {
            _disk = value;
            _diskChangeLeft = DiskChangeCycles;
        }
    }

    /// <summary>
    /// The device number the drive answers to on the serial bus, 8 to 11.
    /// On a real drive this is set by cutting jumpers on the circuit
    /// board. The drive's program only looks at it when it starts, so
    /// follow a change with <see cref="Reset"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The number isn't 8, 9, 10 or 11.</exception>
    public int DeviceNumber
    {
        get => _deviceNumber;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 8);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 11);
            _deviceNumber = value;
        }
    }

    /// <summary>
    /// Where the head is, in half tracks from 0: track 1 is 0, track 18
    /// is 34. A drive that has just been created has its head over the
    /// directory track.
    /// </summary>
    public int HalfTrack { get; private set; } = DirectoryHalfTrack;

    /// <summary>Whether the spindle motor is on and the disk is turning.</summary>
    public bool MotorOn => Drives(0x04) == 0x04;

    /// <summary>Whether the light on the front of the drive is lit.</summary>
    public bool LedOn => Drives(0x08) == 0x08;

    /// <summary>
    /// Pulls the drive's reset line, which a C64 does whenever it's reset
    /// itself. The CPU restarts from the reset vector and both VIAs are
    /// reset. RAM keeps its contents and the head stays where it is.
    /// </summary>
    public void Reset()
    {
        Via1.Reset();
        Via2.Reset();
        Cpu.Reset();
        _shifter = 0;
        _bitCount = 0;
        _sync = false;
        _byteReady = false;
    }

    /// <summary>
    /// Connects the drive to the serial bus for a moment: tells it what
    /// everything else on the bus is doing to the three lines, and gets
    /// back the state of the clock and data lines with the drive's own
    /// pull added in.
    /// </summary>
    /// <param name="attentionLow">Whether the attention line is pulled low. Only the computer drives it.</param>
    /// <param name="clockLow">Whether anything else is pulling the clock line low.</param>
    /// <param name="dataLow">Whether anything else is pulling the data line low.</param>
    /// <returns>Whether each line is low once the drive has had its say.</returns>
    /// <remarks>
    /// Any device can pull a line low and nobody can push one high, so a
    /// line is low if anyone at all is pulling it. Call this whenever
    /// either side may have changed its mind, which in practice is once
    /// before each cycle of each side.
    /// </remarks>
    public (bool ClockLow, bool DataLow) UpdateBus(bool attentionLow, bool clockLow, bool dataLow)
    {
        _attentionLow = attentionLow;

        // Port B, bit 1 pulls data and bit 3 pulls clock. Bit 4 is the
        // drive's promise to answer attention: while it disagrees with
        // the attention line, a gate on the board pulls data low all by
        // itself, so the computer gets an answer faster than the drive's
        // program could give one.
        var port = Via1.PortBOutput;
        var answering = (port & 0x10) != 0;
        _clockLow = clockLow || (port & 0x08) != 0;
        _dataLow = dataLow || (port & 0x02) != 0 || answering != attentionLow;

        // The lines come back in through inverters: a low line reads 1.
        // Bits 5 and 6 are the device number jumpers. Attention also goes
        // to CA1 so it can interrupt.
        var jumpers = (_deviceNumber - 8) << 5;
        Via1.PortBInput = (byte)(0x1A
            | (_dataLow ? 0x01 : 0x00)
            | (_clockLow ? 0x04 : 0x00)
            | jumpers
            | (attentionLow ? 0x80 : 0x00));
        Via1.Ca1 = attentionLow;

        return (_clockLow, _dataLow);
    }

    /// <summary>
    /// Whether the drive itself is pulling the clock line low, going by
    /// what it was last told about the bus.
    /// </summary>
    public bool PullsClock => (Via1.PortBOutput & 0x08) != 0;

    /// <summary>
    /// Whether the drive itself is pulling the data line low, going by
    /// what it was last told about the bus. That's either its program's
    /// doing or the gate that answers attention.
    /// </summary>
    public bool PullsData => (Via1.PortBOutput & 0x02) != 0 || ((Via1.PortBOutput & 0x10) != 0) != _attentionLow;

    /// <summary>Runs the whole drive for exactly one cycle of its own clock.</summary>
    public void Tick()
    {
        // A byte that came off the disk during the last cycle sets the
        // CPU's overflow flag now: the pin takes a cycle to register. The
        // sync detector has no such wait, and programs that look for a
        // sync mark right after a byte count on the difference.
        if (_byteReady)
        {
            _byteReady = false;
            Cpu.SetOverflow();
        }

        Via1.Tick();
        Via2.Tick();
        TurnDisk();
        UpdateMechanics();

        Cpu.IrqLine = Via1.InterruptLine || Via2.InterruptLine;
        Cpu.Tick();
    }

    /// <summary>Runs the drive for a number of cycles of its own clock.</summary>
    /// <param name="cycles">How many cycles to run.</param>
    public void Run(long cycles)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cycles);
        for (var cycle = 0L; cycle < cycles; cycle++)
        {
            Tick();
        }
    }

    // Port B of the second VIA: bits 0 and 1 are the stepper motor, 2 the
    // spindle motor, 3 the light, 4 the write-protect sensor (in), 5 and 6
    // the speed, and 7 the sync detector (in, low while a sync mark is
    // under the head).
    private void UpdateMechanics()
    {
        // The stepper has four positions in a ring, and the head sits at
        // whichever one matches the half track it's on. Asking for the
        // next position around moves the head one half track that way.
        // Until the program has set both pins up as outputs the motor
        // isn't being told anything.
        var phase = Via2.PortBOutput & 0x03;
        var here = HalfTrack & 0x03;
        if (IsOutput(0x03) && phase != here)
        {
            if (phase == ((here + 1) & 0x03))
            {
                MoveHead(HalfTrack + 1);
            }
            else if (phase == ((here - 1) & 0x03))
            {
                MoveHead(HalfTrack - 1);
            }
        }

        if (_diskChangeLeft > 0)
        {
            _diskChangeLeft--;
        }

        // The sensor is a light shining through the notch in the disk's
        // sleeve. With no disk, or a notch, it sees the light and reads
        // 1. Every disk here has its notch covered.
        var settled = _disk is null || !_disk.WriteProtected;
        var seesLight = settled != (_diskChangeLeft > 0);
        Via2.PortBInput = (byte)(0x6F | (seesLight ? 0x10 : 0x00) | (_sync ? 0x00 : 0x80));
    }

    private void MoveHead(int halfTrack)
    {
        // Past either end the head just bangs against the stop, which is
        // the rattle a 1541 is known for.
        if (halfTrack < 0 || halfTrack >= GcrDisk.HalfTracks)
        {
            return;
        }

        // Tracks differ in length, so keep the head at the same angle
        // around the disk and not at the same count of bits. Crossing a
        // blank half track on the way doesn't lose the angle.
        HalfTrack = halfTrack;
        var length = TrackBits;
        if (length == 0)
        {
            return;
        }

        _bitPosition = _bitPositionOf == 0 ? 0 : (int)((long)_bitPosition * length / _bitPositionOf);
        _bitPositionOf = length;
    }

    // Direction register B of the second VIA says which pins the program
    // has taken charge of. A pin left as an input floats high, which
    // isn't the same as being told to be high.
    private bool IsOutput(int pins) => (Via2.Read(0x02) & pins) == pins;

    private int Drives(int pins) => IsOutput(pins) ? Via2.PortBOutput & pins : 0;

    private int TrackBits => _disk is null ? 0 : _disk.Track(HalfTrack).Length * 8;

    private void TurnDisk()
    {
        if (!MotorOn)
        {
            return;
        }

        // The speed setting says how long a bit lasts: 52 ticks at the
        // fastest setting, 3, up to 64 at the slowest, 0.
        var speed = (Via2.PortBOutput >> 5) & 0x03;
        var ticksPerBit = 64 - (4 * speed);
        _bitTicks += TicksPerCycle;
        while (_bitTicks >= ticksPerBit)
        {
            _bitTicks -= ticksPerBit;
            ReadBit();
        }

        // Over a half track with nothing on it there are no bits to
        // count, but the disk keeps turning all the same, once around
        // every fifth of a second. Keep the head's place moving at that
        // pace, measured in bits of the last track that had any, so it
        // comes down at the right angle on the next one.
        var length = TrackBits;
        if (length != 0)
        {
            _bitPositionOf = length;
            _blankTicks = 0;
            return;
        }

        if (_bitPositionOf == 0)
        {
            return;
        }

        _blankTicks += _bitPositionOf;
        while (_blankTicks >= CyclesPerTurn)
        {
            _blankTicks -= CyclesPerTurn;
            _bitPosition = (_bitPosition + 1) % _bitPositionOf;
        }
    }

    private void ReadBit()
    {
        // CB2 low switches the head from reading to writing. Bytes for the
        // head are picked up from port A at each byte boundary, and until
        // the first boundary comes there's nothing new to send, so what
        // goes onto the disk first is the rest of the byte that was last
        // read.
        var writing = !Via2.Cb2Output && _disk is { WriteProtected: false } && _diskChangeLeft == 0;
        if (writing && !_wasWriting)
        {
            _writeByte = (byte)_shifter;
        }

        _wasWriting = writing;

        var bit = 0;
        if (writing)
        {
            bit = WriteBit();
        }
        else if (_disk is not null && _diskChangeLeft == 0)
        {
            var track = _disk.Track(HalfTrack);
            if (track.Length > 0)
            {
                if (_bitPosition >= track.Length * 8)
                {
                    _bitPosition = 0;
                }

                _bitPositionOf = track.Length * 8;

                bit = (track[_bitPosition >> 3] >> (7 - (_bitPosition & 7))) & 1;
                _bitPosition++;
            }
        }

        _shifter = ((_shifter << 1) | bit) & 0x3FF;

        // Ten 1 bits in a row is a sync mark. While one is going by, the
        // byte counter is held at zero, so the first byte after it starts
        // on the first bit after it. CB2 says whether the head is reading
        // or writing, and the detector only works while reading.
        _sync = _shifter == 0x3FF && Via2.Cb2Output;
        if (_sync)
        {
            _bitCount = 0;
            return;
        }

        if (++_bitCount < 8)
        {
            return;
        }

        // A whole byte. Reading, it goes to port A. Writing, the next one
        // comes from there. Either way, if the program has asked to be
        // told (CA2 high), the "byte ready" line pulses: that clocks the
        // byte into the VIA and sets the CPU's overflow flag.
        _bitCount = 0;
        if (writing)
        {
            _writeByte = Via2.PortAOutput;
        }
        else
        {
            Via2.PortAInput = (byte)_shifter;
        }

        if (Via2.Ca2Output)
        {
            Via2.Ca1 = false;
            Via2.Ca1 = true;
            _byteReady = true;
        }
    }

    // Puts the next bit of the outgoing byte onto the disk. A track that
    // was never written comes into being at the speed the drive is set
    // to, with the head at the angle it was already at.
    private int WriteBit()
    {
        var speed = (Via2.PortBOutput >> 5) & 0x03;
        var length = _disk!.TrackBitsForWriting(HalfTrack, speed);
        if (_bitPositionOf != length)
        {
            _bitPosition = _bitPositionOf == 0 ? 0 : (int)((long)_bitPosition * length / _bitPositionOf);
            _bitPositionOf = length;
        }

        if (_bitPosition >= length)
        {
            _bitPosition = 0;
        }

        var bit = _writeByte >> 7;
        _writeByte <<= 1;
        _disk.WriteBit(HalfTrack, _bitPosition, bit);
        _bitPosition++;
        return bit;
    }

    /// <summary>Loads the drive's ROM from a provider and creates a drive with it.</summary>
    /// <param name="provider">Where to get the ROM image.</param>
    /// <returns>The drive.</returns>
    /// <exception cref="RomNotFoundException">The provider doesn't have the ROM.</exception>
    /// <exception cref="ArgumentException">The image is the wrong size.</exception>
    public static Drive1541 Load(IRomProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        return new Drive1541(provider.Load(RomKind.Drive1541));
    }

    // The drive's address decoding is as cheap as it could be made. The
    // top address line alone picks the ROM, so it shows up twice. Below
    // that, two more lines pick between RAM and the VIAs, and everything
    // repeats all the way up.
    private sealed class Bus(Drive1541 drive) : IBus
    {
        public byte Read(ushort address)
        {
            if ((address & 0x8000) != 0)
            {
                drive._openBus = drive._rom[address & 0x3FFF];
            }
            else if ((address & 0x1800) == 0x0000)
            {
                drive._openBus = drive._ram[address & 0x07FF];
            }
            else if ((address & 0x1C00) == 0x1800)
            {
                drive._openBus = drive.Via1.Read(address);
            }
            else if ((address & 0x1C00) == 0x1C00)
            {
                drive._openBus = drive.Via2.Read(address);
            }

            return drive._openBus;
        }

        public void Write(ushort address, byte value)
        {
            drive._openBus = value;
            if ((address & 0x8000) != 0)
            {
                return;
            }

            if ((address & 0x1800) == 0x0000)
            {
                drive._ram[address & 0x07FF] = value;
            }
            else if ((address & 0x1C00) == 0x1800)
            {
                drive.Via1.Write(address, value);
            }
            else if ((address & 0x1C00) == 0x1C00)
            {
                drive.Via2.Write(address, value);
            }
        }
    }
}
