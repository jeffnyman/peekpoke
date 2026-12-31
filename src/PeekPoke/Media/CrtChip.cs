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
        : this(bank, loadAddress, data, 0)
    {
    }

    /// <summary>Creates a chip from its parts, saying what kind of chip it is.</summary>
    /// <param name="bank">Which bank the chip belongs to.</param>
    /// <param name="loadAddress">Where in memory its contents appear.</param>
    /// <param name="data">The contents.</param>
    /// <param name="kind">The kind of chip, as <see cref="Kind"/> has it.</param>
    public CrtChip(int bank, ushort loadAddress, ReadOnlySpan<byte> data, int kind)
    {
        Bank = bank;
        LoadAddress = loadAddress;
        Kind = kind;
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

    /// <summary>
    /// The kind of chip, by the format's numbers: 0 for ROM, 1 for RAM,
    /// 2 for flash memory. Nothing here acts on it. It's kept so an
    /// image that's written back out says what it said coming in.
    /// </summary>
    public int Kind { get; }

    /// <summary>The chip's contents.</summary>
    public ReadOnlySpan<byte> Data => _data;
}
