using PeekPoke.Machines.C64;
using PeekPoke.Media;
using PeekPoke.Tests.Media;

namespace PeekPoke.Tests.Machines.C64;

/// <summary>
/// Loads from a disk the slow way, through the drive's own program
/// talking to the KERNAL over the serial bus. These need the original
/// C64 ROMs and the original 1541 ROM, so they're skipped wherever those
/// aren't available, which includes CI.
/// </summary>
public sealed class TrueDriveTests
{
    // A minute of machine time. The drive is not quick.
    private const long Budget = 60_000_000;

    [Fact]
    public void TheDirectoryComesBackFromTheDrive()
    {
        var c64 = Booted(new D64Builder()
            .Named("HELLO", "JN")
            .WithFile("FIRST", new byte[3000])
            .WithFile("SECOND", [0x00, 0xC0, 1, 2, 3])
            .Build());

        Typist.Type(c64, "LOAD\"$\",8\n");
        RunUntil(c64, () => LastPromptRow(c64) > 5);
        Typist.Type(c64, "LIST\n");
        RunUntil(c64, () => OnScreen(c64, "BLOCKS FREE."));

        var rows = Screen.AllRows(c64.Memory).ToList();
        Assert.Contains("12   \"FIRST\"            PRG", rows);
        Assert.Contains("1    \"SECOND\"           PRG", rows);
        Assert.Contains("651 BLOCKS FREE.", rows);
    }

    [Fact]
    public void AProgramOfManyBlocksLoadsByteForByte()
    {
        var contents = new byte[3000];
        new Random(64).NextBytes(contents);
        contents[0] = 0x01;
        contents[1] = 0x08;
        var c64 = Booted(new D64Builder().WithFile("FIRST", contents).Build());

        Typist.Type(c64, "LOAD\"FIRST\",8\n");
        var started = c64.Cycles;
        RunUntil(c64, () => LastPromptRow(c64) > 5);

        Assert.True(OnScreen(c64, "LOADING"));
        Assert.False(OnScreen(c64, "ERROR"));
        for (var i = 2; i < contents.Length; i++)
        {
            Assert.Equal(contents[i], c64.Memory.Ram[0x0801 + i - 2]);
        }

        // A real 1541 manages about 400 bytes a second. If this was much
        // quicker than that, something other than the drive did it.
        Assert.True(c64.Cycles - started > 4_000_000, "The load was too quick to have come from the drive.");
    }

    [Fact]
    public void AFileLoadsToItsOwnAddressWhenAskedTo()
    {
        var c64 = Booted(new D64Builder().WithFile("CODE", [0x00, 0xC0, 0xA9, 0x02, 0x60]).Build());

        Typist.Type(c64, "LOAD\"CODE\",8,1\n");
        RunUntil(c64, () => LastPromptRow(c64) > 5);

        Assert.Equal([0xA9, 0x02, 0x60], c64.Memory.Ram.Slice(0xC000, 3).ToArray());
    }

    // Tracks get shorter toward the middle of the disk and the drive
    // changes speed three times on the way in. This puts a file in each
    // of the four zones.
    [Theory]
    [InlineData(1, 0)]
    [InlineData(17, 20)]
    [InlineData(24, 18)]
    [InlineData(25, 3)]
    [InlineData(30, 17)]
    [InlineData(31, 0)]
    [InlineData(35, 16)]
    public void AFileLoadsFromAnywhereOnTheDisk(int track, int sector)
    {
        var image = new D64Builder().WithFile("CODE", [0x00, 0xC0, 0xA9, 0x02, 0x60]).Build();

        // The builder put the file's one block at track 1, sector 0. Move
        // it, and point the directory entry at where it went.
        var block = image.AsSpan(D64Builder.Offset(1, 0), 256).ToArray();
        image.AsSpan(D64Builder.Offset(1, 0), 256).Fill(0xEE);
        block.CopyTo(image, D64Builder.Offset(track, sector));
        var entry = image.AsSpan(D64Builder.Offset(18, 1) + 2, 30);
        Assert.Equal(1, entry[1]);
        entry[1] = (byte)track;
        entry[2] = (byte)sector;
        var c64 = Booted(image);

        Typist.Type(c64, "LOAD\"CODE\",8,1\n");
        RunUntil(c64, () => LastPromptRow(c64) > 5);

        Assert.False(OnScreen(c64, "ERROR"));
        Assert.Equal([0xA9, 0x02, 0x60], c64.Memory.Ram.Slice(0xC000, 3).ToArray());
        Assert.Equal((track - 1) * 2, c64.Drive!.HalfTrack);
    }

    [Fact]
    public void AFileThatIsNotOnTheDiskIsReportedAndTheLightBlinks()
    {
        var c64 = Booted(new D64Builder().WithFile("FIRST", [0x01, 0x08, 0, 0]).Build());

        Typist.Type(c64, "LOAD\"NOPE\",8\n");
        RunUntil(c64, () => OnScreen(c64, "?FILE NOT FOUND  ERROR"));

        var changes = 0;
        var lit = c64.Drive!.LedOn;
        for (var slice = 0; slice < 2000; slice++)
        {
            c64.Run(1000);
            if (c64.Drive.LedOn != lit)
            {
                lit = !lit;
                changes++;
            }
        }

        Assert.InRange(changes, 4, 40);
    }

    [Fact]
    public void AnEmptyDriveReportsThatTheFileWasNotFound()
    {
        var c64 = Booted(null);

        Typist.Type(c64, "LOAD\"FIRST\",8\n");
        RunUntil(c64, () => OnScreen(c64, "?FILE NOT FOUND  ERROR"));
    }

    [Fact]
    public void ADriveSetToAnotherNumberAnswersToThatNumberOnly()
    {
        var roms = LocalRoms.RequireC64();
        var drive = LocalRoms.RequireDrive1541();
        drive.DeviceNumber = 9;
        drive.Disk = GcrDisk.FromD64(D64Image.Parse(
            new D64Builder().WithFile("CODE", [0x00, 0xC0, 0xA9, 0x02, 0x60]).Build()));
        var c64 = new Commodore64(roms) { Drive = drive };
        c64.Reset();
        RunUntil(c64, () => Screen.Row(c64.Memory, 5) == "READY.");
        c64.Run(2_000_000);

        Typist.Type(c64, "LOAD\"CODE\",8,1\n");
        RunUntil(c64, () => OnScreen(c64, "?DEVICE NOT PRESENT  ERROR"));

        Typist.Type(c64, "LOAD\"CODE\",9,1\n");
        RunUntil(c64, () => OnScreen(c64, "LOADING"));
        RunUntil(c64, () => c64.Memory.Ram[0xC002] == 0x60);
    }

    [Fact]
    public void WithoutADriveTheKernalFindsNoDevice()
    {
        var c64 = new Commodore64(LocalRoms.RequireC64());
        RunUntil(c64, () => Screen.Row(c64.Memory, 5) == "READY.");

        Typist.Type(c64, "LOAD\"CODE\",8,1\n");
        RunUntil(c64, () => OnScreen(c64, "?DEVICE NOT PRESENT  ERROR"));
    }

    [Fact]
    public void ASavedProgramCanBeLoadedBackFromTheDisk()
    {
        var c64 = Booted(new D64Builder().Named("WORK", "JN").Build(), writable: true);

        Typist.Type(c64, "10 PRINT\"SAVED AND LOADED\"\n");
        Typist.Type(c64, "SAVE\"HELLO\",8\n");
        RunUntil(c64, () => LastPromptRow(c64) > 9);
        Assert.True(OnScreen(c64, "SAVING HELLO"));
        Assert.True(c64.Drive!.Disk!.Changed);

        Typist.Type(c64, "NEW\n");
        Typist.Type(c64, "LOAD\"HELLO\",8\n");
        RunUntil(c64, () => OnScreen(c64, "LOADING"));
        RunUntil(c64, () => LastPromptRow(c64) > 16);
        Typist.Type(c64, "RUN\n");
        RunUntil(c64, () => Screen.AllRows(c64.Memory).Contains("SAVED AND LOADED"));

        // The disk itself agrees: one file, one block, and the block
        // holds the program.
        var disk = c64.Drive.Disk;
        var entry = disk.ReadSector(18, 1)!;
        Assert.Equal(0x82, entry[2]);
        Assert.Equal("HELLO"u8.ToArray(), entry[5..10]);
        Assert.Equal(1, entry[30]);
        var block = disk.ReadSector(entry[3], entry[4])!;
        Assert.Equal([0x01, 0x08], block[2..4]);
    }

    [Fact]
    public void AWriteProtectedDiskIsLeftAlone()
    {
        var c64 = Booted(new D64Builder().Named("WORK", "JN").Build());

        Typist.Type(c64, "10 PRINT\"HI\"\n");
        Typist.Type(c64, "SAVE\"HELLO\",8\n");
        RunUntil(c64, () => LastPromptRow(c64) > 9);
        c64.Run(3_000_000);

        Assert.False(c64.Drive!.Disk!.Changed);
        Assert.Equal(0x00, c64.Drive.Disk.ReadSector(18, 1)![2]);

        // The drive says why, to a program that asks.
        Typist.Type(c64, "NEW\n");
        Typist.Type(c64, "10 OPEN15,8,15:INPUT#15,A,B$:PRINTA;B$:CLOSE15\n");
        Typist.Type(c64, "RUN\n");
        RunUntil(c64, () => OnScreen(c64, " 26 WRITE PROTECT ON"));
    }

    [Fact]
    public void ABlankDiskCanBeFormattedAndThenUsed()
    {
        var c64 = Booted(GcrDisk.Blank());

        Typist.Type(c64, "OPEN15,8,15,\"N:FRESH,JN\":CLOSE15\n");

        // Formatting writes and checks all 35 tracks, which takes a real
        // drive about a minute and a half.
        var deadline = c64.Cycles + 200_000_000;
        c64.Run(5_000_000);
        while (c64.Drive!.MotorOn && c64.Cycles < deadline)
        {
            c64.Run(100_000);
        }

        Assert.False(c64.Drive.MotorOn, "The drive never finished formatting.");
        var disk = c64.Drive.Disk!;
        for (var track = 1; track <= 35; track++)
        {
            for (var sector = 0; sector < D64Image.SectorsOnTrack(track); sector++)
            {
                Assert.True(disk.ReadSector(track, sector) is not null, $"Track {track}, sector {sector} doesn't read.");
            }
        }

        Assert.Null(disk.ReadSector(36, 0));

        // Each track starts partway around from the one before. A disk
        // made from an image copies that, so the two should agree.
        var made = GcrDisk.FromD64(D64Image.Parse(disk.ToD64()));
        var first = TrackLayout.AngleOfSector(disk, 1, 0);
        for (var track = 2; track <= 35; track++)
        {
            var formatted = (TrackLayout.AngleOfSector(disk, track, 0) - first + 1) % 1;
            var off = Math.Abs(formatted - TrackLayout.AngleOfSector(made, track, 0));
            Assert.True(Math.Min(off, 1 - off) < 0.003, $"Track {track} is {off:F4} of a turn from where an image puts it.");
        }

        Typist.Type(c64, "LOAD\"$\",8\n");
        RunUntil(c64, () => LastPromptRow(c64) > 12);
        Typist.Type(c64, "LIST\n");
        RunUntil(c64, () => OnScreen(c64, "BLOCKS FREE."));
        var rows = Screen.AllRows(c64.Memory).ToList();
        Assert.Contains("664 BLOCKS FREE.", rows);
        Assert.Equal("FRESH"u8.ToArray(), disk.ReadSector(18, 0)![0x90..0x95]);
        Assert.Equal("JN"u8.ToArray(), disk.ReadSector(18, 0)![0xA2..0xA4]);
    }

    [Fact]
    public void AScratchedFileIsGoneFromTheDirectory()
    {
        var c64 = Booted(
            new D64Builder().WithFile("KEEP", [0x01, 0x08, 0, 0]).WithFile("TOSS", new byte[1000]).Build(),
            writable: true);

        Typist.Type(c64, "OPEN15,8,15,\"S:TOSS\":CLOSE15\n");
        RunUntil(c64, () => c64.Drive!.Disk!.Changed);
        c64.Run(5_000_000);

        Typist.Type(c64, "LOAD\"$\",8\n");
        RunUntil(c64, () => LastPromptRow(c64) > 12);
        Typist.Type(c64, "LIST\n");
        RunUntil(c64, () => OnScreen(c64, "BLOCKS FREE."));
        var rows = Screen.AllRows(c64.Memory).ToList();
        Assert.Contains(rows, row => row.Contains("\"KEEP\"", StringComparison.Ordinal));
        Assert.DoesNotContain(rows, row => row.Contains("\"TOSS\"", StringComparison.Ordinal));
        Assert.Contains("663 BLOCKS FREE.", rows);
    }

    private static bool OnScreen(Commodore64 c64, string text) =>
        Screen.AllRows(c64.Memory).Any(row => row.Contains(text, StringComparison.Ordinal));

    private static int LastPromptRow(Commodore64 c64) =>
        Screen.AllRows(c64.Memory).ToList().LastIndexOf("READY.");

    // A booted machine with a drive attached, the drive given time to
    // finish its own start-up checks, and the disk (if any) in it.
    private static Commodore64 Booted(byte[]? image, bool writable = false)
    {
        GcrDisk? disk = null;
        if (image is not null)
        {
            disk = GcrDisk.FromD64(D64Image.Parse(image));
            disk.WriteProtected = !writable;
        }

        return Booted(disk);
    }

    private static Commodore64 Booted(GcrDisk? disk)
    {
        var roms = LocalRoms.RequireC64();
        var drive = LocalRoms.RequireDrive1541();
        if (disk is not null)
        {
            drive.Disk = disk;
        }

        var c64 = new Commodore64(roms) { Drive = drive };
        RunUntil(c64, () => Screen.Row(c64.Memory, 5) == "READY.");
        c64.Run(2_000_000);
        return c64;
    }

    private static void RunUntil(Commodore64 c64, Func<bool> done)
    {
        var deadline = c64.Cycles + Budget;
        while (!done())
        {
            if (c64.Cycles >= deadline)
            {
                Assert.Fail(
                    string.Create(
                        System.Globalization.CultureInfo.InvariantCulture,
                        $"Gave up with the CPU at {c64.Cpu.PC:X4}, the drive's at {c64.Drive?.Cpu.PC:X4}, ")
                    + "and the head at half track " + c64.Drive?.HalfTrack + ". The screen showed:"
                    + Environment.NewLine
                    + string.Join(Environment.NewLine, Screen.AllRows(c64.Memory)));
            }

            c64.Run(1000);
        }
    }
}
