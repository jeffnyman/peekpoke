namespace PeekPoke.Roms;

/// <summary>
/// Supplies ROM images to a machine.
/// </summary>
/// <remarks>
/// PeekPoke doesn't ship with any ROMs. The originals are still under
/// copyright, so the library asks the host for them instead, and this is how
/// it asks. Where the bytes come from is entirely up to the implementation:
/// a directory on disk, embedded resources, a download, anything.
/// </remarks>
public interface IRomProvider
{
    /// <summary>Loads the contents of a ROM image.</summary>
    /// <param name="kind">Which ROM is being asked for.</param>
    /// <returns>The raw bytes of the image.</returns>
    /// <exception cref="RomNotFoundException">
    /// The provider doesn't have that ROM.
    /// </exception>
    byte[] Load(RomKind kind);
}
