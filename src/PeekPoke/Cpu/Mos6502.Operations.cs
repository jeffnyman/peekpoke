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
        }
    }

    private byte ValueToWrite() => _instruction.Operation switch
    {
        Operation.Sta => A,
        Operation.Stx => X,
        Operation.Sty => Y,
        _ => 0,
    };

    private byte ExecuteModify(byte value)
    {
        switch (_instruction.Operation)
        {
            case Operation.Asl:
                SetFlag(FlagCarry, (value & 0x80) != 0);
                value <<= 1;
                break;
            case Operation.Lsr:
                SetFlag(FlagCarry, (value & 0x01) != 0);
                value >>= 1;
                break;
            case Operation.Rol:
                {
                    var carryIn = (byte)(_p & FlagCarry);
                    SetFlag(FlagCarry, (value & 0x80) != 0);
                    value = (byte)((value << 1) | carryIn);
                    break;
                }
            case Operation.Ror:
                {
                    var carryIn = (byte)((_p & FlagCarry) << 7);
                    SetFlag(FlagCarry, (value & 0x01) != 0);
                    value = (byte)((value >> 1) | carryIn);
                    break;
                }
            case Operation.Inc: value++; break;
            case Operation.Dec: value--; break;
        }

        SetNegativeAndZero(value);
        return value;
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
