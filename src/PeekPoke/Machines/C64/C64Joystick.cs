namespace PeekPoke.Machines.C64;

/// <summary>
/// A joystick plugged into one of the Commodore 64's two control ports.
/// </summary>
/// <remarks>
/// <para>
/// A joystick of this kind is five switches and nothing else. Each one
/// connects a wire to ground when it's closed. A diagonal is two of them
/// closed at once.
/// </para>
/// <para>
/// Nothing here stops up and down, or left and right, from being closed
/// together. A real stick can't do that, but a host that reads a keyboard
/// can, and some programs behave oddly when it happens. It's the host's
/// business whether to allow it.
/// </para>
/// </remarks>
public sealed class C64Joystick
{
    private const JoystickSwitches All =
        JoystickSwitches.Up | JoystickSwitches.Down | JoystickSwitches.Left | JoystickSwitches.Right | JoystickSwitches.Fire;

    private JoystickSwitches _closed;

    /// <summary>
    /// The switches that are closed right now. Set this to put the stick
    /// in a position all at once.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The value has bits that aren't any of the five switches.
    /// </exception>
    public JoystickSwitches Closed
    {
        get => _closed;
        set
        {
            if ((value & ~All) != 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "A joystick only has five switches.");
            }

            _closed = value;
        }
    }

    /// <summary>Closes switches, leaving the others as they were.</summary>
    /// <param name="switches">The switches to close.</param>
    public void Press(JoystickSwitches switches) => Closed = _closed | switches;

    /// <summary>Opens switches, leaving the others as they were.</summary>
    /// <param name="switches">The switches to open.</param>
    public void Release(JoystickSwitches switches) => Closed = _closed & ~switches;

    /// <summary>Lets go of the stick and the button.</summary>
    public void ReleaseAll() => _closed = JoystickSwitches.None;
}
