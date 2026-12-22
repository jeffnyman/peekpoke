namespace PeekPoke.Cpu;

public sealed partial class Mos6502
{
    private bool GetFlag(byte flag) => (_p & flag) != 0;

    private void SetFlag(byte flag, bool on)
    {
        if (on)
        {
            _p |= flag;
        }
        else
        {
            _p &= (byte)~flag;
        }
    }

    private void SetNegativeAndZero(byte value)
    {
        SetFlag(FlagZero, value == 0);
        SetFlag(FlagNegative, (value & 0x80) != 0);
    }

    private void ExecuteImplied()
    {
        switch (_instruction.Operation)
        {
            case Operation.Clc: SetFlag(FlagCarry, false); break;
            case Operation.Cld: SetFlag(FlagDecimal, false); break;
            case Operation.Cli: SetFlag(FlagInterruptDisable, false); break;
            case Operation.Clv: SetFlag(FlagOverflow, false); break;
            case Operation.Sec: SetFlag(FlagCarry, true); break;
            case Operation.Sed: SetFlag(FlagDecimal, true); break;
            case Operation.Sei: SetFlag(FlagInterruptDisable, true); break;
            case Operation.Dex: SetNegativeAndZero(--X); break;
            case Operation.Dey: SetNegativeAndZero(--Y); break;
            case Operation.Inx: SetNegativeAndZero(++X); break;
            case Operation.Iny: SetNegativeAndZero(++Y); break;
            case Operation.Tax: SetNegativeAndZero(X = A); break;
            case Operation.Tay: SetNegativeAndZero(Y = A); break;
            case Operation.Tsx: SetNegativeAndZero(X = S); break;
            case Operation.Txa: SetNegativeAndZero(A = X); break;
            case Operation.Tya: SetNegativeAndZero(A = Y); break;

            // The one transfer that leaves the flags alone.
            case Operation.Txs: S = X; break;

            case Operation.Nop: break;
        }
    }

    private void ExecuteRead(byte value)
    {
        switch (_instruction.Operation)
        {
            case Operation.Lda: SetNegativeAndZero(A = value); break;
            case Operation.Ldx: SetNegativeAndZero(X = value); break;
            case Operation.Ldy: SetNegativeAndZero(Y = value); break;
            case Operation.And: SetNegativeAndZero(A &= value); break;
            case Operation.Ora: SetNegativeAndZero(A |= value); break;
            case Operation.Eor: SetNegativeAndZero(A ^= value); break;
            case Operation.Adc: AddWithCarry(value); break;
            case Operation.Sbc: SubtractWithCarry(value); break;
            case Operation.Cmp: Compare(A, value); break;
            case Operation.Cpx: Compare(X, value); break;
            case Operation.Cpy: Compare(Y, value); break;
            case Operation.Bit:
                SetFlag(FlagZero, (A & value) == 0);
                SetFlag(FlagNegative, (value & 0x80) != 0);
                SetFlag(FlagOverflow, (value & 0x40) != 0);
                break;

            // From here down it's the undocumented ones. The undocumented
            // NOPs that take an operand land here too, and do nothing with it.
            case Operation.Nop: break;
            case Operation.Lax: SetNegativeAndZero(A = X = value); break;
            case Operation.Las: SetNegativeAndZero(A = X = S = (byte)(value & S)); break;
            case Operation.Anc:
                SetNegativeAndZero(A &= value);
                SetFlag(FlagCarry, (A & 0x80) != 0);
                break;
            case Operation.Alr:
                A &= value;
                SetNegativeAndZero(A = ShiftRight(A));
                break;
            case Operation.Arr: AndThenRotateRight(value); break;
            case Operation.Sbx:
                var both = (byte)(A & X);
                SetFlag(FlagCarry, both >= value);
                SetNegativeAndZero(X = (byte)(both - value));
                break;
            case Operation.Ane: SetNegativeAndZero(A = (byte)((A | UnstableMagic) & X & value)); break;
            case Operation.Lxa: SetNegativeAndZero(A = X = (byte)((A | UnstableMagic) & value)); break;
        }
    }

    private byte ValueToWrite() => _instruction.Operation switch
    {
        Operation.Sta => A,
        Operation.Stx => X,
        Operation.Sty => Y,
        Operation.Sax => (byte)(A & X),
        Operation.Sha => UnstableStore((byte)(A & X)),
        Operation.Shx => UnstableStore(X),
        Operation.Shy => UnstableStore(Y),
        Operation.Tas => UnstableStore(S = (byte)(A & X)),
        _ => 0,
    };

    // SHA, SHX, SHY, and TAS all store a register ANDed with the high byte of
    // the target address plus one. Stranger still, when indexing crosses a
    // page, that same ANDed value ends up as the high byte of the address
    // that actually gets written to.
    private byte UnstableStore(byte register)
    {
        var high = (byte)(_pointer >> 8);
        var value = (byte)(register & (high + 1));

        if ((_address >> 8) != high)
        {
            _address = (ushort)((value << 8) | (_address & 0x00FF));
        }

        return value;
    }

    private byte ExecuteModify(byte value)
    {
        switch (_instruction.Operation)
        {
            case Operation.Asl: value = ShiftLeft(value); break;
            case Operation.Lsr: value = ShiftRight(value); break;
            case Operation.Rol: value = RotateLeft(value); break;
            case Operation.Ror: value = RotateRight(value); break;
            case Operation.Inc: value++; break;
            case Operation.Dec: value--; break;

            // The undocumented combinations: each one is a documented
            // read-modify-write followed by a second operation that uses the
            // result, and it's the second operation that sets the flags.
            case Operation.Slo:
                value = ShiftLeft(value);
                SetNegativeAndZero(A |= value);
                return value;
            case Operation.Rla:
                value = RotateLeft(value);
                SetNegativeAndZero(A &= value);
                return value;
            case Operation.Sre:
                value = ShiftRight(value);
                SetNegativeAndZero(A ^= value);
                return value;
            case Operation.Rra:
                value = RotateRight(value);
                AddWithCarry(value);
                return value;
            case Operation.Dcp:
                value--;
                Compare(A, value);
                return value;
            case Operation.Isc:
                value++;
                SubtractWithCarry(value);
                return value;
        }

        SetNegativeAndZero(value);
        return value;
    }

    private byte ShiftLeft(byte value)
    {
        SetFlag(FlagCarry, (value & 0x80) != 0);
        return (byte)(value << 1);
    }

    private byte ShiftRight(byte value)
    {
        SetFlag(FlagCarry, (value & 0x01) != 0);
        return (byte)(value >> 1);
    }

    private byte RotateLeft(byte value)
    {
        var carryIn = _p & FlagCarry;
        SetFlag(FlagCarry, (value & 0x80) != 0);
        return (byte)((value << 1) | carryIn);
    }

    private byte RotateRight(byte value)
    {
        var carryIn = (_p & FlagCarry) << 7;
        SetFlag(FlagCarry, (value & 0x01) != 0);
        return (byte)((value >> 1) | carryIn);
    }

    // ARR is AND followed by ROR, except the rotate happens partway through
    // the adder, so carry and overflow come out of the middle of the result
    // rather than off the end. In decimal mode it gets a BCD fixup as well.
    private void AndThenRotateRight(byte value)
    {
        var anded = (byte)(A & value);
        var carryIn = (_p & FlagCarry) << 7;
        A = (byte)((anded >> 1) | carryIn);

        if (!GetFlag(FlagDecimal))
        {
            SetNegativeAndZero(A);
            SetFlag(FlagCarry, (A & 0x40) != 0);
            SetFlag(FlagOverflow, ((A ^ (A << 1)) & 0x40) != 0);
            return;
        }

        SetFlag(FlagNegative, carryIn != 0);
        SetFlag(FlagZero, A == 0);
        SetFlag(FlagOverflow, ((anded ^ A) & 0x40) != 0);

        if ((anded & 0x0F) + (anded & 0x01) > 0x05)
        {
            A = (byte)((A & 0xF0) | ((A + 0x06) & 0x0F));
        }

        var carryOut = (anded & 0xF0) + (anded & 0x10) > 0x50;
        if (carryOut)
        {
            A += 0x60;
        }

        SetFlag(FlagCarry, carryOut);
    }

    private bool BranchTaken() => _instruction.Operation switch
    {
        Operation.Bcc => !GetFlag(FlagCarry),
        Operation.Bcs => GetFlag(FlagCarry),
        Operation.Bne => !GetFlag(FlagZero),
        Operation.Beq => GetFlag(FlagZero),
        Operation.Bpl => !GetFlag(FlagNegative),
        Operation.Bmi => GetFlag(FlagNegative),
        Operation.Bvc => !GetFlag(FlagOverflow),
        Operation.Bvs => GetFlag(FlagOverflow),
        _ => false,
    };

    private void Compare(byte register, byte value)
    {
        SetFlag(FlagCarry, register >= value);
        SetNegativeAndZero((byte)(register - value));
    }

    private void AddWithCarry(byte value)
    {
        var carry = _p & FlagCarry;

        if (!GetFlag(FlagDecimal))
        {
            var sum = A + value + carry;
            SetFlag(FlagCarry, sum > 0xFF);
            SetFlag(FlagOverflow, (~(A ^ value) & (A ^ sum) & 0x80) != 0);
            SetNegativeAndZero(A = (byte)sum);
            return;
        }

        // Decimal mode on the NMOS 6502 is famously odd about its flags. Only
        // carry reflects the decimal result. Zero comes from the plain binary
        // sum, and negative and overflow come from the high digit before it
        // gets its decimal correction.
        var low = (A & 0x0F) + (value & 0x0F) + carry;
        if (low > 9)
        {
            low += 6;
        }

        var high = (A >> 4) + (value >> 4) + (low > 0x0F ? 1 : 0);

        SetFlag(FlagZero, ((A + value + carry) & 0xFF) == 0);
        SetFlag(FlagNegative, (high & 0x08) != 0);
        SetFlag(FlagOverflow, (~(A ^ value) & (A ^ (high << 4)) & 0x80) != 0);

        if (high > 9)
        {
            high += 6;
        }

        SetFlag(FlagCarry, high > 0x0F);
        A = (byte)((high << 4) | (low & 0x0F));
    }

    private void SubtractWithCarry(byte value)
    {
        var borrow = 1 - (_p & FlagCarry);
        var difference = A - value - borrow;

        // Subtraction is kinder than addition: in decimal mode every flag
        // still comes from the binary result. Only the accumulator differs.
        SetFlag(FlagCarry, difference >= 0);
        SetFlag(FlagOverflow, ((A ^ value) & (A ^ difference) & 0x80) != 0);
        SetNegativeAndZero((byte)difference);

        if (!GetFlag(FlagDecimal))
        {
            A = (byte)difference;
            return;
        }

        var low = (A & 0x0F) - (value & 0x0F) - borrow;
        var high = (A >> 4) - (value >> 4);

        if ((low & 0x10) != 0)
        {
            low -= 6;
            high--;
        }

        if ((high & 0x10) != 0)
        {
            high -= 6;
        }

        A = (byte)((high << 4) | (low & 0x0F));
    }
}
