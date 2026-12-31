namespace PeekPoke.Chips;

/// <summary>
/// The VIC-II video chip, in its PAL form (the 6569).
/// </summary>
/// <remarks>
/// <para>
/// It keeps the raster beam moving, raises the raster interrupt, and
/// draws all of the chip's text and bitmap modes with their borders, eight
/// pixels per cycle, fetching from memory on the same cycles the real chip
/// does, with all eight sprites on top, and it holds the CPU off the bus
/// while it fetches a row of text or a sprite's data. It has the light pen
/// latch too.
/// </para>
/// <para>
/// Where the chip's documentation runs out, the timing here follows what
/// published test programs show on real machines: which pixel of a cycle
/// a register change lands on, what the chip reads when a program makes
/// it fetch at a moment it can't have the bus, and the various ways its
/// counters can be tripped up. A handful of those programs still don't
/// come out right, mostly ones that switch graphics mode in the middle
/// of a character. There's no NTSC version of the chip yet.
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

    // How far into a cycle the beam is, in pixels, by the time a pulse
    // on the light pen input registers.
    private const int LightPenDelay = 4;

    private const int FirstBadLine = 0x30;
    private const int LastBadLine = 0xF7;

    private const int RegisterCount = 0x40;
    private const int FirstUnusedRegister = 0x2F;

    private const int SpriteXHighBits = 0x10;
    private const int ControlRegister1 = 0x11;
    private const int Raster = 0x12;
    private const int LightPenX = 0x13;
    private const int LightPenY = 0x14;
    private const int SpriteEnable = 0x15;
    private const int ControlRegister2 = 0x16;
    private const int SpriteExpandY = 0x17;
    private const int MemoryPointers = 0x18;
    private const int InterruptLatch = 0x19;
    private const int InterruptEnable = 0x1A;
    private const int SpriteBehindGraphics = 0x1B;
    private const int SpriteMulticolor = 0x1C;
    private const int SpriteExpandX = 0x1D;
    private const int SpriteSpriteCollision = 0x1E;
    private const int SpriteDataCollision = 0x1F;
    private const int FirstColorRegister = 0x20;
    private const int BackgroundColor = 0x21;
    private const int SpriteSharedColor = 0x25;
    private const int FirstSpriteColor = 0x27;

    private const int SpriteCount = 8;
    private const int CollisionClearPixels = 12;

    // A sprite is 21 lines of three bytes each.
    private const int SpriteDataLength = 63;

    // Each sprite gets two cycles in a row for its fetches, starting with
    // sprite 0 at cycle 58 and running on around the end of the line.
    private const int FirstSpriteCycle = 58;

    private const byte RasterInterrupt = 0x01;
    private const byte SpriteDataInterrupt = 0x02;
    private const byte SpriteSpriteInterrupt = 0x04;
    private const byte LightPenInterrupt = 0x08;
    private const byte InterruptSources = 0x0F;

    private readonly byte[] _registers = new byte[RegisterCount];
    private readonly byte[] _frame = new byte[FrameWidth * FrameHeight];

    // The color registers as the picture sees them, which is a pixel
    // behind what was last written.
    private readonly byte[] _colors = new byte[RegisterCount];
    private bool _colorsChanged;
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
    private bool _rasterMatched;
    private bool _displayState;

    // The display state as the picture fetch sees it, a cycle behind.
    private bool _displayStateFetched;
    private bool _badLinesEnabled;
    private byte _refresh = 0xFF;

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

    // What the chip fetched during the cycle whose pixels haven't been
    // drawn yet.
    private byte _fetchedData;
    private byte _fetchedCharacter;
    private byte _fetchedColor;
    private bool _fetched;
    private bool _drawOwed;

    // In the multicolor modes pixels are twice as wide and take two bits
    // each. The pair is picked up on every other pixel and held for the one
    // in between.
    private int _pixelPair;
    private bool _secondHalfOfPair;

    // The sprites. The flags are one bit per sprite. MC and MCBASE are the
    // documentation's names again: MC walks through a sprite's 63 bytes as
    // they're fetched, and MCBASE remembers where the current line started.
    private readonly int[] _spriteMc = new int[SpriteCount];
    private readonly int[] _spriteMcBase = new int[SpriteCount];
    private readonly byte[] _spritePointer = new byte[SpriteCount];

    // The three bytes of a sprite line as they come in, the same 24 bits on
    // their way out, and the pixel currently showing.
    private readonly int[] _spriteX = new int[SpriteCount];
    private readonly int[] _spriteFetched = new int[SpriteCount];
    private readonly int[] _spriteShifter = new int[SpriteCount];
    private readonly int[] _spritePixel = new int[SpriteCount];
    private readonly bool[] _spriteSecondHalfOfPixel = new bool[SpriteCount];
    private readonly bool[] _spriteSecondHalfOfPair = new bool[SpriteCount];

    private byte _spriteFetching;
    private byte _spriteFetchingBefore;
    private byte _spriteShowing;
    private byte _spriteShifting;
    private byte _spriteFetchComplete;
    private byte _spriteFrozen;
    private byte _spriteExpandFlop = 0xFF;

    // Sprites whose data position was scrambled this line by a badly
    // timed write, and sprites that only started fetching a cycle ago.
    private byte _spriteCrunched;
    private byte _spriteJustStarted;

    // The sprite registers as the pixel pipeline sees them. A change to
    // the sideways stretch or the priority gets there six pixels into the
    // cycle it's written in, and a change to multicolor seven.
    private byte _spriteExpandXShown;
    private byte _spriteBehindShown;
    private byte _spriteMulticolorShown;

    // How many cycles in a row the chip has been asking for the bus. The
    // CPU isn't out of the way until the fourth.
    private int _cyclesBusWanted;

    // What the chip's own data pins saw during the CPU's half of the
    // cycle, and the reads that are waiting to be filled in from it: a
    // byte of some sprite's data, or the color of one cell of the row.
    private byte _cpuHalfData = 0xFF;
    private int _spriteByteOwed = -1;
    private int _spriteByteOwedShift;
    private int _colorOwedFromCpu = -1;

    // The light pen: the state of its input, whether it has already
    // latched this frame, and what it latched.
    private bool _lightPenLow;
    private bool _lightPenUsed;
    private byte _lightPenX;
    private byte _lightPenY;
    private byte _spriteSpriteCollisions;
    private byte _spriteDataCollisions;
    private int _spriteSpriteHold;
    private int _spriteDataHold;

    // The two flip-flops that decide where the border is drawn.
    private bool _mainBorder = true;
    private bool _verticalBorder = true;

    // Set for a line that began inside the top or bottom border. No
    // picture data gets loaded on such a line.
    private bool _graphicsHeld = true;

    // The horizontal scroll as the pixel pipeline sees it. A new value
    // doesn't get there until the cycle after it's written.
    private int _xScroll;

    // The width of the picture as the border sees it, a pixel behind
    // what was written.
    private bool _fortyColumnsShown;

    // The graphics mode as the pixel pipeline sees it. The three mode bits
    // each get there a few pixels after they're written, and switching
    // multicolor on or off changes the colors before it changes how the
    // pixels are paired up.
    private bool _extendedColorShown;
    private bool _bitmapShown;
    private bool _multicolorShown;
    private bool _pixelsPaired;
    private bool _pairingWanted;
    private bool _multicolorBlanks;
    private bool _bitmapPairsShown;
    private bool _pairsWhole;

    // Bitmap and extended color mode as they were for the last fetch.
    // Both are slow to let go of the address lines.
    private bool _bitmapFetchedLast;
    private bool _extendedFetchedLast;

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
    /// <para>
    /// Sprites cost the CPU too. Each one that's being drawn takes two
    /// cycles per line for its data, with the same three cycles of notice.
    /// </para>
    /// </remarks>
    public bool BusAvailable =>
        !(BadLine && _cycle is >= FirstStolenCycle - 4 and < LastStolenCycle) && !SpriteNeedsBus;

    /// <summary>
    /// The byte the chip itself read from memory in the current cycle.
    /// </summary>
    /// <remarks>
    /// The chip reads something in its half of every cycle, wanted or not:
    /// picture data, a sprite pointer, a memory refresh, or a throwaway
    /// read from the top of its window. That byte is left sitting on the
    /// data bus, and it's what the CPU gets back if it then reads an
    /// address where nothing answers.
    /// </remarks>
    public byte BusData { get; private set; }

    /// <summary>
    /// Whether the light pen input is being pulled low.
    /// </summary>
    /// <remarks>
    /// The moment this line goes low, the chip notes where the beam is
    /// and keeps that in two registers. It does this once per frame; any
    /// further pulses before the next frame starts are ignored.
    /// </remarks>
    public bool LightPenLow
    {
        get => _lightPenLow;
        set
        {
            if (value && !_lightPenLow && !_lightPenUsed)
            {
                var x = FirstDisplayX + ((_cycle + 1 - FirstDisplayCycle) * 8) + LightPenDelay;
                _lightPenX = (byte)(((x + PixelsPerLine) % PixelsPerLine) >> 1);
                _lightPenY = (byte)_line;
                _lightPenUsed = true;
                _interruptLatch |= LightPenInterrupt;
            }

            _lightPenLow = value;
        }
    }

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

    private bool SpriteNeedsBus => SpritesNeedBus(_spriteFetching);

    // The BA line as it stands at the very start of the cycle, which is
    // when something on the expansion port looks at it. The chip decides
    // to start fetching a sprite partway through a cycle, and for the
    // first sprite that's the same cycle its three cycles of notice
    // begin in. So on the first line of that sprite the line is still
    // high for a moment, long enough for a RAM expansion to get one
    // more byte across. The CPU looks later in the cycle and never sees
    // the difference.
    internal bool BusAvailableEarly =>
        !(BadLine && _cycle is >= FirstStolenCycle - 4 and < LastStolenCycle)
        && !SpritesNeedBus(_spriteFetching & _spriteFetchingBefore);

    // Whether the three cycles of notice are up and the chip has the
    // CPU's half of the cycle as well as its own.
    // Where a run of bad line fetches is followed by sprite fetches the
    // BA line stays low throughout, but the chip isn't fetching in the
    // cycles between, and the bus works again for those.
    internal bool BusTaken =>
        _cyclesBusWanted > 3
        && ((BadLine && _cycle is >= FirstStolenCycle - 1 and < LastStolenCycle)
            || SpritesNeedBus(_spriteFetching, notice: 3));

    private bool SpritesNeedBus(int fetching, int notice = 0)
    {
        if (fetching == 0)
        {
            return false;
        }

        for (var sprite = 0; sprite < SpriteCount; sprite++)
        {
            if ((fetching & (1 << sprite)) == 0)
            {
                continue;
            }

            // Three cycles of notice, then the sprite's two.
            var first = (FirstSpriteCycle - 1 + (sprite * 2)) % CyclesPerLine;
            var into = (_cycle - first + 3 + CyclesPerLine) % CyclesPerLine;
            if (into >= notice && into < 5)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Advances the chip by one CPU cycle.</summary>
    public void Tick()
    {
        // The pixels for a cycle are drawn at the last moment, just before
        // the next cycle starts. That puts the CPU's turn, which the
        // machine runs between two ticks, ahead of the pixels that share
        // its cycle: a register it writes changes those pixels, and a
        // collision among them is not there yet for it to read.
        if (_drawOwed)
        {
            FinishCycle();
        }

        _spriteFetchingBefore = _spriteFetching;

        if (++_cycle == CyclesPerLine)
        {
            _cycle = 0;
            if (++_line == LinesPerFrame)
            {
                _line = 0;
                FrameCount++;
            }
        }

        // The raster compare is looked at once a cycle, and the interrupt
        // fires when it goes from not matching to matching. That's
        // normally at the very start of a line. Line zero is the
        // exception: the chip is a cycle late in starting to count it.
        var rasterMatches = (_line == 0 && _cycle == 0 ? LinesPerFrame - 1 : _line) == _rasterCompare;
        if (rasterMatches && !_rasterMatched)
        {
            _interruptLatch |= RasterInterrupt;
        }

        _rasterMatched = rasterMatches;

        UpdateVerticalBorder();
        if (_cycle == 0)
        {
            _graphicsHeld = _verticalBorder;
        }

        // The chip's documentation numbers the cycles of a line from 1, and
        // everything below follows it.
        var cycle = _cycle + 1;

        if (_line == 0 && cycle == 1)
        {
            _vcBase = 0;
            _badLinesEnabled = false;
            _refresh = 0xFF;
            _lightPenUsed = false;
        }

        // Whether the display is switched on is decided once per frame, by
        // whether it was on at any point during line $30.
        if (_line == FirstBadLine && DisplayEnabled)
        {
            _badLinesEnabled = true;
        }

        // The picture fetch is a cycle behind in noticing that the display
        // state has come on.
        _displayStateFetched = _displayState;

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

        UpdateSprites(cycle);

        // The CPU gets three cycles to get off the bus once it's asked.
        // Until they're up, anything the chip tries to read in the CPU's
        // half of a cycle comes back as $FF.
        _cyclesBusWanted = BusAvailable ? 0 : _cyclesBusWanted + 1;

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

        _drawOwed = true;

        // What the chip reads in its own half of the cycle. Five cycles of
        // every line go to keeping the memory chips refreshed, forty to the
        // picture, sixteen to the sprites, and in the two left over it
        // reads the top of its window for no reason at all.
        if (cycle is >= 16 and <= 55)
        {
            FetchGraphics();
            BusData = _fetchedData;
        }
        else if (cycle is >= 11 and <= 15)
        {
            BusData = _memory.ReadVideo((ushort)(0x3F00 | _refresh));
            _refresh = (byte)(_refresh - 1);
        }
        else if (cycle is 56 or 57)
        {
            BusData = _memory.ReadVideo(0x3FFF);
        }

        _bitmapFetchedLast = Bitmap;
        _extendedFetchedLast = ExtendedColor;

        FetchSprite(cycle);

        if (cycle is >= FirstStolenCycle and <= LastStolenCycle && badLine)
        {
            if (_cyclesBusWanted > 3)
            {
                _rowCharacters[_vmli] = _memory.ReadVideo((ushort)(VideoMatrixBase | _vc));
                _rowColors[_vmli] = (byte)(_memory.ReadColor((ushort)_vc) & 0x0F);
            }
            else
            {
                // A row fetch that starts partway along the line finds the
                // CPU still on the bus. The chip reads anyway, and gets
                // $FF for the character and, for the color, the low half
                // of whatever the CPU is reading at the time.
                _rowCharacters[_vmli] = 0xFF;
                _colorOwedFromCpu = _vmli;
            }
        }
    }

    // Draws the current cycle's pixels, then moves what was fetched during
    // the cycle up to where the next cycle's pixels will find it.
    private void FinishCycle()
    {
        var cycle = _cycle + 1;
        _drawOwed = false;

        // What the chip's data pins saw in the CPU's half of the cycle:
        // the byte going to or from one of its own registers, or all ones
        // if the CPU was busy elsewhere.
        if (_spriteByteOwed >= 0)
        {
            _spriteFetched[_spriteByteOwed] |= _cpuHalfData << _spriteByteOwedShift;
            _spriteByteOwed = -1;
        }

        _cpuHalfData = 0xFF;

        if (_colorOwedFromCpu >= 0)
        {
            _rowColors[_colorOwedFromCpu] = (byte)(_memory.CpuData & 0x0F);
            _colorOwedFromCpu = -1;
        }

        DrawEightPixels(cycle);

        if (_fetched)
        {
            _pendingData = _fetchedData;
            _pendingCharacter = _fetchedCharacter;
            _pendingColor = _fetchedColor;
            _pending = true;
            _fetched = false;
        }

        LatchSpritePositions();
        _xScroll = XScroll;
    }

    // The bookkeeping that decides, line by line, which sprites are being
    // fetched and shown, and how far through its data each one is.
    private void UpdateSprites(int cycle)
    {
        var raster = (byte)_line;

        switch (cycle)
        {
            // MCBASE moves on by three, in two steps, once a line's worth
            // of data has been used. A sprite stretched vertically skips
            // this on alternate lines, so that each line is shown twice.
            case 15:
                for (var sprite = 0; sprite < SpriteCount; sprite++)
                {
                    if ((_spriteExpandFlop & (1 << sprite)) != 0)
                    {
                        _spriteMcBase[sprite] = (_spriteMcBase[sprite] + 2) & 0x3F;
                    }
                }

                break;

            case 16:
                for (var sprite = 0; sprite < SpriteCount; sprite++)
                {
                    if ((_spriteExpandFlop & ~_spriteCrunched & (1 << sprite)) != 0)
                    {
                        _spriteMcBase[sprite] = (_spriteMcBase[sprite] + 1) & 0x3F;
                    }

                    if (_spriteMcBase[sprite] == SpriteDataLength)
                    {
                        _spriteFetching &= (byte)~(1 << sprite);
                    }
                }

                _spriteCrunched = 0;

                break;

            // A sprite starts when the beam reaches its Y coordinate. The
            // chip looks twice, in this cycle and the next.
            case 55:
            case 56:
                // A stretched sprite shows each line of its data twice,
                // which it does by only moving on every other line. The
                // register is read late enough that a write during cycle
                // 55 still counts. A sprite that started a moment ago is
                // left alone.
                if (cycle == 55)
                {
                    _spriteJustStarted = 0;
                }
                else
                {
                    _spriteExpandFlop ^= (byte)(_registers[SpriteExpandY] & ~_spriteJustStarted);
                    _spriteExpandFlop |= (byte)~_registers[SpriteExpandY];
                }

                for (var sprite = 0; sprite < SpriteCount; sprite++)
                {
                    var bit = (byte)(1 << sprite);
                    if ((_registers[SpriteEnable] & bit) != 0
                        && _registers[(sprite * 2) + 1] == raster
                        && (_spriteFetching & bit) == 0)
                    {
                        _spriteFetching |= bit;
                        _spriteJustStarted |= bit;
                        _spriteMcBase[sprite] = 0;
                        if ((_registers[SpriteExpandY] & bit) != 0)
                        {
                            _spriteExpandFlop &= (byte)~bit;
                        }
                    }
                }

                break;

            case 58:
                for (var sprite = 0; sprite < SpriteCount; sprite++)
                {
                    _spriteMc[sprite] = _spriteMcBase[sprite];
                }

                break;
        }
    }

    // Decides which sprites are allowed to start drawing. One that has
    // reached its Y coordinate is let in, and one that has run out of data
    // is shut out. This happens partway through cycle 58, so it's called
    // from the middle of drawing that cycle's pixels.
    private void UpdateSpritesShowing()
    {
        var raster = (byte)_line;
        for (var sprite = 0; sprite < SpriteCount; sprite++)
        {
            var bit = (byte)(1 << sprite);
            if ((_spriteFetching & bit) == 0)
            {
                _spriteShowing &= (byte)~bit;
            }
            else if (_registers[(sprite * 2) + 1] == raster && (_registers[SpriteEnable] & bit) != 0)
            {
                // Still has to be switched on at this point, even though
                // its data is being fetched regardless.
                _spriteShowing |= bit;
            }
        }
    }

    // A sprite stands still while the chip is busy with that sprite's own
    // two cycles. Three pixels into the first of them it freezes: it stops
    // moving through its data and can't be started, and whatever pixel it
    // was showing stays put. One pixel before the end of the second it
    // thaws, and if a new line was fetched, that replaces whatever was
    // left. A sprite positioned from there on shows the new line on this
    // same raster line, a line early.
    private void StepSpriteFetchWindow(int cycle, int pixel)
    {
        var slot = (cycle - FirstSpriteCycle + CyclesPerLine) % CyclesPerLine;
        if (slot >= SpriteCount * 2)
        {
            return;
        }

        var sprite = slot >> 1;
        var bit = (byte)(1 << sprite);

        if ((slot & 1) == 0)
        {
            if (pixel == 3)
            {
                _spriteFrozen |= bit;
            }
        }
        else if (pixel == 7)
        {
            _spriteFrozen &= (byte)~bit;
            if ((_spriteFetchComplete & bit) != 0)
            {
                _spriteShifter[sprite] = _spriteFetched[sprite];
                _spritePixel[sprite] = 0;
                _spriteShifting &= (byte)~bit;
                _spriteFetchComplete &= (byte)~bit;
            }
        }
    }

    // Each sprite has two cycles of the line to itself. In the first the
    // chip reads the sprite's pointer, which says where its shape is, and
    // then the first byte of this line of the shape. In the second it reads
    // the other two bytes.
    private void FetchSprite(int cycle)
    {
        var slot = (cycle - FirstSpriteCycle + CyclesPerLine) % CyclesPerLine;
        if (slot >= SpriteCount * 2)
        {
            return;
        }

        var sprite = slot >> 1;
        var bit = (byte)(1 << sprite);

        if ((slot & 1) == 0)
        {
            _spritePointer[sprite] = _memory.ReadVideo((ushort)(VideoMatrixBase | 0x3F8 | sprite));
            BusData = _spritePointer[sprite];
            _spriteFetched[sprite] = 0;
            ReadSpriteDataInCpuHalf(sprite, 16);
        }
        else
        {
            // A sprite that isn't being fetched gets a line of data all
            // the same. The middle byte is whatever sits at the top of
            // the chip's window, which it reads when it has nothing
            // better to do.
            var fetching = (_spriteFetching & bit) != 0;
            var middle = fetching ? ReadSpriteData(sprite) : _memory.ReadVideo(0x3FFF);
            BusData = (byte)middle;
            _spriteFetched[sprite] |= middle << 8;
            ReadSpriteDataInCpuHalf(sprite, 0);

            // With all three bytes in, the line is ready to be drawn.
            _spriteFetchComplete |= bit;
        }
    }

    // The first and third bytes of a sprite's line are read in the CPU's
    // half of the cycle. That only gets at memory if the sprite is being
    // fetched and the CPU has had its three cycles to get off the bus.
    // Otherwise the chip takes whatever is on its own data pins once the
    // CPU has had its turn, which isn't known yet.
    private void ReadSpriteDataInCpuHalf(int sprite, int shift)
    {
        var fetching = (_spriteFetching & (1 << sprite)) != 0;
        if (fetching && _cyclesBusWanted > 3)
        {
            _spriteFetched[sprite] |= ReadSpriteData(sprite) << shift;
            return;
        }

        if (fetching)
        {
            _spriteMc[sprite] = (_spriteMc[sprite] + 1) & 0x3F;
        }

        _spriteByteOwed = sprite;
        _spriteByteOwedShift = shift;
    }

    private int ReadSpriteData(int sprite)
    {
        var data = _memory.ReadVideo((ushort)((_spritePointer[sprite] << 6) | _spriteMc[sprite]));
        _spriteMc[sprite] = (_spriteMc[sprite] + 1) & 0x3F;
        return data;
    }

    // A new X coordinate takes a cycle to reach the comparison that starts
    // a sprite drawing, so the comparison works from a copy taken at the
    // end of each cycle.
    private void LatchSpritePositions()
    {
        for (var sprite = 0; sprite < SpriteCount; sprite++)
        {
            _spriteX[sprite] = _registers[sprite * 2] | (((_registers[SpriteXHighBits] >> sprite) & 1) << 8);
        }
    }

    // Moves every sprite along by one pixel and works out which of them, if
    // any, shows at this spot. Returns that sprite's number, or -1 where no
    // sprite has anything to draw. This is also where collisions get
    // noticed, since they're defined by pixels landing on top of each other.
    private int StepSprites(int x, bool foreground)
    {
        var winner = -1;
        var solid = 0;

        for (var sprite = 0; sprite < SpriteCount; sprite++)
        {
            var bit = (byte)(1 << sprite);

            var frozen = (_spriteFrozen & bit) != 0;

            if (!frozen && (_spriteShowing & bit) != 0 && (_spriteShifting & bit) == 0 && x == _spriteX[sprite])
            {
                _spriteShifting |= bit;
                _spriteSecondHalfOfPixel[sprite] = false;
                _spriteSecondHalfOfPair[sprite] = false;
            }

            if ((_spriteShifting & bit) == 0)
            {
                continue;
            }

            if (frozen)
            {
                if (_spritePixel[sprite] != 0)
                {
                    solid |= bit;
                    if (winner < 0)
                    {
                        winner = sprite;
                    }
                }

                continue;
            }

            // A sprite stretched sideways holds each pixel for two.
            if (!_spriteSecondHalfOfPixel[sprite])
            {
                var shifter = _spriteShifter[sprite];
                if ((_spriteMulticolorShown & bit) == 0)
                {
                    // Written as a pair so both kinds of sprite can share
                    // the color lookup: a lit pixel is the sprite's own
                    // color, which is pair 2.
                    _spritePixel[sprite] = (shifter >> 22) & 2;

                    // Should the sprite turn multicolor part way along,
                    // its next pixel counts as the back half of a pair.
                    _spriteSecondHalfOfPair[sprite] = true;
                }
                else
                {
                    if (!_spriteSecondHalfOfPair[sprite])
                    {
                        _spritePixel[sprite] = (shifter >> 22) & 3;
                    }

                    _spriteSecondHalfOfPair[sprite] = !_spriteSecondHalfOfPair[sprite];
                }

                _spriteShifter[sprite] = (shifter << 1) & 0xFFFFFF;
            }

            _spriteSecondHalfOfPixel[sprite] =
                (_spriteExpandXShown & bit) != 0 && !_spriteSecondHalfOfPixel[sprite];

            if (_spritePixel[sprite] != 0)
            {
                solid |= bit;
                if (winner < 0)
                {
                    winner = sprite;
                }
            }
            else if (_spriteShifter[sprite] == 0 && (_spriteShowing & bit) == 0)
            {
                // Nothing left to come out, and no more on the way.
                _spriteShifting &= (byte)~bit;
            }
        }

        if (solid == 0)
        {
            return -1;
        }

        // Only the first collision since the register was last read raises
        // the interrupt.
        if ((solid & (solid - 1)) != 0 && _spriteSpriteHold == 0)
        {
            if (_spriteSpriteCollisions == 0)
            {
                _interruptLatch |= SpriteSpriteInterrupt;
            }

            _spriteSpriteCollisions |= (byte)solid;
        }

        if (foreground && _spriteDataHold == 0)
        {
            if (_spriteDataCollisions == 0)
            {
                _interruptLatch |= SpriteDataInterrupt;
            }

            _spriteDataCollisions |= (byte)solid;
        }

        return winner;
    }

    private byte SpriteColor(int sprite) => _spritePixel[sprite] switch
    {
        1 => _colors[SpriteSharedColor],
        2 => _colors[FirstSpriteColor + sprite],
        _ => _colors[SpriteSharedColor + 1],
    };

    // Whether a pixel counts as part of the picture rather than the
    // background behind it. Sprites can be told to pass behind the picture,
    // and they collide with it. For the double-wide pixels, two of the four
    // colors count and two don't.
    private bool IsForeground(bool bit, int pair)
    {
        var doubleWide = _multicolorShown && (_bitmapShown || (_shifterColor & 0x08) != 0);
        return doubleWide ? (pair & 2) != 0 : bit;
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

        // A ROM goes on seeing those two lines held low for one more
        // cycle after extended color is switched off. RAM doesn't.
        var romMask = ExtendedColor || _extendedFetchedLast ? 0x39FF : 0x3FFF;

        if (_displayStateFetched)
        {
            var character = _rowCharacters[_vmli];
            var bitmapAddress = (CharacterBase & 0x2000) | (_vc << 3) | _rc;
            var address = (Bitmap ? bitmapAddress : CharacterBase | (character << 3) | _rc) & mask;

            // The bitmap's address is slow to let go. If the last cycle
            // was in bitmap mode, the chip starts this one still putting
            // out the address that mode would have, and only gets around
            // to the new one partway through.
            var early = _bitmapFetchedLast ? bitmapAddress & mask : address;
            var late = address & romMask;
            _fetchedData = early == address && late == address
                ? _memory.ReadVideo((ushort)address)
                : _memory.ReadVideoChanging((ushort)early, (ushort)late);
            _fetchedCharacter = character;
            _fetchedColor = _rowColors[_vmli];
            _vc = (_vc + 1) & 0x3FF;
            _vmli = (_vmli + 1) & 0x3F;
        }
        else
        {
            _fetchedData = _memory.ReadVideo((ushort)mask);
            _fetchedCharacter = 0;
            _fetchedColor = 0;
        }

        _fetched = true;
    }

    private void DrawEightPixels(int cycle)
    {
        var x = (FirstDisplayX + ((cycle - FirstDisplayCycle) * 8) + PixelsPerLine) % PixelsPerLine;
        var row = _line - FirstFrameLine;
        var rowVisible = row is >= 0 and < FrameHeight;

        var left = _fortyColumnsShown ? 24 : 31;
        var right = _fortyColumnsShown ? 344 : 335;
        var xScroll = _xScroll;
        var spritesActive = (_spriteShowing | _spriteShifting) != 0;

        for (var pixel = 0; pixel < 8; pixel++, x = (x + 1) % PixelsPerLine)
        {
            // A new color takes a pixel to show up.
            if (pixel == 1 && _colorsChanged)
            {
                _registers.AsSpan(FirstColorRegister).CopyTo(_colors.AsSpan(FirstColorRegister));
                _colorsChanged = false;
            }

            // The horizontal scroll works by delaying the moment the next
            // eight pixels are loaded into the shifter.
            if (_pending && pixel == xScroll)
            {
                if (!_graphicsHeld)
                {
                    _shifter = _pendingData;
                    _shifterCharacter = _pendingCharacter;
                    _shifterColor = _pendingColor;
                }

                _pending = false;
                _secondHalfOfPair = false;
                _pairsWhole = _pixelsPaired;
            }

            // A change of graphics mode reaches the picture partway
            // through the cycle, and not all of it at once.
            switch (pixel)
            {
                case 0:
                    _pairingWanted &= _multicolorShown;
                    _pairsWhole = _pixelsPaired && _pairingWanted;
                    break;

                case 4:
                    _extendedColorShown |= ExtendedColor;
                    _bitmapShown |= Bitmap;
                    _bitmapPairsShown |= Bitmap;
                    _multicolorShown = Multicolor;
                    _multicolorBlanks |= Multicolor;
                    break;

                case 5:
                    _multicolorBlanks &= Multicolor;
                    _bitmapPairsShown = Bitmap;

                    // With extended color on as well, bitmap mode lets
                    // go a pixel sooner than it does by itself.
                    if (_extendedColorShown && !Bitmap)
                    {
                        _bitmapShown = false;
                    }

                    break;

                case 6:
                    _spriteExpandXShown = _registers[SpriteExpandX];
                    _spriteBehindShown = _registers[SpriteBehindGraphics];
                    _extendedColorShown &= ExtendedColor;
                    _bitmapShown &= Bitmap;
                    _pairingWanted = Multicolor || (_pixelsPaired && _extendedColorShown);
                    _pixelsPaired |= _pairingWanted;
                    break;

                case 7:
                    _spriteMulticolorShown = _registers[SpriteMulticolor];
                    break;
            }

            // Pairing stops only once the pair in progress is finished.
            if (!_pairingWanted && !_secondHalfOfPair)
            {
                _pixelsPaired = false;
            }

            if (!_pixelsPaired || !(_bitmapShown || (_shifterColor & 0x08) != 0))
            {
                _pixelPair = (_shifter >> 6) & 2;
            }
            else if (!_secondHalfOfPair)
            {
                _pixelPair = _pairsWhole ? _shifter >> 6 : (_shifter >> 6) & 2;
            }

            // The count of which half of a pair this is only runs while
            // pixels are being paired at all.
            _secondHalfOfPair = _pixelsPaired && !_secondHalfOfPair;

            if (pixel == 1 && _fortyColumnsShown != FortyColumns)
            {
                _fortyColumnsShown = FortyColumns;
                left = _fortyColumnsShown ? 24 : 31;
                right = _fortyColumnsShown ? 344 : 335;
            }

            if (x == right)
            {
                _mainBorder = true;
            }

            if (x == left)
            {
                if (!_verticalBorder)
                {
                    _mainBorder = false;
                }
            }

            var bit = (_pixelPair & 2) != 0;
            _shifter <<= 1;

            if (pixel == 4 && cycle == FirstSpriteCycle)
            {
                UpdateSpritesShowing();
                spritesActive = (_spriteShowing | _spriteShifting) != 0;
            }

            if (pixel is 3 or 7)
            {
                StepSpriteFetchWindow(cycle, pixel);
            }

            // Sprites carry on off the edges of the picture, where they can
            // still collide, so they're stepped whether or not this pixel
            // ends up in the frame.
            var sprite = spritesActive ? StepSprites(x, IsForeground(bit, _pixelPair)) : -1;

            if ((_spriteSpriteHold | _spriteDataHold) != 0)
            {
                _spriteSpriteHold = Math.Max(0, _spriteSpriteHold - 1);
                _spriteDataHold = Math.Max(0, _spriteDataHold - 1);
            }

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
                color = _colors[FirstColorRegister];
            }
            else if (sprite >= 0
                && ((_spriteBehindShown & (1 << sprite)) == 0 || !IsForeground(bit, _pixelPair)))
            {
                // Which sprite wins is settled among the sprites first, and
                // only then does the winner go in front of or behind the
                // picture. So a sprite that's behind the picture can hide
                // one that would otherwise have been in front of it.
                color = SpriteColor(sprite);
            }
            else
            {
                color = GraphicsColor(bit, _pixelPair);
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
        if (_extendedColorShown && (_bitmapShown || _multicolorBlanks))
        {
            return 0;
        }

        if (_bitmapShown)
        {
            // A bitmap has no characters, so the screen memory byte is free
            // to hold two colors for the cell, one in each half.
            if (!_multicolorShown)
            {
                return (byte)(bit ? character >> 4 : character & 0x0F);
            }

            // On the way out of bitmap mode, the paired pixels go back
            // to their text colors a pixel ahead of everything else.
            if (_bitmapPairsShown)
            {
                return pair switch
                {
                    0 => _colors[BackgroundColor],
                    1 => (byte)(character >> 4),
                    2 => (byte)(character & 0x0F),
                    _ => color,
                };
            }
        }

        // Multicolor text is decided cell by cell. The top bit of the cell's
        // color switches it on, which leaves only eight colors to pick from.
        if (_multicolorShown && (color & 0x08) != 0)
        {
            return pair switch
            {
                0 => _colors[BackgroundColor],
                1 => _colors[BackgroundColor + 1],
                2 => _colors[BackgroundColor + 2],
                _ => (byte)(color & 0x07),
            };
        }

        if (bit)
        {
            return color;
        }

        // In extended color text the top two bits of the character code
        // pick one of four background colors.
        return _colors[BackgroundColor + (_extendedColorShown ? character >> 6 : 0)];
    }

    // Decides whether the beam is in the top or bottom border. The chip
    // checks on every cycle, so a program that changes the row count
    // partway along one of the four lines that matter gets an answer
    // right then. The picture only follows at the next edge of the window.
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

        return _cpuHalfData = register switch
        {
            // The raster position is nine bits. The ninth lives in bit 7 of
            // control register 1.
            ControlRegister1 => (byte)((_registers[register] & 0x7F) | ((_line & 0x100) >> 1)),
            Raster => (byte)_line,
            LightPenX => _lightPenX,
            LightPenY => _lightPenY,
            ControlRegister2 => (byte)(_registers[register] | 0xC0),
            MemoryPointers => (byte)(_registers[register] | 0x01),
            InterruptLatch => (byte)(_interruptLatch | 0x70 | (IrqLine ? 0x80 : 0x00)),
            InterruptEnable => (byte)(_interruptEnable | 0xF0),
            SpriteSpriteCollision => TakeCollisions(ref _spriteSpriteCollisions, ref _spriteSpriteHold),
            SpriteDataCollision => TakeCollisions(ref _spriteDataCollisions, ref _spriteDataHold),
            >= FirstColorRegister => (byte)(_registers[register] | 0xF0),
            _ => _registers[register],
        };
    }

    // Reading a collision register empties it, and the chip takes a moment
    // over that: collisions in the next dozen pixels are lost.
    private static byte TakeCollisions(ref byte collisions, ref int hold)
    {
        var value = collisions;
        collisions = 0;
        hold = CollisionClearPixels;
        return value;
    }

    /// <summary>Writes to one of the chip's registers.</summary>
    /// <param name="address">
    /// The address being written. Only the low six bits matter.
    /// </param>
    /// <param name="value">The value to write.</param>
    public void Write(ushort address, byte value)
    {
        var register = address & (RegisterCount - 1);
        _cpuHalfData = value;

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
                if (_line == FirstBadLine && DisplayEnabled)
                {
                    _badLinesEnabled = true;
                }

                SetRasterCompare((_rasterCompare & 0x0FF) | ((value & 0x80) << 1));
                break;

            // A sprite that isn't being stretched vertically always moves on
            // to its next line of data.
            case SpriteExpandY:
                _registers[register] = value;
                StopStretchingSprites((byte)~value);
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
                _colorsChanged = true;
                break;

            default:
                _registers[register] = value;
                break;
        }
    }

    // A sprite that stops being stretched vertically goes straight back to
    // stepping through its data on every line. If that lands in cycle 15,
    // the very moment the chip is working out where the next line of the
    // sprite starts, the sum goes wrong: the bits of the old position and
    // the position just past this line's data get mixed, some by AND and
    // some by OR. This is the "sprite crunch."
    private void StopStretchingSprites(byte sprites)
    {
        var held = (byte)(sprites & ~_spriteExpandFlop);
        _spriteExpandFlop |= sprites;

        if (_cycle + 1 != 15)
        {
            return;
        }

        for (var sprite = 0; sprite < SpriteCount; sprite++)
        {
            if ((held & (1 << sprite)) != 0)
            {
                var b = _spriteMcBase[sprite];
                var mc = _spriteMc[sprite];
                _spriteMcBase[sprite] = (0x2A & b & mc) | (0x15 & (b | mc));
            }
        }

        _spriteCrunched |= held;
    }

    // Changing the compare value to the line the beam is already on fires
    // the interrupt right then, rather than waiting a whole frame. It
    // counts as a match starting, the same as the beam reaching the line.
    private void SetRasterCompare(int compare)
    {
        if (compare != _rasterCompare && compare == _line && !_rasterMatched)
        {
            _interruptLatch |= RasterInterrupt;
            _rasterMatched = true;
        }

        _rasterCompare = compare;
    }
}
