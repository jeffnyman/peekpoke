using PeekPoke.Media;

namespace PeekPoke.Tests.Media;

public sealed class GcrDiskTests
{
    // The recording code, written out as it appears in the drive's
    // documentation and kept apart from the library's own table.
    private static readonly string[] Codes =
    [
        "01010", "01011", "10010", "10011", "01110", "01111", "10110", "10111",
        "01001", "11001", "11010", "11011", "01101", "11101", "11110", "10101",
    ];

    [Theory]
    [InlineData(1, 3, 7692)]
    [InlineData(17, 3, 7692)]
    [InlineData(18, 2, 7142)]
    [InlineData(24, 2, 7142)]
    [InlineData(25, 1, 6666)]
    [InlineData(30, 1, 6666)]
    [InlineData(31, 0, 6250)]
    [InlineData(35, 0, 6250)]
    public void EachTrackIsAsLongAsOneTurnOfTheDiskAtItsSpeed(int track, int zone, int length)
    {
        var disk = GcrDisk.FromD64(D64Image.Parse(new D64Builder().Build()));

        Assert.Equal(zone, disk.SpeedZone((track - 1) * 2));
        Assert.Equal(length, disk.Track((track - 1) * 2).Length);
    }

    [Fact]
    public void EverySectorReadsBackAsItWasInTheImage()
    {
        var image = D64Image.Parse(PatternedImage());
        var disk = GcrDisk.FromD64(image);

        var read = 0;
        for (var track = 1; track <= 35; track++)
        {
            for (var sector = 0; sector < D64Image.SectorsOnTrack(track); sector++)
            {
                var bytes = disk.ReadSector(track, sector);
                Assert.NotNull(bytes);
                Assert.True(image.ReadSector(track, sector).SequenceEqual(bytes), $"Track {track}, sector {sector}");
                read++;
            }
        }

        Assert.Equal(683, read);
    }

    [Fact]
    public void TheFirstTrackStartsWithASyncMarkAndTheHeaderOfSectorZero()
    {
        var disk = GcrDisk.FromD64(D64Image.Parse(new D64Builder().Named("X", "AB").Build()));

        var track = disk.Track(0);

        // Track 1, sector 0, ID "AB". The checksum is the four of them
        // exclusive-ored together.
        byte[] header = [0x08, 0 ^ 1 ^ 0x42 ^ 0x41, 0, 1, 0x42, 0x41, 0x0F, 0x0F];
        Assert.Equal([0xFF, 0xFF, 0xFF, 0xFF, 0xFF], track[..5].ToArray());
        Assert.Equal(Record(header), track.Slice(5, 10).ToArray());
        Assert.Equal(Enumerable.Repeat((byte)0x55, 9), track.Slice(15, 9).ToArray());
        Assert.Equal([0xFF, 0xFF, 0xFF, 0xFF, 0xFF], track.Slice(24, 5).ToArray());
    }

    [Fact]
    public void TheDataBlockIsAMarkTheSectorItsChecksumAndTwoZeros()
    {
        var bytes = PatternedImage();
        var disk = GcrDisk.FromD64(D64Image.Parse(bytes));

        var block = new byte[260];
        block[0] = 0x07;
        bytes.AsSpan(D64Builder.Offset(1, 0), 256).CopyTo(block.AsSpan(1));
        foreach (var value in block.AsSpan(1, 256))
        {
            block[257] ^= value;
        }

        Assert.Equal(Record(block), disk.Track(0).Slice(29, 325).ToArray());
    }

    [Theory]
    [InlineData(1, 21)]
    [InlineData(18, 19)]
    [InlineData(25, 18)]
    [InlineData(31, 17)]
    public void ATrackHasTwoSyncMarksForEverySectorAndNoOthers(int track, int sectors)
    {
        var disk = GcrDisk.FromD64(D64Image.Parse(PatternedImage()));

        Assert.Equal(sectors * 2, CountSyncMarks(disk.Track((track - 1) * 2)));
    }

    [Fact]
    public void SectorsAreSpreadEvenlyAroundTheTrack()
    {
        var disk = GcrDisk.FromD64(D64Image.Parse(new D64Builder().Build()));
        var track = disk.Track(0);

        // 21 sectors of 354 bytes leave 258 over, 12 for each.
        for (var sector = 0; sector < 21; sector++)
        {
            Assert.Equal(0xFF, track[sector * 366]);
            Assert.Equal(0x55, track[(sector * 366) - 1 < 0 ? track.Length - 1 : (sector * 366) - 1]);
        }
    }

    [Fact]
    public void HalfTracksAndTracksPastTheEndAreBlank()
    {
        var disk = GcrDisk.FromD64(D64Image.Parse(new D64Builder().Build()));

        Assert.True(disk.Track(1).IsEmpty);
        Assert.True(disk.Track(70).IsEmpty);
        Assert.Null(disk.ReadSector(36, 0));
        Assert.Null(disk.ReadSector(0, 0));
        Assert.Null(disk.ReadSector(43, 0));
    }

    [Fact]
    public void AFortyTrackImageFillsTracks36To40()
    {
        var bytes = new byte[196_608];
        new D64Builder().Build().CopyTo(bytes, 0);
        bytes[^1] = 0xEE;

        var disk = GcrDisk.FromD64(D64Image.Parse(bytes));

        Assert.Equal(6250, disk.Track(78).Length);
        Assert.Equal(0xEE, disk.ReadSector(40, 16)![255]);
        Assert.True(disk.Track(80).IsEmpty);
    }

    [Fact]
    public void AFortyTwoTrackImageFillsTracksOutTo42()
    {
        var bytes = new byte[205_312];
        new D64Builder().Build().CopyTo(bytes, 0);
        bytes[^1] = 0xEE;

        var disk = GcrDisk.FromD64(D64Image.Parse(bytes));

        Assert.Equal(42, D64Image.Parse(bytes).Tracks);
        Assert.Equal(6250, disk.Track(82).Length);
        Assert.Equal(0xEE, disk.ReadSector(42, 16)![255]);
    }

    [Fact]
    public void ASectorThatIsNotOnTheTrackIsNotFound()
    {
        var disk = GcrDisk.FromD64(D64Image.Parse(new D64Builder().Build()));

        Assert.Null(disk.ReadSector(1, 21));
        Assert.Null(disk.ReadSector(35, 17));
    }

    [Fact]
    public void AStreamImageGivesBackTheTracksItHolds()
    {
        var original = GcrDisk.FromD64(D64Image.Parse(PatternedImage()));

        var disk = GcrDisk.FromG64(G64(original));

        for (var halfTrack = 0; halfTrack < GcrDisk.HalfTracks; halfTrack++)
        {
            Assert.True(original.Track(halfTrack).SequenceEqual(disk.Track(halfTrack)), $"Half track {halfTrack}");
            Assert.Equal(original.SpeedZone(halfTrack), disk.SpeedZone(halfTrack));
        }
    }

    [Fact]
    public void AStreamImageKeepsTheSpeedItRecordsForATrack()
    {
        var original = GcrDisk.FromD64(D64Image.Parse(new D64Builder().Build()));
        var bytes = G64(original);

        // The speed table follows the 84 offsets. Give track 1 the
        // slowest speed in place of the fastest.
        bytes[12 + (84 * 4)] = 0;

        Assert.Equal(0, GcrDisk.FromG64(bytes).SpeedZone(0));
    }

    // 8,003 bits puts everything off the byte boundaries. 35 bits cuts
    // the first sync mark in two, leaving too little of it at the start
    // of the track to count, so sector 0 is only found by going around.
    [Theory]
    [InlineData(8003)]
    [InlineData(35)]
    public void ASectorStillReadsWhereverTheTrackHappensToStart(int bits)
    {
        var image = D64Image.Parse(PatternedImage());
        var original = GcrDisk.FromD64(image);

        var disk = GcrDisk.FromG64(G64(original, (halfTrack, bytes) => halfTrack == 0 ? Rotate(bytes, bits) : bytes));

        for (var sector = 0; sector < 21; sector++)
        {
            Assert.True(image.ReadSector(1, sector).SequenceEqual(disk.ReadSector(1, sector)), $"Sector {sector}");
        }
    }

    [Theory]
    [InlineData(40)]
    [InlineData(200)]
    public void ASectorWithADamagedDataBlockDoesNotRead(int offset)
    {
        var original = GcrDisk.FromD64(D64Image.Parse(PatternedImage()));

        var disk = GcrDisk.FromG64(G64(original, (halfTrack, bytes) =>
        {
            if (halfTrack == 0)
            {
                bytes[offset] ^= 0x01;
            }

            return bytes;
        }));

        Assert.Null(disk.ReadSector(1, 0));
        Assert.NotNull(disk.ReadSector(1, 1));
    }

    [Fact]
    public void ASectorWhoseDataDoesNotAddUpToItsChecksumDoesNotRead()
    {
        var image = PatternedImage();
        var original = GcrDisk.FromD64(D64Image.Parse(image));

        var disk = GcrDisk.FromG64(G64(original, (halfTrack, bytes) =>
        {
            if (halfTrack == 0)
            {
                // Record sector 0 again, properly, but with one byte
                // changed and the old checksum left in place.
                var block = new byte[260];
                block[0] = 0x07;
                image.AsSpan(D64Builder.Offset(1, 0), 256).CopyTo(block.AsSpan(1));
                foreach (var value in block.AsSpan(1, 256))
                {
                    block[257] ^= value;
                }

                block[100] ^= 0x40;
                Record(block).CopyTo(bytes, 29);
            }

            return bytes;
        }));

        Assert.Null(disk.ReadSector(1, 0));
        Assert.NotNull(disk.ReadSector(1, 1));
    }

    [Fact]
    public void ASectorWithADamagedHeaderIsNotFound()
    {
        var original = GcrDisk.FromD64(D64Image.Parse(PatternedImage()));

        var disk = GcrDisk.FromG64(G64(original, (halfTrack, bytes) =>
        {
            if (halfTrack == 0)
            {
                // The ID bytes sit in the second half of the header.
                bytes[5 + 6] ^= 0x01;
            }

            return bytes;
        }));

        Assert.Null(disk.ReadSector(1, 0));
        Assert.NotNull(disk.ReadSector(1, 1));
    }

    [Fact]
    public void RejectsAFileThatIsNotAStreamImage()
    {
        var bytes = G64(GcrDisk.FromD64(D64Image.Parse(new D64Builder().Build())));
        bytes[0] = (byte)'X';

        Assert.Throws<ArgumentException>(() => GcrDisk.FromG64(bytes));
        Assert.Throws<ArgumentException>(() => GcrDisk.FromG64([]));
    }

    [Fact]
    public void RejectsAStreamImageThatEndsEarly()
    {
        var bytes = G64(GcrDisk.FromD64(D64Image.Parse(new D64Builder().Build())));

        Assert.Throws<ArgumentException>(() => GcrDisk.FromG64(bytes.AsSpan(0, 200)));
        Assert.Throws<ArgumentException>(() => GcrDisk.FromG64(bytes.AsSpan(0, bytes.Length - 1700)));
        Assert.Throws<ArgumentException>(() => GcrDisk.FromG64(bytes.AsSpan(0, 12 + (84 * 8) + 1)));
    }

    [Fact]
    public void RejectsAStreamImageWithTooManyTracks()
    {
        var bytes = G64(GcrDisk.FromD64(D64Image.Parse(new D64Builder().Build())));
        bytes[9] = 85;

        Assert.Throws<ArgumentException>(() => GcrDisk.FromG64(bytes));
    }

    [Fact]
    public void ReadingASectorOffTheImageIsRefused()
    {
        var image = D64Image.Parse(new D64Builder().Build());

        Assert.Throws<ArgumentOutOfRangeException>(() => image.ReadSector(1, 21));
        Assert.Throws<ArgumentOutOfRangeException>(() => image.ReadSector(36, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => image.ReadSector(0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => image.ReadSector(1, -1));
    }

    // A disk where every sector is different from every other, so one
    // read in the wrong place shows up.
    // Where sector 0 starts on each track of a disk the drive's own
    // program formatted, in ten-thousandths of a turn. Measured once from
    // a format run with the original ROM, and written down here.
    private static readonly int[] FormattedStarts =
    [
        2921, 9790, 6659, 3528, 397, 7266, 4134, 1003, 7872, 4741, 1610, 8479, 5348, 2217, 9085, 5954, 2823,
        754, 9638, 8521, 7406, 6290, 5173, 4057,
        6359, 7284, 8207, 9132, 55, 980,
        9756, 2717, 5679, 8642, 1605,
    ];

    [Fact]
    public void EachTrackStartsPartwayAroundFromTheLastTheWayFormattingLeavesThem()
    {
        var disk = GcrDisk.FromD64(D64Image.Parse(new D64Builder().Build()));

        Assert.Equal(0, TrackLayout.StartOfSector(disk, 1, 0));
        for (var track = 2; track <= 35; track++)
        {
            var expected = (FormattedStarts[track - 1] - FormattedStarts[0] + 10_000) % 10_000 / 10_000.0;
            var off = Math.Abs(TrackLayout.AngleOfSector(disk, track, 0) - expected);
            Assert.True(Math.Min(off, 1 - off) < 0.003, $"Track {track} starts {off:F4} of a turn from where it should.");
        }
    }

    [Fact]
    public void TracksPastTheUsual35KeepSteppingAroundTheSameWay()
    {
        var disk = GcrDisk.FromD64(D64Image.Parse(new byte[802 * 256]));

        for (var track = 36; track <= 42; track++)
        {
            var step = TrackLayout.AngleOfSector(disk, track, 0) - TrackLayout.AngleOfSector(disk, track - 1, 0);
            Assert.InRange(((step % 1) + 1) % 1, 0.2955, 0.2969);
        }
    }

    [Fact]
    public void SectorsFollowOneAnotherInOrderWhereverTheTrackStarts()
    {
        var disk = GcrDisk.FromD64(D64Image.Parse(new D64Builder().Build()));

        // Track 18: 19 sectors of 354 bytes leave 416 over, 21 for each.
        var first = TrackLayout.StartOfSector(disk, 18, 0);
        for (var sector = 1; sector < 19; sector++)
        {
            Assert.Equal((first + (sector * 375 * 8)) % (7142 * 8), TrackLayout.StartOfSector(disk, 18, sector));
        }
    }

    [Fact]
    public void ADiskMadeFromAnImageStartsOutProtectedAndUnchanged()
    {
        var disk = GcrDisk.FromD64(D64Image.Parse(new D64Builder().Build()));
        var stream = GcrDisk.FromG64(G64(disk));

        Assert.True(disk.WriteProtected);
        Assert.False(disk.Changed);
        Assert.True(stream.WriteProtected);
        Assert.False(stream.Changed);
    }

    [Fact]
    public void ABlankDiskHasNothingOnItAndCanBeWritten()
    {
        var disk = GcrDisk.Blank();

        Assert.False(disk.WriteProtected);
        Assert.False(disk.Changed);
        for (var halfTrack = 0; halfTrack < GcrDisk.HalfTracks; halfTrack++)
        {
            Assert.Equal(0, disk.Track(halfTrack).Length);
        }
    }

    // The drive stops writing before the very last byte of a sector is
    // all the way out, which is what the two spare bytes are for.
    [Fact]
    public void ASectorReadsWhateverIsLeftInTheTwoSpareBytesAfterItsChecksum()
    {
        var image = D64Image.Parse(PatternedImage());
        var disk = GcrDisk.FromD64(image);
        var track = disk.Track(0).ToArray();

        // Sector 0's data block: after the sync, header, gap and sync.
        var spare = 5 + 10 + 9 + 5 + 325 - 2;
        track[spare] = 0x00;
        track[spare + 1] = 0x00;
        var changed = GcrDisk.FromG64(G64(disk, (halfTrack, bytes) => halfTrack == 0 ? track : bytes));

        Assert.True(image.ReadSector(1, 0).SequenceEqual(changed.ReadSector(1, 0)));
    }

    [Theory]
    [InlineData(35)]
    [InlineData(40)]
    [InlineData(42)]
    public void ADiskTurnsBackIntoTheImageItCameFrom(int tracks)
    {
        var sectors = 683 + (Math.Min(tracks, 40) - 35) * 17 + Math.Max(tracks - 40, 0) * 17;
        var bytes = new byte[sectors * 256];
        PatternedImage().CopyTo(bytes, 0);
        new Random(tracks).NextBytes(bytes.AsSpan(683 * 256));

        var back = GcrDisk.FromD64(D64Image.Parse(bytes)).ToD64();

        Assert.Equal(bytes, back);
    }

    [Fact]
    public void AnImageOfADiskWithBadSectorsZeroesThemAndListsThemOnTheEnd()
    {
        var bytes = PatternedImage();
        var disk = GcrDisk.FromD64(D64Image.Parse(bytes));

        // Spoil the first byte of the data in track 1, sector 2, so its
        // checksum no longer adds up.
        var spoiled = GcrDisk.FromG64(G64(disk, (halfTrack, track) =>
        {
            if (halfTrack == 0)
            {
                var step = track.Length / 21;
                var data = (2 * step) + 5 + 10 + 9 + 5;
                Assert.Equal(0xFF, track[data - 1]);
                track[data + 2] ^= 0x55;
            }

            return track;
        }));
        Assert.Null(spoiled.ReadSector(1, 2));

        var back = spoiled.ToD64();

        Assert.Equal(683 * 257, back.Length);
        Assert.Equal(new byte[256], back[(2 * 256)..(3 * 256)]);
        Assert.Equal(bytes[..(2 * 256)], back[..(2 * 256)]);
        Assert.Equal(bytes[(3 * 256)..], back[(3 * 256)..(683 * 256)]);
        var table = back[(683 * 256)..];
        Assert.Equal(2, table[2]);
        Assert.Equal(682, table.Count(code => code == 1));
        Assert.Equal(35, D64Image.Parse(back).Tracks);
    }

    [Fact]
    public void ABlankDiskMakesAnImageOfNothingButBadSectors()
    {
        var back = GcrDisk.Blank().ToD64();

        Assert.Equal(683 * 257, back.Length);
        Assert.All(back[..(683 * 256)], value => Assert.Equal(0, value));
        Assert.All(back[(683 * 256)..], value => Assert.Equal(2, value));
    }

    [Fact]
    public void AStreamImageWrittenOutIsLaidOutTheWayTheFormatSays()
    {
        var disk = GcrDisk.FromD64(D64Image.Parse(PatternedImage()));

        var written = disk.ToG64();

        Assert.Equal(G64(disk), written);
    }

    [Fact]
    public void AStreamImageWrittenOutReadsBackWithEveryTrackAndSpeed()
    {
        var disk = GcrDisk.FromD64(D64Image.Parse(PatternedImage()));
        var odd = GcrDisk.FromG64(G64(disk, (halfTrack, track) => halfTrack == 4 ? [.. track, .. new byte[400]] : track));

        var back = GcrDisk.FromG64(odd.ToG64());

        Assert.Equal(8092, back.Track(4).Length);
        for (var halfTrack = 0; halfTrack < GcrDisk.HalfTracks; halfTrack++)
        {
            Assert.True(odd.Track(halfTrack).SequenceEqual(back.Track(halfTrack)), $"Half track {halfTrack}");
            Assert.Equal(odd.SpeedZone(halfTrack), back.SpeedZone(halfTrack));
        }
    }

    private static byte[] PatternedImage()
    {
        var bytes = new D64Builder().Build();
        var random = new Random(1541);
        for (var track = 1; track <= 35; track++)
        {
            if (track == 18)
            {
                continue;
            }

            for (var sector = 0; sector < D64Image.SectorsOnTrack(track); sector++)
            {
                random.NextBytes(bytes.AsSpan(D64Builder.Offset(track, sector), 256));
            }
        }

        return bytes;
    }

    private static byte[] Record(byte[] plain)
    {
        var bits = string.Concat(plain.Select(value => Codes[value >> 4] + Codes[value & 0x0F]));
        var recorded = new byte[bits.Length / 8];
        for (var i = 0; i < recorded.Length; i++)
        {
            recorded[i] = Convert.ToByte(bits.Substring(i * 8, 8), 2);
        }

        return recorded;
    }

    private static int CountSyncMarks(ReadOnlySpan<byte> track)
    {
        var marks = 0;
        var ones = 0;
        for (var bit = 0; bit < track.Length * 8; bit++)
        {
            if (((track[bit >> 3] >> (7 - (bit & 7))) & 1) == 1)
            {
                ones++;
            }
            else
            {
                marks += ones >= 10 ? 1 : 0;
                ones = 0;
            }
        }

        return marks;
    }

    // Turns the track like a wheel by some number of bits.
    private static byte[] Rotate(byte[] track, int bits)
    {
        var total = track.Length * 8;
        var turned = new byte[track.Length];
        for (var bit = 0; bit < total; bit++)
        {
            var from = (bit + bits) % total;
            if (((track[from >> 3] >> (7 - (from & 7))) & 1) == 1)
            {
                turned[bit >> 3] |= (byte)(0x80 >> (bit & 7));
            }
        }

        return turned;
    }

    // Writes a stream image by the published layout: signature, version,
    // track count, longest track, a table of offsets, a table of speeds,
    // and then each track with its length in front.
    private static byte[] G64(GcrDisk disk, Func<int, byte[], byte[]>? change = null)
    {
        var tracks = new byte[GcrDisk.HalfTracks][];
        for (var halfTrack = 0; halfTrack < tracks.Length; halfTrack++)
        {
            var bytes = disk.Track(halfTrack).ToArray();
            tracks[halfTrack] = bytes.Length > 0 && change is not null ? change(halfTrack, bytes) : bytes;
        }

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("GCR-1541"u8);
        writer.Write((byte)0);
        writer.Write((byte)GcrDisk.HalfTracks);
        var longest = Math.Max(7928, tracks.Max(track => track.Length));
        writer.Write((ushort)longest);

        var offset = 12 + (GcrDisk.HalfTracks * 8);
        foreach (var track in tracks)
        {
            writer.Write(track.Length > 0 ? offset : 0);
            offset += track.Length > 0 ? longest + 2 : 0;
        }

        for (var halfTrack = 0; halfTrack < tracks.Length; halfTrack++)
        {
            writer.Write(disk.SpeedZone(halfTrack));
        }

        foreach (var track in tracks.Where(track => track.Length > 0))
        {
            writer.Write((ushort)track.Length);
            writer.Write(track);
            writer.Write(new byte[longest - track.Length]);
        }

        writer.Flush();
        return stream.ToArray();
    }
}
