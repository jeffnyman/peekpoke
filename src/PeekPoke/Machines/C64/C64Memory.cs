using PeekPoke.Chips;
using PeekPoke.Cpu;

namespace PeekPoke.Machines.C64;

/// <summary>
/// The Commodore 64's memory as the CPU sees it: 64K of RAM, with ROM and
/// I/O switched in over the top of it according to the processor port.
/// </summary>
/// <remarks>
/// <para>
/// A C64 has a full 64K of RAM and a 16-bit address bus, which leaves no
/// room for the ROMs and the I/O chips. The answer was to layer them. Three
/// lines on the processor port choose what shows through in each region:
/// </para>
/// <list type="bullet">
/// <item><description>$A000-$BFFF is the BASIC ROM, or RAM.</description></item>
/// <item><description>$D000-$DFFF is I/O, the character ROM, or RAM.</description></item>
/// <item><description>$E000-$FFFF is the KERNAL ROM, or RAM.</description></item>
/// </list>
/// <para>
/// Whatever is showing, the RAM is still there underneath. A write to an
/// address where ROM is visible goes to the RAM below it, which is how
/// programs copy a ROM into RAM and then switch the ROM out.
/// </para>
/// <para>
/// This covers a machine with no cartridge plugged in. In the I/O area, the
/// video chip and color RAM are here so far. The other chips read back as
/// nothing in particular until they exist.
/// </para>
/// </remarks>
public sealed class C64Memory : IBus
{
    private const int ColorRamSize = 0x0400;

    private readonly byte[] _ram = new byte[0x10000];
    private readonly byte[] _colorRam = new byte[ColorRamSize];
    private readonly byte[] _basic;
    private readonly byte[] _kernal;
    private readonly byte[] _character;
    private readonly VicII? _vic;

    // The last byte that went across the data bus. An address with nothing
    // behind it doesn't read as any fixed value. It reads as whatever was
    // left on the bus.
    private byte _lastOnBus;

    /// <summary>
    /// Creates the memory for a machine with the given ROMs and no chips in
    /// the I/O area.
    /// </summary>
    /// <param name="roms">The ROM images to map in.</param>
    public C64Memory(C64RomSet roms)
    {
        ArgumentNullException.ThrowIfNull(roms);
        _basic = roms.Basic.ToArray();
        _kernal = roms.Kernal.ToArray();
        _character = roms.Character.ToArray();
    }

    /// <summary>
    /// Creates the memory for a machine with the given ROMs and video chip.
    /// </summary>
    /// <param name="roms">The ROM images to map in.</param>
    /// <param name="vic">The video chip, which appears at $D000-$D3FF.</param>
    public C64Memory(C64RomSet roms, VicII vic)
        : this(roms)
    {
        ArgumentNullException.ThrowIfNull(vic);
        _vic = vic;
    }

    /// <summary>The processor port at $0000 and $0001.</summary>
    public ProcessorPort Port { get; } = new();

    /// <summary>
    /// Direct access to all 64K of RAM, ignoring banking entirely.
    /// </summary>
    /// <remarks>
    /// This is the RAM chips themselves, not the CPU's view of memory. It's
    /// meant for hosts and tools: loading a program, inspecting state, and
    /// the like. Addresses $0000 and $0001 here are the RAM cells hidden
    /// behind the processor port, not the port.
    /// </remarks>
    public Span<byte> Ram => _ram;

    /// <summary>
    /// Direct access to the 1K of color RAM that sits at $D800. Only the low
    /// four bits of each cell exist.
    /// </summary>
    public Span<byte> ColorRam => _colorRam;

    /// <summary>
    /// Resets the processor port, which switches all of the ROMs back in.
    /// The contents of RAM are left alone, just as on a real machine.
    /// </summary>
    public void Reset() => Port.Reset();

    /// <inheritdoc />
    public byte Read(ushort address)
    {
        var value = ReadVisible(address);
        _lastOnBus = value;
        return value;
    }

    /// <inheritdoc />
    public void Write(ushort address, byte value)
    {
        _lastOnBus = value;

        switch (address)
        {
            case 0x0000:
                Port.Direction = value;
                return;

            case 0x0001:
                Port.Latch = value;
                return;
        }

        if (address is >= 0xD000 and <= 0xDFFF && IoVisible)
        {
            WriteIo(address, value);
            return;
        }

        // Everything else lands in RAM, including writes to addresses where
        // a ROM is currently showing.
        _ram[address] = value;
    }

    private bool BasicVisible => Port.LoRam && Port.HiRam;

    private bool KernalVisible => Port.HiRam;

    // With both LORAM and HIRAM low, the whole machine is RAM and CHAREN
    // stops mattering.
    private bool IoVisible => Port.CharEn && (Port.LoRam || Port.HiRam);

    private bool CharacterVisible => !Port.CharEn && (Port.LoRam || Port.HiRam);

    private byte ReadVisible(ushort address)
    {
        switch (address)
        {
            case 0x0000:
                return Port.Direction;

            case 0x0001:
                return Port.Data;

            case >= 0xA000 and <= 0xBFFF when BasicVisible:
                return _basic[address - 0xA000];

            case >= 0xD000 and <= 0xDFFF when IoVisible:
                return ReadIo(address);

            case >= 0xD000 and <= 0xDFFF when CharacterVisible:
                return _character[address - 0xD000];

            case >= 0xE000 when KernalVisible:
                return _kernal[address - 0xE000];

            default:
                return _ram[address];
        }
    }

    private byte ReadIo(ushort address)
    {
        if (address <= 0xD3FF && _vic is not null)
        {
            return _vic.Read(address);
        }

        // Color RAM is only four bits wide. The top half of the byte isn't
        // driven by anything, so it comes back as whatever was on the bus.
        if (address is >= 0xD800 and <= 0xDBFF)
        {
            return (byte)((_lastOnBus & 0xF0) | _colorRam[address - 0xD800]);
        }

        return _lastOnBus;
    }

    private void WriteIo(ushort address, byte value)
    {
        if (address <= 0xD3FF)
        {
            _vic?.Write(address, value);
            return;
        }

        if (address is >= 0xD800 and <= 0xDBFF)
        {
            _colorRam[address - 0xD800] = (byte)(value & 0x0F);
        }
    }
}
