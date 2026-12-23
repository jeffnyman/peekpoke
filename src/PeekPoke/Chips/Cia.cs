namespace PeekPoke.Chips;

/// <summary>
/// The 6526 CIA, the C64's general-purpose I/O chip: two 8-bit ports, two
/// 16-bit timers, a time-of-day clock, and one interrupt line to report on
/// all of it.
/// </summary>
/// <remarks>
/// <para>
/// A C64 has two of these. The first reads the keyboard and joysticks and
/// drives the CPU's IRQ line. The second handles the serial bus, picks which
/// part of memory the video chip looks at, and drives NMI. The chip itself
/// knows none of that. It only knows about its pins, so the machine does the
/// wiring.
/// </para>
/// <para>
/// Sixteen registers, repeated every sixteen addresses. This models the
/// original 6526, where the interrupt line follows the interrupt flag by one
/// cycle. Still missing: the serial shift register (its data register just
/// holds what was written), the timer outputs on port B, and the FLAG and
/// CNT pins. Timers set to count CNT pulses never count.
/// </para>
/// </remarks>
public sealed class Cia
{
    private const byte TimerAInterrupt = 0x01;
    private const byte TimerBInterrupt = 0x02;
    private const byte AlarmInterrupt = 0x04;
    private const byte InterruptSources = 0x1F;

    private readonly Timer _timerA = new();
    private readonly Timer _timerB = new();

    private byte _latchA;
    private byte _latchB;
    private byte _directionA;
    private byte _directionB;
    private byte _serialData;

    private byte _interruptData;
    private byte _interruptMask;
    private bool _interruptNext;

    // The clock, its alarm, and the snapshot a program reads from. Each is
    // tenths, seconds, minutes, hours, all in BCD, with AM/PM in the top
    // bit of the hours.
    private readonly byte[] _clock = [0x00, 0x00, 0x00, 0x01];
    private readonly byte[] _alarm = new byte[4];
    private readonly byte[] _clockSnapshot = new byte[4];
    private bool _clockSnapshotHeld;
    private bool _clockStopped;
    private int _clockDivider;

    /// <summary>
    /// The levels the outside world puts on the port A pins. A 1 bit leaves
    /// the pin alone and a 0 bit pulls it low. Nothing connected is $FF.
    /// </summary>
    public byte PortAInput { get; set; } = 0xFF;

    /// <summary>
    /// The levels the outside world puts on the port B pins. A 1 bit leaves
    /// the pin alone and a 0 bit pulls it low. Nothing connected is $FF.
    /// </summary>
    public byte PortBInput { get; set; } = 0xFF;

    /// <summary>
    /// What the chip itself puts on the port A pins. A pin set to output
    /// carries its data bit. A pin set to input is pulled high.
    /// </summary>
    public byte PortAOutput => (byte)(_latchA | ~_directionA);

    /// <summary>
    /// What the chip itself puts on the port B pins. A pin set to output
    /// carries its data bit. A pin set to input is pulled high.
    /// </summary>
    public byte PortBOutput => (byte)(_latchB | ~_directionB);

    /// <summary>
    /// The levels actually on the port A pins, which is what a program reads
    /// back. A pin is low if either side pulls it low.
    /// </summary>
    public byte PortA => (byte)(PortAOutput & PortAInput);

    /// <summary>
    /// The levels actually on the port B pins, which is what a program reads
    /// back. A pin is low if either side pulls it low.
    /// </summary>
    public byte PortB => (byte)(PortBOutput & PortBInput);

    /// <summary>
    /// Whether the chip is asking for an interrupt. It keeps asking until a
    /// program reads the interrupt register.
    /// </summary>
    public bool InterruptLine { get; private set; }

    /// <summary>
    /// Pulls the chip's reset pin: both ports become inputs, the timers stop
    /// with their latches at $FFFF, and all interrupts are switched off.
    /// </summary>
    public void Reset()
    {
        _latchA = 0;
        _latchB = 0;
        _directionA = 0;
        _directionB = 0;
        _serialData = 0;
        _interruptData = 0;
        _interruptMask = 0;
        _interruptNext = false;
        InterruptLine = false;
        _timerA.Reset();
        _timerB.Reset();
        _clockSnapshotHeld = false;
        _clockStopped = false;
    }

    /// <summary>Advances the chip by one clock cycle.</summary>
    public void Tick()
    {
        if (_interruptNext)
        {
            _interruptNext = false;
            InterruptLine = true;
        }

        var timerAUnderflowed = _timerA.Tick(pulse: !_timerA.CountsExternalPulses);
        if (timerAUnderflowed)
        {
            Raise(TimerAInterrupt);
        }

        // Timer B can count clock cycles or timer A running out. Its other
        // two settings involve the CNT pin, which nothing is connected to. A
        // pin left alone sits high, so "timer A while CNT is high" is just
        // timer A, and "pulses on CNT" never happens.
        var timerBPulse = ((_timerB.Control >> 5) & 0x03) switch
        {
            0 => true,
            1 => false,
            _ => timerAUnderflowed,
        };

        if (_timerB.Tick(timerBPulse))
        {
            Raise(TimerBInterrupt);
        }
    }

    /// <summary>
    /// Advances the time-of-day clock by one cycle of mains power. The clock
    /// doesn't run off the system clock. It counts the 50 or 60 Hz coming
    /// out of the wall, so the machine calls this at that rate.
    /// </summary>
    public void TickTimeOfDay()
    {
        if (_clockStopped)
        {
            return;
        }

        // Control register A says whether to expect 50 or 60 Hz. Get it
        // wrong, as the C64's own KERNAL does on PAL machines, and the clock
        // runs slow or fast.
        var cyclesPerTenth = (_timerA.Control & 0x80) != 0 ? 5 : 6;
        if (++_clockDivider < cyclesPerTenth)
        {
            return;
        }

        _clockDivider = 0;
        AdvanceClock();

        if (_clock.AsSpan().SequenceEqual(_alarm))
        {
            Raise(AlarmInterrupt);
        }
    }

    /// <summary>Reads a register.</summary>
    /// <param name="address">Any address. Only the low four bits matter.</param>
    /// <returns>The value of the register.</returns>
    /// <remarks>
    /// Reading the interrupt register clears it and lets go of the interrupt
    /// line, so this isn't a harmless peek.
    /// </remarks>
    public byte Read(ushort address)
    {
        switch (address & 0x0F)
        {
            case 0x00: return PortA;
            case 0x01: return PortB;
            case 0x02: return _directionA;
            case 0x03: return _directionB;
            case 0x04: return (byte)_timerA.Counter;
            case 0x05: return (byte)(_timerA.Counter >> 8);
            case 0x06: return (byte)_timerB.Counter;
            case 0x07: return (byte)(_timerB.Counter >> 8);

            case 0x08:
                // Reading the tenths lets the snapshot go again.
                var tenths = ReadClock(0);
                _clockSnapshotHeld = false;
                return tenths;

            case 0x09: return ReadClock(1);
            case 0x0A: return ReadClock(2);

            case 0x0B:
                // Reading the hours freezes what the program sees, so the
                // time can't roll over halfway through being read. The clock
                // itself keeps running.
                if (!_clockSnapshotHeld)
                {
                    _clock.CopyTo(_clockSnapshot, 0);
                    _clockSnapshotHeld = true;
                }

                return _clockSnapshot[3];

            case 0x0C: return _serialData;

            case 0x0D:
                var data = (byte)(_interruptData | (InterruptLine ? 0x80 : 0x00));
                _interruptData = 0;
                _interruptNext = false;
                InterruptLine = false;
                return data;

            case 0x0E: return _timerA.Control;
            default: return _timerB.Control;
        }
    }

    /// <summary>Writes a register.</summary>
    /// <param name="address">Any address. Only the low four bits matter.</param>
    /// <param name="value">The value to write.</param>
    public void Write(ushort address, byte value)
    {
        switch (address & 0x0F)
        {
            case 0x00: _latchA = value; break;
            case 0x01: _latchB = value; break;
            case 0x02: _directionA = value; break;
            case 0x03: _directionB = value; break;
            case 0x04: _timerA.WriteLatchLow(value); break;
            case 0x05: _timerA.WriteLatchHigh(value); break;
            case 0x06: _timerB.WriteLatchLow(value); break;
            case 0x07: _timerB.WriteLatchHigh(value); break;
            case 0x08: WriteClock(0, (byte)(value & 0x0F)); break;
            case 0x09: WriteClock(1, (byte)(value & 0x7F)); break;
            case 0x0A: WriteClock(2, (byte)(value & 0x7F)); break;
            case 0x0B: WriteClock(3, (byte)(value & 0x9F)); break;
            case 0x0C: _serialData = value; break;
            case 0x0D: WriteInterruptMask(value); break;
            case 0x0E: _timerA.WriteControl(value); break;
            default: _timerB.WriteControl(value); break;
        }
    }

    private void Raise(byte source)
    {
        _interruptData |= source;
        if ((_interruptMask & source) != 0 && !InterruptLine)
        {
            _interruptNext = true;
        }
    }

    // The mask register doesn't take a value. The top bit says whether the
    // other bits that are set should be switched on or switched off, and the
    // bits that are clear are left as they were.
    private void WriteInterruptMask(byte value)
    {
        if ((value & 0x80) != 0)
        {
            _interruptMask |= (byte)(value & InterruptSources);
        }
        else
        {
            _interruptMask &= (byte)~value;
        }

        // Switching on a source that has already fired gets an interrupt.
        if ((_interruptData & _interruptMask) != 0 && !InterruptLine)
        {
            _interruptNext = true;
        }
    }

    private byte ReadClock(int part) => _clockSnapshotHeld ? _clockSnapshot[part] : _clock[part];

    private void WriteClock(int part, byte value)
    {
        // The top bit of control register B picks whether writes set the
        // clock or the alarm.
        if ((_timerB.Control & 0x80) != 0)
        {
            _alarm[part] = value;
            return;
        }

        _clock[part] = value;

        // Setting the hours stops the clock and setting the tenths starts
        // it again, so a time can be set without it ticking over partway.
        if (part == 3)
        {
            _clockStopped = true;
        }
        else if (part == 0)
        {
            _clockStopped = false;
            _clockDivider = 0;
        }
    }

    private void AdvanceClock()
    {
        _clock[0] = (byte)((_clock[0] + 1) & 0x0F);
        if (_clock[0] != 0x0A)
        {
            return;
        }

        _clock[0] = 0;
        _clock[1] = NextBcd(_clock[1]);
        if (_clock[1] != 0x60)
        {
            return;
        }

        _clock[1] = 0;
        _clock[2] = NextBcd(_clock[2]);
        if (_clock[2] != 0x60)
        {
            return;
        }

        _clock[2] = 0;

        // A twelve-hour clock: 11 rolls to 12 and flips AM/PM, and 12 rolls
        // to 1.
        var afternoon = (byte)(_clock[3] & 0x80);
        var hour = (byte)(_clock[3] & 0x1F);
        switch (hour)
        {
            case 0x11:
                hour = 0x12;
                afternoon ^= 0x80;
                break;

            case 0x12:
                hour = 0x01;
                break;

            default:
                hour = NextBcd(hour);
                break;
        }

        _clock[3] = (byte)(afternoon | hour);
    }

    private static byte NextBcd(byte value) =>
        (byte)((value & 0x0F) == 0x09 ? (value & 0xF0) + 0x10 : value + 1);

    // One of the two interval timers: a 16-bit counter that counts down and
    // a latch holding the value it starts over from.
    private sealed class Timer
    {
        private const byte StartBit = 0x01;
        private const byte OneShotBit = 0x08;
        private const byte ForceLoadBit = 0x10;
        private const byte ExternalPulsesBit = 0x20;

        // Changes don't take hold at once. A pulse to count spends two
        // cycles working through the chip before the counter moves, so this
        // holds the last three cycles' worth, newest in bit 0.
        private int _pulses;

        // A load asked for by a program lands two cycles later. Zero when
        // there's none on the way.
        private int _loadCountdown;

        private ushort _latch = 0xFFFF;

        public ushort Counter { get; private set; }

        public byte Control { get; private set; }

        public bool CountsExternalPulses => (Control & ExternalPulsesBit) != 0;

        public void Reset()
        {
            _latch = 0xFFFF;
            Counter = 0;
            Control = 0;
            _pulses = 0;
            _loadCountdown = 0;
        }

        public void WriteLatchLow(byte value) => _latch = (ushort)((_latch & 0xFF00) | value);

        public void WriteLatchHigh(byte value)
        {
            _latch = (ushort)((_latch & 0x00FF) | (value << 8));

            // A stopped timer takes the new value right away. A running one
            // picks it up the next time it runs out.
            if ((Control & StartBit) == 0)
            {
                _loadCountdown = 2;
            }
        }

        public void WriteControl(byte value)
        {
            // The force-load bit is a trigger, not a setting. It never
            // reads back as set.
            Control = (byte)(value & ~ForceLoadBit);
            if ((value & ForceLoadBit) != 0)
            {
                _loadCountdown = 2;
            }
        }

        // Runs the timer for a cycle and says whether it ran out. The pulse
        // is whatever this timer counts: every cycle, or the other timer
        // running out.
        public bool Tick(bool pulse)
        {
            var started = (Control & StartBit) != 0;
            _pulses = ((_pulses << 1) | (started && pulse ? 1 : 0)) & 0b111;

            var underflowed = false;
            if ((_pulses & 0b100) != 0)
            {
                if (Counter == 0)
                {
                    // Running out takes the place of a count, which is why a
                    // timer loaded with N comes around every N + 1 cycles.
                    underflowed = true;
                    Counter = _latch;

                    if ((Control & OneShotBit) != 0)
                    {
                        Control &= unchecked((byte)~StartBit);
                        _pulses = 0;
                    }
                }
                else
                {
                    Counter--;
                }
            }

            if (_loadCountdown > 0 && --_loadCountdown == 0)
            {
                Counter = _latch;
            }

            return underflowed;
        }
    }
}
