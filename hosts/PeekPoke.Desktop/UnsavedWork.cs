namespace PeekPoke.Desktop;

/// <summary>
/// What to ask before doing something that would throw away work that
/// only exists in memory.
/// </summary>
/// <remarks>
/// What the drive writes to a disk and what the deck records onto a
/// tape both stay in memory until they're saved on purpose. That keeps
/// the files they came from safe, and it means there's something to
/// lose. So before a disk or a tape with unsaved work on it is taken
/// out, swapped, or lost with the window, the app asks.
/// </remarks>
internal static class UnsavedWork
{
    /// <summary>The question to ask, or <see langword="null"/> when there's nothing to lose.</summary>
    /// <param name="disk">Whether a disk with unsaved changes is about to go.</param>
    /// <param name="tape">Whether a tape with an unsaved recording is about to go.</param>
    /// <returns>The question, which says what would be lost and where to save it.</returns>
    public static string? Question(bool disk, bool tape) => (disk, tape) switch
    {
        (true, true) =>
            "The disk has been written to and the tape has a new recording on it, and neither has been saved. "
            + "Carry on and both are lost. To keep them, go back and use Save disk as on the Drive menu and Save tape as on the Tape menu.",
        (true, false) =>
            "The disk has been written to and the changes haven't been saved. "
            + "Carry on and they're lost. To keep them, go back and use Save disk as on the Drive menu.",
        (false, true) =>
            "The tape has a new recording on it that hasn't been saved. "
            + "Carry on and it's lost. To keep it, go back and use Save tape as on the Tape menu.",
        _ => null,
    };
}
