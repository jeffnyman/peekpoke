namespace PeekPoke.Tests.Media;

/// <summary>
/// Makes <c>.t64</c> files from scratch for the tests, laid out by the
/// published description of the format, with switches for the mistakes
/// real ones are known to have.
/// </summary>
internal sealed class T64Builder
{
    private readonly List<(string Name, ushort Start, byte[] Data, int? End, byte Type)> _files = [];
    private string _name = "TEST TAPE";
    private int? _slots;
    private int? _used;

    public T64Builder Named(string name)
    {
        _name = name;
        return this;
    }

    public T64Builder WithFile(string name, ushort start, byte[] data, int? end = null, byte type = 1)
    {
        _files.Add((name, start, data, end, type));
        return this;
    }

    public T64Builder ClaimingSlots(int slots, int used)
    {
        _slots = slots;
        _used = used;
        return this;
    }

    public byte[] Build()
    {
        var slots = Math.Max(_files.Count, 1);
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);

        var signature = new byte[32];
        "C64 tape image file"u8.CopyTo(signature);
        writer.Write(signature);
        writer.Write((ushort)0x0100);
        writer.Write((ushort)(_slots ?? slots));
        writer.Write((ushort)(_used ?? _files.Count));
        writer.Write((ushort)0);
        writer.Write(Padded(_name, 24));

        var offset = 64 + (slots * 32);
        foreach (var file in _files)
        {
            writer.Write(file.Type);
            writer.Write((byte)0x82);
            writer.Write(file.Start);
            writer.Write((ushort)(file.End ?? (file.Start + file.Data.Length)));
            writer.Write((ushort)0);
            writer.Write(offset);
            writer.Write(0);
            writer.Write(Padded(file.Name, 16));
            offset += file.Data.Length;
        }

        if (_files.Count == 0)
        {
            writer.Write(new byte[32]);
        }

        foreach (var file in _files)
        {
            writer.Write(file.Data);
        }

        writer.Flush();
        return stream.ToArray();
    }

    private static byte[] Padded(string text, int length)
    {
        var field = new byte[length];
        Array.Fill(field, (byte)0x20);
        System.Text.Encoding.ASCII.GetBytes(text).CopyTo(field, 0);
        return field;
    }
}
