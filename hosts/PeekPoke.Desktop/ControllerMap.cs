using PeekPoke.Machines.C64;

namespace PeekPoke.Desktop;

/// <summary>
/// Turns what a real joystick or gamepad is doing into what a C64
/// joystick would be doing.
/// </summary>
/// <remarks>
/// A C64 joystick is five switches: four directions and a fire button.
/// It has no idea how far the stick is pushed, only whether it's pushed
/// far enough to close a switch. A modern stick reports a position, so
/// this decides how far is far enough.
/// </remarks>
internal static class ControllerMap
{
    /// <summary>The hat switch (or a gamepad's direction pad) pressed up.</summary>
    public const byte HatUp = 1;

    /// <summary>The hat switch pressed right.</summary>
    public const byte HatRight = 2;

    /// <summary>The hat switch pressed down.</summary>
    public const byte HatDown = 4;

    /// <summary>The hat switch pressed left.</summary>
    public const byte HatLeft = 8;

    /// <summary>
    /// How far the stick has to be from its center to count. The full
    /// throw is 32,767 either way, so this is a little over a third of
    /// it: far enough that a stick resting slightly off center does
    /// nothing, and not so far that diagonals are hard to hit.
    /// </summary>
    public const int Threshold = 12_000;

    /// <summary>The C64 joystick switches a real controller is closing.</summary>
    /// <param name="x">The stick's side-to-side position: negative is left.</param>
    /// <param name="y">The stick's front-to-back position: negative is up.</param>
    /// <param name="hat">The hat switch's directions, as the Hat values added together.</param>
    /// <param name="fire">Whether a button that counts as fire is down.</param>
    /// <returns>The switches.</returns>
    public static JoystickSwitches Read(int x, int y, byte hat, bool fire)
    {
        var switches = JoystickSwitches.None;

        if (x <= -Threshold || (hat & HatLeft) != 0)
        {
            switches |= JoystickSwitches.Left;
        }

        if (x >= Threshold || (hat & HatRight) != 0)
        {
            switches |= JoystickSwitches.Right;
        }

        if (y <= -Threshold || (hat & HatUp) != 0)
        {
            switches |= JoystickSwitches.Up;
        }

        if (y >= Threshold || (hat & HatDown) != 0)
        {
            switches |= JoystickSwitches.Down;
        }

        if (fire)
        {
            switches |= JoystickSwitches.Fire;
        }

        return switches;
    }

    /// <summary>
    /// What to tell the person when the controllers plugged in change.
    /// </summary>
    /// <param name="before">The names of the controllers there were.</param>
    /// <param name="after">The names of the controllers there are now.</param>
    /// <returns>Something to say, or null if nothing changed.</returns>
    public static string? Announce(IReadOnlyList<string> before, IReadOnlyList<string> after)
    {
        var arrived = after.Where(name => after.Count(n => n == name) > before.Count(n => n == name)).Distinct().ToList();
        if (arrived.Count > 0)
        {
            return $"{string.Join(" and ", arrived)} plugged in. It steers the joystick.";
        }

        var left = before.Where(name => before.Count(n => n == name) > after.Count(n => n == name)).Distinct().ToList();
        return left.Count > 0 ? $"{string.Join(" and ", left)} unplugged." : null;
    }
}
