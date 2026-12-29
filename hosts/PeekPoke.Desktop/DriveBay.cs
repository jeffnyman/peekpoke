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
/// <para>
/// The true drive can also write to the disk. What it writes stays in
/// memory: the file the disk came from is never touched. Whoever owns
/// this asks for the disk's bytes and decides where they go.
/// </para>
/// </remarks>
internal sealed class DriveBay
{
    private readonly Commodore64 _c64;
    private readonly Drive1541? _drive;
    private IFileSource? _files;
    private GcrDisk? _disk;
    private bool _stream;
    private bool _written;
    private bool _trueDrive;
    private bool _writeProtected;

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
    /// which is so for a <c>.g64</c> and for a blank disk that hasn't
    /// been written to yet.
    /// </summary>
    public bool NeedsTrueDrive => _disk is not null && _files is null;

    /// <summary>Whether there's a disk in the drive, as opposed to a lone program or nothing.</summary>
    public bool HasDisk => _disk is not null;

    /// <summary>The disk in the drive, if there is one.</summary>
    public GcrDisk? Disk => _disk;

    /// <summary>
    /// Whether disks have a sticker over the notch, which stops the true
    /// drive writing to them. Off to begin with, since nothing written
    /// reaches a file unless it's saved on purpose.
    /// </summary>
    public bool WriteProtected
    {
        get => _writeProtected;
        set
        {
            _writeProtected = value;
            _disk?.WriteProtected = value;
        }
    }

    /// <summary>Whether the drive has written to the disk since it was put in or last saved.</summary>
    public bool HasChanges => _disk is { Changed: true };

    /// <summary>The extension a saved copy of the disk should have, with its dot.</summary>
    public string DiskExtension => _stream ? ".g64" : ".d64";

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
            _stream = true;
            _trueDrive = true;
        }
        else if (extension.Equals(".d64", StringComparison.OrdinalIgnoreCase))
        {
            var image = D64Image.Parse(bytes);
            _disk = GcrDisk.FromD64(image);
            _files = image;
            _stream = false;
        }
        else if (extension.Equals(".t64", StringComparison.OrdinalIgnoreCase))
        {
            _files = T64Image.Parse(bytes);
            _disk = null;
        }
        else
        {
            _files = new SingleFileSource(PrgFile.Parse(bytes));
            _disk = null;
        }

        _written = false;
        _disk?.WriteProtected = _writeProtected;
        Apply();
    }

    /// <summary>
    /// Puts a blank disk in the drive, one that hasn't even been
    /// formatted, and switches the true drive on, since formatting is
    /// the drive's job.
    /// </summary>
    /// <exception cref="NotSupportedException">There's no true drive.</exception>
    public void InsertBlank()
    {
        if (_drive is null)
        {
            throw new NotSupportedException(
                "A blank disk needs the true drive to format it, and that needs the 1541's ROM beside the others.");
        }

        _disk = GcrDisk.Blank();
        _disk.WriteProtected = _writeProtected;
        _files = null;
        _stream = false;
        _written = false;
        _trueDrive = true;
        Apply();
    }

    /// <summary>
    /// The disk as the bytes of a file, in the format its extension
    /// names: a <c>.g64</c> keeps the raw tracks and anything else gets
    /// a <c>.d64</c>.
    /// </summary>
    /// <param name="extension">The extension of the file being saved, with its dot.</param>
    /// <returns>The file's bytes.</returns>
    /// <exception cref="InvalidOperationException">There's no disk in the drive.</exception>
    public byte[] DiskBytes(string extension)
    {
        if (_disk is null)
        {
            throw new InvalidOperationException("There's no disk in the drive to save.");
        }

        return extension.Equals(".g64", StringComparison.OrdinalIgnoreCase) ? _disk.ToG64() : _disk.ToD64();
    }

    /// <summary>Notes that the disk has been saved, so there are no changes left to lose.</summary>
    public void MarkSaved()
    {
        if (_disk is { Changed: true })
        {
            _written = true;
            _disk.Changed = false;
        }
    }

    /// <summary>Takes out whatever is in the drive.</summary>
    public void Eject()
    {
        _files = null;
        _disk = null;
        _written = false;
        Apply();
    }

    private void Apply()
    {
        if (!_trueDrive || _drive is null)
        {
            // The quick way reads sectors, not the disk itself, so if the
            // drive has written anything the sectors are read off again.
            // A .g64 has no quick way at all.
            if (_disk is not null && !_stream && (_written || _disk.Changed))
            {
                _written = _written || _disk.Changed;
                _files = D64Image.Parse(_disk.ToD64());
            }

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
