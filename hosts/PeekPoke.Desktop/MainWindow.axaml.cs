using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;

using PeekPoke.Chips;
using PeekPoke.Machines.C64;
using PeekPoke.Media;

namespace PeekPoke.Desktop;

/// <summary>
/// The window: the machine's picture, and the keyboard that goes with it.
/// </summary>
/// <remarks>
/// The machine in the library has no clock of its own. It runs when it's
/// told to, a frame at a time. This is what does the telling: every time
/// the screen is about to be redrawn, it works out how many of the C64's
/// frames should have gone by since the last time, and runs that many.
/// </remarks>
[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "A window gets closed, not disposed. The bitmap is let go of when it closes.")]
public partial class MainWindow : Window
{
    // A PAL C64 runs at 985,248 cycles a second and takes 19,656 of them
    // to draw a frame, which comes to a shade over fifty frames a second.
    private static readonly TimeSpan FrameTime = TimeSpan.FromSeconds(19_656 / 985_248.0);

    // If the window was held up for a while (dragged, or the computer
    // went to sleep), don't try to make up all the lost time at once.
    private const int MostFramesToCatchUp = 3;

    private readonly Commodore64? _c64;
    private readonly WriteableBitmap _bitmap = new(
        new PixelSize(VicII.FrameWidth, VicII.FrameHeight),
        new Vector(96, 96),
        PixelFormats.Bgra8888,
        AlphaFormat.Opaque);

    private readonly int[] _pixels = new int[VicII.FrameWidth * VicII.FrameHeight];
    private readonly HashSet<PhysicalKey> _held = [];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private TimeSpan _owed;
    private TimeSpan _lastTime;
    private bool _closed;

    /// <summary>Creates the window with nothing asked for on the command line.</summary>
    public MainWindow()
        : this(new Options(null, null))
    {
    }

    internal MainWindow(Options options)
    {
        InitializeComponent();

        if (RomFinder.Find(options.RomDirectory, out var problem) is not { } roms)
        {
            Notice.Text = problem;
            Notice.IsVisible = true;
            return;
        }

        _c64 = new Commodore64(roms);
        Picture.Source = _bitmap;
        Status.Text = "Nothing in the drive. Open a .prg or .d64, or drop one on the window.";

        Deactivated += OnDeactivated;
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DropEvent, OnDrop);

        if (options.FileToOpen is { } path)
        {
            Insert(path);
        }
    }

    /// <inheritdoc />
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        if (_c64 is not null)
        {
            _lastTime = _clock.Elapsed;
            RequestAnimationFrame(OnAnimationFrame);
        }
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        Picture.Source = null;
        _bitmap.Dispose();
        base.OnClosed(e);
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        // Leave Alt alone, so the menus can still be reached from the
        // keyboard.
        if (_c64 is null || e.KeyModifiers.HasFlag(KeyModifiers.Alt) || !HasAPartToPlay(e.PhysicalKey))
        {
            base.OnKeyDown(e);
            return;
        }

        _held.Add(e.PhysicalKey);
        UpdateInputs();
        e.Handled = true;
    }

    private static bool HasAPartToPlay(PhysicalKey key) =>
        KeyMap.For(key).Count != 0 || JoystickMap.For(key, arrowsToo: true) != JoystickSwitches.None;

    /// <inheritdoc />
    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (_held.Remove(e.PhysicalKey))
        {
            UpdateInputs();
            e.Handled = true;
            return;
        }

        base.OnKeyUp(e);
    }

    // A key that's let go while some other window has the focus is never
    // heard about, and would stay down forever.
    private void OnDeactivated(object? sender, EventArgs e)
    {
        _held.Clear();
        UpdateInputs();
    }

    private void OnJoystickChanged(object? sender, RoutedEventArgs e) => UpdateInputs();

    // Works the C64's keyboard and joysticks out afresh from everything
    // that's held down. Some PC keys hold down two C64 keys, and two PC
    // keys can share one, so letting go of a PC key can't simply let go
    // of its C64 keys.
    private void UpdateInputs()
    {
        if (_c64 is null)
        {
            return;
        }

        var arrowsSteer = ArrowKeysSteer.IsChecked && !JoystickUnplugged.IsChecked;
        var stick = JoystickSwitches.None;

        _c64.Keyboard.ReleaseAll();
        foreach (var held in _held)
        {
            var switches = JoystickMap.For(held, arrowsSteer);
            if (switches != JoystickSwitches.None)
            {
                // A key that's steering isn't also typing.
                stick |= switches;
                continue;
            }

            foreach (var key in KeyMap.For(held))
            {
                _c64.Keyboard.Press(key);
            }
        }

        _c64.Joystick1.Closed = JoystickInPort1.IsChecked ? stick : JoystickSwitches.None;
        _c64.Joystick2.Closed = JoystickInPort2.IsChecked ? stick : JoystickSwitches.None;
    }

    private void OnAnimationFrame(TimeSpan time)
    {
        if (_closed)
        {
            return;
        }

        var now = _clock.Elapsed;
        _owed += now - _lastTime;
        _lastTime = now;

        if (_owed > FrameTime * MostFramesToCatchUp)
        {
            _owed = FrameTime * MostFramesToCatchUp;
        }

        var drawn = false;
        while (_owed >= FrameTime)
        {
            _c64!.RunFrame();
            _owed -= FrameTime;
            drawn = true;
        }

        if (drawn)
        {
            ShowFrame();
        }

        RequestAnimationFrame(OnAnimationFrame);
    }

    private void ShowFrame()
    {
        VicIIPalette.ToArgb(_c64!.Vic.Frame, _pixels);

        using (var buffer = _bitmap.Lock())
        {
            for (var row = 0; row < VicII.FrameHeight; row++)
            {
                Marshal.Copy(
                    _pixels,
                    row * VicII.FrameWidth,
                    buffer.Address + (row * buffer.RowBytes),
                    VicII.FrameWidth);
            }
        }

        Picture.InvalidateVisual();
    }

    private async void OnOpenClicked(object? sender, RoutedEventArgs e)
    {
        if (_c64 is null)
        {
            return;
        }

        var picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open a program or a disk image",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("C64 programs and disks") { Patterns = ["*.prg", "*.d64"] },
                FilePickerFileTypes.All,
            ],
        });

        if (picked.Count == 1 && picked[0].TryGetLocalPath() is { } path)
        {
            Insert(path);
        }
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.TryGetFiles() is [var first, ..] && first.TryGetLocalPath() is { } path)
        {
            Insert(path);
        }
    }

    private void OnEjectClicked(object? sender, RoutedEventArgs e)
    {
        if (_c64 is null)
        {
            return;
        }

        _c64.FileSource = null;
        Title = "PeekPoke";
        Status.Text = "Nothing in the drive.";
    }

    private void OnResetClicked(object? sender, RoutedEventArgs e) => _c64?.Reset();

    private void OnExitClicked(object? sender, RoutedEventArgs e) => Close();

    // Puts a file in the drive. It isn't loaded: that's the C64's job,
    // and it's done the way it was on the real thing, by typing LOAD.
    private void Insert(string path)
    {
        var name = Path.GetFileName(path);

        try
        {
            var bytes = File.ReadAllBytes(path);
            _c64!.FileSource = Path.GetExtension(path).Equals(".d64", StringComparison.OrdinalIgnoreCase)
                ? D64Image.Parse(bytes)
                : new SingleFileSource(PrgFile.Parse(bytes));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Status.Text = $"Couldn't open {name}. {error.Message}";
            return;
        }

        Title = $"PeekPoke - {name}";
        Status.Text = $"{name} is in the drive. Type LOAD\"*\",8 and then RUN. The quote is Shift+2 and the asterisk is the ] key.";
    }
}
