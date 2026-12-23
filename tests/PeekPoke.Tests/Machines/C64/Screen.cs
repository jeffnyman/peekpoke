using System.Text;

using PeekPoke.Machines.C64;

namespace PeekPoke.Tests.Machines.C64;

/// <summary>
/// Reads text off the C64's screen by looking at screen memory directly,
/// which works whether or not anything is drawing a picture.
/// </summary>
internal static class Screen
{
    public const int Columns = 40;
    public const int Rows = 25;

    private const int Start = 0x0400;

    // A reversed space, which is what a blank looks like while the blinking
    // cursor is sitting on it. It reads as the blank it is.
    private const byte CursorOverBlank = 160;

    /// <summary>
    /// Returns one row of the screen as text, with trailing spaces removed.
    /// Only the characters that show up in ordinary uppercase text are
    /// translated. Anything else comes back as a question mark.
    /// </summary>
    public static string Row(C64Memory memory, int row)
    {
        var text = new StringBuilder(Columns);
        foreach (var code in memory.Ram.Slice(Start + (row * Columns), Columns))
        {
            text.Append(ToCharacter(code));
        }

        return text.ToString().TrimEnd();
    }

    public static IEnumerable<string> AllRows(C64Memory memory)
    {
        var rows = new List<string>(Rows);
        for (var row = 0; row < Rows; row++)
        {
            rows.Add(Row(memory, row));
        }

        return rows;
    }

    // Screen codes aren't ASCII, or even PETSCII. The letters sit at 1-26,
    // and the block from 32 to 63 happens to line up with ASCII.
    private static char ToCharacter(byte code) => code switch
    {
        0 => '@',
        >= 1 and <= 26 => (char)('A' + code - 1),
        >= 32 and <= 63 => (char)code,
        CursorOverBlank => ' ',
        _ => '?',
    };
}
