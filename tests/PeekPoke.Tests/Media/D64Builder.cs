namespace PeekPoke.Tests.Media;

/// <summary>
/// Makes disk images from scratch for the tests, so no real disk has to be
/// kept in the repo. It lays files out one after another from track 1 and
/// knows nothing about how the reader works.
/// </summary>
internal sealed class D64Builder
{
    private const int SectorSize = 256;
    private const int TotalSectors = 683;

    // The offset of each track's first sector, counted in sectors. Track
    // numbers start at 1, so the first entry is unused.
    private static readonly int[] TrackStart = BuildTrackStarts();

    private readonly List<(string Name, byte[] Contents, byte Type, int? Blocks)> _files = [];
    private string _name = "TEST DISK";
    private string _id = "TD";

    public D64Builder Named(string name, string id)
    {
        _name = name;
        _id = id;
        return this;
    }

    public D64Builder WithFile(string name, byte[] contents, byte type = 0x82, int? blocks = null)
    {
        _files.Add((name, contents, type, blocks));
        return this;
    }

    public static int Offset(int track, int sector) => (TrackStart[track] + sector) * SectorSize;

    public byte[] Build()
    {
        var image = new byte[TotalSectors * SectorSize];
        var used = new int[36];

        // Files first, packed in from the start of the disk and stepping
        // over the directory track.
        var next = (Track: 1, Sector: 0);
        var starts = new List<(int Track, int Sector, int Blocks)>();
        foreach (var file in _files)
        {
            var blocks = Math.Max((file.Contents.Length + 253) / 254, 1);
            starts.Add((next.Track, next.Sector, blocks));

            for (var block = 0; block < blocks; block++)
            {
                var here = next;
                used[here.Track]++;
                next = After(next);

                var sector = image.AsSpan(Offset(here.Track, here.Sector), SectorSize);
                var chunk = file.Contents.AsSpan(block * 254, Math.Min(254, file.Contents.Length - (block * 254)));
                chunk.CopyTo(sector[2..]);

                if (block == blocks - 1)
                {
                    sector[0] = 0;
                    sector[1] = (byte)(chunk.Length + 1);
                }
                else
                {
                    sector[0] = (byte)next.Track;
                    sector[1] = (byte)next.Sector;
                }
            }
        }

        // The directory, eight entries to a sector, starting at 18/1.
        var directorySectors = Math.Max((_files.Count + 7) / 8, 1);
        for (var index = 0; index < directorySectors; index++)
        {
            var sector = image.AsSpan(Offset(18, 1 + index), SectorSize);
            var last = index == directorySectors - 1;
            sector[0] = (byte)(last ? 0 : 18);
            sector[1] = (byte)(last ? 0xFF : 2 + index);
        }

        for (var index = 0; index < _files.Count; index++)
        {
            var file = _files[index];
            var entry = image.AsSpan(Offset(18, 1 + (index / 8)) + (index % 8 * 32), 32);
            entry[2] = file.Type;
            entry[3] = (byte)starts[index].Track;
            entry[4] = (byte)starts[index].Sector;
            WritePadded(entry.Slice(5, 16), file.Name);
            var blocks = file.Blocks ?? starts[index].Blocks;
            entry[30] = (byte)blocks;
            entry[31] = (byte)(blocks >> 8);
        }

        // Sector 18/0: the name, the ID, and for each track how many
        // sectors are free and a map of which ones, a bit apiece, set for
        // free. Everything used sits at the front of its track.
        var header = image.AsSpan(Offset(18, 0), SectorSize);
        header[0] = 18;
        header[1] = 1;
        header[2] = 0x41;
        for (var track = 1; track <= 35; track++)
        {
            var inUse = track == 18 ? 1 + directorySectors : used[track];
            var sectors = TrackStart[track + 1] - TrackStart[track];
            header[4 * track] = (byte)(sectors - inUse);
            for (var sector = inUse; sector < sectors; sector++)
            {
                header[(4 * track) + 1 + (sector >> 3)] |= (byte)(1 << (sector & 7));
            }
        }

        WritePadded(header.Slice(0x90, 16), _name);
        header[0xA0] = 0xA0;
        header[0xA1] = 0xA0;
        header[0xA2] = (byte)_id[0];
        header[0xA3] = (byte)_id[1];
        header[0xA4] = 0xA0;
        header[0xA5] = (byte)'2';
        header[0xA6] = (byte)'A';

        return image;
    }

    private static (int Track, int Sector) After((int Track, int Sector) position)
    {
        var sector = position.Sector + 1;
        if (sector < TrackStart[position.Track + 1] - TrackStart[position.Track])
        {
            return (position.Track, sector);
        }

        var track = position.Track + 1;
        return (track == 18 ? 19 : track, 0);
    }

    private static void WritePadded(Span<byte> field, string text)
    {
        field.Fill(0xA0);
        System.Text.Encoding.ASCII.GetBytes(text).CopyTo(field);
    }

    private static int[] BuildTrackStarts()
    {
        var starts = new int[42];
        for (var track = 1; track <= 40; track++)
        {
            var sectors = track <= 17 ? 21 : track <= 24 ? 19 : track <= 30 ? 18 : 17;
            starts[track + 1] = starts[track] + sectors;
        }

        return starts;
    }
}
