using System.Buffers.Binary;
using System.Text;

namespace PeekPoke.Tests.Media;

/// <summary>
/// Puts together the bytes of a cartridge image for tests, so that no
/// real cartridge's contents need to be stored in the repo.
/// </summary>
internal sealed class CrtBuilder
{
    private readonly List<byte[]> _chips = [];
    private readonly int _hardwareType;
    private readonly bool _exromLine;
    private readonly bool _gameLine;
    private string _name = "TEST";
    private int _headerLength = 0x40;

    public CrtBuilder(int hardwareType, bool exromLine, bool gameLine)
    {
        _hardwareType = hardwareType;
        _exromLine = exromLine;
        _gameLine = gameLine;
    }

    public CrtBuilder Named(string name)
    {
        _name = name;
        return this;
    }

    // What the header says about its own length, which some files in
    // circulation get wrong.
    public CrtBuilder ClaimingHeaderLength(int length)
    {
        _headerLength = length;
        return this;
    }

    public CrtBuilder Chip(int bank, ushort loadAddress, byte[] data)
    {
        var chip = new byte[0x10 + data.Length];
        Encoding.ASCII.GetBytes("CHIP").CopyTo(chip, 0);
        BinaryPrimitives.WriteUInt32BigEndian(chip.AsSpan(0x04), (uint)chip.Length);
        BinaryPrimitives.WriteUInt16BigEndian(chip.AsSpan(0x0A), (ushort)bank);
        BinaryPrimitives.WriteUInt16BigEndian(chip.AsSpan(0x0C), loadAddress);
        BinaryPrimitives.WriteUInt16BigEndian(chip.AsSpan(0x0E), (ushort)data.Length);
        data.CopyTo(chip, 0x10);
        _chips.Add(chip);
        return this;
    }

    // A chip of the given size with every byte the same.
    public CrtBuilder Chip(int bank, ushort loadAddress, int size, byte fill)
    {
        var data = new byte[size];
        Array.Fill(data, fill);
        return Chip(bank, loadAddress, data);
    }

    public byte[] Build()
    {
        var header = new byte[0x40];
        Encoding.ASCII.GetBytes("C64 CARTRIDGE   ").CopyTo(header, 0);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x10), (uint)_headerLength);
        header[0x14] = 0x01;
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(0x16), (ushort)_hardwareType);
        header[0x18] = (byte)(_exromLine ? 1 : 0);
        header[0x19] = (byte)(_gameLine ? 1 : 0);
        Encoding.ASCII.GetBytes(_name).CopyTo(header, 0x20);
        return [.. header, .. _chips.SelectMany(chip => chip)];
    }
}
