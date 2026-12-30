using System.Buffers.Binary;

namespace PeekPoke.Media;

/// <summary>
/// A <c>.tap</c> file: a recording of a cassette tape, kept as the length
/// of every pulse on it.
/// </summary>
/// <remarks>
/// <para>
/// A C64 tape is a square wave, and all the machine ever looks at is how
/// long it is from one falling edge to the next. So that's all a
/// <c>.tap</c> keeps: one number per pulse, counted in the machine's own
/// clock cycles. It knows nothing about bytes or files. Whatever scheme
/// the tape used to turn pulses into data, the KERNAL's own slow one or
/// a game's fast loader, the pulses are the same pulses, and it's up to
/// the program reading them to make sense of them.
/// </para>
/// <para>
/// The file starts with the text <c>C64-TAPE-RAW</c>, a version, and how
/// many bytes of pulses follow. Each byte is a pulse that many times
/// eight cycles long. A zero byte means the pulse was too long to fit. In
/// version 1 the exact length follows in the next three bytes. In version
/// 0 it's lost, so a zero there is taken as a silence of 256 times eight
/// cycles tacked onto the front of the next pulse.
/// </para>
/// </remarks>
public sealed class TapFile
{
    private const int HeaderSize = 20;
    private const int CyclesPerUnit = 8;

    // What a zero byte stands for when the file doesn't say: one more
    // than the longest pulse a byte can hold.
    private const int Overflow = 256 * CyclesPerUnit;

    // The longest pulse the three bytes of a version 1 file can hold.
    private const int LongestPulse = 0xFFFFFF;

    private static readonly byte[] Signature = "C64-TAPE-RAW"u8.ToArray();

    private readonly int[] _pulses;

    private TapFile(int version, int[] pulses)
    {
        Version = version;
        _pulses = pulses;
    }

    /// <summary>Which version of the format the file was in: 0 or 1.</summary>
    public int Version { get; }

    /// <summary>
    /// The pulses on the tape in order, each one the number of clock
    /// cycles from one falling edge to the next.
    /// </summary>
    public ReadOnlySpan<int> Pulses => _pulses;

    /// <summary>A tape with nothing on it, for recording onto.</summary>
    /// <returns>The tape.</returns>
    public static TapFile Blank() => new(1, []);

    /// <summary>Makes a tape from the lengths of its pulses.</summary>
    /// <param name="pulses">Each pulse in clock cycles, from 1 to 16,777,215, which is the longest a file can hold.</param>
    /// <returns>The tape.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A pulse is shorter or longer than that.</exception>
    public static TapFile FromPulses(ReadOnlySpan<int> pulses)
    {
        foreach (var pulse in pulses)
        {
            if (pulse is < 1 or > LongestPulse)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(pulses), pulse, $"A pulse has to be from 1 to {LongestPulse} cycles long.");
            }
        }

        return new TapFile(1, pulses.ToArray());
    }

    /// <summary>
    /// The tape as the bytes of a version 1 <c>.tap</c> file, whatever
    /// version it was read from.
    /// </summary>
    /// <returns>The file's bytes.</returns>
    /// <remarks>
    /// A pulse that fits in a byte is written as one, rounded to the
    /// nearest eight cycles, which is as fine as the format goes and is
    /// what every other <c>.tap</c> does. A pulse too long or too short
    /// for that is written the long way, with its exact length.
    /// </remarks>
    public byte[] ToBytes()
    {
        var data = new List<byte>(_pulses.Length);
        foreach (var pulse in _pulses)
        {
            var units = (pulse + (CyclesPerUnit / 2)) / CyclesPerUnit;
            if (units is > 0 and < 256)
            {
                data.Add((byte)units);
            }
            else
            {
                data.AddRange([0, (byte)pulse, (byte)(pulse >> 8), (byte)(pulse >> 16)]);
            }
        }

        var bytes = new byte[HeaderSize + data.Count];
        Signature.CopyTo(bytes, 0);
        bytes[12] = 1;
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), (uint)data.Count);
        data.CopyTo(bytes, HeaderSize);
        return bytes;
    }

    /// <summary>Reads a tape from the raw bytes of a <c>.tap</c>.</summary>
    /// <param name="bytes">The whole file.</param>
    /// <returns>The tape.</returns>
    /// <exception cref="ArgumentException">The file isn't a C64 <c>.tap</c>, or it's a version this doesn't read.</exception>
    /// <remarks>
    /// The length in the header is often wrong, so it's only believed when
    /// it's shorter than what's there. A long pulse cut off by the end of
    /// the file is dropped.
    /// </remarks>
    public static TapFile Parse(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < HeaderSize || !bytes[..Signature.Length].SequenceEqual(Signature))
        {
            throw new ArgumentException("This isn't a .tap file: it doesn't start with C64-TAPE-RAW.", nameof(bytes));
        }

        int version = bytes[12];
        if (version > 1)
        {
            throw new ArgumentException(
                $"This .tap file is version {version}. Only versions 0 and 1 are for the C64.", nameof(bytes));
        }

        var claimed = BinaryPrimitives.ReadUInt32LittleEndian(bytes[16..]);
        var data = bytes[HeaderSize..];
        if (claimed < data.Length)
        {
            data = data[..(int)claimed];
        }

        var pulses = new List<int>(data.Length);
        var silence = 0;
        for (var at = 0; at < data.Length; at++)
        {
            if (data[at] != 0)
            {
                pulses.Add(silence + (data[at] * CyclesPerUnit));
                silence = 0;
            }
            else if (version == 0)
            {
                silence += Overflow;
            }
            else if (at + 3 < data.Length)
            {
                var cycles = data[at + 1] | (data[at + 2] << 8) | (data[at + 3] << 16);
                at += 3;
                if (cycles > 0)
                {
                    pulses.Add(silence + cycles);
                    silence = 0;
                }
            }
            else
            {
                break;
            }
        }

        return new TapFile(version, [.. pulses]);
    }
}
