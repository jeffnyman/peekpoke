using PeekPoke.Machines.C64;
using PeekPoke.Peripherals;
using PeekPoke.Roms;

namespace PeekPoke.Desktop;

/// <summary>
/// Finds the ROMs. PeekPoke doesn't come with any, so they have to be
/// somewhere on this machine.
/// </summary>
internal static class RomFinder
{
    /// <summary>
    /// If the command line named a directory, that's the only place
    /// looked. Otherwise it's where the PEEKPOKE_ROMS environment variable
    /// says, and then a directory called <c>roms</c> in the working
    /// directory, beside the program, or in any directory above it. That
    /// last one is what makes running straight out of a checkout work.
    /// </summary>
    /// <param name="fromCommandLine">The directory named on the command line, if any.</param>
    /// <param name="problem">If no ROMs turned up, what to tell the person about it.</param>
    /// <returns>The ROMs, or nothing if there aren't any to be found.</returns>
    public static C64RomSet? Find(string? fromCommandLine, out string problem)
    {
        var tried = new List<string>();

        foreach (var directory in Candidates(fromCommandLine))
        {
            try
            {
                var roms = C64RomSet.Load(new DirectoryRomProvider(directory));
                problem = string.Empty;
                return roms;
            }
            catch (RomNotFoundException)
            {
                tried.Add(directory);
            }
            catch (ArgumentException error)
            {
                // The files are there, but one is the wrong size.
                tried.Add($"{directory} ({error.Message})");
            }
        }

        problem =
            "PeekPoke doesn't come with the Commodore 64's ROMs. They're still under copyright, so you have to"
            + " bring your own: the BASIC, KERNAL, and character ROM images, named basic, kernal, and chargen."
            + Environment.NewLine + Environment.NewLine
            + "Put them in a directory called roms, point the PEEKPOKE_ROMS environment variable at them,"
            + " or start PeekPoke with --roms followed by the directory."
            + Environment.NewLine + Environment.NewLine
            + "Looked in:" + Environment.NewLine
            + string.Join(Environment.NewLine, tried.Select(directory => "  " + directory));
        return null;
    }

    /// <summary>
    /// Looks in the same places for the 1541 disk drive's ROM, which is
    /// only needed for the true drive.
    /// </summary>
    /// <param name="fromCommandLine">The directory named on the command line, if any.</param>
    /// <returns>A drive, or nothing if its ROM isn't to be found.</returns>
    public static Drive1541? FindDrive(string? fromCommandLine)
    {
        foreach (var directory in Candidates(fromCommandLine))
        {
            try
            {
                return Drive1541.Load(new DirectoryRomProvider(directory));
            }
            catch (Exception error) when (error is RomNotFoundException or ArgumentException)
            {
                // Not here, or not the right size. Keep looking.
            }
        }

        return null;
    }

    private static IEnumerable<string> Candidates(string? fromCommandLine)
    {
        if (!string.IsNullOrEmpty(fromCommandLine))
        {
            yield return Path.GetFullPath(fromCommandLine);
            yield break;
        }

        var fromEnvironment = Environment.GetEnvironmentVariable("PEEKPOKE_ROMS");
        if (!string.IsNullOrEmpty(fromEnvironment))
        {
            yield return Path.GetFullPath(fromEnvironment);
        }

        var working = Path.GetFullPath("roms");
        yield return working;

        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "roms");
            if (candidate != working && Directory.Exists(candidate))
            {
                yield return candidate;
            }
        }
    }
}
