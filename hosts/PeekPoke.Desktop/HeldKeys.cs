using Avalonia.Input;

using PeekPoke.Machines.C64;

namespace PeekPoke.Desktop;

/// <summary>
/// Keeps track of which PC keys are down, and works out from them what
/// the C64's keyboard and joysticks should be doing.
/// </summary>
/// <remarks>
/// <para>
/// What a PC key means is settled when it goes down and doesn't change
/// until it comes back up. People let go of shift before they let go of
/// the key they were shifting, and the character shouldn't change under
/// them when they do.
/// </para>
/// <para>
/// The C64's side is worked out afresh from everything that's held, not
/// nudged one key at a time. Some PC keys hold down two C64 keys, and two
/// PC keys can share one, so letting go of a PC key can't simply let go
/// of its C64 keys.
/// </para>
/// </remarks>
internal sealed class HeldKeys
{
    // In the order they went down.
    private readonly List<(PhysicalKey Key, Meaning Meaning)> _held = [];

    /// <summary>
    /// Whether keys type the character printed on them. Otherwise they
    /// stand for the C64 key in the same spot.
    /// </summary>
    public bool Symbolic { get; set; } = true;

    /// <summary>The control port the joystick is in: 1, 2, or 0 for neither.</summary>
    public int JoystickPort { get; set; } = 2;

    /// <summary>
    /// Moves the joystick to the other control port. Games don't agree
    /// on which port they want, and the only way to find out is to try.
    /// An unplugged joystick stays unplugged.
    /// </summary>
    public void SwapJoystickPort() => JoystickPort = JoystickPort switch
    {
        1 => 2,
        2 => 1,
        _ => JoystickPort,
    };

    /// <summary>Whether the arrow keys steer the joystick instead of moving the cursor.</summary>
    public bool ArrowKeysSteer { get; set; }

    /// <summary>
    /// What a real joystick or gamepad is doing right now. It steers the
    /// same C64 joystick the keys do.
    /// </summary>
    public JoystickSwitches Controller { get; set; }

    /// <summary>Takes note of a key going down.</summary>
    /// <param name="key">Which key, by where it is on the keyboard.</param>
    /// <param name="symbol">The text the key press produced, if it produced any.</param>
    /// <returns><see langword="false"/> if the key means nothing to a C64.</returns>
    public bool Press(PhysicalKey key, string? symbol)
    {
        // A key that's held down repeats, and the repeats change nothing.
        if (_held.Exists(held => held.Key == key))
        {
            return true;
        }

        Meaning meaning;
        if (JoystickMap.For(key, arrowsToo: true) != JoystickSwitches.None && KeyMap.For(key).Count == 0)
        {
            // The numeric keypad: never anything but the joystick.
            meaning = new Meaning([], ShiftRule.AsHeld);
        }
        else if (Symbolic && SymbolMap.TryFind(symbol, out var typed, out var shift))
        {
            meaning = new Meaning([typed], shift);
        }
        else if (KeyMap.For(key) is { Count: > 0 } keys)
        {
            meaning = new Meaning(keys, ShiftRule.AsHeld);
        }
        else
        {
            return false;
        }

        _held.Add((key, meaning));
        return true;
    }

    /// <summary>Takes note of a key coming back up.</summary>
    /// <param name="key">Which key.</param>
    /// <returns><see langword="false"/> if the key wasn't being held.</returns>
    public bool Release(PhysicalKey key) => _held.RemoveAll(held => held.Key == key) > 0;

    /// <summary>Forgets every key, as if they'd all been let go.</summary>
    public void ReleaseAll() => _held.Clear();

    /// <summary>
    /// Sets the C64's keyboard and joysticks to match what's held.
    /// </summary>
    /// <param name="keyboard">The machine's keyboard.</param>
    /// <param name="joystick1">The joystick in control port 1.</param>
    /// <param name="joystick2">The joystick in control port 2.</param>
    public void Apply(C64Keyboard keyboard, C64Joystick joystick1, C64Joystick joystick2)
    {
        var steering = JoystickPort != 0;
        var stick = Controller;
        var shift = ShiftRule.AsHeld;

        keyboard.ReleaseAll();
        foreach (var (key, meaning) in _held)
        {
            var switches = steering ? JoystickMap.For(key, ArrowKeysSteer) : JoystickSwitches.None;
            if (switches != JoystickSwitches.None)
            {
                // A key that's steering isn't also typing.
                stick |= switches;
                continue;
            }

            foreach (var typed in meaning.Keys)
            {
                keyboard.Press(typed);
            }

            // If two characters want different things of shift, the one
            // typed last gets its way.
            if (meaning.Shift != ShiftRule.AsHeld)
            {
                shift = meaning.Shift;
            }
        }

        if (shift == ShiftRule.Up)
        {
            keyboard.Release(C64Key.LeftShift);
            keyboard.Release(C64Key.RightShift);
        }
        else if (shift == ShiftRule.Down)
        {
            keyboard.Press(C64Key.LeftShift);
        }

        joystick1.Closed = JoystickPort == 1 ? stick : JoystickSwitches.None;
        joystick2.Closed = JoystickPort == 2 ? stick : JoystickSwitches.None;
    }

    private readonly record struct Meaning(IReadOnlyList<C64Key> Keys, ShiftRule Shift);
}
