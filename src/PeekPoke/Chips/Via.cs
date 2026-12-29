namespace PeekPoke.Chips;

/// <summary>
/// The 6522 VIA, the I/O chip Commodore used before the CIA and kept using
/// in its disk drives: two 8-bit ports, four handshake lines, two timers,
/// and one interrupt line to report on all of it.
/// </summary>
/// <remarks>
/// <para>
/// A 1541 has two of these. The first talks to the serial bus and the
/// second runs the drive mechanics: the stepper, the motor, and the bytes
/// coming off the read head. The chip itself knows none of that. It only
/// knows about its pins, so whatever owns it does the wiring.
/// </para>
/// <para>
/// Sixteen registers, repeated every sixteen addresses. This follows the
/// datasheet, and where the datasheet is silent, what the chips in real
/// drives have been measured doing. Still missing: the shift register.
/// Its data register just holds what was written and its interrupt never
/// fires, though timer 2 does keep time for it the way it should.
/// </para>
/// </remarks>
public sealed class Via
{
    /// <summary>The interrupt flag for an edge on CA2.</summary>
    public const byte Ca2Interrupt = 0x01;

    /// <summary>The interrupt flag for an edge on CA1.</summary>
    public const byte Ca1Interrupt = 0x02;

    /// <summary>The interrupt flag for the shift register.</summary>
    public const byte ShiftInterrupt = 0x04;

    /// <summary>The interrupt flag for an edge on CB2.</summary>
    public const byte Cb2Interrupt = 0x08;

    /// <summary>The interrupt flag for an edge on CB1.</summary>
    public const byte Cb1Interrupt = 0x10;

    /// <summary>The interrupt flag for timer 2 running out.</summary>
    public const byte Timer2Interrupt = 0x20;

    /// <summary>The interrupt flag for timer 1 running out.</summary>
    public const byte Timer1Interrupt = 0x40;

    private const byte InterruptSources = 0x7F;

    // The four settings a control line can have when it's an output.
    private const int Handshake = 0b100;
    private const int Pulse = 0b101;
    private const int HeldLow = 0b110;
    private const int HeldHigh = 0b111;

    private byte _outputA;
    private byte _outputB;
    private byte _directionA;
    private byte _directionB;
    private byte _latchedA = 0xFF;
    private byte _latchedB = 0xFF;
    private byte _shift;
    private byte _auxiliary;
    private byte _peripheral;
    private byte _interruptFlags;
    private byte _interruptEnable;

    private ushort _timer1 = 0xFFFF;
    private ushort _timer1Latch = 0xFFFF;
    private bool _timer1Loads;
    private bool _timer1Armed;
    private bool _timer1Pin = true;

    private ushort _timer2 = 0xFFFF;
    private byte _timer2LatchLow = 0xFF;
    private bool _timer2Holds;
    private bool _timer2Armed;
    private bool _timer2CountedPulses;
    private bool _pb6Was = true;

    private bool _ca1 = true;
    private bool _ca2 = true;
    private bool _cb1 = true;
    private bool _cb2 = true;
    private bool _ca2Out = true;
    private bool _cb2Out = true;
    private int _ca2PulseLeft;
    private int _cb2PulseLeft;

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
    public byte PortAOutput => (byte)(_outputA | ~_directionA);

    /// <summary>
    /// What the chip itself puts on the port B pins. A pin set to output
    /// carries its data bit. A pin set to input is pulled high.
    /// </summary>
    /// <remarks>
    /// Timer 1 can take over bit 7 to show when it runs out. A pin taken
    /// over this way is an output no matter what the direction register
    /// says.
    /// </remarks>
    public byte PortBOutput
    {
        get
        {
            var pins = _outputB | ~_directionB;
            if (Timer1DrivesPin)
            {
                pins = (pins & ~0x80) | (_timer1Pin ? 0x80 : 0x00);
            }

            return (byte)pins;
        }
    }

    /// <summary>
    /// The levels actually on the port A pins. A pin is low if either side
    /// pulls it low.
    /// </summary>
    public byte PortA => (byte)(PortAOutput & PortAInput);

    /// <summary>
    /// The levels actually on the port B pins. A pin is low if either side
    /// pulls it low.
    /// </summary>
    public byte PortB => (byte)(PortBOutput & PortBInput);

    /// <summary>
    /// The level the outside world puts on the CA1 pin. The chip watches
    /// for the edge the peripheral control register asks for, raises the
    /// CA1 interrupt flag on it, and (when port A latching is on) takes a
    /// snapshot of port A.
    /// </summary>
    public bool Ca1
    {
        get => _ca1;
        set
        {
            if (value == _ca1)
            {
                return;
            }

            _ca1 = value;
            if (value != ((_peripheral & 0x01) != 0))
            {
                return;
            }

            _latchedA = PortA;
            Raise(Ca1Interrupt);
            if (Ca2Mode == Handshake)
            {
                _ca2Out = true;
            }
        }
    }

    /// <summary>
    /// The level the outside world puts on the CA2 pin. It only matters
    /// while the peripheral control register has CA2 set up as an input.
    /// </summary>
    public bool Ca2Input
    {
        get => _ca2;
        set
        {
            if (value == _ca2)
            {
                return;
            }

            _ca2 = value;
            if (Ca2Mode < Handshake && value == ((Ca2Mode & 0b010) != 0))
            {
                Raise(Ca2Interrupt);
            }
        }
    }

    /// <summary>
    /// The level the outside world puts on the CB1 pin. The chip watches
    /// for the edge the peripheral control register asks for, raises the
    /// CB1 interrupt flag on it, and (when port B latching is on) takes a
    /// snapshot of port B.
    /// </summary>
    public bool Cb1
    {
        get => _cb1;
        set
        {
            if (value == _cb1)
            {
                return;
            }

            _cb1 = value;
            if (value != ((_peripheral & 0x10) != 0))
            {
                return;
            }

            _latchedB = PortBInput;
            Raise(Cb1Interrupt);
            if (Cb2Mode == Handshake)
            {
                _cb2Out = true;
            }
        }
    }

    /// <summary>
    /// The level the outside world puts on the CB2 pin. It only matters
    /// while the peripheral control register has CB2 set up as an input.
    /// </summary>
    public bool Cb2Input
    {
        get => _cb2;
        set
        {
            if (value == _cb2)
            {
                return;
            }

            _cb2 = value;
            if (Cb2Mode < Handshake && value == ((Cb2Mode & 0b010) != 0))
            {
                Raise(Cb2Interrupt);
            }
        }
    }

    /// <summary>
    /// What the chip itself puts on the CA2 pin. High whenever CA2 is set
    /// up as an input, since the chip isn't driving it then.
    /// </summary>
    public bool Ca2Output => Ca2Mode < Handshake || _ca2Out;

    /// <summary>
    /// What the chip itself puts on the CB2 pin. High whenever CB2 is set
    /// up as an input, since the chip isn't driving it then.
    /// </summary>
    public bool Cb2Output => Cb2Mode < Handshake || _cb2Out;

    /// <summary>
    /// Whether the chip is asking for an interrupt: some flag is up and
    /// that flag's interrupt is switched on.
    /// </summary>
    public bool InterruptLine => (_interruptFlags & _interruptEnable & InterruptSources) != 0;

    private int Ca2Mode => (_peripheral >> 1) & 0b111;

    private int Cb2Mode => (_peripheral >> 5) & 0b111;

    private bool Timer1DrivesPin => (_auxiliary & 0x80) != 0;

    private bool Timer1FreeRuns => (_auxiliary & 0x40) != 0;

    private bool Timer2CountsPulses => (_auxiliary & 0x20) != 0;

    // Three of the shift register's settings take their pace from timer 2.
    private bool Timer2PacesShifter => ((_auxiliary >> 2) & 0b111) is 0b001 or 0b100 or 0b101;

    /// <summary>
    /// Pulls the chip's reset pin: both ports become inputs, all four
    /// control lines become inputs, and all interrupts are switched off.
    /// The timers and the shift register keep whatever they held.
    /// </summary>
    public void Reset()
    {
        _outputA = 0;
        _outputB = 0;
        _directionA = 0;
        _directionB = 0;
        _auxiliary = 0;
        _peripheral = 0;
        _interruptFlags = 0;
        _interruptEnable = 0;
        _timer1Loads = false;
        _timer1Armed = false;
        _timer1Pin = true;
        _timer2Holds = false;
        _timer2Armed = false;
        _timer2CountedPulses = false;
        _ca2Out = true;
        _cb2Out = true;
        _ca2PulseLeft = 0;
        _cb2PulseLeft = 0;
    }

    /// <summary>Advances the chip by one clock cycle.</summary>
    public void Tick()
    {
        if (_ca2PulseLeft > 0 && --_ca2PulseLeft == 0)
        {
            _ca2Out = true;
        }

        if (_cb2PulseLeft > 0 && --_cb2PulseLeft == 0)
        {
            _cb2Out = true;
        }

        TickTimer1();
        TickTimer2();
    }

    /// <summary>Reads a register.</summary>
    /// <param name="address">Any address. Only the low four bits matter.</param>
    /// <returns>The value of the register.</returns>
    /// <remarks>
    /// Reading a port or a timer's low byte clears the interrupt flags that
    /// go with it, so this isn't a harmless peek.
    /// </remarks>
    public byte Read(ushort address)
    {
        switch (address & 0x0F)
        {
            case 0x00:
                var value = ReadPortB();
                TouchPortB();
                return value;

            case 0x01:
                value = ReadPortA();
                TouchPortA();
                return value;

            case 0x02: return _directionB;
            case 0x03: return _directionA;

            case 0x04:
                _interruptFlags &= unchecked((byte)~Timer1Interrupt);
                return (byte)_timer1;

            case 0x05: return (byte)(_timer1 >> 8);
            case 0x06: return (byte)_timer1Latch;
            case 0x07: return (byte)(_timer1Latch >> 8);

            case 0x08:
                _interruptFlags &= unchecked((byte)~Timer2Interrupt);
                return (byte)_timer2;

            case 0x09: return (byte)(_timer2 >> 8);
            case 0x0A: return _shift;
            case 0x0B: return _auxiliary;
            case 0x0C: return _peripheral;
            case 0x0D: return (byte)(_interruptFlags | (InterruptLine ? 0x80 : 0x00));
            case 0x0E: return (byte)(_interruptEnable | 0x80);

            // Port A again, but without the handshake and without
            // clearing any flags.
            default: return ReadPortA();
        }
    }

    /// <summary>Writes a register.</summary>
    /// <param name="address">Any address. Only the low four bits matter.</param>
    /// <param name="value">The value to write.</param>
    public void Write(ushort address, byte value)
    {
        switch (address & 0x0F)
        {
            case 0x00:
                _outputB = value;
                TouchPortB();
                StartHandshake(Cb2Mode, ref _cb2Out, ref _cb2PulseLeft);
                break;

            case 0x01:
                _outputA = value;
                TouchPortA();
                break;

            case 0x02: _directionB = value; break;
            case 0x03: _directionA = value; break;

            case 0x04:
            case 0x06:
                _timer1Latch = (ushort)((_timer1Latch & 0xFF00) | value);
                break;

            case 0x05:
                // This is the write that starts the timer. The counter
                // takes the latch on the next cycle and counts from there.
                _timer1Latch = (ushort)((_timer1Latch & 0x00FF) | (value << 8));
                _timer1Loads = true;
                _timer1Armed = true;
                _interruptFlags &= unchecked((byte)~Timer1Interrupt);
                if (Timer1DrivesPin)
                {
                    _timer1Pin = false;
                }

                break;

            case 0x07:
                // Changes what the timer starts over from without
                // disturbing the count in progress.
                _timer1Latch = (ushort)((_timer1Latch & 0x00FF) | (value << 8));
                _interruptFlags &= unchecked((byte)~Timer1Interrupt);
                break;

            case 0x08: _timer2LatchLow = value; break;

            case 0x09:
                _timer2 = (ushort)((value << 8) | _timer2LatchLow);
                _timer2Holds = true;
                _timer2Armed = true;
                _interruptFlags &= unchecked((byte)~Timer2Interrupt);
                break;

            case 0x0A: _shift = value; break;
            case 0x0B:
                _auxiliary = value;
                if (!Timer1DrivesPin)
                {
                    // With the timer's output switched off its pin
                    // goes back to resting high.
                    _timer1Pin = true;
                }

                break;
            case 0x0C: WritePeripheralControl(value); break;

            case 0x0D:
                // Writing a 1 to a flag knocks it down.
                _interruptFlags &= (byte)~(value & InterruptSources);
                break;

            case 0x0E: WriteInterruptEnable(value); break;
            default: _outputA = value; break;
        }
    }

    // Port A reads the pins themselves, even for pins set to output. With
    // latching on it reads the snapshot taken at the last CA1 edge for as
    // long as that edge's flag is still up.
    private byte ReadPortA() =>
        (_auxiliary & 0x01) != 0 && (_interruptFlags & Ca1Interrupt) != 0 ? _latchedA : PortA;

    // Port B is different: a pin set to output reads back what was written
    // to it, whatever the pin is really doing.
    private byte ReadPortB()
    {
        var latched = (_auxiliary & 0x02) != 0 && (_interruptFlags & Cb1Interrupt) != 0;
        var pins = latched ? _latchedB : PortBInput;
        var value = (_outputB & _directionB) | (pins & ~_directionB);
        if (Timer1DrivesPin)
        {
            value = (value & ~0x80) | (_timer1Pin ? 0x80 : 0x00);
        }

        return (byte)value;
    }

    // Reading or writing port A answers CA1 and CA2, and tells the other
    // side so through CA2 if that's how CA2 is set up.
    private void TouchPortA()
    {
        _interruptFlags &= unchecked((byte)~Ca1Interrupt);
        if (!IsIndependentInput(Ca2Mode))
        {
            _interruptFlags &= unchecked((byte)~Ca2Interrupt);
        }

        StartHandshake(Ca2Mode, ref _ca2Out, ref _ca2PulseLeft);
    }

    private void TouchPortB()
    {
        _interruptFlags &= unchecked((byte)~Cb1Interrupt);
        if (!IsIndependentInput(Cb2Mode))
        {
            _interruptFlags &= unchecked((byte)~Cb2Interrupt);
        }
    }

    // An "independent" input keeps its flag up through port accesses. Only
    // a write to the flag register clears it.
    private static bool IsIndependentInput(int mode) => mode is 0b001 or 0b011;

    private static void StartHandshake(int mode, ref bool line, ref int pulseLeft)
    {
        if (mode == Handshake)
        {
            line = false;
        }
        else if (mode == Pulse)
        {
            // Low for the one cycle after this one.
            line = false;
            pulseLeft = 2;
        }
    }

    private void WritePeripheralControl(byte value)
    {
        var oldCa2 = Ca2Mode;
        var oldCb2 = Cb2Mode;
        _peripheral = value;
        SettleOutput(oldCa2, Ca2Mode, ref _ca2Out, ref _ca2PulseLeft);
        SettleOutput(oldCb2, Cb2Mode, ref _cb2Out, ref _cb2PulseLeft);
    }

    private static void SettleOutput(int oldMode, int mode, ref bool line, ref int pulseLeft)
    {
        if (mode == HeldLow)
        {
            line = false;
            pulseLeft = 0;
        }
        else if (mode == HeldHigh || mode != oldMode)
        {
            line = true;
            pulseLeft = 0;
        }
    }

    // The enable register doesn't take a value. The top bit says whether
    // the other bits that are set should be switched on or switched off,
    // and the bits that are clear are left as they were.
    private void WriteInterruptEnable(byte value)
    {
        if ((value & 0x80) != 0)
        {
            _interruptEnable |= (byte)(value & InterruptSources);
        }
        else
        {
            _interruptEnable &= (byte)~value;
        }
    }

    private void Raise(byte source) => _interruptFlags |= source;

    // Timer 1 counts down every cycle. It runs out when it steps from zero
    // to $FFFF, and takes its latch again the cycle after, so a timer
    // loaded with N comes around every N + 2 cycles. It keeps going
    // around in one-shot mode too, but running out only counts for
    // something while the timer is armed. Writing the counter's high
    // byte arms it, and running out in one-shot mode disarms it again.
    // So a timer whose one shot is spent stays quiet even if it's then
    // switched to free running: it takes a new write to the counter to
    // wake it up. Each time it runs out armed, the pin flips over.
    private void TickTimer1()
    {
        if (_timer1Loads)
        {
            _timer1 = _timer1Latch;
            _timer1Loads = false;
            return;
        }

        if (_timer1-- != 0)
        {
            return;
        }

        _timer1Loads = true;
        if (!_timer1Armed)
        {
            return;
        }

        Raise(Timer1Interrupt);
        _timer1Armed = Timer1FreeRuns;
        if (Timer1DrivesPin)
        {
            _timer1Pin = !_timer1Pin;
        }
    }

    // Timer 2 is one-shot only and has no latch for its high byte. It
    // either counts cycles or counts falling edges on port B's bit 6. It
    // raises its flag once, stepping from zero to $FFFF, and then just
    // keeps counting down. A change of what it counts takes a cycle to
    // sink in. While it sets the pace for the shift register, its low
    // byte starts over from the latch each time it runs out instead of
    // wrapping around, and only the high byte carries on down.
    private void TickTimer2()
    {
        var pb6 = (PortB & 0x40) != 0;
        var fell = _pb6Was && !pb6;
        _pb6Was = pb6;

        var countsPulses = _timer2CountedPulses;
        _timer2CountedPulses = Timer2CountsPulses;
        if (countsPulses)
        {
            _timer2Holds = false;
            if (!fell)
            {
                return;
            }
        }
        else if (_timer2Holds)
        {
            _timer2Holds = false;
            return;
        }

        var ranOut = _timer2 == 0;
        if (Timer2PacesShifter && (_timer2 & 0xFF) == 0)
        {
            ranOut = _timer2 >> 8 == 0;
            _timer2 = (ushort)(((_timer2 - 0x100) & 0xFF00) | _timer2LatchLow);
        }
        else
        {
            _timer2--;
        }

        if (ranOut && _timer2Armed)
        {
            Raise(Timer2Interrupt);
            _timer2Armed = false;
        }
    }
}
