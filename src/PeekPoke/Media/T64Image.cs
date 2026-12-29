using System.Buffers.Binary;

namespace PeekPoke.Media;

/// <summary>
/// A <c>.t64</c> file: a handful of programs kept together in one file,
/// with a small directory in front.
/// </summary>
/// <remarks>
/// <para>
/// The name says tape, but there's no tape in it. The format came from an
/// early emulator as a way to keep the files from a cassette in one
/// place, and it stuck around as a container for games that are a single
/// program. Most hold exactly one.
/// </para>
/// <para>
/// The file starts with a 64-byte header: a line of text that begins
/// <c>C64</c>, a version, how many directory slots there are and how many
/// are used, and a name. Then come the slots, 32 bytes each: what kind of
/// entry it is, the address the program loads to, the address just past
/// its end, where in the file its bytes are, and its name padded with
/// spaces. The programs themselves follow.
/// </para>
/// <para>
/// A lot of these files were written by tools that got the numbers
/// wrong. The count of used slots is often zero when there's a file, and
/// the end address is often nonsense. So this goes by what's actually
/// there: every slot that points at a program counts, and a program runs
/// to wherever its end address says only if that fits before the next
/// one starts.
/// </para>
/// </remarks>
public sealed class T64Image : IFileSource
{
    private const int HeaderSize = 64;
    private const int EntrySize = 32;
    private const int NameLength = 16;

    // The end address a well-known broken tool wrote into every file it
    // made, whatever the program's real length.
    private const int BogusEnd = 0xC3C6;

    private readonly byte[] _bytes;

    private T64Image(byte[] bytes, List<T64Entry> entries)
    {
        _bytes = bytes;
        Entries = entries;
    }

    /// <summary>
    /// The archive's own name, up to 24 characters, in the machine's
    /// character codes.
    /// </summary>
    public ReadOnlySpan<byte> Name => _bytes.AsSpan(0x28, 24).TrimEnd((byte)0x20);

    /// <summary>The programs in the archive, in the order its directory lists them.</summary>
    public IReadOnlyList<T64Entry> Entries { get; }

    /// <summary>Reads an archive from the raw bytes of a <c>.t64</c>.</summary>
    /// <param name="bytes">The whole file.</param>
    /// <returns>The archive.</returns>
    /// <exception cref="ArgumentException">The file isn't a <c>.t64</c>, or its directory runs off the end.</exception>
    public static T64Image Parse(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < HeaderSize || !bytes[..3].SequenceEqual("C64"u8))
        {
            throw new ArgumentException("This isn't a .t64 file: it doesn't start with C64.", nameof(bytes));
        }

        // A directory with no slots at all is one of the usual mistakes.
        // There's always room for one.
        var slots = Math.Max((int)BinaryPrimitives.ReadUInt16LittleEndian(bytes[0x22..]), 1);
        if (bytes.Length < HeaderSize + (slots * EntrySize))
        {
            throw new ArgumentException("This .t64 file ends before its directory does.", nameof(bytes));
        }

        var found = new List<(byte[] Name, ushort Start, int End, int Offset)>();
        for (var slot = 0; slot < slots; slot++)
        {
            var entry = bytes.Slice(HeaderSize + (slot * EntrySize), EntrySize);
            var offset = BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]);

            // Type 1 is a program. Anything else is an empty slot or a
            // snapshot of a running machine, which nothing here can use.
            if (entry[0] != 1 || offset < HeaderSize + (slots * EntrySize) || offset >= bytes.Length)
            {
                continue;
            }

            found.Add((
                entry.Slice(16, NameLength).TrimEnd((byte)0x20).ToArray(),
                BinaryPrimitives.ReadUInt16LittleEndian(entry[2..]),
                BinaryPrimitives.ReadUInt16LittleEndian(entry[4..]),
                (int)offset));
        }

        var entries = new List<T64Entry>();
        foreach (var file in found)
        {
            // The most a program can be is what lies between where it
            // starts and where the next one does, or the end of the file.
            var room = found
                .Where(other => other.Offset > file.Offset)
                .Select(other => other.Offset)
                .DefaultIfEmpty(bytes.Length)
                .Min() - file.Offset;
            var claimed = file.End - file.Start;
            var length = file.End == BogusEnd || claimed <= 0 || claimed > room ? room : claimed;
            entries.Add(new T64Entry(file.Name, file.Start, file.Offset, length));
        }

        return new T64Image(bytes.ToArray(), entries);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The name can use the same wildcards a disk drive takes: <c>?</c>
    /// stands for any one character, and <c>*</c> for whatever is left.
    /// The first program that fits is the one returned, so
    /// <c>LOAD"*",8</c> gets the first one in the archive. A drive number
    /// on the front, as in <c>0:NAME</c>, is ignored.
    /// </remarks>
    public PrgFile? Find(ReadOnlySpan<byte> name)
    {
        var colon = name.IndexOf((byte)':');
        var pattern = colon >= 0 ? name[(colon + 1)..] : name;

        foreach (var entry in Entries)
        {
            if (Matches(pattern, entry.Name))
            {
                return new PrgFile(entry.LoadAddress, _bytes.AsSpan(entry.Offset, entry.Length));
            }
        }

        return null;
    }

    private static bool Matches(ReadOnlySpan<byte> pattern, ReadOnlySpan<byte> name)
    {
        for (var index = 0; index < pattern.Length; index++)
        {
            if (pattern[index] == (byte)'*')
            {
                return true;
            }

            if (index >= name.Length || (pattern[index] != (byte)'?' && pattern[index] != name[index]))
            {
                return false;
            }
        }

        return pattern.Length == name.Length;
    }
}
