namespace PeekPoke.Chips;

/// <summary>
/// The VIC-II video chip, in its PAL form (the 6569).
/// </summary>
/// <remarks>
/// <para>
/// This is still an early version. It keeps the raster beam moving, raises
/// the raster interrupt, and draws all of the chip's text and bitmap modes
/// with their borders, eight pixels per cycle, fetching from memory on the
/// same cycles the real chip does, and it holds the CPU off the bus while
/// it fetches a row of text. It doesn't know sprites yet.
/// </para>
/// <para>
/// One thing that's easy to miss: the real chip has no reset pin. Its
/// registers hold whatever they held until software writes to them, so there
/// is deliberately no reset method here either.
/// </para>
/// </remarks>
public sealed class VicII
{
    /// <summary>How many CPU cycles one raster line takes on a PAL machine.</summary>
    public const int CyclesPerLine = 63;

    /// <summary>How many raster lines make up one PAL frame.</summary>
    public const int LinesPerFrame = 312;

    /// <summary>The width of <see cref="Frame"/> in pixels.</summary>
    public const int FrameWidth = 384;

    /// <summary>The height of <see cref="Frame"/> in pixels.</summary>
    public const int FrameHeight = 272;

    /// <summary>
    /// The column of <see cref="Frame"/> where the 320-pixel display window
    /// starts when the screen is at its full 40-column width.
    /// </summary>
    public const int DisplayLeft = 32;

    /// <summary>
    /// The row of <see cref="Frame"/> where the 200-line display window
    /// starts when the screen is at its full 25-row height.
    /// </summary>
    public const int DisplayTop = 35;

    // The frame buffer is a crop of the full raster: it leaves out the
    // blanking intervals and the outermost part of the border, which is what
    // a monitor does too. These are where the crop starts, as a raster line
    // and as an X coordinate in the chip's own numbering.
    private const int FirstFrameLine = 16;
    private const int FirstFrameX = PixelsPerLine - 8;
    private const int PixelsPerLine = CyclesPerLine * 8;

    // The chip's X coordinate at the start of each cycle. The display window
    // begins at X = 24, and that's lined up here with the start of cycle 17.
    // The true alignment inside a cycle is a few pixels finer than that, and
    // gets pinned down when the chip is made cycle-exact.
    private const int FirstDisplayX = 24;
    private const int FirstDisplayCycle = 17;

    // The cycles of a bad line on which the chip reads character codes, in
    // the chip documentation's numbering, which starts at 1.
    private const int FirstStolenCycle = 15;
    private const int LastStolenCycle = 54;

    private const int FirstBadLine = 0x30;
    private const int LastBadLine = 0xF7;

    private const int RegisterCount = 0x40;
    private const int FirstUnusedRegister = 0x2F;

    private const int ControlRegister1 = 0x11;
    private const int Raster = 0x12;
    private const int LightPenX = 0x13;
    private const int LightPenY = 0x14;
    private const int ControlRegister2 = 0x16;
    private const int MemoryPointers = 0x18;
    private const int InterruptLatch = 0x19;
    private const int InterruptEnable = 0x1A;
    private const int SpriteSpriteCollision = 0x1E;
    private const int SpriteDataCollision = 0x1F;
    private const int FirstColorRegister = 0x20;
    private const int BackgroundColor = 0x21;

    private const byte RasterInterrupt = 0x01;
    private const byte InterruptSources = 0x0F;

    private readonly byte[] _registers = new byte[RegisterCount];
    private readonly byte[] _frame = new byte[FrameWidth * FrameHeight];
    private readonly IVicMemory _memory;

    // One text row's worth of character codes and colors. The chip fetches
    // these once, on the first raster line of each row, and then reuses them
    // for the seven lines that follow.
    private readonly byte[] _rowCharacters = new byte[64];
    private readonly byte[] _rowColors = new byte[64];

    // Start one step before the top-left corner, so the first tick lands
    // exactly on cycle zero of line zero.
    private int _line;
    private int _cycle = -1;

    private int _rasterCompare;
    private byte _interruptLatch;
    private byte _interruptEnable;

    // The counters that walk the chip through screen memory. Their names
    // come from the chip's own documentation: VC is the position in the
    // video matrix, VCBASE is where the current text row started, RC is the
    // line within the row, and VMLI is the column within the row buffer.
    private int _vc;
    private int _vcBase;
    private int _rc;
    private int _vmli;
    private bool _displayState;
    private bool _badLinesEnabled;

    // The pixel pipeline: eight bits of character data on their way out, the
    // color they'll be drawn in, and the next eight bits waiting behind them.
    // Alongside the pixels travel the character code and the color that
    // were fetched for the cell, because every mode but plain text gets some
    // of its colors from them.
    private byte _shifter;
    private byte _shifterCharacter;
    private byte _shifterColor;
    private byte _pendingData;
    private byte _pendingCharacter;
    private byte _pendingColor;
    private bool _pending;

    // In the multicolor modes pixels are twice as wide and take two bits
    // each. The pair is picked up on every other pixel and held for the one
    // in between.
    private int _pixelPair;
    private bool _secondHalfOfPair;

    // The two flip-flops that decide where the border is drawn.
    private bool _mainBorder = true;
    private bool _verticalBorder = true;

    /// <summary>Creates a video chip that reads from the given memory.</summary>
    /// <param name="memory">Memory as the chip sees it.</param>
    public VicII(IVicMemory memory)
    {
        ArgumentNullException.ThrowIfNull(memory);
        _memory = memory;
    }

    /// <summary>The raster line the beam is on, from 0 to 311.</summary>
    public int RasterLine => _line;

    /// <summary>
    /// How far along the current raster line the beam is, in CPU cycles,
    /// from 0 to 62.
    /// </summary>
    public int RasterCycle => _cycle;

    /// <summary>
    /// Whether the chip is asking the CPU for an interrupt. This stays set
    /// until software acknowledges the interrupt by writing to $D019.
    /// </summary>
    public bool IrqLine => (_interruptLatch & _interruptEnable & InterruptSources) != 0;

    /// <summary>
    /// The picture, as one color number (0 to 15) per pixel, in rows from
    /// the top, <see cref="FrameWidth"/> by <see cref="FrameHeight"/>.
    /// </summary>
    /// <remarks>
    /// The chip draws into this continuously as the beam moves, so the
    /// picture is only whole at the moment a frame ends. The colors are the
    /// chip's sixteen color numbers, not RGB. Turning those into something a
    /// display can show is the host's job.
    /// </remarks>
    public ReadOnlySpan<byte> Frame => _frame;

    /// <summary>
    /// The chip's BA line: whether the CPU may use the bus. The machine
    /// wires this to the CPU's RDY input.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The chip normally does its reading in the half of each cycle the CPU
    /// isn't using. Fetching a row of forty character codes is more than
    /// fits there, so on the first raster line of every text row, a "bad
    /// line," it takes forty whole cycles for itself.
    /// </para>
    /// <para>
    /// It pulls this line low three cycles before it starts, which is the
    /// notice the CPU needs to finish any writes it has underway. All told
    /// the CPU can lose up to 43 of the line's 63 cycles.
    /// </para>
    /// </remarks>
    public bool BusAvailable => !(BadLine && _cycle is >= FirstStolenCycle - 4 and < LastStolenCycle);

    /// <summary>How many complete frames the chip has drawn.</summary>
    public long FrameCount { get; private set; }

    private bool DisplayEnabled => (_registers[ControlRegister1] & 0x10) != 0;

    private bool TwentyFiveRows => (_registers[ControlRegister1] & 0x08) != 0;

    private bool FortyColumns => (_registers[ControlRegister2] & 0x08) != 0;

    // The three bits that pick the graphics mode between them.
    private bool ExtendedColor => (_registers[ControlRegister1] & 0x40) != 0;

    private bool Bitmap => (_registers[ControlRegister1] & 0x20) != 0;

    private bool Multicolor => (_registers[ControlRegister2] & 0x10) != 0;

    private int YScroll => _registers[ControlRegister1] & 0x07;

    private int XScroll => _registers[ControlRegister2] & 0x07;

    // A "bad line" is a raster line on which the chip has to fetch a fresh
    // row of character codes. It's the first line of each text row, and
    // where exactly that falls depends on the vertical scroll.
    private bool BadLine =>
        _badLinesEnabled && _line >= FirstBadLine && _line <= LastBadLine && (_line & 0x07) == YScroll;

    /// <summary>Advances the chip by one CPU cycle.</summary>
    public void Tick()
    {
        if (++_cycle == CyclesPerLine)
        {
            _cycle = 0;
            if (++_line == LinesPerFrame)
            {
                _line = 0;
                FrameCount++;
            }
        }

        // The raster compare happens at the very start of each line, except
        // on line zero, where the chip is a cycle late.
        if (_cycle == (_line == 0 ? 1 : 0) && _line == _rasterCompare)
        {
            _interruptLatch |= RasterInterrupt;
        }

        // The chip's documentation numbers the cycles of a line from 1, and
        // everything below follows it.
        var cycle = _cycle + 1;

        if (_line == 0 && cycle == 1)
        {
            _vcBase = 0;
            _badLinesEnabled = false;
        }

        // Whether the display is switched on is decided once per frame, by
        // whether it was on at any point during line $30.
        if (_line == FirstBadLine && DisplayEnabled)
        {
            _badLinesEnabled = true;
        }

        var badLine = BadLine;
        if (badLine)
        {
            _displayState = true;
        }

        if (cycle == 14)
        {
            _vc = _vcBase;
            _vmli = 0;
            if (badLine)
            {
                _rc = 0;
            }
        }

        if (cycle == 58)
        {
            // After the eighth line of a text row, the row is finished and
            // the next one starts where this one left off.
            if (_rc == 7)
            {
                _displayState = badLine;
                _vcBase = _vc;
            }

            if (_displayState)
            {
                _rc = (_rc + 1) & 0x07;
            }
        }

        DrawEightPixels(cycle);

        if (cycle is >= 16 and <= 55)
        {
            FetchGraphics();
        }

        if (cycle is >= FirstStolenCycle and <= LastStolenCycle && badLine)
        {
            _rowCharacters[_vmli] = _memory.ReadVideo((ushort)(VideoMatrixBase | _vc));
            _rowColors[_vmli] = (byte)(_memory.ReadColor((ushort)_vc) & 0x0F);
        }

        if (cycle == CyclesPerLine)
        {
            UpdateVerticalBorder();
        }
    }

    private int VideoMatrixBase => (_registers[MemoryPointers] & 0xF0) << 6;

    private int CharacterBase => (_registers[MemoryPointers] & 0x0E) << 10;

    // Fetches the eight pixels for the next character cell. In the display
    // state that's one row of a character's shape, or in the bitmap modes
    // the next byte of the bitmap. Outside it (above and below the text,
    // for instance) the chip idles, reading from the very top of its window
    // and drawing whatever it finds there as if the cell's character and
    // color were both zero.
    private void FetchGraphics()
    {
        // Extended color mode holds two of the address lines low. In text
        // that's what limits it to the first 64 characters: the top two
        // bits of the code are busy picking a background color.
        var mask = ExtendedColor ? 0x39FF : 0x3FFF;

        if (_displayState)
        {
            var character = _rowCharacters[_vmli];
            var address = Bitmap
                ? (CharacterBase & 0x2000) | (_vc << 3) | _rc
                : CharacterBase | (character << 3) | _rc;
            _pendingData = _memory.ReadVideo((ushort)(address & mask));
            _pendingCharacter = character;
            _pendingColor = _rowColors[_vmli];
            _vc = (_vc + 1) & 0x3FF;
            _vmli = (_vmli + 1) & 0x3F;
        }
        else
        {
            _pendingData = _memory.ReadVideo((ushort)mask);
            _pendingCharacter = 0;
            _pendingColor = 0;
        }

        _pending = true;
    }

    private void DrawEightPixels(int cycle)
    {
        var x = (FirstDisplayX + ((cycle - FirstDisplayCycle) * 8) + PixelsPerLine) % PixelsPerLine;
        var row = _line - FirstFrameLine;
        var rowVisible = row is >= 0 and < FrameHeight;

        var left = FortyColumns ? 24 : 31;
        var right = FortyColumns ? 344 : 335;
        var top = TwentyFiveRows ? 51 : 55;
        var bottom = TwentyFiveRows ? 251 : 247;
        var xScroll = XScroll;

        for (var pixel = 0; pixel < 8; pixel++, x = (x + 1) % PixelsPerLine)
        {
            // The horizontal scroll works by delaying the moment the next
            // eight pixels are loaded into the shifter.
            if (_pending && pixel == xScroll)
            {
                _shifter = _pendingData;
                _shifterCharacter = _pendingCharacter;
                _shifterColor = _pendingColor;
                _pending = false;
                _secondHalfOfPair = false;
            }

            if (!_secondHalfOfPair)
            {
                _pixelPair = _shifter >> 6;
            }

            _secondHalfOfPair = !_secondHalfOfPair;

            if (x == right)
            {
                _mainBorder = true;
            }

            if (x == left)
            {
                if (_line == bottom)
                {
                    _verticalBorder = true;
                }
                else if (_line == top && DisplayEnabled)
                {
                    _verticalBorder = false;
                }

                if (!_verticalBorder)
                {
                    _mainBorder = false;
                }
            }

            var foreground = (_shifter & 0x80) != 0;
            _shifter <<= 1;

            if (!rowVisible)
            {
                continue;
            }

            var column = (x - FirstFrameX + PixelsPerLine) % PixelsPerLine;
            if (column >= FrameWidth)
            {
                continue;
            }

            byte color;
            if (_mainBorder)
            {
                color = _registers[FirstColorRegister];
            }
            else if (_verticalBorder)
            {
                color = _registers[BackgroundColor];
            }
            else
            {
                color = GraphicsColor(foreground, _pixelPair);
            }

            _frame[(row * FrameWidth) + column] = color;
        }
    }

    // Works out the color of one pixel from the bit (or, for the double-wide
    // multicolor pixels, the pair of bits) coming out of the shifter. Each
    // mode has its own idea of where the colors come from.
    private byte GraphicsColor(bool bit, int pair)
    {
        var character = _shifterCharacter;
        var color = _shifterColor;

        // Extended color can't be combined with either of the other two.
        // Ask for it anyway and the chip draws nothing but black.
        if (ExtendedColor && (Bitmap || Multicolor))
        {
            return 0;
        }

        if (Bitmap)
        {
            // A bitmap has no characters, so the screen memory byte is free
            // to hold two colors for the cell, one in each half.
            if (!Multicolor)
            {
                return (byte)(bit ? character >> 4 : character & 0x0F);
            }

            return pair switch
            {
                0 => _registers[BackgroundColor],
                1 => (byte)(character >> 4),
                2 => (byte)(character & 0x0F),
                _ => color,
            };
        }

        // Multicolor text is decided cell by cell. The top bit of the cell's
        // color switches it on, which leaves only eight colors to pick from.
        if (Multicolor && (color & 0x08) != 0)
        {
            return pair switch
            {
                0 => _registers[BackgroundColor],
                1 => _registers[BackgroundColor + 1],
                2 => _registers[BackgroundColor + 2],
                _ => (byte)(color & 0x07),
            };
        }

        if (bit)
        {
            return color;
        }

        // In extended color text the top two bits of the character code
        // pick one of four background colors.
        return _registers[BackgroundColor + (ExtendedColor ? character >> 6 : 0)];
    }

    // The top and bottom borders are switched at the end of a line, so that
    // they always cover whole lines.
    private void UpdateVerticalBorder()
    {
        var top = TwentyFiveRows ? 51 : 55;
        var bottom = TwentyFiveRows ? 251 : 247;

        if (_line == bottom)
        {
            _verticalBorder = true;
        }
        else if (_line == top && DisplayEnabled)
        {
            _verticalBorder = false;
        }
    }

    /// <summary>Reads one of the chip's registers.</summary>
    /// <param name="address">
    /// The address being read. Only the low six bits matter, so the registers
    /// repeat every 64 bytes all the way through $D000-$D3FF.
    /// </param>
    /// <returns>The register's value, with any unconnected bits reading as 1.</returns>
    public byte Read(ushort address)
    {
        var register = address & (RegisterCount - 1);

        if (register >= FirstUnusedRegister)
        {
            return 0xFF;
        }

        return register switch
        {
            // The raster position is nine bits. The ninth lives in bit 7 of
            // control register 1.
            ControlRegister1 => (byte)((_registers[register] & 0x7F) | ((_line & 0x100) >> 1)),
            Raster => (byte)_line,
            LightPenX or LightPenY => 0x00,
            ControlRegister2 => (byte)(_registers[register] | 0xC0),
            MemoryPointers => (byte)(_registers[register] | 0x01),
            InterruptLatch => (byte)(_interruptLatch | 0x70 | (IrqLine ? 0x80 : 0x00)),
            InterruptEnable => (byte)(_interruptEnable | 0xF0),
            SpriteSpriteCollision or SpriteDataCollision => 0x00,
            >= FirstColorRegister => (byte)(_registers[register] | 0xF0),
            _ => _registers[register],
        };
    }

    /// <summary>Writes to one of the chip's registers.</summary>
    /// <param name="address">
    /// The address being written. Only the low six bits matter.
    /// </param>
    /// <param name="value">The value to write.</param>
    public void Write(ushort address, byte value)
    {
        var register = address & (RegisterCount - 1);

        switch (register)
        {
            case >= FirstUnusedRegister:
            case SpriteSpriteCollision:
            case SpriteDataCollision:
            case LightPenX:
            case LightPenY:
                break;

            // Writing the raster registers doesn't move the beam. It sets the
            // line the raster interrupt should fire on.
            case ControlRegister1:
                _registers[register] = value;
                SetRasterCompare((_rasterCompare & 0x0FF) | ((value & 0x80) << 1));
                break;

            case Raster:
                SetRasterCompare((_rasterCompare & 0x100) | value);
                break;

            // Interrupts are acknowledged by writing a 1 to the bit, which is
            // backwards from what you'd guess.
            case InterruptLatch:
                _interruptLatch &= (byte)~(value & InterruptSources);
                break;

            case InterruptEnable:
                _interruptEnable = (byte)(value & InterruptSources);
                break;

            case >= FirstColorRegister:
                _registers[register] = (byte)(value & 0x0F);
                break;

            default:
                _registers[register] = value;
                break;
        }
    }

    // Changing the compare value to the line the beam is already on fires
    // the interrupt right then, rather than waiting a whole frame.
    private void SetRasterCompare(int compare)
    {
        if (compare != _rasterCompare && compare == _line)
        {
            _interruptLatch |= RasterInterrupt;
        }

        _rasterCompare = compare;
    }
}
