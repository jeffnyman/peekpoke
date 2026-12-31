using PeekPoke.Chips;
using PeekPoke.Cpu;
using PeekPoke.Peripherals;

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
    private ExpansionSide? _expansion;

    /// <summary>Creates the memory for a machine with the given ROMs.</summary>
    /// <param name="roms">The ROM images to map in.</param>
    public C64Memory(C64RomSet roms)
    {
        ArgumentNullException.ThrowIfNull(roms);
        _basic = roms.Basic.ToArray();
        _kernal = roms.Kernal.ToArray();
        _character = roms.Character.ToArray();
    }

    /// <summary>
    /// What's plugged into the expansion port, if anything. It can swap
    /// its own ROM in over parts of memory, for the CPU and in one case
    /// for the video chip too.
    /// </summary>
    public Cartridge? Cartridge { get; set; }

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
    public void Reset()
    {
        Port.Reset();
        Cartridge?.Reset();
    }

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

        // An Ultimax cartridge shows the video chip the top half of its
        // ROM in the top quarter of the window, wherever the window is,
        // and takes the character ROM away. That machine had no
        // character ROM, so its cartridges carry their own shapes.
        if (Ultimax)
        {
            if (address >= 0x3000)
            {
                return Cartridge!.ReadRomHigh(address - 0x2000);
            }
        }
        else if (address is >= 0x1000 and <= 0x1FFF && (bank & 0x01) == 0)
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
        if (Ultimax)
        {
            return ReadVideo(early);
        }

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
        // While a cartridge has the bus, the CPU's address never gets
        // onto it, so nothing answers and no chip sees a read.
        if (CpuCutOff)
        {
            return _lastOnBus;
        }

        var value = ReadVisible(address);
        _lastOnBus = value;
        return value;
    }

    /// <inheritdoc />
    public void Write(ushort address, byte value)
    {
        // A write the CPU makes while a cartridge has the bus goes
        // nowhere, for the same reason.
        if (CpuCutOff)
        {
            return;
        }

        Cartridge?.SeeWrite(address, value);

        switch (address)
        {
            // The processor port is inside the CPU, and a write to it
            // never drives the data bus. The RAM underneath is still
            // told to store something, and what it gets is whatever the
            // video chip left on the bus in the first half of the cycle.
            case 0x0000:
                _ram[0] = _vic?.BusData ?? _lastOnBus;
                Port.Direction = value;
                return;

            case 0x0001:
                _ram[1] = _vic?.BusData ?? _lastOnBus;
                Port.Latch = value;
                return;
        }

        WriteVisible(address, value);
    }

    // The machine as the expansion port gets to it.
    internal IExpansionPort Expansion => _expansion ??= new ExpansionSide(this);

    // Whether a cartridge is holding the DMA line low, which takes the
    // CPU off the bus.
    internal bool CpuCutOff { get; set; }

    private void WriteVisible(ushort address, byte value)
    {
        _lastOnBus = value;

        if (address is >= 0xD000 and <= 0xDFFF && IoVisible)
        {
            IoWritten?.Invoke(address, value);
            WriteIo(address, value);
            return;
        }

        // An Ultimax cartridge leaves the machine with 4K of RAM. Writes
        // anywhere else have nowhere to go, except the two areas where
        // the cartridge is: this is the one arrangement in which the
        // machine selects the cartridge for writes as well as reads,
        // and a cartridge with memory that can be written gets them.
        if (Ultimax && address >= 0x1000)
        {
            switch (address)
            {
                case >= 0x8000 and <= 0x9FFF:
                    Cartridge!.WriteRomLow(address - 0x8000, value);
                    break;

                case >= 0xE000:
                    Cartridge!.WriteRomHigh(address - 0xE000, value);
                    break;
            }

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

    // The two lines a cartridge uses to ask for room. Both rest high.
    private bool GameLine => Cartridge?.GameLine ?? true;

    private bool ExromLine => Cartridge?.ExromLine ?? true;

    // GAME low with EXROM high is the odd one out. It's there for
    // cartridges written for the Ultimax, a cut-down relative of the C64
    // sold briefly in Japan, and it turns the machine into one: 4K of
    // RAM, cartridge ROM at $8000 and at $E000 in place of the KERNAL,
    // the I/O area, and nothing anywhere else, whatever the processor
    // port says.
    private bool Ultimax => !GameLine && ExromLine;

    // What follows is the machine's address decoding, which on the real
    // board is one chip, the PLA. Each area of memory shows one of
    // several things depending on the three lines of the processor port
    // and the two from the expansion port.
    private bool RomLowVisible => Ultimax || (!ExromLine && Port.LoRam && Port.HiRam);

    private bool RomHighVisible => !ExromLine && !GameLine && Port.HiRam;

    private bool BasicVisible => GameLine && Port.LoRam && Port.HiRam;

    /// <summary>
    /// Whether the CPU sees the KERNAL ROM at $E000-$FFFF right now.
    /// </summary>
    internal bool KernalVisible => Port.HiRam && !Ultimax;

    // With both LORAM and HIRAM low, the whole machine is RAM and CHAREN
    // stops mattering.
    private bool IoVisible => Ultimax || (Port.CharEn && (Port.LoRam || Port.HiRam));

    // A 16K cartridge changes one thing here: with it plugged in, LORAM
    // on its own no longer brings the character ROM in.
    private bool CharacterVisible => !Ultimax && !Port.CharEn && (Port.HiRam || (Port.LoRam && GameLine));

    private byte ReadVisible(ushort address)
    {
        switch (address)
        {
            case 0x0000:
                return Port.Direction;

            case 0x0001:
                return Port.Data;

            case >= 0x8000 and <= 0x9FFF when RomLowVisible:
                return Cartridge!.ReadRomLow(address - 0x8000);

            case >= 0xA000 and <= 0xBFFF when RomHighVisible:
                return Cartridge!.ReadRomHigh(address - 0xA000);

            case >= 0xA000 and <= 0xBFFF when BasicVisible:
                return _basic[address - 0xA000];

            case >= 0xD000 and <= 0xDFFF when IoVisible:
                return ReadIo(address);

            case >= 0xD000 and <= 0xDFFF when CharacterVisible:
                return _character[address - 0xD000];

            case >= 0xE000 when Ultimax:
                return Cartridge!.ReadRomHigh(address - 0xE000);

            case >= 0xE000 when KernalVisible:
                return _kernal[address - 0xE000];

            // The parts of an Ultimax's memory with nothing in them.
            case >= 0x1000 when Ultimax:
                return _vic is not null ? _vic.BusData : _lastOnBus;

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

        // The last two pages belong to the expansion port.
        if (address >= 0xDE00 && Cartridge is not null)
        {
            var answer = address <= 0xDEFF
                ? Cartridge.ReadIo1((byte)address)
                : Cartridge.ReadIo2((byte)address);
            if (answer is { } value)
            {
                return value;
            }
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
            return;
        }

        if (address is >= 0xDE00 and <= 0xDEFF)
        {
            Cartridge?.WriteIo1((byte)address, value);
        }
        else if (address >= 0xDF00)
        {
            Cartridge?.WriteIo2((byte)address, value);
        }
    }

    // What a cartridge that has taken the bus reads and writes through.
    // It sees memory laid out the way the CPU left it, with one
    // difference: the processor port at addresses 0 and 1 is inside the
    // CPU, so from out here those two are the RAM underneath.
    private sealed class ExpansionSide(C64Memory memory) : IExpansionPort
    {
        public bool BusAvailable => memory._vic?.BusAvailableEarly ?? true;

        public bool BusTaken => memory._vic?.BusTaken ?? false;

        public byte Read(ushort address)
        {
            var value = address < 2 ? memory._ram[address] : memory.ReadVisible(address);
            memory._lastOnBus = value;
            return value;
        }

        public void Write(ushort address, byte value)
        {
            if (address < 2)
            {
                memory._lastOnBus = value;
                memory._ram[address] = value;
                return;
            }

            memory.WriteVisible(address, value);
        }
    }
}
