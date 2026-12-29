using PeekPoke.Machines.C64;
using PeekPoke.Media;
using PeekPoke.Peripherals;

namespace PeekPoke.Desktop.Tests;

public sealed class DriveBayTests
{
    private static readonly byte[] Program = [0x01, 0x08, 0x00, 0x00];
    private static readonly byte[] BlankDisk = new byte[174_848];

    private readonly Commodore64 _c64 = new(new C64RomSet(new byte[0x2000], new byte[0x2000], new byte[0x1000]));
    private readonly Drive1541 _drive = new(new byte[Drive1541.RomSize]);

    [Fact]
    public void StartsWithQuickLoadingAndNothingInTheDrive()
    {
        var bay = new DriveBay(_c64, _drive);

        Assert.False(bay.TrueDrive);
        Assert.True(bay.HasTrueDrive);
        Assert.Null(_c64.Drive);
        Assert.Null(_c64.FileSource);
    }

    [Fact]
    public void ADiskLoadsTheQuickWayUntilTheTrueDriveIsSwitchedOn()
    {
        var bay = new DriveBay(_c64, _drive);

        bay.Insert(".d64", BlankDisk);

        Assert.IsType<D64Image>(_c64.FileSource);
        Assert.Null(_c64.Drive);
    }

    [Fact]
    public void SwitchingTheTrueDriveOnPlugsItInWithTheDiskAndStopsTheQuickWay()
    {
        var bay = new DriveBay(_c64, _drive);
        bay.Insert(".D64", BlankDisk);

        bay.TrueDrive = true;

        Assert.Same(_drive, _c64.Drive);
        Assert.NotNull(_drive.Disk);
        Assert.Null(_c64.FileSource);
    }

    [Fact]
    public void ADiskPutInWhileTheTrueDriveIsOnGoesIntoIt()
    {
        var bay = new DriveBay(_c64, _drive) { TrueDrive = true };
        Assert.Null(_drive.Disk);

        bay.Insert(".d64", BlankDisk);

        Assert.NotNull(_drive.Disk);
        Assert.Null(_c64.FileSource);
    }

    [Fact]
    public void SwitchingBackToQuickLoadingUnplugsTheDrive()
    {
        var bay = new DriveBay(_c64, _drive) { TrueDrive = true };
        bay.Insert(".d64", BlankDisk);

        bay.TrueDrive = false;

        Assert.Null(_c64.Drive);
        Assert.IsType<D64Image>(_c64.FileSource);
    }

    [Fact]
    public void ALoneProgramStillLoadsTheQuickWayWithTheTrueDriveOn()
    {
        var bay = new DriveBay(_c64, _drive) { TrueDrive = true };
        bay.Insert(".d64", BlankDisk);

        bay.Insert(".prg", Program);

        Assert.Same(_drive, _c64.Drive);
        Assert.Null(_drive.Disk);
        Assert.IsType<SingleFileSource>(_c64.FileSource);
    }

    [Fact]
    public void AStreamImageSwitchesTheTrueDriveOnByItself()
    {
        var bay = new DriveBay(_c64, _drive);

        bay.Insert(".g64", BlankStreamImage());

        Assert.True(bay.TrueDrive);
        Assert.True(bay.NeedsTrueDrive);
        Assert.Same(_drive, _c64.Drive);
        Assert.NotNull(_drive.Disk);
        Assert.Null(_c64.FileSource);
    }

    [Fact]
    public void AStreamImageHasNoQuickWay()
    {
        var bay = new DriveBay(_c64, _drive);
        bay.Insert(".g64", BlankStreamImage());

        bay.TrueDrive = false;

        Assert.Null(_c64.Drive);
        Assert.Null(_c64.FileSource);
        Assert.True(bay.NeedsTrueDrive);
    }

    [Fact]
    public void WithoutTheDriveRomThereIsOnlyTheQuickWay()
    {
        var bay = new DriveBay(_c64, null);
        bay.Insert(".d64", BlankDisk);

        bay.TrueDrive = true;

        Assert.False(bay.HasTrueDrive);
        Assert.False(bay.TrueDrive);
        Assert.Null(_c64.Drive);
        Assert.IsType<D64Image>(_c64.FileSource);
    }

    [Fact]
    public void WithoutTheDriveRomAStreamImageIsTurnedAwayAndWhatWasThereStays()
    {
        var bay = new DriveBay(_c64, null);
        bay.Insert(".d64", BlankDisk);

        Assert.Throws<NotSupportedException>(() => bay.Insert(".g64", BlankStreamImage()));

        Assert.IsType<D64Image>(_c64.FileSource);
        Assert.False(bay.NeedsTrueDrive);
    }

    [Fact]
    public void AFileThatIsNotWhatItsNameSaysIsTurnedAwayAndWhatWasThereStays()
    {
        var bay = new DriveBay(_c64, _drive) { TrueDrive = true };
        bay.Insert(".d64", BlankDisk);
        var disk = _drive.Disk;

        Assert.Throws<ArgumentException>(() => bay.Insert(".d64", Program));
        Assert.Throws<ArgumentException>(() => bay.Insert(".g64", Program));

        Assert.Same(disk, _drive.Disk);
    }

    [Fact]
    public void EjectingEmptiesBothKindsOfDrive()
    {
        var bay = new DriveBay(_c64, _drive) { TrueDrive = true };
        bay.Insert(".d64", BlankDisk);

        bay.Eject();
        Assert.Null(_drive.Disk);
        Assert.Null(_c64.FileSource);

        bay.TrueDrive = false;
        Assert.Null(_c64.FileSource);
    }

    [Fact]
    public void TheTrueDriveStartsOverEachTimeItIsPluggedIn()
    {
        var bay = new DriveBay(_c64, _drive) { TrueDrive = true };
        _drive.Via1.Write(0x1802, 0x1A);

        bay.TrueDrive = false;
        bay.TrueDrive = true;

        Assert.Equal(0x00, _drive.Via1.Read(0x1802));
    }

    [Fact]
    public void PuttingInANewDiskDoesNotRestartTheDrive()
    {
        var bay = new DriveBay(_c64, _drive) { TrueDrive = true };
        _drive.Via1.Write(0x1802, 0x1A);

        bay.Insert(".d64", BlankDisk);

        Assert.Equal(0x1A, _drive.Via1.Read(0x1802));
    }

    [Fact]
    public void ATapeArchiveLoadsTheQuickWayAndIsNotADisk()
    {
        var bay = new DriveBay(_c64, _drive) { TrueDrive = true };
        bay.Insert(".d64", BlankDisk);

        bay.Insert(".T64", TapeArchive());

        Assert.IsType<T64Image>(_c64.FileSource);
        Assert.False(bay.HasDisk);
        Assert.Null(_drive.Disk);
        Assert.Throws<ArgumentException>(() => bay.Insert(".t64", Program));
    }

    [Fact]
    public void DisksCanBeWrittenToUnlessTheyAreProtected()
    {
        var bay = new DriveBay(_c64, _drive);
        bay.Insert(".d64", BlankDisk);
        Assert.False(bay.WriteProtected);
        Assert.False(bay.Disk!.WriteProtected);

        bay.WriteProtected = true;
        Assert.True(bay.Disk.WriteProtected);

        // The setting outlives the disk it was made on.
        bay.Insert(".g64", BlankStreamImage());
        Assert.True(bay.Disk.WriteProtected);
        bay.InsertBlank();
        Assert.True(bay.Disk.WriteProtected);

        bay.WriteProtected = false;
        Assert.False(bay.Disk.WriteProtected);
    }

    [Fact]
    public void ABlankDiskGoesIntoTheTrueDriveAndSwitchesItOn()
    {
        var bay = new DriveBay(_c64, _drive);
        bay.Insert(".d64", BlankDisk);

        bay.InsertBlank();

        Assert.True(bay.TrueDrive);
        Assert.True(bay.HasDisk);
        Assert.True(bay.NeedsTrueDrive);
        Assert.Same(bay.Disk, _drive.Disk);
        Assert.Equal(0, _drive.Disk!.Track(34).Length);
        Assert.Null(_c64.FileSource);
        Assert.Equal(".d64", bay.DiskExtension);
    }

    [Fact]
    public void WithoutTheDriveRomThereIsNoBlankDiskAndWhatWasThereStays()
    {
        var bay = new DriveBay(_c64, null);
        bay.Insert(".d64", BlankDisk);

        Assert.Throws<NotSupportedException>(bay.InsertBlank);

        Assert.IsType<D64Image>(_c64.FileSource);
    }

    [Fact]
    public void ADiskHasChangesFromWhenTheDriveWritesUntilItIsSaved()
    {
        var bay = new DriveBay(_c64, _drive) { TrueDrive = true };
        bay.Insert(".d64", BlankDisk);
        Assert.False(bay.HasChanges);

        Scribble();
        Assert.True(bay.HasChanges);

        bay.MarkSaved();
        Assert.False(bay.HasChanges);
    }

    [Fact]
    public void NothingInTheDriveOrALoneProgramHasNoChangesAndNothingToSave()
    {
        var bay = new DriveBay(_c64, _drive);
        Assert.False(bay.HasDisk);
        Assert.False(bay.HasChanges);
        Assert.Throws<InvalidOperationException>(() => bay.DiskBytes(".d64"));

        bay.Insert(".prg", Program);
        Assert.False(bay.HasDisk);
        Assert.Throws<InvalidOperationException>(() => bay.DiskBytes(".d64"));
        bay.MarkSaved();
    }

    [Fact]
    public void ADiskIsSavedInTheFormatItsNewNameAsksFor()
    {
        var bay = new DriveBay(_c64, _drive);
        bay.Insert(".d64", MarkedDisk());

        Assert.Equal(MarkedDisk(), bay.DiskBytes(".d64"));
        Assert.Equal(MarkedDisk(), bay.DiskBytes(".D64"));
        Assert.Equal("GCR-1541"u8.ToArray(), bay.DiskBytes(".G64")[..8]);
        Assert.Equal(".d64", bay.DiskExtension);

        bay.Insert(".g64", bay.DiskBytes(".g64"));
        Assert.Equal(".g64", bay.DiskExtension);
        Assert.Equal(MarkedDisk(), bay.DiskBytes(".d64"));
    }

    [Fact]
    public void WhatTheDriveWroteShowsUpTheQuickWayToo()
    {
        var bay = new DriveBay(_c64, _drive) { TrueDrive = true };
        bay.Insert(".d64", MarkedDisk());
        Scribble();

        bay.TrueDrive = false;

        // Track 18 is gone, so its first sector reads as nothing, where
        // the file the disk came from had it full of $AA.
        var files = Assert.IsType<D64Image>(_c64.FileSource);
        Assert.Equal(new byte[256], files.ReadSector(18, 0).ToArray());
        Assert.Equal(0xAA, files.ReadSector(17, 0)[0]);

    }

    [Fact]
    public void WhatTheDriveWroteStillShowsUpTheQuickWayAfterTheDiskIsSaved()
    {
        var bay = new DriveBay(_c64, _drive) { TrueDrive = true };
        bay.Insert(".d64", MarkedDisk());
        Scribble();
        bay.MarkSaved();

        bay.TrueDrive = false;

        Assert.Equal(new byte[256], Assert.IsType<D64Image>(_c64.FileSource).ReadSector(18, 0).ToArray());
    }

    [Fact]
    public void ADiskTheDriveNeverWroteToIsReadTheQuickWayFromTheFileItCameFrom()
    {
        var bay = new DriveBay(_c64, _drive);
        bay.Insert(".d64", BlankDisk);
        var files = _c64.FileSource;

        bay.TrueDrive = true;
        bay.TrueDrive = false;

        Assert.Same(files, _c64.FileSource);
    }

    [Fact]
    public void ANewDiskStartsWithNoChangesWhateverTheLastOneHad()
    {
        var bay = new DriveBay(_c64, _drive) { TrueDrive = true };
        bay.Insert(".d64", MarkedDisk());
        Scribble();
        bay.MarkSaved();
        Scribble();

        bay.Insert(".d64", BlankDisk);
        Assert.False(bay.HasChanges);

        bay.TrueDrive = false;
        var files = Assert.IsType<D64Image>(_c64.FileSource);
        Assert.Equal(new byte[256], files.ReadSector(17, 0).ToArray());
        bay.TrueDrive = true;
        bay.TrueDrive = false;
        Assert.Same(files, _c64.FileSource);
    }

    // Has the drive write garbage over track 18, by working its pins the
    // way a drive program would: motor on, head set to write, and a
    // byte waiting on the port.
    private void Scribble()
    {
        _drive.Run(500_000);
        _drive.Via2.Write(0x1C02, 0x6F);
        _drive.Via2.Write(0x1C03, 0xFF);
        _drive.Via2.Write(0x1C01, 0x55);
        _drive.Via2.Write(0x1C0C, 0xCE);
        _drive.Via2.Write(0x1C00, 0x46);
        _drive.Run(250_000);
        _drive.Via2.Write(0x1C0C, 0xEE);
        _drive.Via2.Write(0x1C00, 0x42);
    }

    // A disk with every byte of every sector set, so a sector that's
    // gone missing shows.
    private static byte[] MarkedDisk()
    {
        var bytes = new byte[174_848];
        Array.Fill(bytes, (byte)0xAA);
        return bytes;
    }

    // A tape archive with one slot in its directory and nothing in it.
    private static byte[] TapeArchive()
    {
        var bytes = new byte[64 + 32];
        "C64 tape image file"u8.CopyTo(bytes);
        bytes[0x22] = 1;
        return bytes;
    }

    // A stream image with its header and track table and no tracks.
    private static byte[] BlankStreamImage()
    {
        var bytes = new byte[12 + (84 * 8)];
        "GCR-1541"u8.CopyTo(bytes);
        bytes[9] = 84;
        return bytes;
    }
}
