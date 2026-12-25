using Avalonia.Input;

using PeekPoke.Machines.C64;

namespace PeekPoke.Desktop;

/// <summary>
/// Which keys on a PC keyboard stand for which keys on a C64's.
/// </summary>
/// <remarks>
/// <para>
/// This goes by where a key is, not by what's printed on it. The C64
/// decides for itself what a key means, and it doesn't agree with a PC:
/// shift and 2 is a double quote there, not an at sign. Mapping positions
/// means everything on the C64's keyboard can be reached, and the keys
/// are about where a C64 owner's fingers expect them. The price is that a
/// few of them aren't where the PC's keycaps say.
/// </para>
/// <para>
/// A C64 has two cursor keys and four function keys, and gets the other
/// directions and the even-numbered function keys with shift. A PC has
/// keys of their own for those, so they're mapped to the C64 key with a
/// shift key held down alongside.
/// </para>
/// </remarks>
internal static class KeyMap
{
    private static readonly Dictionary<PhysicalKey, C64Key[]> Keys = new()
    {
        [PhysicalKey.A] = [C64Key.A],
        [PhysicalKey.B] = [C64Key.B],
        [PhysicalKey.C] = [C64Key.C],
        [PhysicalKey.D] = [C64Key.D],
        [PhysicalKey.E] = [C64Key.E],
        [PhysicalKey.F] = [C64Key.F],
        [PhysicalKey.G] = [C64Key.G],
        [PhysicalKey.H] = [C64Key.H],
        [PhysicalKey.I] = [C64Key.I],
        [PhysicalKey.J] = [C64Key.J],
        [PhysicalKey.K] = [C64Key.K],
        [PhysicalKey.L] = [C64Key.L],
        [PhysicalKey.M] = [C64Key.M],
        [PhysicalKey.N] = [C64Key.N],
        [PhysicalKey.O] = [C64Key.O],
        [PhysicalKey.P] = [C64Key.P],
        [PhysicalKey.Q] = [C64Key.Q],
        [PhysicalKey.R] = [C64Key.R],
        [PhysicalKey.S] = [C64Key.S],
        [PhysicalKey.T] = [C64Key.T],
        [PhysicalKey.U] = [C64Key.U],
        [PhysicalKey.V] = [C64Key.V],
        [PhysicalKey.W] = [C64Key.W],
        [PhysicalKey.X] = [C64Key.X],
        [PhysicalKey.Y] = [C64Key.Y],
        [PhysicalKey.Z] = [C64Key.Z],

        [PhysicalKey.Digit0] = [C64Key.Digit0],
        [PhysicalKey.Digit1] = [C64Key.Digit1],
        [PhysicalKey.Digit2] = [C64Key.Digit2],
        [PhysicalKey.Digit3] = [C64Key.Digit3],
        [PhysicalKey.Digit4] = [C64Key.Digit4],
        [PhysicalKey.Digit5] = [C64Key.Digit5],
        [PhysicalKey.Digit6] = [C64Key.Digit6],
        [PhysicalKey.Digit7] = [C64Key.Digit7],
        [PhysicalKey.Digit8] = [C64Key.Digit8],
        [PhysicalKey.Digit9] = [C64Key.Digit9],

        // The top row, either side of the digits.
        [PhysicalKey.Backquote] = [C64Key.LeftArrow],
        [PhysicalKey.Minus] = [C64Key.Plus],
        [PhysicalKey.Equal] = [C64Key.Minus],
        [PhysicalKey.Insert] = [C64Key.Pound],
        [PhysicalKey.Home] = [C64Key.Home],
        [PhysicalKey.Backspace] = [C64Key.Delete],

        // To the right of P.
        [PhysicalKey.BracketLeft] = [C64Key.At],
        [PhysicalKey.BracketRight] = [C64Key.Asterisk],
        [PhysicalKey.Delete] = [C64Key.UpArrow],
        [PhysicalKey.PageUp] = [C64Key.Restore],

        // To the right of L.
        [PhysicalKey.Semicolon] = [C64Key.Colon],
        [PhysicalKey.Quote] = [C64Key.Semicolon],
        [PhysicalKey.Backslash] = [C64Key.EqualsSign],
        [PhysicalKey.Enter] = [C64Key.Return],
        [PhysicalKey.NumPadEnter] = [C64Key.Return],

        // The bottom row.
        [PhysicalKey.Comma] = [C64Key.Comma],
        [PhysicalKey.Period] = [C64Key.Period],
        [PhysicalKey.Slash] = [C64Key.Slash],
        [PhysicalKey.Space] = [C64Key.Space],

        // Down the left-hand side.
        [PhysicalKey.Escape] = [C64Key.RunStop],
        [PhysicalKey.Tab] = [C64Key.Control],
        [PhysicalKey.ControlLeft] = [C64Key.Commodore],
        [PhysicalKey.ShiftLeft] = [C64Key.LeftShift],
        [PhysicalKey.ShiftRight] = [C64Key.RightShift],

        [PhysicalKey.ArrowRight] = [C64Key.CursorRight],
        [PhysicalKey.ArrowLeft] = [C64Key.RightShift, C64Key.CursorRight],
        [PhysicalKey.ArrowDown] = [C64Key.CursorDown],
        [PhysicalKey.ArrowUp] = [C64Key.RightShift, C64Key.CursorDown],

        [PhysicalKey.F1] = [C64Key.F1],
        [PhysicalKey.F2] = [C64Key.RightShift, C64Key.F1],
        [PhysicalKey.F3] = [C64Key.F3],
        [PhysicalKey.F4] = [C64Key.RightShift, C64Key.F3],
        [PhysicalKey.F5] = [C64Key.F5],
        [PhysicalKey.F6] = [C64Key.RightShift, C64Key.F5],
        [PhysicalKey.F7] = [C64Key.F7],
        [PhysicalKey.F8] = [C64Key.RightShift, C64Key.F7],
    };

    /// <summary>
    /// The C64 keys a PC key holds down, or none if it has no part to play.
    /// </summary>
    public static IReadOnlyList<C64Key> For(PhysicalKey key) =>
        Keys.TryGetValue(key, out var keys) ? keys : [];
}
