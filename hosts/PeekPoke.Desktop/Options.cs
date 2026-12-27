namespace PeekPoke.Desktop;

/// <summary>What was asked for on the command line.</summary>
/// <param name="RomDirectory">Where to look for the ROMs, if it was said.</param>
/// <param name="FileToOpen">A program or disk image to put in the drive at startup, or a cartridge to plug in, if one was named.</param>
internal sealed record Options(string? RomDirectory, string? FileToOpen)
{
    /// <summary>
    /// Reads the command line: <c>--roms</c> followed by a directory, and
    /// anything else is taken as a file to open.
    /// </summary>
    public static Options Parse(IReadOnlyList<string> args)
    {
        string? roms = null;
        string? file = null;

        for (var index = 0; index < args.Count; index++)
        {
            if (args[index] == "--roms" && index + 1 < args.Count)
            {
                roms = args[++index];
            }
            else
            {
                file ??= args[index];
            }
        }

        return new Options(roms, file);
    }
}
