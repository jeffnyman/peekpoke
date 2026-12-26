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
/// video chip, color RAM, and the two CIAs are here so far. The sound chip
/// reads back as nothing in particular until it exists.
/// </para>
/// </remarks>
public sealed class C64Memory : IBus, IVicMemory
{
    private const int ColorRamSize = 0x0400;

    private readonly byte[] _ram = new byte[0x10000];
    private readonly byte[] _colorRam = new byte[ColorRamSize];
    private readonly byte[] _basic;
    private readonly byte[] _kernal;
    private readonly byte[] _character;
    private VicII? _vic;
    private Sid? _sid;
    private Cia? _cia1;
    private Cia? _cia2;

    // The last byte that went across the data bus. An address with nothing
    // behind it doesn't read as any fixed value. It reads as whatever was
    // left on the bus.
    private byte _lastOnBus;

    /// <summary>Creates the memory for a machine with the given ROMs.</summary>
    /// <param name="roms">The ROM images to map in.</param>
    public C64Memory(C64RomSet roms)
    {
        ArgumentNullException.ThrowIfNull(roms);
        _basic = roms.Basic.ToArray();
        _kernal = roms.Kernal.ToArray();
        _character = roms.Character.ToArray();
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

    /// <summary>
    /// Reads memory the way the video chip sees it: straight from RAM, no
    /// matter what the CPU has banked in, with the character ROM showing at
    /// $1000-$1FFF of the chip's window.
    /// </summary>
    /// <param name="address">A 14-bit address, from $0000 to $3FFF.</param>
    /// <returns>The byte the video chip sees there.</returns>
    /// <remarks>
    /// The chip's 16K window can be moved to any quarter of memory. Two
    /// pins on the second CIA's port A choose which, and they're inverted:
    /// both high, which is how they sit after power-on, is the bottom
    /// quarter. The character ROM only shows in the first and third
    /// positions.
    /// </remarks>
    public byte ReadVideo(ushort address)
    {
        address &= 0x3FFF;
        var bank = _cia2 is null ? 0 : ~_cia2.PortA & 0x03;
        if (address is >= 0x1000 and <= 0x1FFF && (bank & 0x01) == 0)
        {
            return _character[address - 0x1000];
        }

        return _ram[(bank << 14) | address];
    }

    /// <inheritdoc />
    public byte CpuData => _lastOnBus;

    /// <inheritdoc />
    /// <remarks>
    /// Whether the character ROM answers is decided by where the address
    /// ended up. The ROM then sees the late address in all but its low
    /// eight bits, which were latched early.
    /// </remarks>
    public byte ReadVideoChanging(ushort early, ushort late)
    {
        late &= 0x3FFF;
        var bank = _cia2 is null ? 0 : ~_cia2.PortA & 0x03;
        if (late is >= 0x1000 and <= 0x1FFF && (bank & 0x01) == 0)
        {
            return _character[(late & 0x0F00) | (early & 0x00FF)];
        }

        return _ram[(bank << 14) | (early & 0x3FFF)];
    }

    /// <summary>
    /// Called with the address and value each time the CPU writes to the
    /// I/O area at $D000-$DFFF while it's switched in, just before the
    /// write takes effect.
    /// </summary>
    /// <remarks>
    /// This is for a host that wants to watch what a program does to the
    /// hardware, or to stand in for something on the expansion port that
    /// listens at an address nothing else uses.
    /// </remarks>
    public Action<ushort, byte>? IoWritten { get; set; }

    /// <inheritdoc />
    public byte ReadColor(ushort index) => _colorRam[index & (ColorRamSize - 1)];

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
            IoWritten?.Invoke(address, value);
            WriteIo(address, value);
            return;
        }

        // Everything else lands in RAM, including writes to addresses where
        // a ROM is currently showing.
        _ram[address] = value;
    }

    // Puts the video chip's registers at $D000-$D3FF, the sound chip's at
    // $D400-$D7FF, and the two CIAs at $DC00 and $DD00. The video chip and
    // the memory each need the other, so one of them has to be handed over
    // after the fact, and it's this one.
    internal void Attach(VicII vic, Sid sid, Cia cia1, Cia cia2)
    {
        _vic = vic;
        _sid = sid;
        _cia1 = cia1;
        _cia2 = cia2;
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

        if (address <= 0xD7FF && _sid is not null)
        {
            return _sid.Read(address);
        }

        // Color RAM is only four bits wide. The top half of the byte isn't
        // driven by anything, so it comes back as whatever was on the bus.
        if (address is >= 0xD800 and <= 0xDBFF)
        {
            return (byte)((_lastOnBus & 0xF0) | _colorRam[address - 0xD800]);
        }

        if (address is >= 0xDC00 and <= 0xDCFF && _cia1 is not null)
        {
            return _cia1.Read(address);
        }

        if (address is >= 0xDD00 and <= 0xDDFF && _cia2 is not null)
        {
            return _cia2.Read(address);
        }

        // Nothing lives here, so what comes back is whatever the video
        // chip left on the bus when it had its turn earlier in the cycle.
        return _vic is not null ? _vic.BusData : _lastOnBus;
    }

    private void WriteIo(ushort address, byte value)
    {
        if (address <= 0xD3FF)
        {
            _vic?.Write(address, value);
            return;
        }

        if (address <= 0xD7FF)
        {
            _sid?.Write(address, value);
            return;
        }

        if (address is >= 0xD800 and <= 0xDBFF)
        {
            _colorRam[address - 0xD800] = (byte)(value & 0x0F);
            return;
        }

        if (address is >= 0xDC00 and <= 0xDCFF)
        {
            _cia1?.Write(address, value);
            return;
        }

        if (address is >= 0xDD00 and <= 0xDDFF)
        {
            _cia2?.Write(address, value);
        }
    }
}
