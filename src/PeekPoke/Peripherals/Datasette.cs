using PeekPoke.Media;

namespace PeekPoke.Peripherals;

/// <summary>
/// The C2N Datasette, the cassette deck that plugs into the back of the
/// machine.
/// </summary>
/// <remarks>
/// <para>
/// There's very little to a Datasette. It has a motor, which the computer
/// switches on and off, and buttons, which a person presses. The computer
/// can't press PLAY. All it can do is see that some button is down, which
/// is why the KERNAL has to ask: PRESS PLAY ON TAPE. With PLAY down and
/// the motor running, the tape moves past the head, and each time the
/// signal on it falls the deck's read line gives a short pulse.
/// </para>
/// <para>
/// This plays tapes. It doesn't record, it has no fast forward, and the
/// motor is at full speed the instant it's switched on and stopped dead
/// the instant it's off, where a real one takes a moment to do either.
/// </para>
/// </remarks>
public sealed class Datasette
{
    private TapFile? _tape;
    private int _left;

    /// <summary>
    /// The tape in the deck, or <see langword="null"/> for none. A tape
    /// goes in rewound to the start.
    /// </summary>
    public TapFile? Tape
    {
        get => _tape;
        set
        {
            _tape = value;
            Rewind();
        }
    }

    /// <summary>
    /// Whether the PLAY button is down. It stays down until
    /// <see cref="Stop"/>, even when the tape runs out, since this deck
    /// has nothing to pop it back up.
    /// </summary>
    public bool PlayPressed { get; private set; }

    /// <summary>Whether the computer is running the motor. The machine sets this.</summary>
    public bool MotorOn { get; set; }

    /// <summary>How many pulses of the tape have gone past the head.</summary>
    public int Position { get; private set; }

    /// <summary>Whether the tape has run out, or there isn't one.</summary>
    public bool AtEnd => _tape is null || Position >= _tape.Pulses.Length;

    /// <summary>
    /// Whether the tape is moving: PLAY is down, the motor is running, and
    /// there's tape left.
    /// </summary>
    public bool Turning => PlayPressed && MotorOn && !AtEnd;

    /// <summary>
    /// The level on the read line, which is high except for the one cycle
    /// in which a pulse on the tape ends.
    /// </summary>
    public bool ReadLine { get; private set; } = true;

    /// <summary>Presses PLAY.</summary>
    public void Play() => PlayPressed = true;

    /// <summary>Presses STOP, which lets PLAY back up.</summary>
    public void Stop() => PlayPressed = false;

    /// <summary>Winds the tape back to the start. The buttons stay as they are.</summary>
    public void Rewind()
    {
        Position = 0;
        _left = _tape is { Pulses.Length: > 0 } ? _tape.Pulses[0] : 0;
    }

    /// <summary>Advances the deck by one of the machine's clock cycles.</summary>
    public void Tick()
    {
        ReadLine = true;
        if (!Turning)
        {
            return;
        }

        if (--_left > 0)
        {
            return;
        }

        ReadLine = false;
        Position++;
        _left = AtEnd ? 0 : _tape!.Pulses[Position];
    }
}
