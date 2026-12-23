namespace PeekPoke.Media;

/// <summary>
/// A program file, the plainest of the Commodore formats: two bytes saying
/// where in memory it belongs, low byte first, and then the bytes that go
/// there.
/// </summary>
/// <remarks>
/// It's the same layout a program has on a disk or a tape, which is why a
/// <c>.prg</c> file on a PC is nothing more than those bytes copied out.
/// The format doesn't say whether the contents are BASIC or machine code.
/// A BASIC program is one that happens to load at the start of BASIC's
/// memory, $0801 on a C64.
/// </remarks>
public sealed class PrgFile
{
    private readonly byte[] _data;

    /// <summary>Creates a program file from its parts.</summary>
    /// <param name="loadAddress">Where the program was saved from.</param>
    /// <param name="data">The program's bytes, without the address in front.</param>
    public PrgFile(ushort loadAddress, ReadOnlySpan<byte> data)
    {
        LoadAddress = loadAddress;
        _data = data.ToArray();
    }

    /// <summary>
    /// Where the program was saved from, and so where it loads back to
    /// unless whoever loads it says otherwise.
    /// </summary>
    public ushort LoadAddress { get; }

    /// <summary>The program's bytes, without the address in front.</summary>
    public ReadOnlySpan<byte> Data => _data;

    /// <summary>Reads a program file from the raw bytes of a <c>.prg</c>.</summary>
    /// <param name="bytes">The whole file, load address included.</param>
    /// <returns>The program.</returns>
    /// <exception cref="ArgumentException">
    /// The file is shorter than two bytes, so it has no load address.
    /// </exception>
    public static PrgFile Parse(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 2)
        {
            throw new ArgumentException(
                "A program file starts with a two-byte load address, and this one is too short to have it.",
                nameof(bytes));
        }

        return new PrgFile((ushort)(bytes[0] | (bytes[1] << 8)), bytes[2..]);
    }
}
