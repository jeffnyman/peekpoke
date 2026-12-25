namespace PeekPoke.Machines.C64;

/// <summary>
/// The five switches inside a joystick: one for each direction, and the
/// fire button.
/// </summary>
/// <remarks>
/// The values are the bits a program finds them on when it reads the
/// port, though there a switch that's closed reads as 0, not 1.
/// </remarks>
[Flags]
public enum JoystickSwitches
{
    /// <summary>Nothing is pushed or pressed.</summary>
    None = 0,

    /// <summary>The stick is pushed up.</summary>
    Up = 0x01,

    /// <summary>The stick is pushed down.</summary>
    Down = 0x02,

    /// <summary>The stick is pushed left.</summary>
    Left = 0x04,

    /// <summary>The stick is pushed right.</summary>
    Right = 0x08,

    /// <summary>The fire button is pressed.</summary>
    Fire = 0x10,
}
