using PeekPoke.Machines.C64;

namespace PeekPoke.Desktop;

/// <summary>
/// The real joysticks and gamepads plugged into the computer.
/// </summary>
/// <remarks>
/// Avalonia has nothing for these either, so like the sound they come
/// from a library of the app's own choosing, kept behind this.
/// </remarks>
internal interface IControllers : IDisposable
{
    /// <summary>The names of the controllers plugged in right now.</summary>
    IReadOnlyList<string> Names { get; }

    /// <summary>
    /// Looks at every controller and says what a C64 joystick would be
    /// doing if it were all of them at once. Also notices controllers
    /// being plugged in and pulled out.
    /// </summary>
    /// <returns>The switches that are closed.</returns>
    JoystickSwitches Read();
}
