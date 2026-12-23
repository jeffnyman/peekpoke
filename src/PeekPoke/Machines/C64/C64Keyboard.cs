namespace PeekPoke.Machines.C64;

/// <summary>
/// The Commodore 64's keyboard: sixty-four switches on an eight-by-eight
/// grid of wires, plus RESTORE off on its own.
/// </summary>
/// <remarks>
/// <para>
/// There's no keyboard controller in a C64. Eight wires run from port A of
/// the first CIA and eight from port B, and each key is a switch that joins
/// one of the first eight to one of the second. The KERNAL finds out what's
/// held down by pulling the port A wires low one at a time and watching
/// which port B wires follow.
/// </para>
/// <para>
/// Since the keys are plain switches with nothing to keep them apart,
/// holding three that share wires makes a fourth appear to be down as well.
/// Real keyboards do this, programs know about it, and so this does it too.
/// </para>
/// <para>
/// The keyboard holds no clock and no buffer. A key is down from
/// <see cref="Press"/> until <see cref="Release"/>, and it's up to the host
/// to hold it long enough to be noticed. The KERNAL looks sixty times a
/// second.
/// </para>
/// </remarks>
public sealed class C64Keyboard
{
    // One bit per key on the grid, numbered the way C64Key is.
    private ulong _down;

    /// <summary>
    /// Whether RESTORE is held down. The machine feeds this to the CPU's
    /// NMI line.
    /// </summary>
    public bool RestoreDown { get; private set; }

    /// <summary>Holds a key down. Pressing a key that's already down does nothing.</summary>
    /// <param name="key">The key to press.</param>
    public void Press(C64Key key)
    {
        if (key == C64Key.Restore)
        {
            RestoreDown = true;
            return;
        }

        _down |= Bit(key);
    }

    /// <summary>Lets a key go. Releasing a key that's already up does nothing.</summary>
    /// <param name="key">The key to release.</param>
    public void Release(C64Key key)
    {
        if (key == C64Key.Restore)
        {
            RestoreDown = false;
            return;
        }

        _down &= ~Bit(key);
    }

    /// <summary>Lets go of every key.</summary>
    public void ReleaseAll()
    {
        _down = 0;
        RestoreDown = false;
    }

    /// <summary>Says whether a key is being held down.</summary>
    /// <param name="key">The key to ask about.</param>
    /// <returns><see langword="true"/> if the key is down.</returns>
    public bool IsDown(C64Key key) =>
        key == C64Key.Restore ? RestoreDown : (_down & Bit(key)) != 0;

    /// <summary>
    /// Works out what the keys held down do to the sixteen wires, given what
    /// the CIA is putting on them.
    /// </summary>
    /// <param name="portA">The levels the CIA drives onto its port A pins.</param>
    /// <param name="portB">The levels the CIA drives onto its port B pins.</param>
    /// <returns>The levels that end up on each port's wires.</returns>
    /// <remarks>
    /// A key joins two wires, and a wire is low if anything on it is pulling
    /// it low. So a low wire drags down every wire it's joined to through a
    /// held key, and those drag down whatever they're joined to in turn. It
    /// works in both directions, which lets a program scan the keyboard
    /// backward, and some do.
    /// </remarks>
    public (byte PortA, byte PortB) Scan(byte portA, byte portB)
    {
        if (_down == 0)
        {
            return (portA, portB);
        }

        bool changed;
        do
        {
            changed = false;
            for (var remaining = _down; remaining != 0; remaining &= remaining - 1)
            {
                var key = System.Numerics.BitOperations.TrailingZeroCount(remaining);
                var wireA = (byte)(1 << (key >> 3));
                var wireB = (byte)(1 << (key & 0x07));
                var lowA = (portA & wireA) == 0;
                var lowB = (portB & wireB) == 0;
                if (lowA == lowB)
                {
                    continue;
                }

                portA &= (byte)~wireA;
                portB &= (byte)~wireB;
                changed = true;
            }
        }
        while (changed);

        return (portA, portB);
    }

    private static ulong Bit(C64Key key)
    {
        if (!Enum.IsDefined(key))
        {
            throw new ArgumentOutOfRangeException(nameof(key), key, "That isn't a key on the C64 keyboard.");
        }

        return 1UL << (int)key;
    }
}
