namespace PeekPoke.Machines.C64;

/// <summary>
/// The six-bit I/O port built into the C64's 6510 CPU, which shows up in
/// memory at $0000 (direction) and $0001 (data).
/// </summary>
/// <remarks>
/// <para>
/// This little port punches well above its weight. Its low three lines,
/// LORAM, HIRAM, and CHAREN, decide whether the CPU sees ROM, RAM, or I/O in
/// the upper parts of memory. The next three run the cassette deck.
/// </para>
/// <para>
/// Each line is an output or an input depending on its direction bit. An
/// output carries whatever was last written. An input carries whatever the
/// outside world puts on it, and for the three banking lines that's a
/// pull-up resistor. So a freshly reset machine, with every line an input,
/// has all three high and all of its ROMs showing.
/// </para>
/// </remarks>
public sealed class ProcessorPort
{
    // Lines that read high when they're inputs: the three banking lines,
    // which have pull-ups, and cassette sense, which is high when no button
    // on the deck is pressed.
    private const byte PulledHigh = 0b0001_0111;

    // Lines with nothing holding them either way when they're inputs: the
    // cassette write line and the two bits that aren't connected at all.
    private const byte Floating = 0b1100_1000;

    private byte _direction;
    private byte _latch;

    // What each floating line was last driven to as an output.
    private byte _held;

    /// <summary>
    /// The data direction register, at $0000. A set bit makes that line an
    /// output; a clear bit makes it an input.
    /// </summary>
    public byte Direction
    {
        get => _direction;
        set
        {
            _direction = value;
            Drive();
        }
    }

    /// <summary>
    /// The output latch behind $0001: the value last written, whether or not
    /// each line is currently driving it out.
    /// </summary>
    public byte Latch
    {
        get => _latch;
        set
        {
            _latch = value;
            Drive();
        }
    }

    /// <summary>
    /// What reading $0001 gives back: the latch for lines that are outputs,
    /// and the state of the pin for lines that are inputs.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Bits 6 and 7 aren't connected to anything on a 6510, and bit 3 has
    /// nothing pulling it either way. Switch one of those from output to
    /// input and the pin keeps the charge it had, so it goes on reading as
    /// whatever it was last driven to. On a real chip that charge leaks away
    /// after a moment. Here it lasts until the next reset.
    /// </para>
    /// <para>
    /// Bit 5, the cassette motor line, reads low as an input.
    /// </para>
    /// </remarks>
    public byte Data => (byte)((Latch & Direction) | ((Pulled | (_held & Floating)) & ~Direction));

    /// <summary>
    /// The level on the cassette sense line, which the deck pulls low
    /// while any of its buttons is pressed down. High with no deck, or
    /// with nothing pressed. It's set from outside and a reset doesn't
    /// change it.
    /// </summary>
    public bool CassetteSense { get; set; } = true;

    /// <summary>
    /// Whether the port is telling the cassette deck's motor to run. The
    /// line works upside down: the motor runs while it's an output and
    /// low.
    /// </summary>
    public bool CassetteMotor => (Direction & 0x20) != 0 && (Latch & 0x20) == 0;

    /// <summary>The level on the cassette write line, which is what gets recorded.</summary>
    public bool CassetteWrite => (Data & 0x08) != 0;

    private int Pulled => CassetteSense ? PulledHigh : PulledHigh & ~0x10;

    /// <summary>
    /// The LORAM line. When low, the BASIC ROM is switched out.
    /// </summary>
    public bool LoRam => (Data & 0x01) != 0;

    /// <summary>
    /// The HIRAM line. When low, the KERNAL ROM is switched out, and BASIC
    /// goes with it.
    /// </summary>
    public bool HiRam => (Data & 0x02) != 0;

    /// <summary>
    /// The CHAREN line. When high, $D000-$DFFF is I/O. When low, it's the
    /// character ROM.
    /// </summary>
    public bool CharEn => (Data & 0x04) != 0;

    /// <summary>
    /// Puts the port back the way a reset leaves it: every line an input and
    /// the latch cleared.
    /// </summary>
    public void Reset()
    {
        _direction = 0;
        _latch = 0;
        _held = 0;
    }

    private void Drive() => _held = (byte)((_held & ~_direction) | (_latch & _direction));
}
