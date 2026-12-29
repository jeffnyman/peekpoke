namespace PeekPoke.Cpu;

/// <summary>
/// The MOS Technology 6502, stepped one clock cycle at a time.
/// </summary>
/// <remarks>
/// <para>
/// Each call to <see cref="Tick"/> is one cycle, and each cycle makes exactly
/// one bus access, just like the real chip. That includes the "wasted" reads
/// the 6502 performs while it's busy working something out internally. Those
/// matter, because hardware on the bus can see them and react to them.
/// </para>
/// <para>
/// All 256 opcodes are here, the undocumented ones included, along with NMOS
/// decimal mode, the reset sequence, and the IRQ and NMI lines.
/// </para>
/// </remarks>
public sealed partial class Mos6502
{
    private const byte FlagCarry = 0x01;
    private const byte FlagZero = 0x02;
    private const byte FlagInterruptDisable = 0x04;
    private const byte FlagDecimal = 0x08;
    private const byte FlagBreak = 0x10;
    private const byte FlagUnused = 0x20;
    private const byte FlagOverflow = 0x40;
    private const byte FlagNegative = 0x80;

    private const ushort StackPage = 0x0100;
    private const ushort NmiVector = 0xFFFA;
    private const ushort ResetVector = 0xFFFC;
    private const ushort IrqVector = 0xFFFE;

    // Steps below this number belong to whatever sequence the addressing mode
    // calls for. Once the effective address is known, the step jumps here and
    // the read, write, or read-modify-write tail takes over.
    private const int AccessStep = 16;

    // ANE and LXA mix in a "magic" constant that comes from analog effects
    // on the data bus. It varies from chip to chip. This value is the one
    // most often seen in practice.
    private const byte UnstableMagic = 0xEE;

    private readonly IBus _bus;

    private Instruction _instruction;
    private int _step;
    private ushort _address;
    private ushort _pointer;
    private byte _data;
    private byte _p = FlagUnused;
    private bool _resetting;

    // Interrupt bookkeeping. The lines are sampled at the end of every cycle,
    // and what was sampled only becomes visible to the CPU on the cycle
    // after. That one-cycle lag is why an interrupt has to show up before an
    // instruction's last cycle in order to be taken when it ends.
    private bool _irqSampled;
    private bool _nmiLineWas;
    private bool _nmiLatched;
    private bool _pollNow;
    private bool _pollEarlier;
    private bool _servicing;
    private bool _serviceNext;
    private int _branchCycles;

    /// <summary>Creates a CPU attached to the given bus.</summary>
    /// <param name="bus">The bus the CPU reads from and writes to.</param>
    /// <remarks>
    /// The CPU starts out ready to fetch an opcode from address zero. Call
    /// <see cref="Reset"/> to have it start from the reset vector instead,
    /// which is what a real machine does at power-on.
    /// </remarks>
    public Mos6502(IBus bus)
    {
        ArgumentNullException.ThrowIfNull(bus);
        _bus = bus;
    }

    /// <summary>The accumulator.</summary>
    public byte A { get; set; }

    /// <summary>The X index register.</summary>
    public byte X { get; set; }

    /// <summary>The Y index register.</summary>
    public byte Y { get; set; }

    /// <summary>
    /// The stack pointer. The stack lives in page one, so this is the low
    /// byte of an address between $0100 and $01FF.
    /// </summary>
    public byte S { get; set; }

    /// <summary>The program counter.</summary>
    public ushort PC { get; set; }

    /// <summary>
    /// The processor status flags, laid out as NV-BDIZC.
    /// </summary>
    /// <remarks>
    /// Bit 5 always reads as set and bit 4 (break) always reads as clear.
    /// Neither one exists as a real flag inside the chip. The break bit only
    /// ever shows up in the copy of the status that gets pushed to the stack.
    /// </remarks>
    public byte P
    {
        get => _p;
        set => _p = (byte)((value & ~FlagBreak) | FlagUnused);
    }

    /// <summary>
    /// Whether the next <see cref="Tick"/> starts something new (an opcode
    /// fetch or a pending reset) rather than continuing an instruction that's
    /// already underway.
    /// </summary>
    public bool AtInstructionBoundary => _step == 0;

    /// <summary>
    /// The IRQ line. Set it to <see langword="true"/> while a device is
    /// asking for an interrupt.
    /// </summary>
    /// <remarks>
    /// IRQ is level-sensitive: the CPU keeps responding for as long as the
    /// line is held and the interrupt-disable flag is clear. It's up to the
    /// device (or whatever is standing in for it) to let go of the line once
    /// it has been acknowledged.
    /// </remarks>
    public bool IrqLine { get; set; }

    /// <summary>
    /// The NMI line. Set it to <see langword="true"/> while a device is
    /// asserting it.
    /// </summary>
    /// <remarks>
    /// NMI is edge-sensitive: the CPU responds once each time the line goes
    /// from released to asserted, no matter how long it's then held, and the
    /// interrupt-disable flag has no say in it.
    /// </remarks>
    public bool NmiLine { get; set; }

    /// <summary>
    /// The RDY line. Set it to <see langword="false"/> to make the CPU wait.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is how another chip borrows the bus. With the line held low, the
    /// CPU stops in its tracks at the next cycle in which it would read, and
    /// stays there until the line comes back.
    /// </para>
    /// <para>
    /// It doesn't stop for writes. A write already underway goes through,
    /// and so do any that follow it directly. No instruction writes on more
    /// than three cycles in a row, which is why a chip that wants the bus
    /// gives three cycles' notice.
    /// </para>
    /// <para>
    /// A waiting CPU still watches its interrupt lines.
    /// </para>
    /// </remarks>
    public bool RdyLine { get; set; } = true;

    /// <summary>
    /// Whether the cycle the next <see cref="Tick"/> runs is one where the
    /// CPU writes to the bus. That's the one thing that keeps it going
    /// while <see cref="RdyLine"/> is low.
    /// </summary>
    public bool WritesNextCycle
    {
        get
        {
            if (_step == 0)
            {
                return false;
            }

            if (_step >= AccessStep)
            {
                return _instruction.Access switch
                {
                    Access.Write => true,
                    Access.ReadModifyWrite => _step > AccessStep,
                    _ => false,
                };
            }

            return _instruction.Mode switch
            {
                Mode.Push => _step == 2,
                Mode.JumpSubroutine => _step is 3 or 4,
                Mode.Interrupt => !_resetting && _step is 2 or 3 or 4,
                _ => false,
            };
        }
    }

    /// <summary>
    /// Whether the CPU has locked up after fetching one of the twelve
    /// undocumented opcodes that halt it. A jammed CPU keeps the clock
    /// running and the bus busy but never fetches another instruction.
    /// <see cref="Reset"/> is the only way out.
    /// </summary>
    public bool IsJammed => _step != 0 && _instruction.Mode == Mode.Jam;

    /// <summary>
    /// Pulses the SO pin, which sets the overflow flag from outside, with
    /// no instruction involved.
    /// </summary>
    /// <remarks>
    /// Hardly anything uses this pin, but the 1541 disk drive depends on
    /// it: the drive's electronics pulse it for every byte that comes off
    /// the disk, and the drive's program waits for a byte by spinning on
    /// a branch until the flag goes up.
    /// </remarks>
    public void SetOverflow() => _p |= FlagOverflow;

    /// <summary>
    /// Pulls the reset line. Whatever the CPU was doing is abandoned, and the
    /// next seven cycles run the reset sequence, ending with the program
    /// counter loaded from the vector at $FFFC.
    /// </summary>
    public void Reset()
    {
        _resetting = true;
        _servicing = false;
        _serviceNext = false;
        _nmiLatched = false;
        _step = 0;
    }

    /// <summary>Runs the CPU for exactly one clock cycle.</summary>
    public void Tick()
    {
        // Decide up front whether an interrupt would be recognized on this
        // cycle. It has to happen before the cycle runs, because a cycle that
        // changes the interrupt-disable flag (CLI, SEI, PLP) is judged by the
        // flag's old value. That's the reason CLI lets one more instruction
        // through before a waiting IRQ is taken.
        _pollNow = _nmiLatched || (_irqSampled && !GetFlag(FlagInterruptDisable));

        // With RDY low the cycle doesn't happen, unless it's a write.
        if (RdyLine || WritesNextCycle)
        {
            RunCycle();

            if (_step == 0)
            {
                _serviceNext = InterruptRecognized();
            }
        }
        else if (_step == 0 && !_resetting)
        {
            // A held CPU still does the read it's stuck on, over and over,
            // which keeps that byte on the data bus. Only the wait between
            // instructions is modeled, since that one is easy to name.
            _bus.Read(PC);
        }

        // Sample the lines for the next cycle to see.
        if (NmiLine && !_nmiLineWas)
        {
            _nmiLatched = true;
        }

        _nmiLineWas = NmiLine;
        _irqSampled = IrqLine;
    }

    // Called on the cycle that ends an instruction, to decide whether what
    // comes next is an interrupt rather than another opcode.
    private bool InterruptRecognized()
    {
        switch (_instruction.Mode)
        {
            // The first instruction of an interrupt handler always runs.
            // Anything still waiting gets picked up after it.
            case Mode.Interrupt:
                return false;

            // Branches check on their second cycle. A taken branch that stays
            // on the same page does not check again on its third, so an
            // interrupt arriving right then waits out one more instruction.
            // A branch that crosses a page does check again on its fourth.
            case Mode.Branch:
                return _branchCycles == 3 ? _pollEarlier : _pollEarlier || _pollNow;

            default:
                return _pollNow;
        }
    }

    private void RunCycle()
    {
        if (_step == 0)
        {
            Begin();
            return;
        }

        if (_step >= AccessStep)
        {
            TickAccess();
            return;
        }

        switch (_instruction.Mode)
        {
            case Mode.Implied: TickImplied(); break;
            case Mode.Accumulator: TickAccumulator(); break;
            case Mode.Immediate: TickImmediate(); break;
            case Mode.ZeroPage: TickZeroPage(); break;
            case Mode.ZeroPageX: TickZeroPageIndexed(X); break;
            case Mode.ZeroPageY: TickZeroPageIndexed(Y); break;
            case Mode.Absolute: TickAbsolute(); break;
            case Mode.AbsoluteX: TickAbsoluteIndexed(X); break;
            case Mode.AbsoluteY: TickAbsoluteIndexed(Y); break;
            case Mode.IndexedIndirect: TickIndexedIndirect(); break;
            case Mode.IndirectIndexed: TickIndirectIndexed(); break;
            case Mode.Branch: TickBranch(); break;
            case Mode.JumpAbsolute: TickJumpAbsolute(); break;
            case Mode.JumpIndirect: TickJumpIndirect(); break;
            case Mode.JumpSubroutine: TickJumpSubroutine(); break;
            case Mode.ReturnSubroutine: TickReturnSubroutine(); break;
            case Mode.ReturnInterrupt: TickReturnInterrupt(); break;
            case Mode.Push: TickPush(); break;
            case Mode.Pull: TickPull(); break;
            case Mode.Interrupt: TickInterrupt(); break;
            case Mode.Jam: TickJam(); break;
        }
    }

    private byte Read(ushort address) => _bus.Read(address);

    private void Write(ushort address, byte value) => _bus.Write(address, value);

    private byte ReadStack() => Read((ushort)(StackPage | S));

    private void Push(byte value) => Write((ushort)(StackPage | S--), value);

    private void Finish() => _step = 0;

    // Cycle 1 of everything: fetch the opcode, or start a reset.
    private void Begin()
    {
        // Reset and the hardware interrupts take the place of an opcode
        // fetch. The CPU still reads the opcode, then throws it away and
        // doesn't move the program counter.
        if (_resetting || _serviceNext)
        {
            Read(PC);
            _servicing = !_resetting;
            _serviceNext = false;
            _instruction = new Instruction(Operation.Brk, Mode.Interrupt, Access.None);
            _step = 1;
            return;
        }

        _instruction = Instructions[Read(PC++)];
        _step = 1;
    }

    // The tail end of any instruction that works on memory, once the
    // effective address has been worked out.
    private void TickAccess()
    {
        switch (_instruction.Access)
        {
            case Access.Read:
                ExecuteRead(Read(_address));
                Finish();
                break;

            case Access.Write:
                // The value comes first because the unstable stores can
                // change the address they write to.
                var value = ValueToWrite();
                Write(_address, value);
                Finish();
                break;

            case Access.ReadModifyWrite:
                switch (_step)
                {
                    case AccessStep:
                        _data = Read(_address);
                        _step++;
                        break;

                    // The 6502 writes the original value back while it works
                    // out the new one. I/O registers notice that extra write.
                    case AccessStep + 1:
                        Write(_address, _data);
                        _data = ExecuteModify(_data);
                        _step++;
                        break;

                    default:
                        Write(_address, _data);
                        Finish();
                        break;
                }

                break;
        }
    }

    private void TickImplied()
    {
        Read(PC);
        ExecuteImplied();
        Finish();
    }

    private void TickAccumulator()
    {
        Read(PC);
        A = ExecuteModify(A);
        Finish();
    }

    private void TickImmediate()
    {
        ExecuteRead(Read(PC++));
        Finish();
    }

    private void TickZeroPage()
    {
        _address = Read(PC++);
        _step = AccessStep;
    }

    private void TickZeroPageIndexed(byte index)
    {
        switch (_step)
        {
            case 1:
                _address = Read(PC++);
                _step = 2;
                break;

            // Indexing stays inside page zero: it wraps rather than carrying.
            default:
                Read(_address);
                _address = (byte)(_address + index);
                _step = AccessStep;
                break;
        }
    }

    private void TickAbsolute()
    {
        switch (_step)
        {
            case 1:
                _data = Read(PC++);
                _step = 2;
                break;

            default:
                _address = (ushort)((Read(PC++) << 8) | _data);
                _step = AccessStep;
                break;
        }
    }

    private void TickAbsoluteIndexed(byte index)
    {
        switch (_step)
        {
            case 1:
                _data = Read(PC++);
                _step = 2;
                break;

            case 2:
                _pointer = (ushort)((Read(PC++) << 8) | _data);
                _address = (ushort)(_pointer + index);
                _step = 3;
                break;

            default:
                TickIndexFixup();
                break;
        }
    }

    // The cycle shared by absolute,X / absolute,Y / (zp),Y after the base
    // address is in hand. The CPU adds the index to the low byte first and
    // reads from that address before it has fixed up the high byte. If the
    // index didn't cross a page, that address was right all along, and an
    // instruction that only reads gets to finish a cycle early. Anything that
    // writes always spends the extra cycle.
    private void TickIndexFixup()
    {
        var uncorrected = (ushort)((_pointer & 0xFF00) | (_address & 0x00FF));

        if (_instruction.Access == Access.Read && uncorrected == _address)
        {
            ExecuteRead(Read(_address));
            Finish();
            return;
        }

        Read(uncorrected);
        _step = AccessStep;
    }

    private void TickIndexedIndirect()
    {
        switch (_step)
        {
            case 1:
                _pointer = Read(PC++);
                _step = 2;
                break;

            case 2:
                Read(_pointer);
                _pointer = (byte)(_pointer + X);
                _step = 3;
                break;

            case 3:
                _data = Read(_pointer);
                _step = 4;
                break;

            // The pointer itself wraps within page zero too.
            default:
                _address = (ushort)((Read((byte)(_pointer + 1)) << 8) | _data);
                _step = AccessStep;
                break;
        }
    }

    private void TickIndirectIndexed()
    {
        switch (_step)
        {
            case 1:
                _address = Read(PC++);
                _step = 2;
                break;

            case 2:
                _data = Read(_address);
                _step = 3;
                break;

            case 3:
                _pointer = (ushort)((Read((byte)(_address + 1)) << 8) | _data);
                _address = (ushort)(_pointer + Y);
                _step = 4;
                break;

            default:
                TickIndexFixup();
                break;
        }
    }

    private void TickBranch()
    {
        switch (_step)
        {
            case 1:
                _data = Read(PC++);
                _pollEarlier = _pollNow;
                _branchCycles = 2;
                if (BranchTaken())
                {
                    _step = 2;
                }
                else
                {
                    Finish();
                }

                break;

            case 2:
                Read(PC);
                _address = (ushort)(PC + (sbyte)_data);
                if ((_address & 0xFF00) == (PC & 0xFF00))
                {
                    PC = _address;
                    _branchCycles = 3;
                    Finish();
                }
                else
                {
                    // Crossing a page costs one more cycle, spent reading from
                    // the right low byte on the wrong page.
                    PC = (ushort)((PC & 0xFF00) | (_address & 0x00FF));
                    _step = 3;
                }

                break;

            default:
                Read(PC);
                PC = _address;
                _branchCycles = 4;
                Finish();
                break;
        }
    }

    private void TickJumpAbsolute()
    {
        switch (_step)
        {
            case 1:
                _data = Read(PC++);
                _step = 2;
                break;

            default:
                PC = (ushort)((Read(PC) << 8) | _data);
                Finish();
                break;
        }
    }

    private void TickJumpIndirect()
    {
        switch (_step)
        {
            case 1:
                _data = Read(PC++);
                _step = 2;
                break;

            case 2:
                _pointer = (ushort)((Read(PC++) << 8) | _data);
                _step = 3;
                break;

            case 3:
                _data = Read(_pointer);
                _step = 4;
                break;

            // The well-known bug: the pointer's high byte is fetched without
            // carrying into the next page, so a pointer at $xxFF wraps around
            // to $xx00 for its second byte.
            default:
                var high = Read((ushort)((_pointer & 0xFF00) | ((_pointer + 1) & 0x00FF)));
                PC = (ushort)((high << 8) | _data);
                Finish();
                break;
        }
    }

    private void TickJumpSubroutine()
    {
        switch (_step)
        {
            case 1:
                _data = Read(PC++);
                _step = 2;
                break;

            case 2:
                ReadStack();
                _step = 3;
                break;

            case 3:
                Push((byte)(PC >> 8));
                _step = 4;
                break;

            case 4:
                Push((byte)PC);
                _step = 5;
                break;

            // The high byte of the target is fetched last, after the return
            // address is already on the stack.
            default:
                PC = (ushort)((Read(PC) << 8) | _data);
                Finish();
                break;
        }
    }

    private void TickReturnSubroutine()
    {
        switch (_step)
        {
            case 1:
                Read(PC);
                _step = 2;
                break;

            case 2:
                ReadStack();
                S++;
                _step = 3;
                break;

            case 3:
                _data = ReadStack();
                S++;
                _step = 4;
                break;

            case 4:
                PC = (ushort)((ReadStack() << 8) | _data);
                _step = 5;
                break;

            // JSR pushed the address of its own last byte, so there's one
            // more step to get to the instruction after it.
            default:
                Read(PC++);
                Finish();
                break;
        }
    }

    private void TickReturnInterrupt()
    {
        switch (_step)
        {
            case 1:
                Read(PC);
                _step = 2;
                break;

            case 2:
                ReadStack();
                S++;
                _step = 3;
                break;

            case 3:
                P = ReadStack();
                S++;
                _step = 4;
                break;

            case 4:
                _data = ReadStack();
                S++;
                _step = 5;
                break;

            default:
                PC = (ushort)((ReadStack() << 8) | _data);
                Finish();
                break;
        }
    }

    private void TickPush()
    {
        switch (_step)
        {
            case 1:
                Read(PC);
                _step = 2;
                break;

            // PHP is one of the two places the break bit appears: it's set
            // in the pushed copy of the status.
            default:
                Push(_instruction.Operation == Operation.Pha ? A : (byte)(_p | FlagBreak));
                Finish();
                break;
        }
    }

    private void TickPull()
    {
        switch (_step)
        {
            case 1:
                Read(PC);
                _step = 2;
                break;

            case 2:
                ReadStack();
                S++;
                _step = 3;
                break;

            default:
                if (_instruction.Operation == Operation.Pla)
                {
                    SetNegativeAndZero(A = ReadStack());
                }
                else
                {
                    P = ReadStack();
                }

                Finish();
                break;
        }
    }

    // BRK, IRQ, NMI, and reset all share one sequence, because inside the
    // chip they really are the same thing with small differences:
    //
    //   - BRK skips the byte after it and sets the break bit in the status
    //     it pushes. That bit is the only way a handler can tell a BRK from
    //     an IRQ, since both go through the same vector.
    //   - Reset keeps the CPU from writing, so its three "pushes" turn into
    //     reads that still move the stack pointer.
    //   - The vector isn't chosen until the status is pushed, five cycles
    //     in. If an NMI has shown up by then, it takes over the sequence,
    //     even one that started out as a BRK or an IRQ. One that shows up
    //     any later has to wait its turn.
    private void TickInterrupt()
    {
        switch (_step)
        {
            case 1:
                Read(PC);
                if (!_resetting && !_servicing)
                {
                    PC++;
                }

                _step = 2;
                break;

            case 2:
                PushUnlessResetting((byte)(PC >> 8));
                _step = 3;
                break;

            case 3:
                PushUnlessResetting((byte)PC);
                _step = 4;
                break;

            case 4:
                PushUnlessResetting(_servicing ? _p : (byte)(_p | FlagBreak));

                if (_resetting)
                {
                    _pointer = ResetVector;
                }
                else if (_nmiLatched)
                {
                    _pointer = NmiVector;
                    _nmiLatched = false;
                }
                else
                {
                    _pointer = IrqVector;
                }

                _step = 5;
                break;

            case 5:
                _data = Read(_pointer);
                SetFlag(FlagInterruptDisable, true);
                _step = 6;
                break;

            default:
                PC = (ushort)((Read((ushort)(_pointer + 1)) << 8) | _data);
                _resetting = false;
                _servicing = false;
                Finish();
                break;
        }
    }

    // A jammed CPU settles into putting $FFFF on the address bus forever,
    // after a brief detour past $FFFE. The step never returns to zero, so no
    // further instruction is ever fetched.
    private void TickJam()
    {
        switch (_step)
        {
            case 1:
                Read(PC);
                _step = 2;
                break;

            case 2:
                Read(0xFFFF);
                _step = 3;
                break;

            case 3:
            case 4:
                Read(0xFFFE);
                _step++;
                break;

            default:
                Read(0xFFFF);
                break;
        }
    }

    private void PushUnlessResetting(byte value)
    {
        if (_resetting)
        {
            ReadStack();
            S--;
        }
        else
        {
            Push(value);
        }
    }
}
