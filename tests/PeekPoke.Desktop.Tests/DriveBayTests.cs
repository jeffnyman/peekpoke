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

    // A stream image with its header and track table and no tracks.
    private static byte[] BlankStreamImage()
    {
        var bytes = new byte[12 + (84 * 8)];
        "GCR-1541"u8.CopyTo(bytes);
        bytes[9] = 84;
        return bytes;
    }
}
