using PeekPoke.Media;
using PeekPoke.Peripherals;

namespace PeekPoke.Desktop;

/// <summary>
/// The hands on the cassette deck: putting a tape in, pressing its
/// buttons, and reading off what it's doing.
/// </summary>
/// <remarks>
/// <para>
/// A real deck's buttons are mechanical and get in each other's way on
/// purpose. PLAY stays down until STOP knocks it back up, and you can't
/// rewind or open the door with PLAY down. So everything here other
/// than PLAY lets PLAY up first.
/// </para>
/// <para>
/// The deck records as well. What's recorded stays in memory, the way
/// what the disk drive writes does: whoever owns this asks for the
/// tape's bytes and decides where they go.
/// </para>
/// </remarks>
internal sealed class TapeDeck
{
    private readonly Datasette _deck;

    public TapeDeck(Datasette deck) => _deck = deck;

    /// <summary>Whether there's a tape in the deck.</summary>
    public bool HasTape => _deck.Tape is not null;

    /// <summary>Whether PLAY is down.</summary>
    public bool Playing => _deck.PlayPressed;

    /// <summary>Whether RECORD is down along with PLAY.</summary>
    public bool Recording => _deck.RecordPressed;

    /// <summary>
    /// Whether something has been recorded onto the tape that hasn't
    /// been saved. A recording still going on doesn't count until
    /// RECORD comes up.
    /// </summary>
    public bool HasChanges => _deck.Changed;

    /// <summary>Whether the tape is moving, which also takes the C64 running the motor.</summary>
    public bool Moving => _deck.Turning;

    /// <summary>How far through the tape the head is, from 0 to 100.</summary>
    public int Percent => _deck.Tape is { Pulses.Length: > 0 } tape
        ? (int)(_deck.Position * 100L / tape.Pulses.Length)
        : 0;

    /// <summary>
    /// What the deck would show if it had a display: which button is
    /// down, how far along the tape is, and whether there's anything on
    /// it that hasn't been saved. A tape being recorded onto has no
    /// length to be a percentage of, so it just says it's recording.
    /// </summary>
    public string Shows => Recording
        ? "● recording"
        : $"{(Playing ? "▶" : "■")} tape {Percent}%{(HasChanges ? " (unsaved)" : string.Empty)}";

    /// <summary>
    /// Whether the C64 has asked for PLAY and is waiting for it, going by
    /// what's on its screen. The KERNAL prints PRESS PLAY ON TAPE and
    /// then does nothing else until a button goes down.
    /// </summary>
    /// <param name="ram">The machine's memory, with the screen at its usual place, $0400.</param>
    /// <returns>Whether that message is on the screen.</returns>
    /// <remarks>
    /// This matters because PLAY at any other time doesn't load
    /// anything. The C64 runs the motor whenever a button is down, so
    /// the tape just winds past with nothing reading it.
    /// </remarks>
    public static bool AskedForPlay(ReadOnlySpan<byte> ram)
    {
        // PRESS PLAY ON TAPE in the codes the screen keeps characters
        // in, where A is 1 and a space is 32.
        ReadOnlySpan<byte> message = [16, 18, 5, 19, 19, 32, 16, 12, 1, 25, 32, 15, 14, 32, 20, 1, 16, 5];
        return OnScreen(ram, message);
    }

    /// <summary>
    /// Whether the C64 has asked for RECORD and PLAY, which it does in
    /// the middle of a SAVE with PRESS RECORD &amp; PLAY ON TAPE.
    /// </summary>
    /// <param name="ram">The machine's memory, with the screen at its usual place, $0400.</param>
    /// <returns>Whether that message is on the screen.</returns>
    public static bool AskedForRecord(ReadOnlySpan<byte> ram)
    {
        // PRESS RECORD & PLAY ON TAPE. The ampersand is 38.
        ReadOnlySpan<byte> message =
        [
            16, 18, 5, 19, 19, 32, 18, 5, 3, 15, 18, 4, 32, 38, 32, 16, 12, 1, 25, 32, 15, 14, 32, 20, 1, 16, 5,
        ];
        return OnScreen(ram, message);
    }

    /// <summary>Puts a blank tape in, with PLAY up, ready to record onto.</summary>
    public void InsertBlank()
    {
        _deck.Stop();
        _deck.Tape = TapFile.Blank();
    }

    /// <summary>Presses RECORD and PLAY together, which does nothing with no tape in.</summary>
    public void Record() => _deck.Record();

    /// <summary>
    /// The tape as the bytes of a <c>.tap</c> file. RECORD comes up
    /// first if it was down, since a recording isn't on the tape until
    /// it's finished.
    /// </summary>
    /// <returns>The file's bytes.</returns>
    /// <exception cref="InvalidOperationException">There's no tape in the deck.</exception>
    public byte[] TapeBytes()
    {
        if (Recording)
        {
            _deck.Stop();
        }

        return _deck.Tape is { } tape
            ? tape.ToBytes()
            : throw new InvalidOperationException("There's no tape in the deck to save.");
    }

    /// <summary>Notes that the tape has been saved, so there's nothing left to lose.</summary>
    public void MarkSaved() => _deck.Changed = false;

    /// <summary>Puts a tape in, rewound, with PLAY up.</summary>
    /// <param name="bytes">The whole <c>.tap</c> file.</param>
    /// <exception cref="ArgumentException">The file isn't a C64 <c>.tap</c>.</exception>
    public void Insert(ReadOnlySpan<byte> bytes)
    {
        var tape = TapFile.Parse(bytes);
        _deck.Stop();
        _deck.Tape = tape;
    }

    /// <summary>Takes the tape out.</summary>
    public void Eject()
    {
        _deck.Stop();
        _deck.Tape = null;
    }

    /// <summary>Presses PLAY, which does nothing with no tape in.</summary>
    public void Play()
    {
        if (HasTape)
        {
            _deck.Play();
        }
    }

    /// <summary>Presses STOP.</summary>
    public void Stop() => _deck.Stop();

    /// <summary>Presses PLAY if it's up and STOP if it's down.</summary>
    public void PlayOrStop()
    {
        if (Playing)
        {
            Stop();
        }
        else
        {
            Play();
        }
    }

    private static bool OnScreen(ReadOnlySpan<byte> ram, ReadOnlySpan<byte> message) =>
        ram.Length >= 0x07E8 && ram[0x0400..0x07E8].IndexOf(message) >= 0;

    /// <summary>Winds the tape back to the start and leaves it stopped.</summary>
    public void Rewind()
    {
        _deck.Stop();
        _deck.Rewind();
    }
}
