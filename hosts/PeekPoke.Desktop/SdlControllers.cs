using PeekPoke.Machines.C64;

using SDL;

using static SDL.SDL3;

namespace PeekPoke.Desktop;

/// <summary>
/// Reads joysticks and gamepads through SDL.
/// </summary>
/// <remarks>
/// <para>
/// SDL knows a controller one of two ways. A gamepad it recognizes comes
/// with names for its parts, so the direction pad, the left stick, and
/// the four face buttons can be asked for by name. Anything else (a
/// flight stick, an arcade stick, an adapter for an old joystick) is just
/// numbered axes, hat switches, and buttons. For those the first two axes
/// and the first hat steer, and every button fires, since there's no
/// telling which one the person thinks of as the trigger.
/// </para>
/// <para>
/// There's no SDL window here and nothing reading SDL's events, so this
/// asks SDL to refresh its picture of the controllers every time it's
/// read, and tells it not to wait for a window of its own to have focus.
/// </para>
/// </remarks>
internal sealed unsafe class SdlControllers : IControllers
{
    private const SDL_InitFlags Subsystems = SDL_InitFlags.SDL_INIT_JOYSTICK | SDL_InitFlags.SDL_INIT_GAMEPAD;

    // How many reads go by between looks for controllers that have come
    // or gone. Reads happen about fifty times a second.
    private const int ReadsBetweenScans = 25;

    private readonly List<Device> _devices = [];
    private string[] _names = [];
    private int _untilScan;
    private bool _open = true;

    private SdlControllers()
    {
    }

    /// <inheritdoc />
    public IReadOnlyList<string> Names => _names;

    /// <summary>Gets SDL ready to read controllers.</summary>
    /// <param name="problem">What went wrong, if it couldn't.</param>
    /// <returns>The controllers, or null if SDL isn't up to it.</returns>
    public static SdlControllers? TryOpen(out string? problem)
    {
        try
        {
            SDL_SetHint(SDL_HINT_JOYSTICK_ALLOW_BACKGROUND_EVENTS, "1"u8);
            if (!SDL_InitSubSystem(Subsystems))
            {
                problem = SDL_GetError();
                return null;
            }

            problem = null;
            return new SdlControllers();
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            problem = error.Message;
            return null;
        }
    }

    /// <inheritdoc />
    public JoystickSwitches Read()
    {
        if (!_open)
        {
            return JoystickSwitches.None;
        }

        SDL_UpdateJoysticks();
        SDL_UpdateGamepads();

        // Nothing here reads SDL's events, so don't let them pile up.
        SDL_FlushEvents(SDL_EventType.SDL_EVENT_FIRST, SDL_EventType.SDL_EVENT_LAST);

        if (--_untilScan <= 0)
        {
            _untilScan = ReadsBetweenScans;
            Scan();
        }

        var switches = JoystickSwitches.None;
        foreach (var device in _devices)
        {
            switches |= device.Gamepad is not null ? ReadGamepad(device.Gamepad) : ReadJoystick(device.Joystick);
        }

        return switches;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (!_open)
        {
            return;
        }

        _open = false;
        foreach (var device in _devices)
        {
            Close(device);
        }

        _devices.Clear();
        _names = [];
        SDL_QuitSubSystem(Subsystems);
    }

    private static JoystickSwitches ReadGamepad(SDL_Gamepad* gamepad)
    {
        byte hat = 0;
        hat |= SDL_GetGamepadButton(gamepad, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_UP) ? ControllerMap.HatUp : (byte)0;
        hat |= SDL_GetGamepadButton(gamepad, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_DOWN) ? ControllerMap.HatDown : (byte)0;
        hat |= SDL_GetGamepadButton(gamepad, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_LEFT) ? ControllerMap.HatLeft : (byte)0;
        hat |= SDL_GetGamepadButton(gamepad, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_RIGHT) ? ControllerMap.HatRight : (byte)0;

        var fire = SDL_GetGamepadButton(gamepad, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_SOUTH)
            || SDL_GetGamepadButton(gamepad, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_EAST)
            || SDL_GetGamepadButton(gamepad, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_WEST)
            || SDL_GetGamepadButton(gamepad, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_NORTH);

        return ControllerMap.Read(
            SDL_GetGamepadAxis(gamepad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX),
            SDL_GetGamepadAxis(gamepad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTY),
            hat,
            fire);
    }

    private static JoystickSwitches ReadJoystick(SDL_Joystick* joystick)
    {
        var steers = SDL_GetNumJoystickAxes(joystick) >= 2;
        var x = steers ? SDL_GetJoystickAxis(joystick, 0) : 0;
        var y = steers ? SDL_GetJoystickAxis(joystick, 1) : 0;
        var hat = SDL_GetNumJoystickHats(joystick) > 0 ? SDL_GetJoystickHat(joystick, 0) : (byte)0;

        var fire = false;
        var buttons = SDL_GetNumJoystickButtons(joystick);
        for (var button = 0; button < buttons && !fire; button++)
        {
            fire = SDL_GetJoystickButton(joystick, button);
        }

        return ControllerMap.Read(x, y, hat, fire);
    }

    private static void Close(Device device)
    {
        if (device.Gamepad is not null)
        {
            SDL_CloseGamepad(device.Gamepad);
        }
        else
        {
            SDL_CloseJoystick(device.Joystick);
        }
    }

    // Opens controllers that have turned up and lets go of ones that
    // have gone.
    private void Scan()
    {
        using var found = SDL_GetJoysticks();
        var present = new List<SDL_JoystickID>();
        for (var i = 0; found is not null && i < found.Count; i++)
        {
            present.Add(found[i]);
        }

        var changed = false;
        for (var i = _devices.Count - 1; i >= 0; i--)
        {
            if (!present.Contains(_devices[i].Id))
            {
                Close(_devices[i]);
                _devices.RemoveAt(i);
                changed = true;
            }
        }

        foreach (var id in present)
        {
            if (_devices.Exists(device => device.Id == id))
            {
                continue;
            }

            var device = new Device { Id = id };
            if (SDL_IsGamepad(id))
            {
                device.Gamepad = SDL_OpenGamepad(id);
            }
            else
            {
                device.Joystick = SDL_OpenJoystick(id);
            }

            if (device.Gamepad is null && device.Joystick is null)
            {
                continue;
            }

            var name = SDL_GetJoystickNameForID(id);
            device.Name = string.IsNullOrWhiteSpace(name) ? "A controller" : name.Trim();
            _devices.Add(device);
            changed = true;
        }

        if (changed)
        {
            _names = [.. _devices.Select(device => device.Name)];
        }
    }

    private sealed class Device
    {
        public SDL_JoystickID Id { get; init; }

        public SDL_Gamepad* Gamepad { get; set; }

        public SDL_Joystick* Joystick { get; set; }

        public string Name { get; set; } = string.Empty;
    }
}
