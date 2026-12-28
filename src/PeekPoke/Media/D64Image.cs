namespace PeekPoke.Media;

/// <summary>
/// A <c>.d64</c> disk image: a copy of every sector of a 1541 floppy disk,
/// one after another.
/// </summary>
/// <remarks>
/// <para>
/// A 1541 disk has 35 tracks of 256-byte sectors, with more sectors on the
/// outer tracks than the inner ones, for 683 in all. Track 18, in the
/// middle, holds the directory. A file is a chain: the first two bytes of
/// each sector say where the next one is, and the other 254 are data.
/// </para>
/// <para>
/// This reads images. It doesn't change them. It can also stand in for the
/// disk when a machine loads by name, including the trick of loading
/// <c>$</c> to get the directory as a BASIC listing. It isn't a disk drive:
/// a program that talks to the drive itself needs the real thing.
/// </para>
/// <para>
/// Images of disks formatted out to 40 tracks are accepted, as are ones
/// with a table of read errors on the end. The error table is ignored.
/// </para>
/// </remarks>
public sealed class D64Image : IFileSource
{
    private const int SectorSize = 256;
    private const int DataPerSector = SectorSize - 2;
    private const int DirectoryTrack = 18;
    private const int StandardTracks = 35;
    private const int ExtendedTracks = 40;
    private const int EntrySize = 32;
    private const int NameLength = 16;
    private const byte Padding = 0xA0;

    private readonly byte[] _bytes;
    private readonly int _tracks;

    private D64Image(byte[] bytes, int tracks)
    {
        _bytes = bytes;
        _tracks = tracks;
        Entries = ReadDirectory();
    }

    /// <summary>
    /// The disk's name, up to sixteen characters, in the machine's own
    /// character codes.
    /// </summary>
    public ReadOnlySpan<byte> Name => TrimPadding(Sector(DirectoryTrack, 0).Slice(0x90, NameLength));

    /// <summary>The two-character ID the disk was formatted with.</summary>
    public ReadOnlySpan<byte> Id => Sector(DirectoryTrack, 0).Slice(0xA2, 2);

    /// <summary>
    /// How many blocks the disk says it has free. The directory track is
    /// never counted, which is why a blank disk has 664 and not 683.
    /// </summary>
    public int BlocksFree
    {
        get
        {
            var map = Sector(DirectoryTrack, 0);
            var free = 0;
            for (var track = 1; track <= StandardTracks; track++)
            {
                if (track != DirectoryTrack)
                {
                    free += map[4 * track];
                }
            }

            return free;
        }
    }

    /// <summary>How many tracks the image holds: 35, or 40 for an extended one.</summary>
    public int Tracks => _tracks;

    /// <summary>
    /// The files in the directory, in the order they appear on the disk.
    /// Slots that have been wiped clean are left out.
    /// </summary>
    public IReadOnlyList<D64DirectoryEntry> Entries { get; }

    /// <summary>Reads a disk image from the raw bytes of a <c>.d64</c>.</summary>
    /// <param name="bytes">The whole file.</param>
    /// <returns>The disk image.</returns>
    /// <exception cref="ArgumentException">
    /// The file isn't one of the sizes a <c>.d64</c> can be.
    /// </exception>
    public static D64Image Parse(ReadOnlySpan<byte> bytes)
    {
        var standard = SectorsBefore(StandardTracks + 1);
        var extended = SectorsBefore(ExtendedTracks + 1);

        // An image may have one extra byte per sector on the end, recording
        // any errors the drive hit while the disk was being copied.
        int tracks;
        if (bytes.Length == standard * SectorSize || bytes.Length == standard * (SectorSize + 1))
        {
            tracks = StandardTracks;
        }
        else if (bytes.Length == extended * SectorSize || bytes.Length == extended * (SectorSize + 1))
        {
            tracks = ExtendedTracks;
        }
        else
        {
            throw new ArgumentException(
                $"A .d64 image is 174,848 bytes, or a little more with extras. This is {bytes.Length:N0}.",
                nameof(bytes));
        }

        return new D64Image(bytes.ToArray(), tracks);
    }

    /// <summary>How many sectors a track holds. The outer tracks are longer, so they hold more.</summary>
    /// <param name="track">The track, counting from 1.</param>
    /// <returns>21, 19, 18 or 17.</returns>
    public static int SectorsOnTrack(int track) => SectorsOn(track);

    /// <summary>Reads one sector as it sits in the image.</summary>
    /// <param name="track">The track, counting from 1.</param>
    /// <param name="sector">The sector on that track, counting from 0.</param>
    /// <returns>The sector's 256 bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The disk has no such sector.</exception>
    public ReadOnlySpan<byte> ReadSector(int track, int sector)
    {
        if (!Exists(track, sector) || sector < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sector), $"There is no sector {sector} on track {track}.");
        }

        return Sector(track, sector);
    }

    /// <summary>Reads the whole of a file by following its chain of sectors.</summary>
    /// <param name="entry">A directory entry from this disk.</param>
    /// <returns>The file's contents.</returns>
    /// <remarks>
    /// A damaged chain, one that points off the disk or loops back on
    /// itself, ends the file at that point without complaint.
    /// </remarks>
    public byte[] ReadFile(D64DirectoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var contents = new List<byte>();
        foreach (var sector in Chain(entry.FirstTrack, entry.FirstSector))
        {
            var data = Sector(sector.Track, sector.Number);

            // In the last sector of a chain the "next track" is zero, and
            // the byte after it says where the data stops.
            var length = data[0] == 0 ? Math.Max(data[1] - 1, 0) : DataPerSector;
            contents.AddRange(data.Slice(2, length));
        }

        return [.. contents];
    }

    /// <inheritdoc />
    /// <remarks>
    /// <para>
    /// The name can use the drive's wildcards: <c>?</c> stands for any one
    /// character, and <c>*</c> for whatever is left. The first file in the
    /// directory that fits is the one returned. A drive number on the front,
    /// as in <c>0:NAME</c>, is ignored.
    /// </para>
    /// <para>
    /// A name starting with <c>$</c> returns the directory itself, made up
    /// as a BASIC program the way the drive does it, ready to be listed.
    /// </para>
    /// </remarks>
    public PrgFile? Find(ReadOnlySpan<byte> name)
    {
        if (!name.IsEmpty && name[0] == (byte)'$')
        {
            return DirectoryListing();
        }

        var colon = name.IndexOf((byte)':');
        var pattern = colon >= 0 ? name[(colon + 1)..] : name;

        foreach (var entry in Entries)
        {
            if (entry.Type == D64FileType.Deleted || !entry.IsClosed || !Matches(pattern, entry.Name))
            {
                continue;
            }

            var contents = ReadFile(entry);
            return contents.Length < 2 ? null : PrgFile.Parse(contents);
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

    private static ReadOnlySpan<byte> TrimPadding(ReadOnlySpan<byte> name)
    {
        var end = name.IndexOf(Padding);
        return end >= 0 ? name[..end] : name;
    }

    // The outer tracks are longer, so they hold more.
    private static int SectorsOn(int track) => track switch
    {
        <= 17 => 21,
        <= 24 => 19,
        <= 30 => 18,
        _ => 17,
    };

    private static int SectorsBefore(int track)
    {
        var sectors = 0;
        for (var earlier = 1; earlier < track; earlier++)
        {
            sectors += SectorsOn(earlier);
        }

        return sectors;
    }

    private bool Exists(int track, int sector) =>
        track >= 1 && track <= _tracks && sector < SectorsOn(track);

    private ReadOnlySpan<byte> Sector(int track, int sector) =>
        _bytes.AsSpan((SectorsBefore(track) + sector) * SectorSize, SectorSize);

    // Follows the links from sector to sector, giving up quietly if they
    // lead somewhere that doesn't exist or somewhere already visited.
    private List<(int Track, int Number)> Chain(int track, int sector)
    {
        var chain = new List<(int Track, int Number)>();
        var visited = new HashSet<(int, int)>();

        while (Exists(track, sector) && visited.Add((track, sector)))
        {
            chain.Add((track, sector));
            var data = Sector(track, sector);
            track = data[0];
            sector = data[1];
        }

        return chain;
    }

    private List<D64DirectoryEntry> ReadDirectory()
    {
        var entries = new List<D64DirectoryEntry>();

        // The directory always starts at sector 1 of its track, whatever
        // the link in sector 0 says. The drive doesn't trust it either.
        foreach (var sector in Chain(DirectoryTrack, 1))
        {
            var data = Sector(sector.Track, sector.Number);
            for (var offset = 0; offset < SectorSize; offset += EntrySize)
            {
                var entry = data.Slice(offset, EntrySize);
                var type = entry[2];
                if (type == 0)
                {
                    continue;
                }

                entries.Add(new D64DirectoryEntry(
                    TrimPadding(entry.Slice(5, NameLength)).ToArray(),
                    (type & 0x07) <= 4 ? (D64FileType)(type & 0x07) : D64FileType.Deleted,
                    isClosed: (type & 0x80) != 0,
                    isLocked: (type & 0x40) != 0,
                    blocks: entry[30] | (entry[31] << 8),
                    firstTrack: entry[3],
                    firstSector: entry[4]));
            }
        }

        return entries;
    }

    // The drive answers a request for "$" with something shaped like a
    // BASIC program, so that LIST can show it. Each line's number is a block
    // count and its text is a file name. BASIC fixes up the line links after
    // loading, so the drive doesn't bother with real ones, and neither does
    // this.
    private PrgFile DirectoryListing()
    {
        var listing = new List<byte>();
        var header = Sector(DirectoryTrack, 0);

        // The title line: line number 0, then the disk name in reverse
        // video, its ID, and the two characters naming the disk format.
        StartLine(listing, 0);
        listing.Add(0x12);
        listing.Add((byte)'"');
        AddPadded(listing, header.Slice(0x90, NameLength));
        listing.Add((byte)'"');
        listing.Add((byte)' ');
        AddPadded(listing, header.Slice(0xA2, 5));
        listing.Add(0);

        foreach (var entry in Entries)
        {
            StartLine(listing, entry.Blocks);

            // Fewer digits in the block count means more spaces after it,
            // which keeps the names lined up.
            var indent = entry.Blocks switch
            {
                < 10 => 3,
                < 100 => 2,
                < 1000 => 1,
                _ => 0,
            };

            listing.AddRange(Enumerable.Repeat((byte)' ', indent));
            listing.Add((byte)'"');
            listing.AddRange(entry.Name);
            listing.Add((byte)'"');
            listing.AddRange(Enumerable.Repeat((byte)' ', NameLength - entry.Name.Length));
            listing.Add((byte)(entry.IsClosed ? ' ' : '*'));
            listing.AddRange(TypeName(entry.Type));
            listing.Add((byte)(entry.IsLocked ? '<' : ' '));
            listing.Add(0);
        }

        StartLine(listing, BlocksFree);
        listing.AddRange("BLOCKS FREE."u8);
        listing.Add(0);

        listing.Add(0);
        listing.Add(0);

        return new PrgFile(0x0401, listing.ToArray());
    }

    private static void StartLine(List<byte> listing, int number)
    {
        listing.Add(0x01);
        listing.Add(0x01);
        listing.Add((byte)number);
        listing.Add((byte)(number >> 8));
    }

    private static void AddPadded(List<byte> listing, ReadOnlySpan<byte> text)
    {
        foreach (var character in text)
        {
            listing.Add(character == Padding ? (byte)' ' : character);
        }
    }

    private static ReadOnlySpan<byte> TypeName(D64FileType type) => type switch
    {
        D64FileType.Sequential => "SEQ"u8,
        D64FileType.Program => "PRG"u8,
        D64FileType.User => "USR"u8,
        D64FileType.Relative => "REL"u8,
        _ => "DEL"u8,
    };
}
