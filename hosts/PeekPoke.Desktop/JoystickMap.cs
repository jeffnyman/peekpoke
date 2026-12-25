using Avalonia.Input;

using PeekPoke.Machines.C64;

namespace PeekPoke.Desktop;

/// <summary>
/// Which keys on a PC keyboard stand in for a joystick.
/// </summary>
/// <remarks>
/// The numeric keypad is the joystick: 8, 4, 6, and 2 are the four
/// directions, the corners are the diagonals, and 0, 5, and the right
/// Ctrl key are the fire button. Not every keyboard has a keypad, so the
/// arrow keys can be asked to do the directions as well.
/// </remarks>
internal static class JoystickMap
{
    private static readonly Dictionary<PhysicalKey, JoystickSwitches> Keypad = new()
    {
        [PhysicalKey.NumPad8] = JoystickSwitches.Up,
        [PhysicalKey.NumPad2] = JoystickSwitches.Down,
        [PhysicalKey.NumPad4] = JoystickSwitches.Left,
        [PhysicalKey.NumPad6] = JoystickSwitches.Right,
        [PhysicalKey.NumPad7] = JoystickSwitches.Up | JoystickSwitches.Left,
        [PhysicalKey.NumPad9] = JoystickSwitches.Up | JoystickSwitches.Right,
        [PhysicalKey.NumPad1] = JoystickSwitches.Down | JoystickSwitches.Left,
        [PhysicalKey.NumPad3] = JoystickSwitches.Down | JoystickSwitches.Right,
        [PhysicalKey.NumPad0] = JoystickSwitches.Fire,
        [PhysicalKey.NumPad5] = JoystickSwitches.Fire,
        [PhysicalKey.ControlRight] = JoystickSwitches.Fire,
    };

    private static readonly Dictionary<PhysicalKey, JoystickSwitches> Arrows = new()
    {
        [PhysicalKey.ArrowUp] = JoystickSwitches.Up,
        [PhysicalKey.ArrowDown] = JoystickSwitches.Down,
        [PhysicalKey.ArrowLeft] = JoystickSwitches.Left,
        [PhysicalKey.ArrowRight] = JoystickSwitches.Right,
    };

    /// <summary>
    /// The joystick switches a PC key closes, or none if it isn't a
    /// joystick key.
    /// </summary>
    /// <param name="key">The PC key.</param>
    /// <param name="arrowsToo">Whether the arrow keys are standing in for the stick.</param>
    public static JoystickSwitches For(PhysicalKey key, bool arrowsToo)
    {
        if (Keypad.TryGetValue(key, out var switches))
        {
            return switches;
        }

        return arrowsToo && Arrows.TryGetValue(key, out switches) ? switches : JoystickSwitches.None;
    }
}
