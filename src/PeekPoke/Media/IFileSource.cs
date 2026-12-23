namespace PeekPoke.Media;

/// <summary>
/// Somewhere a machine can get program files from by name: a single file, a
/// disk image, a folder on the host.
/// </summary>
/// <remarks>
/// This is the quick way to load, with no disk drive being emulated. The
/// machine notices a program asking its operating system to load a file,
/// asks one of these for it, and puts the bytes in memory on the spot.
/// </remarks>
public interface IFileSource
{
    /// <summary>Looks for a program by name.</summary>
    /// <param name="name">
    /// The name exactly as the program on the machine gave it, in the
    /// machine's own character codes, not ASCII or Unicode. It may hold the
    /// wildcards <c>*</c> and <c>?</c>, and what they match is up to the
    /// source.
    /// </param>
    /// <returns>The program, or <see langword="null"/> if there's no such file.</returns>
    PrgFile? Find(ReadOnlySpan<byte> name);
}
