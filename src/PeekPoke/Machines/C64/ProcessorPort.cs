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

    // The 6510 only brings six of the eight bits out to pins.
    private const byte Floating = 0b1100_0000;

    /// <summary>
    /// The data direction register, at $0000. A set bit makes that line an
    /// output; a clear bit makes it an input.
    /// </summary>
    public byte Direction { get; set; }

    /// <summary>
    /// The output latch behind $0001: the value last written, whether or not
    /// each line is currently driving it out.
    /// </summary>
    public byte Latch { get; set; }

    /// <summary>
    /// What reading $0001 gives back: the latch for lines that are outputs,
    /// and the state of the pin for lines that are inputs.
    /// </summary>
    /// <remarks>
    /// Bits 6 and 7 aren't connected to anything on a 6510. On a real chip,
    /// when they're inputs they hold their last value for a while and then
    /// fade to zero. Here they simply read back the latch.
    /// </remarks>
    public byte Data => (byte)((Latch & (Direction | Floating)) | (PulledHigh & ~Direction));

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
        Direction = 0;
        Latch = 0;
    }
}
