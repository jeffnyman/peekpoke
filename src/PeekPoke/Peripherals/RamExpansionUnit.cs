namespace PeekPoke.Peripherals;

/// <summary>
/// A RAM Expansion Unit: the box Commodore sold as the 1700, 1764 and
/// 1750, which plugs into the expansion port and gives the machine
/// 128K, 256K or 512K of extra memory.
/// </summary>
/// <remarks>
/// <para>
/// The extra memory isn't mapped in anywhere. A program reaches it by
/// asking the unit's controller chip to copy a block between the
/// machine's memory and the unit's, and the controller does the copying
/// itself: it takes the bus away from the CPU and moves a byte every
/// cycle, about a megabyte a second. It can copy either way, swap two
/// blocks, or compare them, and it can hold either address still, which
/// fills a block with one byte or pours a block into one register.
/// </para>
/// <para>
/// The controller's registers are at $DF00-$DF0A and repeat every 32
/// addresses through the page:
/// </para>
/// <list type="bullet">
/// <item><description>$DF00, status: bit 7 interrupt pending, bit 6 end of block, bit 5 compare error, bit 4 set on the bigger units. Reading it clears bits 7 to 5.</description></item>
/// <item><description>$DF01, command: bit 7 go, bit 5 reload the addresses and length afterwards, bit 4 go at once (clear means wait for a write to $FF00), bits 1 and 0 the kind: 0 to the unit, 1 from the unit, 2 swap, 3 compare.</description></item>
/// <item><description>$DF02-$DF03, the address in the machine.</description></item>
/// <item><description>$DF04-$DF06, the address in the unit, the last being the 64K bank.</description></item>
/// <item><description>$DF07-$DF08, the length. Zero means 65,536.</description></item>
/// <item><description>$DF09, interrupt mask: bit 7 enable, bit 6 on end of block, bit 5 on compare error.</description></item>
/// <item><description>$DF0A, address control: bit 7 holds the machine's address still, bit 6 the unit's.</description></item>
/// </list>
/// <para>
/// This follows Wolfgang Moser's published technical reference for the
/// controller, the 8726, including its oddities: a finished transfer
/// leaves the length at 1, the flags in the status register pile up
/// until they're read, and writing one half of an address or of the
/// length puts the other half back to what was last written to it.
/// </para>
/// <para>
/// The video chip comes first on the bus, so a transfer pauses for
/// every bad line and sprite fetch, and one that hasn't moved a byte
/// yet doesn't begin. Just how it pauses is measured from real units
/// by the test programs in the VICE collection, and it differs by
/// kind. The chip gives three cycles of notice before it takes the
/// bus. A copy into the unit stops for all three. A copy out of it
/// still uses the first. A swap goes on reading through them and
/// writes nothing. A compare that finds a difference takes one more
/// cycle to stop.
/// </para>
/// <para>
/// The three sizes Commodore made behave like the units they were. The
/// 128K one wraps from the end of its second bank to the start of its
/// first. The 256K one has half its sockets empty, and reads from the
/// empty half give back whatever byte the controller handled last.
/// Sizes from 1 MB to 16 MB are here too, for programs written for
/// the expanded units and their modern stand-ins. For those the bank
/// register simply has as many bits as the size needs.
/// </para>
/// <para>
/// Plug one in the way any cartridge goes in, through
/// <see cref="PeekPoke.Machines.C64.Commodore64.Cartridge"/>. The unit
/// had no socket of its own to pass a second cartridge through, and
/// neither does this.
/// </para>
/// </remarks>
public sealed class RamExpansionUnit : Cartridge
{
    private const int BankSize = 0x10000;

    private const byte ExecuteBit = 0x80;
    private const byte AutoloadBit = 0x20;
    private const byte ImmediateBit = 0x10;
    private const byte KindBits = 0x03;

    private const byte PendingFlag = 0x80;
    private const byte EndOfBlockFlag = 0x40;
    private const byte CompareErrorFlag = 0x20;

    private const byte HoldMachineBit = 0x80;
    private const byte HoldUnitBit = 0x40;

    private readonly byte[] _ram;
    private readonly int _bankBits;

    private byte _flags;
    private byte _command;
    private byte _mask;
    private byte _control;

    // The counters a transfer moves, and beside each the value last
    // written to it, which is what a reload brings back.
    private ushort _machine;
    private ushort _machineWritten;
    private ushort _unit;
    private ushort _unitWritten;
    private byte _bank;
    private byte _bankWritten;
    private ushort _length;
    private ushort _lengthWritten;

    private bool _asked;
    private bool _running;
    private bool _holdingBus;
    private bool _secondHalf;
    private bool _started;
    private bool _stopping;
    private bool _busWasFree = true;
    private byte _held;

    // The last byte the controller moved to or from its own memory.
    // Empty sockets give this back.
    private byte _latch = 0xFF;

    /// <summary>Creates a unit of the given size, with nothing in it.</summary>
    /// <param name="kilobytes">
    /// How much memory it has: 128, 256 or 512 for the units Commodore
    /// made, or 1024, 2048, 4096, 8192 or 16384.
    /// </param>
    /// <exception cref="ArgumentException">
    /// <paramref name="kilobytes"/> isn't one of those sizes.
    /// </exception>
    public RamExpansionUnit(int kilobytes)
    {
        if (kilobytes is not (128 or 256 or 512 or 1024 or 2048 or 4096 or 8192 or 16384))
        {
            throw new ArgumentException(
                $"A RAM Expansion Unit comes in 128K, 256K and 512K, and in powers of two from there up to 16 MB, not {kilobytes}K.",
                nameof(kilobytes));
        }

        Kilobytes = kilobytes;
        _ram = new byte[kilobytes * 1024];

        // The three real units count through 512K whatever they hold.
        _bankBits = kilobytes <= 512 ? 3 : int.Log2(kilobytes / 64);

        // Memory chips that have never been written tend to come up in
        // stripes. These are the ones seen on a real unit: $FF, $00,
        // $00, $FF over and over, and the other way up in every second
        // 128K.
        for (var index = 0; index < _ram.Length; index++)
        {
            var high = (index & 3) is 0 or 3;
            _ram[index] = high == ((index & 0x20000) == 0) ? (byte)0xFF : (byte)0x00;
        }

        Reset();
    }

    /// <summary>How much memory the unit has, in kilobytes.</summary>
    public int Kilobytes { get; }

    /// <summary>
    /// The unit's memory, all of it, in address order. A host can fill
    /// it from a file before the machine starts and save it afterwards.
    /// </summary>
    public Span<byte> Memory => _ram;

    /// <inheritdoc />
    public override bool GameLine => true;

    /// <inheritdoc />
    public override bool ExromLine => true;

    /// <inheritdoc />
    public override bool DmaLine => !_holdingBus;

    /// <inheritdoc />
    public override bool IrqLine => !InterruptPending;

    private bool InterruptPending =>
        (_mask & PendingFlag) != 0 && (_flags & _mask & (EndOfBlockFlag | CompareErrorFlag)) != 0;

    private int BankMask => (1 << _bankBits) - 1;

    /// <inheritdoc />
    public override byte ReadRomLow(int offset) => 0xFF;

    /// <inheritdoc />
    public override byte ReadRomHigh(int offset) => 0xFF;

    /// <inheritdoc />
    public override byte? ReadIo2(byte offset)
    {
        // The controller doesn't answer at its own registers while it's
        // the one doing the reading.
        if (_holdingBus)
        {
            return null;
        }

        switch (offset & 0x1F)
        {
            case 0x00:
                var status = (byte)(_flags | (InterruptPending ? PendingFlag : 0) | (Kilobytes >= 256 ? 0x10 : 0x00));
                _flags = 0;
                return status;

            case 0x01:
                return _command;

            case 0x02:
                return (byte)_machine;

            case 0x03:
                return (byte)(_machine >> 8);

            case 0x04:
                return (byte)_unit;

            case 0x05:
                return (byte)(_unit >> 8);

            case 0x06:
                return (byte)(_bank | ~BankMask);

            case 0x07:
                return (byte)_length;

            case 0x08:
                return (byte)(_length >> 8);

            case 0x09:
                return (byte)(_mask | 0x1F);

            case 0x0A:
                return (byte)(_control | 0x3F);

            default:
                return 0xFF;
        }
    }

    /// <inheritdoc />
    public override void WriteIo2(byte offset, byte value)
    {
        if (_holdingBus)
        {
            return;
        }

        // A write to either half of an address or of the length loads
        // the whole counter from what was last written, which brings
        // the other half back too.
        switch (offset & 0x1F)
        {
            case 0x01:
                _command = value;
                _asked = (value & (ExecuteBit | ImmediateBit)) == (ExecuteBit | ImmediateBit);
                break;

            case 0x02:
                _machine = _machineWritten = (ushort)((_machineWritten & 0xFF00) | value);
                break;

            case 0x03:
                _machine = _machineWritten = (ushort)((_machineWritten & 0x00FF) | (value << 8));
                break;

            case 0x04:
                _unit = _unitWritten = (ushort)((_unitWritten & 0xFF00) | value);
                break;

            case 0x05:
                _unit = _unitWritten = (ushort)((_unitWritten & 0x00FF) | (value << 8));
                break;

            case 0x06:
                _bank = _bankWritten = (byte)(value & BankMask);
                break;

            case 0x07:
                _length = _lengthWritten = (ushort)((_lengthWritten & 0xFF00) | value);
                break;

            case 0x08:
                _length = _lengthWritten = (ushort)((_lengthWritten & 0x00FF) | (value << 8));
                break;

            case 0x09:
                _mask = (byte)(value & 0xE0);
                break;

            case 0x0A:
                _control = (byte)(value & 0xC0);
                break;
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// The unit watches for a write to $FF00. A command given with bit 4
    /// clear waits for one, so that a program can switch the I/O area
    /// out, where the unit's own registers are, and still set a
    /// transfer going.
    /// </remarks>
    public override void SeeWrite(ushort address, byte value)
    {
        if (address == 0xFF00 && (_command & (ExecuteBit | ImmediateBit)) == ExecuteBit)
        {
            _asked = true;
        }
    }

    /// <inheritdoc />
    public override void Tick(IExpansionPort port)
    {
        ArgumentNullException.ThrowIfNull(port);

        if (_asked)
        {
            _asked = false;
            _running = true;
            _started = false;
            _stopping = false;
            _secondHalf = false;
        }

        _holdingBus = _running;
        if (!_running)
        {
            _busWasFree = port.BusAvailable;
            return;
        }

        // The video chip comes first. While it wants the bus the
        // transfer waits where it is, and one that hasn't moved a byte
        // yet doesn't begin.
        var free = port.BusAvailable;
        var wasFree = _busWasFree;
        _busWasFree = free;

        if (free)
        {
            _started = true;
            Step(port);
        }
        else if (wasFree && (_command & KindBits) == 1)
        {
            // A byte on its way out of the unit when the chip asks for
            // the bus still lands: the bus goes on working through the
            // chip's three cycles of notice, and the controller uses
            // the first of them. Two bytes are different. The first of
            // a block lands but isn't counted, so it's written again
            // when the bus comes back, and the last waits.
            if (!_started)
            {
                port.Write(_machine, ReadOwn());
            }
            else if (_length != 1)
            {
                Step(port);
            }
        }
        else if (_started && (_command & KindBits) == 2 && !port.BusTaken)
        {
            // A swap is the exception. The chip gives three cycles of
            // notice before it takes the bus, and through those a swap
            // goes on taking its two steps in turn: it reads the
            // machine's byte afresh each time the reading step comes
            // round, and the writing step is held back. Whichever step
            // it has got to when the bus is finally taken is where it
            // picks up afterwards. Only the last byte of a block gets
            // written during the notice.
            if (!_secondHalf)
            {
                _held = port.Read(_machine);
                _secondHalf = true;
            }
            else if (_length == 1)
            {
                Step(port);
            }
            else
            {
                _secondHalf = false;
            }
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// The registers go back to what they are at power-on and a transfer
    /// underway is dropped. The memory keeps what it has.
    /// </remarks>
    public override void Reset()
    {
        _flags = 0;
        _command = ImmediateBit;
        _mask = 0;
        _control = 0;
        _machine = _machineWritten = 0;
        _unit = _unitWritten = 0;
        _bank = _bankWritten = 0;
        _length = _lengthWritten = 0xFFFF;
        _asked = false;
        _running = false;
        _holdingBus = false;
        _started = false;
        _stopping = false;
        _secondHalf = false;
    }

    // One cycle of a transfer.
    private void Step(IExpansionPort port)
    {
        var kind = _command & KindBits;
        var differed = false;
        switch (kind)
        {
            case 0:
                WriteOwn(port.Read(_machine));
                break;

            case 1:
                port.Write(_machine, ReadOwn());
                break;

            case 2:
                // A swap takes two cycles a byte: the machine's side is
                // read on the first, and both are written on the second.
                if (!_secondHalf)
                {
                    _held = port.Read(_machine);
                    _secondHalf = true;
                    return;
                }

                _secondHalf = false;
                var mine = ReadOwn();
                WriteOwn(_held);
                port.Write(_machine, mine);
                break;

            default:
                differed = port.Read(_machine) != ReadOwn();
                if (_stopping)
                {
                    // The cycle a compare takes to stop after finding a
                    // difference. The next pair of bytes is looked at
                    // on the way out, though not counted, and if that
                    // pair was the last of the block and matches, the
                    // block still counts as having reached its end.
                    Finish(endOfBlock: _length == 1 && !differed);
                    return;
                }

                if (differed)
                {
                    _flags |= CompareErrorFlag;
                }

                break;
        }

        Advance();
        if (kind == 1)
        {
            LookAhead();
        }

        // The length counter stops at 1, not 0.
        if (_length == 1)
        {
            Finish(endOfBlock: true);
            return;
        }

        _length--;
        _stopping = differed;
    }

    private void Finish(bool endOfBlock)
    {
        if (endOfBlock)
        {
            _flags |= EndOfBlockFlag;
        }

        _running = false;
        _stopping = false;
        _command = (byte)((_command & ~ExecuteBit) | ImmediateBit);

        if ((_command & AutoloadBit) != 0)
        {
            _machine = _machineWritten;
            _unit = _unitWritten;
            _bank = _bankWritten;
            _length = _lengthWritten;
        }
    }

    private void Advance()
    {
        if ((_control & HoldMachineBit) == 0)
        {
            _machine++;
        }

        if ((_control & HoldUnitBit) != 0)
        {
            return;
        }

        var next = ((_bank << 16) | _unit) + 1;

        // The 128K unit, alone, also goes from the end of its second
        // bank back to the start of its first.
        if (Kilobytes == 128 && next == 0x20000)
        {
            next = 0;
        }

        _unit = (ushort)next;
        _bank = (byte)((next >> 16) & BankMask);
    }

    // Where in the memory the counter points, or -1 for a socket with
    // no chip in it. The 128K unit sees its two banks over and over,
    // and the 256K one has the top half of its 512K missing.
    private int Place()
    {
        var address = (_bank << 16) | _unit;
        return Kilobytes switch
        {
            128 => address & 0x1FFFF,
            256 => address < 0x40000 ? address : -1,
            _ => address,
        };
    }

    private byte ReadOwn()
    {
        var place = Place();
        if (place >= 0)
        {
            _latch = _ram[place];
        }

        return _latch;
    }

    // On the way out of the unit the controller already has the next
    // byte in hand by the time it delivers this one. That shows after a
    // transfer ends: the byte it's left holding is the one after the
    // last, which is what an empty socket then gives back.
    private void LookAhead()
    {
        var place = Place();
        if (place >= 0)
        {
            _latch = _ram[place];
        }
    }

    private void WriteOwn(byte value)
    {
        _latch = value;
        var place = Place();
        if (place >= 0)
        {
            _ram[place] = value;
        }
    }
}
