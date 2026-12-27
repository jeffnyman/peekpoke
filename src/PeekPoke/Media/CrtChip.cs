namespace PeekPoke.Media;

/// <summary>
/// One chip's worth of contents out of a cartridge image.
/// </summary>
public sealed class CrtChip
{
    private readonly byte[] _data;

    /// <summary>Creates a chip from its parts.</summary>
    /// <param name="bank">Which bank the chip belongs to.</param>
    /// <param name="loadAddress">Where in memory its contents appear.</param>
    /// <param name="data">The contents.</param>
    public CrtChip(int bank, ushort loadAddress, ReadOnlySpan<byte> data)
    {
        Bank = bank;
        LoadAddress = loadAddress;
        _data = data.ToArray();
    }

    /// <summary>
    /// Which bank the chip belongs to. A cartridge with more ROM than
    /// fits in the space it's given shows one bank at a time, and this
    /// is the chip's number among them. Zero for a cartridge that
    /// doesn't switch.
    /// </summary>
    public int Bank { get; }

    /// <summary>
    /// Where in the machine's memory the contents appear when the chip
    /// is showing: $8000, $A000, or $E000 as a rule.
    /// </summary>
    public ushort LoadAddress { get; }

    /// <summary>The chip's contents.</summary>
    public ReadOnlySpan<byte> Data => _data;
}
