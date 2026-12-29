namespace PeekPoke.Media;

/// <summary>One file in a <c>.t64</c> archive.</summary>
public sealed class T64Entry
{
    private readonly byte[] _name;

    internal T64Entry(byte[] name, ushort loadAddress, int offset, int length)
    {
        _name = name;
        LoadAddress = loadAddress;
        Offset = offset;
        Length = length;
    }

    /// <summary>
    /// The file's name, up to sixteen characters, in the machine's own
    /// character codes, not ASCII or Unicode.
    /// </summary>
    public ReadOnlySpan<byte> Name => _name;

    /// <summary>Where the file was saved from, and so where it loads back to.</summary>
    public ushort LoadAddress { get; }

    /// <summary>How many bytes the file holds, not counting its load address.</summary>
    public int Length { get; }

    internal int Offset { get; }
}
