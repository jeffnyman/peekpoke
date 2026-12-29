namespace PeekPoke.Tests.Media;

/// <summary>
/// Makes <c>.tap</c> files from scratch for the tests. It can lay down
/// bare pulses, or record a program the way the KERNAL's own SAVE does,
/// working from the published description of that recording and knowing
/// nothing about how the library reads one.
/// </summary>
internal sealed class TapBuilder
{
    // The three lengths of pulse the KERNAL writes, in the file's units
    // of eight clock cycles.
    public const byte Short = 0x30;
    public const byte Medium = 0x42;
    public const byte Long = 0x56;

    private readonly List<byte> _data = [];
    private byte _version = 1;
    private int? _claimedLength;

    public TapBuilder Version(byte version)
    {
        _version = version;
        return this;
    }

    public TapBuilder ClaimingLength(int length)
    {
        _claimedLength = length;
        return this;
    }

    /// <summary>Adds bytes exactly as given.</summary>
    public TapBuilder Raw(params byte[] bytes)
    {
        _data.AddRange(bytes);
        return this;
    }

    /// <summary>Adds a pulse of any length, the long way if it won't fit in a byte.</summary>
    public TapBuilder Pulse(int cycles)
    {
        if (cycles % 8 == 0 && cycles / 8 is > 0 and < 256)
        {
            _data.Add((byte)(cycles / 8));
        }
        else
        {
            _data.AddRange([0, (byte)cycles, (byte)(cycles >> 8), (byte)(cycles >> 16)]);
        }

        return this;
    }

    /// <summary>
    /// Records a program the way the KERNAL saves one: a header saying
    /// what it is and where it goes, then the program, each of them
    /// written twice over.
    /// </summary>
    public TapBuilder Program(string name, ushort start, byte[] contents, byte type = 1)
    {
        var header = new byte[192];
        Array.Fill(header, (byte)0x20);
        header[0] = type;
        header[1] = (byte)start;
        header[2] = (byte)(start >> 8);
        var end = start + contents.Length;
        header[3] = (byte)end;
        header[4] = (byte)(end >> 8);
        System.Text.Encoding.ASCII.GetBytes(name).CopyTo(header, 5);

        Block(header, leader: 0x6A00);
        Block(contents, leader: 0x1A00);
        return this;
    }

    public byte[] Build()
    {
        var bytes = new byte[20 + _data.Count];
        "C64-TAPE-RAW"u8.CopyTo(bytes);
        bytes[12] = _version;
        BitConverter.GetBytes(_claimedLength ?? _data.Count).CopyTo(bytes, 16);
        _data.CopyTo(bytes, 20);
        return bytes;
    }

    // A block goes down twice: a long run of short pulses for the deck
    // to settle and the KERNAL to find its feet, a countdown, the bytes
    // and their checksum, and then all of it again after a shorter run,
    // with the countdown's top bit off to mark it as the copy.
    private void Block(byte[] contents, int leader)
    {
        Copy(contents, leader, countdownFrom: 0x89);
        Copy(contents, 0x4F, countdownFrom: 0x09);
        Shorts(0x4E);
    }

    private void Copy(byte[] contents, int leader, byte countdownFrom)
    {
        Shorts(leader);
        for (var count = 0; count < 9; count++)
        {
            Byte((byte)(countdownFrom - count));
        }

        byte checksum = 0;
        foreach (var value in contents)
        {
            Byte(value);
            checksum ^= value;
        }

        Byte(checksum);

        // Long then short says the data is over.
        _data.AddRange([Long, Short]);
    }

    private void Shorts(int count)
    {
        for (var pulse = 0; pulse < count; pulse++)
        {
            _data.Add(Short);
        }
    }

    // A byte is announced by long then medium, and goes out lowest bit
    // first, each bit a pair of pulses: short then medium for 0, medium
    // then short for 1. A last bit makes the number of 1s odd.
    private void Byte(byte value)
    {
        _data.AddRange([Long, Medium]);
        var parity = 1;
        for (var bit = 0; bit < 8; bit++)
        {
            var one = ((value >> bit) & 1) != 0;
            _data.AddRange(one ? [Medium, Short] : [Short, Medium]);
            parity ^= one ? 1 : 0;
        }

        _data.AddRange(parity != 0 ? [Medium, Short] : [Short, Medium]);
    }
}
