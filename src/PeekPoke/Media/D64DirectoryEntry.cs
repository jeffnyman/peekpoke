namespace PeekPoke.Media;

/// <summary>One file's line in a disk's directory.</summary>
public sealed class D64DirectoryEntry
{
    private readonly byte[] _name;

    internal D64DirectoryEntry(
        byte[] name, D64FileType type, bool isClosed, bool isLocked, int blocks, byte firstTrack, byte firstSector)
    {
        _name = name;
        Type = type;
        IsClosed = isClosed;
        IsLocked = isLocked;
        Blocks = blocks;
        FirstTrack = firstTrack;
        FirstSector = firstSector;
    }

    /// <summary>
    /// The file's name, up to sixteen characters, in the machine's own
    /// character codes, not ASCII or Unicode.
    /// </summary>
    public ReadOnlySpan<byte> Name => _name;

    /// <summary>What kind of file it is.</summary>
    public D64FileType Type { get; }

    /// <summary>
    /// Whether the file was finished properly. One that wasn't shows up in a
    /// listing with an asterisk, and its contents can't be trusted.
    /// </summary>
    public bool IsClosed { get; }

    /// <summary>Whether the file is protected against being deleted.</summary>
    public bool IsLocked { get; }

    /// <summary>
    /// The file's size in 254-byte blocks, as the directory records it. It's
    /// a note for the listing, and nothing makes it match the real length.
    /// </summary>
    public int Blocks { get; }

    internal byte FirstTrack { get; }

    internal byte FirstSector { get; }
}
