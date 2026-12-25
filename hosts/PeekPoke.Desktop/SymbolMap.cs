using PeekPoke.Machines.C64;

namespace PeekPoke.Desktop;

/// <summary>What a character needs the C64's shift keys to be doing.</summary>
internal enum ShiftRule
{
    /// <summary>Whatever the person's own shift keys are doing.</summary>
    AsHeld,

    /// <summary>Down, whether or not the person is holding one.</summary>
    Down,

    /// <summary>Up, even if the person is holding one.</summary>
    Up,
}

/// <summary>
/// Which C64 key, with or without shift, types a given character.
/// </summary>
/// <remarks>
/// <para>
/// This is the other way of mapping a keyboard. Going by position, the
/// key that says <c>"</c> on a PC does whatever the C64 key in that spot
/// does, which is a semicolon. Going by character, it types a <c>"</c>,
/// whatever it takes: on a C64 that's shift and 2.
/// </para>
/// <para>
/// The two keyboards don't agree about shift. An asterisk is shift and 8
/// on a PC and a key of its own on a C64, so typing one means holding the
/// asterisk key while pretending the person's shift key isn't down. A
/// double quote can go the other way on some layouts. That's what
/// <see cref="ShiftRule"/> is for.
/// </para>
/// <para>
/// Letters and the space bar take shift as it comes. Caps Lock would
/// otherwise turn every letter into a shifted one, and on a C64 that
/// gives graphics characters, not capitals.
/// </para>
/// <para>
/// A few characters have no C64 key at all, such as the curly braces.
/// Those aren't here, and neither is anything that isn't a character.
/// </para>
/// </remarks>
internal static class SymbolMap
{
    private static readonly Dictionary<char, (C64Key Key, ShiftRule Shift)> Symbols = new()
    {
        [' '] = (C64Key.Space, ShiftRule.AsHeld),

        ['0'] = (C64Key.Digit0, ShiftRule.Up),
        ['1'] = (C64Key.Digit1, ShiftRule.Up),
        ['2'] = (C64Key.Digit2, ShiftRule.Up),
        ['3'] = (C64Key.Digit3, ShiftRule.Up),
        ['4'] = (C64Key.Digit4, ShiftRule.Up),
        ['5'] = (C64Key.Digit5, ShiftRule.Up),
        ['6'] = (C64Key.Digit6, ShiftRule.Up),
        ['7'] = (C64Key.Digit7, ShiftRule.Up),
        ['8'] = (C64Key.Digit8, ShiftRule.Up),
        ['9'] = (C64Key.Digit9, ShiftRule.Up),

        ['+'] = (C64Key.Plus, ShiftRule.Up),
        ['-'] = (C64Key.Minus, ShiftRule.Up),
        ['@'] = (C64Key.At, ShiftRule.Up),
        ['*'] = (C64Key.Asterisk, ShiftRule.Up),
        [':'] = (C64Key.Colon, ShiftRule.Up),
        [';'] = (C64Key.Semicolon, ShiftRule.Up),
        ['='] = (C64Key.EqualsSign, ShiftRule.Up),
        [','] = (C64Key.Comma, ShiftRule.Up),
        ['.'] = (C64Key.Period, ShiftRule.Up),
        ['/'] = (C64Key.Slash, ShiftRule.Up),
        ['£'] = (C64Key.Pound, ShiftRule.Up),

        // The C64 has an up arrow where ASCII has a caret, and a left
        // arrow where ASCII has an underscore. BASIC's power sign is the
        // up arrow, which is the caret everywhere else.
        ['^'] = (C64Key.UpArrow, ShiftRule.Up),
        ['_'] = (C64Key.LeftArrow, ShiftRule.Up),

        ['!'] = (C64Key.Digit1, ShiftRule.Down),
        ['"'] = (C64Key.Digit2, ShiftRule.Down),
        ['#'] = (C64Key.Digit3, ShiftRule.Down),
        ['$'] = (C64Key.Digit4, ShiftRule.Down),
        ['%'] = (C64Key.Digit5, ShiftRule.Down),
        ['&'] = (C64Key.Digit6, ShiftRule.Down),
        ['\''] = (C64Key.Digit7, ShiftRule.Down),
        ['('] = (C64Key.Digit8, ShiftRule.Down),
        [')'] = (C64Key.Digit9, ShiftRule.Down),
        ['<'] = (C64Key.Comma, ShiftRule.Down),
        ['>'] = (C64Key.Period, ShiftRule.Down),
        ['?'] = (C64Key.Slash, ShiftRule.Down),
        ['['] = (C64Key.Colon, ShiftRule.Down),
        [']'] = (C64Key.Semicolon, ShiftRule.Down),
    };

    /// <summary>
    /// Finds the C64 key for what a PC key press typed.
    /// </summary>
    /// <param name="symbol">The text the key press produced, if it produced any.</param>
    /// <param name="key">The C64 key that types it.</param>
    /// <param name="shift">What the C64's shift keys have to be doing for it.</param>
    /// <returns><see langword="false"/> if there's no C64 key for it.</returns>
    public static bool TryFind(string? symbol, out C64Key key, out ShiftRule shift)
    {
        key = default;
        shift = ShiftRule.AsHeld;

        if (symbol is not { Length: 1 })
        {
            return false;
        }

        var character = char.ToUpperInvariant(symbol[0]);
        if (character is >= 'A' and <= 'Z')
        {
            key = Enum.Parse<C64Key>(character.ToString());
            return true;
        }

        if (Symbols.TryGetValue(character, out var found))
        {
            (key, shift) = found;
            return true;
        }

        return false;
    }
}
