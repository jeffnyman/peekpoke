using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;

using PeekPoke.Chips;
using PeekPoke.Machines.C64;
using PeekPoke.Media;
using PeekPoke.Peripherals;

namespace PeekPoke.Desktop;

/// <summary>
/// The window: the machine's picture, its sound, and the keyboard that
/// goes with them.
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
    Justification = "A window gets closed, not disposed. The bitmap and the sound are let go of when it closes.")]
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
    private readonly HeldKeys _keys = new();
    private readonly OneShotKeys _hotkeys = new();
    private readonly DriveBay? _bay;
    private readonly TapeDeck? _tape;
    private string? _tapeShows;
    private bool _tapeMoves;
    private bool _tapeUnasked;
    private bool _tapeChangesShown;
    private string? _tapeName;
    private int _lightShows = -1;
    private string? _diskName;
    private bool _changesShown;
    private string? _cartridgeName;
    private bool _cartridgeChangesShown;
    private readonly SdlAudioOutput? _speakers;
    private readonly Sound? _sound;
    private readonly SdlControllers? _controllers;
    private IReadOnlyList<string> _controllerNames = [];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private TimeSpan _owed;
    private TimeSpan _lastTime;
    private bool _closed;
    private bool _asking;
    private bool _sureToClose;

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
        _bay = new DriveBay(_c64, RomFinder.FindDrive(options.RomDirectory));
        _tape = new TapeDeck(_c64.Datasette);
        ShowTape();
        DriveTrue.IsEnabled = _bay.HasTrueDrive;
        DiskProtected.IsEnabled = _bay.HasTrueDrive;
        DiskSaveAs.IsEnabled = _bay.HasTrueDrive;
        DiskNew.IsEnabled = _bay.HasTrueDrive;
        Picture.Source = _bitmap;
        Status.Text = "Nothing in the drive. Open a .prg, a .d64, a .tap, or a .crt cartridge, or drop one on the window.";

        _speakers = SdlAudioOutput.TryOpen(_c64.Sid.SampleRate, out var noSound);
        _sound = new Sound(_speakers);
        if (noSound is not null)
        {
            Mute.IsEnabled = false;
            Status.Text = $"No sound: {noSound}";
        }

        _controllers = SdlControllers.TryOpen(out _);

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
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        // Closing the window loses whatever is only in memory, so it
        // waits for an answer first. The window can't wait and close
        // in one go, so it refuses this time and closes itself if the
        // answer is yes.
        if (!_sureToClose && _c64 is not null && HasUnsaved(disk: true, tape: true, cartridge: true))
        {
            e.Cancel = true;
            _ = AskThenCloseAsync();
        }

        base.OnClosing(e);
    }

    private async Task AskThenCloseAsync()
    {
        if (await OkToLoseAsync(disk: true, tape: true, cartridge: true))
        {
            _sureToClose = true;
            Close();
        }
    }

    private bool HasUnsaved(bool disk, bool tape, bool cartridge) => QuestionFor(disk, tape, cartridge) is not null;

    // The question for whichever of the three are both about to go and
    // have something on them that was never saved.
    private string? QuestionFor(bool disk, bool tape, bool cartridge) => UnsavedWork.Question(
        disk && _bay!.HasChanges,
        tape && (_tape!.HasChanges || _tape.Recording),
        cartridge && _c64!.Cartridge is { Changed: true });

    // Asks before a disk, tape or cartridge with unsaved work on it
    // goes. With nothing to lose it doesn't ask at all.
    private async Task<bool> OkToLoseAsync(bool disk, bool tape, bool cartridge = false)
    {
        var question = QuestionFor(disk, tape, cartridge);
        if (question is null)
        {
            return true;
        }

        // One question at a time, whatever gets clicked meanwhile.
        if (_asking)
        {
            return false;
        }

        _asking = true;
        try
        {
            return await new ConfirmDialog(question, "Lose it and carry on", "Go back").ShowDialog<bool>(this);
        }
        finally
        {
            _asking = false;
        }
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        Picture.Source = null;
        _bitmap.Dispose();
        _speakers?.Dispose();
        _controllers?.Dispose();
        base.OnClosed(e);
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        // F12 isn't a key a C64 has, so it's free to be the quick way
        // to move the joystick to the other port. Nor is F11, so that
        // one is the PLAY button, since the KERNAL stops and waits for
        // it in the middle of a LOAD. Both flip something, so a key
        // held down long enough to repeat must only count once.
        if (_c64 is not null && e.PhysicalKey is (PhysicalKey.F11 or PhysicalKey.F12) && e.KeyModifiers == KeyModifiers.None)
        {
            if (_hotkeys.Press(e.PhysicalKey))
            {
                if (e.PhysicalKey == PhysicalKey.F12)
                {
                    SwapJoystickPort();
                }
                else
                {
                    PressPlayOrStop();
                }
            }

            e.Handled = true;
            return;
        }

        // Leave Alt alone, so the menus can still be reached from the
        // keyboard.
        if (_c64 is null || e.KeyModifiers.HasFlag(KeyModifiers.Alt) || !_keys.Press(e.PhysicalKey, e.KeySymbol))
        {
            base.OnKeyDown(e);
            return;
        }

        UpdateInputs();
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnKeyUp(KeyEventArgs e)
    {
        _hotkeys.Release(e.PhysicalKey);

        if (_keys.Release(e.PhysicalKey))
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
        _keys.ReleaseAll();
        _hotkeys.ReleaseAll();
        UpdateInputs();
    }

    private void OnKeyboardChanged(object? sender, RoutedEventArgs e)
    {
        // Keys already down keep the meaning they went down with, so
        // start clean.
        _keys.Symbolic = ReferenceEquals(sender, KeyboardByCharacter);
        KeyboardByCharacter.IsChecked = _keys.Symbolic;
        KeyboardByPosition.IsChecked = !_keys.Symbolic;
        _keys.ReleaseAll();
        UpdateInputs();
    }

    private void OnJoystickPortChanged(object? sender, RoutedEventArgs e)
    {
        _keys.JoystickPort = ReferenceEquals(sender, JoystickInPort1) ? 1 : ReferenceEquals(sender, JoystickInPort2) ? 2 : 0;
        ShowJoystickPort();
    }

    private void OnSwapPortsClicked(object? sender, RoutedEventArgs e) => SwapJoystickPort();

    private void SwapJoystickPort()
    {
        _keys.SwapJoystickPort();
        ShowJoystickPort();
        Status.Text = _keys.JoystickPort == 0
            ? "The joystick is unplugged. Plug it into a port from the Joystick menu."
            : $"The joystick is now in port {_keys.JoystickPort}.";
    }

    private void ShowJoystickPort()
    {
        JoystickInPort1.IsChecked = _keys.JoystickPort == 1;
        JoystickInPort2.IsChecked = _keys.JoystickPort == 2;
        JoystickUnplugged.IsChecked = _keys.JoystickPort == 0;
        UpdateInputs();
    }

    private void OnArrowKeysSteerChanged(object? sender, RoutedEventArgs e)
    {
        _keys.ArrowKeysSteer = !_keys.ArrowKeysSteer;
        ArrowKeysSteer.IsChecked = _keys.ArrowKeysSteer;
        UpdateInputs();
    }

    private void OnDriveChanged(object? sender, RoutedEventArgs e)
    {
        if (_bay is null)
        {
            return;
        }

        _bay.TrueDrive = ReferenceEquals(sender, DriveTrue);
        ShowDrive();
        Status.Text = _bay.TrueDrive
            ? "The true 1541 is on. Loading takes as long as it really did. Give the drive a couple of seconds to start."
            : _bay.NeedsTrueDrive
                ? "Quick loading is on, but the disk in the drive is a .g64, which only the true 1541 can read."
                : "Quick loading is on. Files load at once.";
    }

    private void ShowDrive()
    {
        DriveQuick.IsChecked = !_bay!.TrueDrive;
        DriveTrue.IsChecked = _bay.TrueDrive;
        DriveLight.IsVisible = _bay.TrueDrive;
        _lightShows = -1;
    }

    private void OnWriteProtectChanged(object? sender, RoutedEventArgs e)
    {
        if (_bay is null)
        {
            return;
        }

        _bay.WriteProtected = !_bay.WriteProtected;
        DiskProtected.IsChecked = _bay.WriteProtected;
        Status.Text = _bay.WriteProtected
            ? "Disks are write-protected. The true 1541 will refuse to save to them."
            : "Disks can be written to. Nothing reaches a file until you pick Save disk as from the Drive menu.";
    }

    private async void OnNewDiskClicked(object? sender, RoutedEventArgs e)
    {
        if (_bay is null || !await OkToLoseAsync(disk: true, tape: false))
        {
            return;
        }

        try
        {
            _bay.InsertBlank();
        }
        catch (NotSupportedException error)
        {
            Status.Text = error.Message;
            return;
        }

        _diskName = "new disk";
        _changesShown = false;
        ShowDrive();
        Title = "PeekPoke - new disk";
        Status.Text = "A blank disk is in the drive. Format it with OPEN15,8,15,\"N:NAME,ID\":CLOSE15, which takes a minute and a half.";
    }

    private async void OnSaveDiskClicked(object? sender, RoutedEventArgs e)
    {
        if (_bay is null || !_bay.HasDisk)
        {
            Status.Text = "There's no disk in the drive to save.";
            return;
        }

        var extension = _bay.DiskExtension;
        var picked = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save the disk in the drive",
            SuggestedFileName = Path.ChangeExtension(_diskName ?? "disk", extension),
            DefaultExtension = extension.TrimStart('.'),
            ShowOverwritePrompt = true,
            FileTypeChoices =
            [
                new FilePickerFileType("Disk image") { Patterns = ["*" + extension] },
                new FilePickerFileType("Raw disk image") { Patterns = ["*.g64"] },
            ],
        });

        if (picked?.TryGetLocalPath() is not { } path)
        {
            return;
        }

        var name = Path.GetFileName(path);
        try
        {
            File.WriteAllBytes(path, _bay.DiskBytes(Path.GetExtension(path)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Status.Text = $"Couldn't save {name}. {error.Message}";
            return;
        }

        _bay.MarkSaved();
        _diskName = name;
        _changesShown = false;
        Title = $"PeekPoke - {name}";
        Status.Text = $"Saved the disk as {name}.";
    }

    // Says so, once, when the drive first writes to the disk, since
    // what it wrote is only in memory until it's saved.
    private void ShowDiskChanges()
    {
        if (_bay!.HasChanges == _changesShown)
        {
            return;
        }

        _changesShown = _bay.HasChanges;
        if (_changesShown)
        {
            Title = $"PeekPoke - {_diskName ?? "disk"} (changed)";
            Status.Text = "The drive wrote to the disk. To keep the changes, pick Save disk as from the Drive menu.";
        }
    }

    // The same for a cartridge a program has written to, which so far
    // means an EasyFlash with a new high score in it.
    private void ShowCartridgeChanges()
    {
        var cartridge = _c64!.Cartridge;
        CartridgeSaveAs.IsEnabled = cartridge is not null;
        CartridgeUnplug.IsEnabled = cartridge is not null;

        var changed = cartridge is { Changed: true };
        if (changed == _cartridgeChangesShown)
        {
            return;
        }

        _cartridgeChangesShown = changed;
        if (changed)
        {
            Title = $"PeekPoke - {_cartridgeName ?? "cartridge"} (changed)";
            Status.Text = "The program wrote to the cartridge. To keep what it wrote, pick Save cartridge as from the Machine menu.";
        }
    }

    private async void OnSaveCartridgeClicked(object? sender, RoutedEventArgs e)
    {
        if (_c64?.Cartridge is not { } cartridge)
        {
            Status.Text = "There's no cartridge plugged in to save.";
            return;
        }

        if (cartridge.ToCrt() is not { } image)
        {
            Status.Text = "This cartridge is plain ROM, so nothing can have changed in it. The file it came from is still the whole of it.";
            return;
        }

        var picked = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save the cartridge that's plugged in",
            SuggestedFileName = Path.ChangeExtension(_cartridgeName ?? "cartridge", ".crt"),
            DefaultExtension = "crt",
            ShowOverwritePrompt = true,
            FileTypeChoices = [new FilePickerFileType("Cartridge image") { Patterns = ["*.crt"] }],
        });

        if (picked?.TryGetLocalPath() is not { } path)
        {
            return;
        }

        // The program has been running while the file dialog was up,
        // so the image to save is the cartridge as it is now, and only
        // if it's still the same cartridge.
        var name = Path.GetFileName(path);
        if (!ReferenceEquals(_c64.Cartridge, cartridge) || cartridge.ToCrt() is not { } latest)
        {
            Status.Text = $"Didn't save {name}: that cartridge isn't plugged in any more.";
            return;
        }

        try
        {
            File.WriteAllBytes(path, latest.ToBytes());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Status.Text = $"Couldn't save {name}. {error.Message}";
            return;
        }

        cartridge.Changed = false;
        _cartridgeName = name;
        _cartridgeChangesShown = false;
        Title = $"PeekPoke - {name}";
        Status.Text = $"Saved the cartridge as {name}.";
    }

    // The light on the front of the drive and the track the head is
    // over, which is all a 1541 ever tells anyone about what it's up to.
    private void ShowDriveLight()
    {
        if (_c64!.Drive is not { } drive)
        {
            return;
        }

        var shows = (drive.HalfTrack << 1) | (drive.LedOn ? 1 : 0);
        if (shows == _lightShows)
        {
            return;
        }

        _lightShows = shows;
        DriveLight.Text = $"● track {(drive.HalfTrack / 2) + 1}";
        DriveLight.Foreground = drive.LedOn ? Brushes.Red : Brushes.Gray;
    }

    private void OnTapePlayClicked(object? sender, RoutedEventArgs e) => PressPlayOrStop();

    private void PressPlayOrStop()
    {
        if (_tape is null)
        {
            return;
        }

        // PLAY only loads something if the C64 is in the middle of a
        // LOAD. Otherwise the tape runs past with nothing reading it,
        // which looks like it's working and isn't.
        var asked = TapeDeck.AskedForPlay(_c64!.Memory.Ram);
        _tape.PlayOrStop();
        _tapeUnasked = _tape.Playing && !asked;
        ShowTape();
        Status.Text = !_tape.HasTape
            ? "There's no tape in the deck. Open a .tap first."
            : !_tape.Playing
                ? StoppedText()
                : _tapeUnasked
                    ? "PLAY is down, but the C64 isn't loading, so the tape is running past unread. Press F11 to stop, rewind from the Tape menu, type LOAD, and press F11 when it asks."
                    : "PLAY is down. The tape moves whenever the C64 runs the motor, which it does during a LOAD.";
    }

    // What's recorded only reaches the tape when RECORD comes up, so
    // stopping is the moment to say it needs saving.
    private string StoppedText() => _tape!.HasChanges
        ? "The tape is stopped. There's a recording on it that isn't saved yet: pick Save tape as from the Tape menu."
        : "The tape is stopped.";

    private void OnTapeRecordClicked(object? sender, RoutedEventArgs e)
    {
        if (_tape is null)
        {
            return;
        }

        if (_tape.Recording)
        {
            _tape.Stop();
            _tapeUnasked = false;
            ShowTape();
            Status.Text = StoppedText();
            return;
        }

        // The same goes for RECORD as for PLAY: outside of a SAVE the
        // tape just runs, and here it's being wiped as it goes.
        var asked = TapeDeck.AskedForRecord(_c64!.Memory.Ram);
        _tape.Record();
        _tapeUnasked = _tape.Recording && !asked;
        ShowTape();
        Status.Text = !_tape.Recording
            ? "There's no tape in the deck. Pick New blank tape from the Tape menu first."
            : _tapeUnasked
                ? "RECORD is down, but the C64 isn't saving, so the tape is being wiped with nothing going onto it. Pick Stop, type SAVE\"NAME\", and pick Record when it asks."
                : "RECORD and PLAY are down. The C64 is writing to the tape.";
    }

    private async void OnNewTapeClicked(object? sender, RoutedEventArgs e)
    {
        if (_tape is null || !await OkToLoseAsync(disk: false, tape: true))
        {
            return;
        }

        _tape.InsertBlank();
        _tapeUnasked = false;
        _tapeName = "new tape";
        _tapeChangesShown = false;
        ShowTape();
        Status.Text = "A blank tape is in the deck. Type SAVE\"NAME\" and press Enter. Then, when the screen says PRESS RECORD & PLAY ON TAPE, pick Record from the Tape menu.";
    }

    private async void OnSaveTapeClicked(object? sender, RoutedEventArgs e)
    {
        if (_tape is null || !_tape.HasTape)
        {
            Status.Text = "There's no tape in the deck to save.";
            return;
        }

        var picked = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save the tape in the deck",
            SuggestedFileName = Path.ChangeExtension(_tapeName ?? "tape", ".tap"),
            DefaultExtension = "tap",
            ShowOverwritePrompt = true,
            FileTypeChoices = [new FilePickerFileType("Tape image") { Patterns = ["*.tap"] }],
        });

        if (picked?.TryGetLocalPath() is not { } path)
        {
            return;
        }

        var name = Path.GetFileName(path);
        try
        {
            File.WriteAllBytes(path, _tape.TapeBytes());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Status.Text = $"Couldn't save {name}. {error.Message}";
            return;
        }

        _tape.MarkSaved();
        _tapeName = name;
        _tapeChangesShown = false;
        ShowTape();
        Status.Text = $"Saved the tape as {name}.";
    }

    private void OnTapeStopClicked(object? sender, RoutedEventArgs e)
    {
        if (_tape is null)
        {
            return;
        }

        _tape.Stop();
        _tapeUnasked = false;
        ShowTape();
        Status.Text = StoppedText();
    }

    private void OnTapeRewindClicked(object? sender, RoutedEventArgs e)
    {
        if (_tape is null)
        {
            return;
        }

        _tape.Rewind();
        _tapeUnasked = false;
        ShowTape();
        Status.Text = "The tape is rewound.";
    }

    private async void OnTapeEjectClicked(object? sender, RoutedEventArgs e)
    {
        if (_tape is null || !await OkToLoseAsync(disk: false, tape: true))
        {
            return;
        }

        _tape.Eject();
        _tapeUnasked = false;
        _tapeName = null;
        _tapeChangesShown = false;
        ShowTape();
        Status.Text = "Nothing in the tape deck.";
    }

    // The deck's buttons, and a counter of sorts at the bottom of the
    // window, lit while the tape is actually moving.
    private void ShowTape()
    {
        TapePlay.IsChecked = _tape!.Playing && !_tape.Recording;
        TapePlay.IsEnabled = _tape.HasTape;
        TapeRecord.IsChecked = _tape.Recording;
        TapeRecord.IsEnabled = _tape.HasTape;
        TapeSaveAs.IsEnabled = _tape.HasTape;
        TapeStop.IsEnabled = _tape.HasTape;
        TapeRewind.IsEnabled = _tape.HasTape;
        TapeEject.IsEnabled = _tape.HasTape;
        TapeLight.IsVisible = _tape.HasTape;

        if (_tape.Shows == _tapeShows && _tape.Moving == _tapeMoves)
        {
            return;
        }

        // A tape load looks like a crash to anyone who hasn't seen one:
        // the screen goes blank for a good while. So say what's going on.
        if (_tape.Moving != _tapeMoves && _tape.Playing && !_tapeUnasked)
        {
            Status.Text = _tape.Recording
                ? _tape.Moving
                    ? "Recording. The C64 blanks its screen while it writes to tape, so a blank screen is a good sign."
                    : "The tape has stopped. If the screen says READY., the save is done: pick Stop, then Save tape as, from the Tape menu."
                : _tape.Moving
                    ? "The tape is running. The C64 blanks its screen while it reads tape, so a blank screen is a good sign."
                    : "The tape has stopped. If the screen says READY., type RUN, and leave PLAY down.";
        }

        // What's recorded is only in memory until it's saved, so say so
        // once, when a recording first lands on the tape.
        if (_tape.HasChanges != _tapeChangesShown)
        {
            _tapeChangesShown = _tape.HasChanges;
            if (_tapeChangesShown)
            {
                Status.Text = "There's a new recording on the tape. To keep it, pick Save tape as from the Tape menu.";
            }
        }

        _tapeShows = _tape.Shows;
        _tapeMoves = _tape.Moving;
        TapeLight.Text = _tapeShows;
        TapeLight.Foreground = !_tapeMoves ? Brushes.Gray : _tape.Recording ? Brushes.Red : Brushes.LimeGreen;
    }

    private void OnMuteChanged(object? sender, RoutedEventArgs e)
    {
        if (_sound is not null)
        {
            _sound.Muted = !_sound.Muted;
            Mute.IsChecked = _sound.Muted;
        }
    }

    private void UpdateInputs()
    {
        if (_c64 is not null)
        {
            _keys.Apply(_c64.Keyboard, _c64.Joystick1, _c64.Joystick2);
        }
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

        ReadControllers();

        var drawn = false;
        while (_owed >= FrameTime)
        {
            _c64!.RunFrame();
            _sound!.Carry(_c64.Sid);
            _owed -= FrameTime;
            drawn = true;
        }

        if (drawn)
        {
            ShowFrame();
            ShowDriveLight();
            ShowDiskChanges();
            ShowCartridgeChanges();
            ShowTape();
        }

        RequestAnimationFrame(OnAnimationFrame);
    }

    // A real joystick doesn't send word when it moves the way a key
    // does. It has to be asked, so it's asked once for every redraw.
    private void ReadControllers()
    {
        if (_controllers is null)
        {
            return;
        }

        // It's still read while another window is in front, so that one
        // plugged in or pulled out then gets noticed, but it steers
        // nothing until this window is the one in use again.
        var switches = _controllers.Read();
        if (!IsActive)
        {
            switches = JoystickSwitches.None;
        }

        if (!ReferenceEquals(_controllers.Names, _controllerNames))
        {
            if (ControllerMap.Announce(_controllerNames, _controllers.Names) is { } news)
            {
                Status.Text = news;
            }

            _controllerNames = _controllers.Names;
        }

        if (switches != _keys.Controller)
        {
            _keys.Controller = switches;
            UpdateInputs();
        }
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
            Title = "Open a program, a disk image, a tape, or a cartridge",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("C64 programs, disks, tapes, and cartridges") { Patterns = ["*.prg", "*.t64", "*.d64", "*.g64", "*.tap", "*.crt"] },
                FilePickerFileTypes.All,
            ],
        });

        if (picked.Count == 1 && picked[0].TryGetLocalPath() is { } path)
        {
            await InsertAskingFirstAsync(path);
        }
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.TryGetFiles() is [var first, ..] && first.TryGetLocalPath() is { } path)
        {
            await InsertAskingFirstAsync(path);
        }
    }

    // A file takes the place of whatever was there before it: a tape
    // replaces the tape, a cartridge replaces the cartridge, and
    // anything else is for the drive and replaces the disk.
    private async Task InsertAskingFirstAsync(string path)
    {
        var extension = Path.GetExtension(path);
        var cartridge = extension.Equals(".crt", StringComparison.OrdinalIgnoreCase);
        var tape = extension.Equals(".tap", StringComparison.OrdinalIgnoreCase);

        if (await OkToLoseAsync(disk: !cartridge && !tape, tape: tape, cartridge: cartridge))
        {
            Insert(path);
        }
    }

    private async void OnEjectClicked(object? sender, RoutedEventArgs e)
    {
        if (_c64 is null || !await OkToLoseAsync(disk: true, tape: false))
        {
            return;
        }

        _bay!.Eject();
        _diskName = null;
        _changesShown = false;
        Title = "PeekPoke";
        Status.Text = "Nothing in the drive.";
    }

    private void OnResetClicked(object? sender, RoutedEventArgs e) => _c64?.Reset();

    private async void OnUnplugClicked(object? sender, RoutedEventArgs e)
    {
        if (_c64 is null || _c64.Cartridge is null || !await OkToLoseAsync(disk: false, tape: false, cartridge: true))
        {
            return;
        }

        _c64.Cartridge = null;
        _cartridgeName = null;
        _cartridgeChangesShown = false;
        _c64.Reset();
        Title = "PeekPoke";
        Status.Text = "Cartridge unplugged.";
    }

    private void OnExitClicked(object? sender, RoutedEventArgs e) => Close();

    // Puts a file in the drive. It isn't loaded: that's the C64's job,
    // and it's done the way it was on the real thing, by typing LOAD.
    private void Insert(string path)
    {
        var name = Path.GetFileName(path);

        if (Path.GetExtension(path).Equals(".crt", StringComparison.OrdinalIgnoreCase))
        {
            PlugIn(path, name);
            return;
        }

        if (Path.GetExtension(path).Equals(".tap", StringComparison.OrdinalIgnoreCase))
        {
            PutInDeck(path, name);
            return;
        }

        try
        {
            _bay!.Insert(Path.GetExtension(path), File.ReadAllBytes(path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Status.Text = $"Couldn't open {name}. {error.Message}";
            return;
        }

        _diskName = _bay.HasDisk ? name : null;
        _changesShown = false;
        ShowDrive();
        Title = $"PeekPoke - {name}";
        Status.Text = _keys.Symbolic
            ? $"{name} is in the drive. Type LOAD\"*\",8 and then RUN."
            : $"{name} is in the drive. Type LOAD\"*\",8 and then RUN. The quote is Shift+2 and the asterisk is the ] key.";
    }

    // Puts a tape in the cassette deck. The drive keeps whatever it has.
    private void PutInDeck(string path, string name)
    {
        try
        {
            _tape!.Insert(File.ReadAllBytes(path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Status.Text = $"Couldn't open {name}. {error.Message}";
            return;
        }

        _tapeUnasked = false;
        _tapeName = name;
        _tapeChangesShown = false;
        ShowTape();
        Title = $"PeekPoke - {name}";
        Status.Text = $"{name} is in the tape deck. First type LOAD and press Enter. Then, when the screen says PRESS PLAY ON TAPE, press F11.";
    }

    // Plugs a cartridge in. That's done with the power off on a real
    // machine, so this resets it, and the cartridge starts by itself.
    private void PlugIn(string path, string name)
    {
        try
        {
            _c64!.Cartridge = Cartridge.FromCrt(CrtFile.Parse(File.ReadAllBytes(path)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Status.Text = $"Couldn't plug in {name}. {error.Message}";
            return;
        }

        _c64.Reset();
        _cartridgeName = name;
        _cartridgeChangesShown = false;
        Title = $"PeekPoke - {name}";
        Status.Text = $"{name} is plugged in.";
    }
}
