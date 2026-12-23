namespace PeekPoke.Media;

/// <summary>The kinds of file a 1541 disk can hold.</summary>
public enum D64FileType
{
    /// <summary>A deleted file whose directory entry is still around.</summary>
    Deleted = 0,

    /// <summary>A sequential data file.</summary>
    Sequential = 1,

    /// <summary>A program: a load address followed by the bytes to load.</summary>
    Program = 2,

    /// <summary>A user file, laid out like a sequential file.</summary>
    User = 3,

    /// <summary>A relative file, with fixed-length records.</summary>
    Relative = 4,
}
