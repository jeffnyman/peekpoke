namespace PeekPoke.Media;

/// <summary>
/// Group code recording, the way a 1541 puts bytes on a disk. Every four
/// bits become five, picked so that the result never has more than two 0
/// bits in a row (the drive would lose count) and never more than eight 1
/// bits (ten or more is a sync mark, which has to stand out).
/// </summary>
internal static class Gcr
{
    private static readonly byte[] Codes =
    [
        0b01010, 0b01011, 0b10010, 0b10011, 0b01110, 0b01111, 0b10110, 0b10111,
        0b01001, 0b11001, 0b11010, 0b11011, 0b01101, 0b11101, 0b11110, 0b10101,
    ];

    private static readonly sbyte[] Values = BuildValues();

    /// <summary>Turns bytes into their recorded form, five bytes out for every four in.</summary>
    /// <param name="plain">The bytes to record. The length has to be a multiple of four.</param>
    /// <param name="recorded">Where the result goes: five bytes for every four.</param>
    public static void Encode(ReadOnlySpan<byte> plain, Span<byte> recorded)
    {
        for (int i = 0, o = 0; i < plain.Length; i += 4, o += 5)
        {
            ulong bits = 0;
            for (var b = 0; b < 4; b++)
            {
                bits = (bits << 5) | Codes[plain[i + b] >> 4];
                bits = (bits << 5) | Codes[plain[i + b] & 0x0F];
            }

            for (var b = 4; b >= 0; b--)
            {
                recorded[o + b] = (byte)bits;
                bits >>= 8;
            }
        }
    }

    /// <summary>Gives the four bits a five-bit code stands for, or -1 if no such code exists.</summary>
    /// <param name="code">Five bits off the disk.</param>
    /// <returns>The value, or -1.</returns>
    public static int Decode(int code) => Values[code & 0x1F];

    private static sbyte[] BuildValues()
    {
        var values = new sbyte[32];
        Array.Fill(values, (sbyte)-1);
        for (var value = 0; value < Codes.Length; value++)
        {
            values[Codes[value]] = (sbyte)value;
        }

        return values;
    }
}
