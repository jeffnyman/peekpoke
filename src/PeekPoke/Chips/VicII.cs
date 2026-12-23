namespace PeekPoke.Chips;

/// <summary>
/// The VIC-II video chip, in its PAL form (the 6569).
/// </summary>
/// <remarks>
/// <para>
/// This is a first cut, and an honest name for it would be "the parts of the
/// VIC-II a machine needs in order to boot." It keeps the raster beam moving,
/// holds the registers, and raises the raster interrupt. It doesn't draw
/// anything yet, and it doesn't steal cycles from the CPU the way the real
/// chip does.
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

    private const byte RasterInterrupt = 0x01;
    private const byte InterruptSources = 0x0F;

    private readonly byte[] _registers = new byte[RegisterCount];

    // Start one step before the top-left corner, so the first tick lands
    // exactly on cycle zero of line zero.
    private int _line = LinesPerFrame - 1;
    private int _cycle = CyclesPerLine - 1;

    private int _rasterCompare;
    private byte _interruptLatch;
    private byte _interruptEnable;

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

    /// <summary>Advances the chip by one CPU cycle.</summary>
    public void Tick()
    {
        if (++_cycle == CyclesPerLine)
        {
            _cycle = 0;
            if (++_line == LinesPerFrame)
            {
                _line = 0;
            }
        }

        // The raster compare happens at the very start of each line, except
        // on line zero, where the chip is a cycle late.
        if (_cycle == (_line == 0 ? 1 : 0) && _line == _rasterCompare)
        {
            _interruptLatch |= RasterInterrupt;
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
