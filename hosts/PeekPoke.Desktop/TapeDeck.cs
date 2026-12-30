using PeekPoke.Media;
using PeekPoke.Peripherals;

namespace PeekPoke.Desktop;

/// <summary>
/// The hands on the cassette deck: putting a tape in, pressing its
/// buttons, and reading off what it's doing.
/// </summary>
/// <remarks>
/// A real deck's buttons are mechanical and get in each other's way on
/// purpose. PLAY stays down until STOP knocks it back up, and you can't
/// rewind or open the door with PLAY down. So everything here other
/// than PLAY lets PLAY up first.
/// </remarks>
internal sealed class TapeDeck
{
    private readonly Datasette _deck;

    public TapeDeck(Datasette deck) => _deck = deck;

    /// <summary>Whether there's a tape in the deck.</summary>
    public bool HasTape => _deck.Tape is not null;

    /// <summary>Whether PLAY is down.</summary>
    public bool Playing => _deck.PlayPressed;

    /// <summary>Whether the tape is moving, which also takes the C64 running the motor.</summary>
    public bool Moving => _deck.Turning;

    /// <summary>How far through the tape the head is, from 0 to 100.</summary>
    public int Percent => _deck.Tape is { Pulses.Length: > 0 } tape
        ? (int)(_deck.Position * 100L / tape.Pulses.Length)
        : 0;

    /// <summary>
    /// What the deck would show if it had a display: whether PLAY is
    /// down and how far along the tape is.
    /// </summary>
    public string Shows => $"{(Playing ? "▶" : "■")} tape {Percent}%";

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
        return ram.Length >= 0x07E8 && ram[0x0400..0x07E8].IndexOf(message) >= 0;
    }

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

    /// <summary>Winds the tape back to the start and leaves it stopped.</summary>
    public void Rewind()
    {
        _deck.Stop();
        _deck.Rewind();
    }
}
