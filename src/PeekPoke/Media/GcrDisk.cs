using System.Buffers.Binary;

namespace PeekPoke.Media;

/// <summary>
/// A 1541 floppy disk as the drive's read head sees it: for each track, the
/// stream of bits that goes by as the disk turns.
/// </summary>
/// <remarks>
/// <para>
/// A <c>.d64</c> only keeps what the sectors hold. The disk itself has a lot
/// more on it: sync marks so the drive can find its place, a header in
/// front of every sector saying which one it is, checksums, and gaps. All
/// of it is recorded five bits for every four. A real drive reads that
/// stream and nothing else, so this is what a true 1541 needs to be given.
/// </para>
/// <para>
/// The head can stop halfway between two tracks, so positions here are
/// counted in half tracks from 0: track 1 is half track 0, track 2 is half
/// track 2, and track 18 is half track 34. There are 84 positions in all.
/// A normally formatted disk has nothing on the odd ones.
/// </para>
/// <para>
/// A disk can be made from a <c>.d64</c>, which lays it out the way a
/// freshly formatted disk would be, or read from a <c>.g64</c>, which is a
/// copy of the stream itself and so can hold disks that break the rules.
/// This reads disks. It doesn't change them yet.
/// </para>
/// </remarks>
public sealed class GcrDisk
{
    /// <summary>How many positions the head can stop at: two for each of 42 tracks.</summary>
    public const int HalfTracks = 84;

    private const int SyncLength = 5;
    private const int HeaderLength = 10;
    private const int HeaderGapLength = 9;
    private const int DataLength = 325;
    private const int SectorLength = SyncLength + HeaderLength + HeaderGapLength + SyncLength + DataLength;
    private const byte GapByte = 0x55;
    private const byte HeaderMark = 0x08;
    private const byte DataMark = 0x07;

    // A sync mark is a run of 1 bits longer than anything the recording
    // code can produce, which tops out at eight.
    private const int SyncBits = 10;

    private static readonly byte[] G64Signature = "GCR-1541"u8.ToArray();

    private readonly byte[][] _tracks = new byte[HalfTracks][];
    private readonly int[] _speeds = new int[HalfTracks];

    private GcrDisk()
    {
        for (var halfTrack = 0; halfTrack < HalfTracks; halfTrack++)
        {
            _tracks[halfTrack] = [];
            _speeds[halfTrack] = StandardSpeedZone((halfTrack / 2) + 1);
        }
    }

    /// <summary>
    /// Which of the drive's four recording speeds a track is normally
    /// written at, from 3 (the fastest, on the long outer tracks 1 to 17)
    /// down to 0 (tracks 31 and up).
    /// </summary>
    /// <param name="track">The track, counting from 1.</param>
    /// <returns>The speed zone, 0 to 3.</returns>
    public static int StandardSpeedZone(int track) => track switch
    {
        <= 17 => 3,
        <= 24 => 2,
        <= 30 => 1,
        _ => 0,
    };

    /// <summary>
    /// How many bytes go by in one turn of the disk at a recording speed.
    /// The disk turns five times a second and a byte takes 26, 28, 30 or
    /// 32 millionths of a second, fastest first.
    /// </summary>
    /// <param name="speedZone">The speed zone, 0 to 3.</param>
    /// <returns>The length of a track in bytes.</returns>
    public static int TrackLength(int speedZone) => 200_000 / (32 - (2 * (speedZone & 3)));

    /// <summary>Lays out a disk image the way a freshly formatted disk holds it.</summary>
    /// <param name="image">The disk image.</param>
    /// <returns>The disk.</returns>
    /// <remarks>
    /// Every sector gets a sync mark, its header, a short gap, another
    /// sync mark, and its data, with the room left over on the track
    /// shared out evenly between sectors. Checksums are all correct and
    /// every header carries the ID from the disk's directory, so an image
    /// that recorded read errors comes out without them.
    /// </remarks>
    public static GcrDisk FromD64(D64Image image)
    {
        ArgumentNullException.ThrowIfNull(image);

        var disk = new GcrDisk();
        var id = image.Id;
        Span<byte> header = stackalloc byte[8];
        Span<byte> block = stackalloc byte[260];

        for (var track = 1; track <= image.Tracks; track++)
        {
            var sectors = D64Image.SectorsOnTrack(track);
            var bytes = new byte[TrackLength(StandardSpeedZone(track))];
            Array.Fill(bytes, GapByte);
            var gap = (bytes.Length - (sectors * SectorLength)) / sectors;
            var at = 0;

            for (var sector = 0; sector < sectors; sector++)
            {
                bytes.AsSpan(at, SyncLength).Fill(0xFF);
                at += SyncLength;

                header[0] = HeaderMark;
                header[1] = (byte)(sector ^ track ^ id[1] ^ id[0]);
                header[2] = (byte)sector;
                header[3] = (byte)track;
                header[4] = id[1];
                header[5] = id[0];
                header[6] = 0x0F;
                header[7] = 0x0F;
                Gcr.Encode(header, bytes.AsSpan(at, HeaderLength));
                at += HeaderLength + HeaderGapLength;

                bytes.AsSpan(at, SyncLength).Fill(0xFF);
                at += SyncLength;

                var data = image.ReadSector(track, sector);
                byte checksum = 0;
                foreach (var value in data)
                {
                    checksum ^= value;
                }

                block.Clear();
                block[0] = DataMark;
                data.CopyTo(block[1..]);
                block[257] = checksum;
                Gcr.Encode(block, bytes.AsSpan(at, DataLength));
                at += DataLength + gap;
            }

            disk._tracks[(track - 1) * 2] = bytes;
        }

        return disk;
    }

    /// <summary>Reads a disk from the raw bytes of a <c>.g64</c>.</summary>
    /// <param name="bytes">The whole file.</param>
    /// <returns>The disk.</returns>
    /// <exception cref="ArgumentException">The file isn't a <c>.g64</c>, or it's damaged.</exception>
    /// <remarks>
    /// A track whose speed changes partway around (the format allows a
    /// table of speeds for it) is read at the usual speed for where it is
    /// on the disk.
    /// </remarks>
    public static GcrDisk FromG64(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 12 || !bytes[..8].SequenceEqual(G64Signature))
        {
            throw new ArgumentException("This isn't a .g64 image: it doesn't start with GCR-1541.", nameof(bytes));
        }

        int count = bytes[9];
        if (count > HalfTracks)
        {
            throw new ArgumentException(
                $"A .g64 image has at most {HalfTracks} half tracks. This one claims {count}.", nameof(bytes));
        }

        if (bytes.Length < 12 + (count * 8))
        {
            throw new ArgumentException("This .g64 image ends before its track table does.", nameof(bytes));
        }

        var disk = new GcrDisk();
        for (var halfTrack = 0; halfTrack < count; halfTrack++)
        {
            var offset = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(12 + (halfTrack * 4))..]);
            var speed = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(12 + (count * 4) + (halfTrack * 4))..]);
            if (speed <= 3)
            {
                disk._speeds[halfTrack] = (int)speed;
            }

            if (offset == 0)
            {
                continue;
            }

            if (offset > bytes.Length - 2)
            {
                throw new ArgumentException(
                    $"This .g64 image says half track {halfTrack} starts past the end of the file.", nameof(bytes));
            }

            var start = (int)offset;
            int length = BinaryPrimitives.ReadUInt16LittleEndian(bytes[start..]);
            if (length > bytes.Length - start - 2)
            {
                throw new ArgumentException(
                    $"This .g64 image ends partway through half track {halfTrack}.", nameof(bytes));
            }

            disk._tracks[halfTrack] = bytes.Slice(start + 2, length).ToArray();
        }

        return disk;
    }

    /// <summary>
    /// The bits recorded at a head position, packed eight to a byte with
    /// the first bit to go by in the top of the first byte. The track is a
    /// circle: after the last bit comes the first again.
    /// </summary>
    /// <param name="halfTrack">The head position, 0 to 83.</param>
    /// <returns>The track, or nothing at all if that position was never written.</returns>
    public ReadOnlySpan<byte> Track(int halfTrack)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(halfTrack);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(halfTrack, HalfTracks);
        return _tracks[halfTrack];
    }

    /// <summary>The recording speed of the track at a head position.</summary>
    /// <param name="halfTrack">The head position, 0 to 83.</param>
    /// <returns>The speed zone, 0 to 3.</returns>
    public int SpeedZone(int halfTrack)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(halfTrack);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(halfTrack, HalfTracks);
        return _speeds[halfTrack];
    }

    /// <summary>
    /// Reads a sector the way the drive would: finds a sync mark followed
    /// by the right header, then the data after the next sync mark, and
    /// checks both checksums.
    /// </summary>
    /// <param name="track">The track, counting from 1.</param>
    /// <param name="sector">The sector on that track, counting from 0.</param>
    /// <returns>
    /// The sector's 256 bytes, or <see langword="null"/> if it isn't there
    /// or doesn't read cleanly.
    /// </returns>
    public byte[]? ReadSector(int track, int sector)
    {
        if (track < 1 || track > HalfTracks / 2)
        {
            return null;
        }

        var bytes = _tracks[(track - 1) * 2];
        var totalBits = bytes.Length * 8;
        if (totalBits == 0)
        {
            return null;
        }

        Span<byte> header = stackalloc byte[8];
        Span<byte> block = stackalloc byte[260];

        // Twice around is enough to meet every sync mark from the front,
        // even one the start of the array cuts in half.
        var position = 0;
        while (true)
        {
            position = AfterSync(bytes, position, totalBits * 2);
            if (position < 0)
            {
                return null;
            }

            if (!ReadBlock(bytes, position, header)
                || header[0] != HeaderMark
                || header[2] != sector
                || header[3] != track
                || (header[1] ^ header[2] ^ header[3] ^ header[4] ^ header[5]) != 0)
            {
                continue;
            }

            var data = AfterSync(bytes, position + (HeaderLength * 8), position + totalBits);
            if (data < 0 || !ReadBlock(bytes, data, block) || block[0] != DataMark)
            {
                return null;
            }

            byte checksum = 0;
            foreach (var value in block.Slice(1, 256))
            {
                checksum ^= value;
            }

            return checksum == block[257] ? block.Slice(1, 256).ToArray() : null;
        }
    }

    private static int Bit(byte[] bytes, int position)
    {
        position %= bytes.Length * 8;
        return (bytes[position >> 3] >> (7 - (position & 7))) & 1;
    }

    // Finds the first bit after the next sync mark at or after a position,
    // or -1 if the limit comes first.
    private static int AfterSync(byte[] bytes, int position, int limit)
    {
        var ones = 0;
        for (; position < limit; position++)
        {
            if (Bit(bytes, position) == 1)
            {
                ones++;
            }
            else if (ones >= SyncBits)
            {
                return position;
            }
            else
            {
                ones = 0;
            }
        }

        return -1;
    }

    // Undoes the recording code for a whole block. False if any group of
    // five bits isn't one of the sixteen the code uses.
    private static bool ReadBlock(byte[] bytes, int position, Span<byte> plain)
    {
        for (var i = 0; i < plain.Length; i++)
        {
            var value = 0;
            for (var half = 0; half < 2; half++)
            {
                var code = 0;
                for (var bit = 0; bit < 5; bit++)
                {
                    code = (code << 1) | Bit(bytes, position++);
                }

                var four = Gcr.Decode(code);
                if (four < 0)
                {
                    return false;
                }

                value = (value << 4) | four;
            }

            plain[i] = (byte)value;
        }

        return true;
    }
}
