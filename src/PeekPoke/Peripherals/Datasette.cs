using System.Runtime.InteropServices;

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
/// With RECORD down as well, it goes the other way: whatever the
/// computer does to the write line goes onto the tape. A pulse runs
/// from one rise of that line to the next, because the deck turns the
/// signal over between writing it and reading it back.
/// </para>
/// <para>
/// Recording here is simpler than on real tape. It starts where the
/// head is and everything after that point is gone, where a real deck
/// would only wipe as much tape as went past. There's no fast forward,
/// and the motor is at full speed the instant it's switched on and
/// stopped dead the instant it's off, where a real one takes a moment
/// to do either.
/// </para>
/// </remarks>
public sealed class Datasette
{
    // The longest pulse a tape file can hold. A silence longer than
    // this is cut into pieces.
    private const int LongestPulse = 0xFFFFFF;

    private TapFile? _tape;
    private int _left;
    private List<int>? _recording;
    private int _sinceRise;
    private bool _writeLine;

    /// <summary>
    /// The tape in the deck, or <see langword="null"/> for none. A tape
    /// goes in rewound to the start, and changing tapes lets RECORD up.
    /// </summary>
    /// <remarks>
    /// While recording this still shows the tape as it was. What's been
    /// recorded joins it when RECORD comes up: on <see cref="Stop"/>,
    /// <see cref="Play"/>, <see cref="Rewind"/>, or a change of tape.
    /// </remarks>
    public TapFile? Tape
    {
        get => _tape;
        set
        {
            FinishRecording();
            _tape = value;
            Changed = false;
            Rewind();
        }
    }

    /// <summary>
    /// Whether the PLAY button is down. It stays down until
    /// <see cref="Stop"/>, even when the tape runs out, since this deck
    /// has nothing to pop it back up. RECORD holds it down too.
    /// </summary>
    public bool PlayPressed { get; private set; }

    /// <summary>Whether RECORD is down, along with PLAY.</summary>
    public bool RecordPressed => _recording is not null;

    /// <summary>Whether the computer is running the motor. The machine sets this.</summary>
    public bool MotorOn { get; set; }

    /// <summary>
    /// The level on the write line, which is what gets recorded. The
    /// machine sets this.
    /// </summary>
    public bool WriteLine { get; set; }

    /// <summary>
    /// Whether anything has been recorded onto the tape since it went
    /// in. Set it back to <see langword="false"/> once the tape has
    /// been kept somewhere.
    /// </summary>
    public bool Changed { get; set; }

    /// <summary>How many pulses of the tape have gone past the head.</summary>
    public int Position { get; private set; }

    /// <summary>Whether the tape has run out, or there isn't one. A tape being recorded onto never runs out.</summary>
    public bool AtEnd => _tape is null || (_recording is null && Position >= _tape.Pulses.Length);

    /// <summary>
    /// Whether the tape is moving: PLAY is down, the motor is running, and
    /// there's tape left.
    /// </summary>
    public bool Turning => PlayPressed && MotorOn && !AtEnd;

    /// <summary>
    /// The level on the read line, which is high except for the one cycle
    /// in which a pulse on the tape ends. Nothing is read while recording.
    /// </summary>
    public bool ReadLine { get; private set; } = true;

    /// <summary>Presses PLAY on its own, which lets RECORD up if it was down.</summary>
    public void Play()
    {
        FinishRecording();
        PlayPressed = true;
    }

    /// <summary>
    /// Presses RECORD and PLAY together. From here on what the computer
    /// writes goes onto the tape, starting where the head is, and
    /// whatever was on the tape after that point is gone. Does nothing
    /// with no tape in.
    /// </summary>
    public void Record()
    {
        if (_tape is null || _recording is not null)
        {
            return;
        }

        _recording = [.. _tape.Pulses[..Position]];
        _sinceRise = 0;
        _writeLine = WriteLine;
        PlayPressed = true;
    }

    /// <summary>Presses STOP, which lets PLAY and RECORD back up.</summary>
    public void Stop()
    {
        FinishRecording();
        PlayPressed = false;
    }

    /// <summary>Winds the tape back to the start. PLAY stays as it is, and RECORD comes up.</summary>
    public void Rewind()
    {
        FinishRecording();
        Position = 0;
        _left = _tape is { Pulses.Length: > 0 } ? _tape.Pulses[0] : 0;
    }

    /// <summary>Advances the deck by one of the machine's clock cycles.</summary>
    public void Tick()
    {
        ReadLine = true;
        if (!Turning)
        {
            _writeLine = WriteLine;
            return;
        }

        if (_recording is not null)
        {
            RecordCycle();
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

    // One cycle of tape going past the head with RECORD down. Time only
    // counts while the tape moves, so a pulse the motor stopped in the
    // middle of picks up where it left off.
    private void RecordCycle()
    {
        _sinceRise++;
        var rose = WriteLine && !_writeLine;
        _writeLine = WriteLine;

        if (rose || _sinceRise == LongestPulse)
        {
            _recording!.Add(_sinceRise);
            _sinceRise = 0;
            Position++;
        }
    }

    // Lets RECORD up. What was recorded becomes the tape. A pulse that
    // was still being written is dropped, since it never ended.
    private void FinishRecording()
    {
        if (_recording is null)
        {
            return;
        }

        var recorded = CollectionsMarshal.AsSpan(_recording);
        Changed = Changed || !_tape!.Pulses.SequenceEqual(recorded);
        _tape = TapFile.FromPulses(recorded);
        _recording = null;

        // Recording wiped everything after the head, so the head is at
        // the end of the tape now.
        _left = 0;
    }
}
