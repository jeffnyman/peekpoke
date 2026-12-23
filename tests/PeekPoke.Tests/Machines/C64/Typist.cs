using PeekPoke.Machines.C64;

namespace PeekPoke.Tests.Machines.C64;

/// <summary>
/// Types text on the machine's keyboard the slow way, one key at a time,
/// holding each long enough for the KERNAL to notice it.
/// </summary>
internal static class Typist
{
    // The KERNAL looks at the keyboard sixty times a second, which is a bit
    // more often than once a frame. Two frames down and two frames up gives
    // it at least two looks at each.
    private const int FramesHeld = 2;

    private static readonly Dictionary<char, C64Key> Plain = new()
    {
        [' '] = C64Key.Space,
        ['\n'] = C64Key.Return,
        ['0'] = C64Key.Digit0,
        ['1'] = C64Key.Digit1,
        ['2'] = C64Key.Digit2,
        ['3'] = C64Key.Digit3,
        ['4'] = C64Key.Digit4,
        ['5'] = C64Key.Digit5,
        ['6'] = C64Key.Digit6,
        ['7'] = C64Key.Digit7,
        ['8'] = C64Key.Digit8,
        ['9'] = C64Key.Digit9,
        ['+'] = C64Key.Plus,
        ['-'] = C64Key.Minus,
        ['*'] = C64Key.Asterisk,
        ['/'] = C64Key.Slash,
        ['='] = C64Key.EqualsSign,
        ['.'] = C64Key.Period,
        [','] = C64Key.Comma,
        [':'] = C64Key.Colon,
        [';'] = C64Key.Semicolon,
        ['@'] = C64Key.At,
    };

    private static readonly Dictionary<char, C64Key> Shifted = new()
    {
        ['!'] = C64Key.Digit1,
        ['"'] = C64Key.Digit2,
        ['#'] = C64Key.Digit3,
        ['$'] = C64Key.Digit4,
        ['%'] = C64Key.Digit5,
        ['&'] = C64Key.Digit6,
        ['\''] = C64Key.Digit7,
        ['('] = C64Key.Digit8,
        [')'] = C64Key.Digit9,
        ['<'] = C64Key.Comma,
        ['>'] = C64Key.Period,
        ['?'] = C64Key.Slash,
    };

    /// <summary>
    /// Types the text. Letters must be uppercase, and a newline is RETURN.
    /// </summary>
    public static void Type(Commodore64 c64, string text)
    {
        foreach (var character in text)
        {
            if (character is >= 'A' and <= 'Z')
            {
                Tap(c64, Enum.Parse<C64Key>(character.ToString()));
            }
            else if (Plain.TryGetValue(character, out var key))
            {
                Tap(c64, key);
            }
            else if (Shifted.TryGetValue(character, out key))
            {
                Tap(c64, C64Key.LeftShift, key);
            }
            else
            {
                throw new ArgumentException($"Don't know how to type '{character}'.", nameof(text));
            }
        }
    }

    /// <summary>Presses the keys together, holds them, and lets them go.</summary>
    public static void Tap(Commodore64 c64, params C64Key[] keys)
    {
        foreach (var key in keys)
        {
            c64.Keyboard.Press(key);
        }

        RunFrames(c64);

        foreach (var key in keys)
        {
            c64.Keyboard.Release(key);
        }

        RunFrames(c64);
    }

    private static void RunFrames(Commodore64 c64)
    {
        for (var frame = 0; frame < FramesHeld; frame++)
        {
            c64.RunFrame();
        }
    }
}
