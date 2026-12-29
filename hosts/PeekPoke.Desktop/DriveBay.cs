using PeekPoke.Machines.C64;
using PeekPoke.Media;
using PeekPoke.Peripherals;

namespace PeekPoke.Desktop;

/// <summary>
/// What's in the disk drive, and which kind of drive it is.
/// </summary>
/// <remarks>
/// <para>
/// There are two ways to load. The quick one isn't a drive at all: the
/// machine catches the C64 asking for a file and hands it over at once.
/// The slow one is a whole 1541, which takes as long as the real thing
/// did but can run software that talks to the drive directly. This keeps
/// track of what was put in and sets the machine up for whichever of the
/// two is switched on.
/// </para>
/// <para>
/// The true drive needs the 1541's own ROM. Without it there's only the
/// quick way.
/// </para>
/// </remarks>
internal sealed class DriveBay
{
    private readonly Commodore64 _c64;
    private readonly Drive1541? _drive;
    private IFileSource? _files;
    private GcrDisk? _disk;
    private bool _trueDrive;

    public DriveBay(Commodore64 c64, Drive1541? drive)
    {
        _c64 = c64;
        _drive = drive;
    }

    /// <summary>Whether there's a true drive to switch to.</summary>
    public bool HasTrueDrive => _drive is not null;

    /// <summary>
    /// Whether the true drive is the one in use. Asking for it when
    /// there isn't one changes nothing.
    /// </summary>
    public bool TrueDrive
    {
        get => _trueDrive;
        set
        {
            _trueDrive = value && _drive is not null;
            Apply();
        }
    }

    /// <summary>
    /// Whether what's in the drive can only be read by the true drive,
    /// which is so for a <c>.g64</c>.
    /// </summary>
    public bool NeedsTrueDrive => _disk is not null && _files is null;

    /// <summary>
    /// Puts a file in the drive. A <c>.g64</c> switches the true drive
    /// on, since nothing else can read one.
    /// </summary>
    /// <param name="extension">The file's extension, with its dot.</param>
    /// <param name="bytes">The whole file.</param>
    /// <exception cref="ArgumentException">The file isn't what its extension says.</exception>
    /// <exception cref="NotSupportedException">It's a <c>.g64</c> and there's no true drive.</exception>
    public void Insert(string extension, ReadOnlySpan<byte> bytes)
    {
        if (extension.Equals(".g64", StringComparison.OrdinalIgnoreCase))
        {
            var disk = GcrDisk.FromG64(bytes);
            if (_drive is null)
            {
                throw new NotSupportedException(
                    "A .g64 only works in the true drive, and that needs the 1541's ROM beside the others.");
            }

            _disk = disk;
            _files = null;
            _trueDrive = true;
        }
        else if (extension.Equals(".d64", StringComparison.OrdinalIgnoreCase))
        {
            var image = D64Image.Parse(bytes);
            _disk = GcrDisk.FromD64(image);
            _files = image;
        }
        else
        {
            _files = new SingleFileSource(PrgFile.Parse(bytes));
            _disk = null;
        }

        Apply();
    }

    /// <summary>Takes out whatever is in the drive.</summary>
    public void Eject()
    {
        _files = null;
        _disk = null;
        Apply();
    }

    private void Apply()
    {
        if (!_trueDrive || _drive is null)
        {
            _c64.Drive = null;
            _c64.FileSource = _files;
            return;
        }

        // The drive stood still while it was unplugged, so it starts
        // over, the way one does when it's switched on.
        if (!ReferenceEquals(_c64.Drive, _drive))
        {
            _drive.Reset();
            _c64.Drive = _drive;
        }

        if (!ReferenceEquals(_drive.Disk, _disk))
        {
            _drive.Disk = _disk;
        }

        // A lone program isn't a disk, so the true drive has nothing to
        // read it from. It still loads the quick way.
        _c64.FileSource = _disk is null ? _files : null;
    }
}
