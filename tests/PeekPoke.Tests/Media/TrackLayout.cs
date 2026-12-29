using PeekPoke.Media;

namespace PeekPoke.Tests.Media;

/// <summary>
/// Finds things on a track by looking at its bits, without using the
/// library's own reader.
/// </summary>
internal static class TrackLayout
{
    // The recording code, written out as it appears in the drive's
    // documentation and kept apart from the library's own table.
    private static readonly string[] Codes =
    [
        "01010", "01011", "10010", "10011", "01110", "01111", "10110", "10111",
        "01001", "11001", "11010", "11011", "01101", "11101", "11110", "10101",
    ];

    /// <summary>The bits of a track as a string of 0s and 1s.</summary>
    public static string Bits(ReadOnlySpan<byte> track) =>
        string.Concat(track.ToArray().Select(value => Convert.ToString(value, 2).PadLeft(8, '0')));

    /// <summary>
    /// Which bit of the track the sync mark in front of a sector's header
    /// starts at, or -1 if the sector isn't there.
    /// </summary>
    public static int StartOfSector(GcrDisk disk, int track, int sector)
    {
        var bits = Bits(disk.Track((track - 1) * 2));
        if (bits.Length == 0)
        {
            return -1;
        }

        // A header is a sync mark, then the byte 8, a checksum, the
        // sector, and the track.
        var header = Record(8) + ".{10}" + Record(sector) + Record(track);
        var match = System.Text.RegularExpressions.Regex.Match(bits + bits, "(?<!1)1{10,}" + header);
        return match.Success ? match.Index % bits.Length : -1;
    }

    /// <summary>The same, as a fraction of the way around the track.</summary>
    public static double AngleOfSector(GcrDisk disk, int track, int sector) =>
        (double)StartOfSector(disk, track, sector) / (disk.Track((track - 1) * 2).Length * 8);

    private static string Record(int value) => Codes[value >> 4] + Codes[value & 0x0F];
}
