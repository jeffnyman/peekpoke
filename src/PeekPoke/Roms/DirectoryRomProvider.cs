namespace PeekPoke.Roms;

/// <summary>
/// Loads ROM images from files in a directory.
/// </summary>
/// <remarks>
/// <para>
/// ROM files have gone by a few different names over the years, so for each
/// ROM this looks for any of several, and takes the first it finds:
/// </para>
/// <list type="bullet">
/// <item><description>BASIC: <c>basic</c>, <c>basic.rom</c>, <c>basic.bin</c>, <c>basic-901226-01.bin</c>, <c>basic.901226-01.bin</c></description></item>
/// <item><description>KERNAL: <c>kernal</c>, <c>kernal.rom</c>, <c>kernal.bin</c>, <c>kernal-901227-03.bin</c>, <c>kernal.901227-03.bin</c></description></item>
/// <item><description>Character: <c>chargen</c>, <c>chargen.rom</c>, <c>chargen.bin</c>, <c>chargen-901225-01.bin</c>, <c>characters.901225-01.bin</c></description></item>
/// <item><description>1541 drive: <c>dos1541</c>, <c>dos1541.rom</c>, <c>dos1541.bin</c>, <c>dos1541-325302-01+901229-05.bin</c>, <c>dos1541ii-251968-03.bin</c></description></item>
/// </list>
/// <para>
/// If your files are named something else, rename them or write your own
/// <see cref="IRomProvider"/>. It's a one-method interface.
/// </para>
/// </remarks>
public sealed class DirectoryRomProvider : IRomProvider
{
    private static readonly Dictionary<RomKind, string[]> FileNames = new()
    {
        [RomKind.C64Basic] = ["basic", "basic.rom", "basic.bin", "basic-901226-01.bin", "basic.901226-01.bin"],
        [RomKind.C64Kernal] = ["kernal", "kernal.rom", "kernal.bin", "kernal-901227-03.bin", "kernal.901227-03.bin"],
        [RomKind.C64Character] = ["chargen", "chargen.rom", "chargen.bin", "chargen-901225-01.bin", "characters.901225-01.bin"],
        [RomKind.Drive1541] = ["dos1541", "dos1541.rom", "dos1541.bin", "dos1541-325302-01+901229-05.bin", "dos1541ii-251968-03.bin"],
    };

    private readonly string _directory;

    /// <summary>Creates a provider that reads from the given directory.</summary>
    /// <param name="directory">The directory holding the ROM files.</param>
    /// <remarks>
    /// The directory isn't touched until a ROM is asked for, so it's fine to
    /// create a provider for a directory that doesn't exist yet.
    /// </remarks>
    public DirectoryRomProvider(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        _directory = directory;
    }

    /// <inheritdoc />
    public byte[] Load(RomKind kind)
    {
        if (!FileNames.TryGetValue(kind, out var candidates))
        {
            throw new RomNotFoundException($"This provider doesn't know any file names for the {kind} ROM.");
        }

        foreach (var candidate in candidates)
        {
            var path = Path.Combine(_directory, candidate);
            if (File.Exists(path))
            {
                return File.ReadAllBytes(path);
            }
        }

        throw new RomNotFoundException(
            $"Couldn't find the {kind} ROM in '{_directory}'. Looked for: {string.Join(", ", candidates)}.");
    }
}
