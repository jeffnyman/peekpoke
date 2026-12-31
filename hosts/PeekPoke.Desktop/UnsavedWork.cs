namespace PeekPoke.Desktop;

/// <summary>
/// What to ask before doing something that would throw away work that
/// only exists in memory.
/// </summary>
/// <remarks>
/// What the drive writes to a disk, what the deck records onto a tape,
/// and what a program writes into a cartridge all stay in memory until
/// they're saved on purpose. That keeps the files they came from safe,
/// and it means there's something to lose. So before any of them with
/// unsaved work on it is taken out, swapped, or lost with the window,
/// the app asks.
/// </remarks>
internal static class UnsavedWork
{
    /// <summary>The question to ask, or <see langword="null"/> when there's nothing to lose.</summary>
    /// <param name="disk">Whether a disk with unsaved changes is about to go.</param>
    /// <param name="tape">Whether a tape with an unsaved recording is about to go.</param>
    /// <param name="cartridge">Whether a cartridge a program has written to is about to go.</param>
    /// <returns>The question, which says what would be lost and where to save it.</returns>
    public static string? Question(bool disk, bool tape, bool cartridge = false)
    {
        var lost = new List<(string What, string Save)>();
        if (disk)
        {
            lost.Add(("the disk has been written to", "Save disk as on the Drive menu"));
        }

        if (tape)
        {
            lost.Add(("the tape has a new recording on it", "Save tape as on the Tape menu"));
        }

        if (cartridge)
        {
            lost.Add(("the cartridge has been written to", "Save cartridge as on the Machine menu"));
        }

        switch (lost.Count)
        {
            case 0:
                return null;

            // One thing at a time gets a sentence written for it.
            case 1 when disk:
                return "The disk has been written to and the changes haven't been saved. "
                    + "Carry on and they're lost. To keep them, go back and use Save disk as on the Drive menu.";

            case 1 when tape:
                return "The tape has a new recording on it that hasn't been saved. "
                    + "Carry on and it's lost. To keep it, go back and use Save tape as on the Tape menu.";

            case 1:
                return "The cartridge has been written to and the changes haven't been saved. "
                    + "Carry on and they're lost. To keep them, go back and use Save cartridge as on the Machine menu.";

            case 2:
                return $"{Capitalized(lost[0].What)} and {lost[1].What}, and neither has been saved. "
                    + $"Carry on and both are lost. To keep them, go back and use {lost[0].Save} and {lost[1].Save}.";

            default:
                return $"{Capitalized(lost[0].What)}, {lost[1].What}, and {lost[2].What}, and none of that has been saved. "
                    + $"Carry on and all of it is lost. To keep it, go back and use {lost[0].Save}, {lost[1].Save}, and {lost[2].Save}.";
        }
    }

    private static string Capitalized(string text) => char.ToUpperInvariant(text[0]) + text[1..];
}
