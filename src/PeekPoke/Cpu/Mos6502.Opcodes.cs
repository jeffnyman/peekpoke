namespace PeekPoke.Cpu;

public sealed partial class Mos6502
{
    private enum Operation : byte
    {
        Unimplemented,
        Adc, And, Asl, Bcc, Bcs, Beq, Bit, Bmi, Bne, Bpl, Brk, Bvc, Bvs,
        Clc, Cld, Cli, Clv, Cmp, Cpx, Cpy, Dec, Dex, Dey, Eor, Inc, Inx, Iny,
        Jmp, Jsr, Lda, Ldx, Ldy, Lsr, Nop, Ora, Pha, Php, Pla, Plp, Rol, Ror,
        Rti, Rts, Sbc, Sec, Sed, Sei, Sta, Stx, Sty, Tax, Tay, Tsx, Txa, Txs, Tya,
    }

    // Addressing modes, plus the handful of instructions whose cycle
    // pattern is unique enough that they get a sequence of their own.
    private enum Mode : byte
    {
        Implied,
        Accumulator,
        Immediate,
        ZeroPage,
        ZeroPageX,
        ZeroPageY,
        Absolute,
        AbsoluteX,
        AbsoluteY,
        IndexedIndirect,
        IndirectIndexed,
        Branch,
        JumpAbsolute,
        JumpIndirect,
        JumpSubroutine,
        ReturnSubroutine,
        ReturnInterrupt,
        Push,
        Pull,
        Interrupt,
    }

    // What an instruction does with its operand once the address is known.
    // This is what decides how many cycles the tail end of it takes.
    private enum Access : byte
    {
        None,
        Read,
        Write,
        ReadModifyWrite,
    }

    private readonly record struct Instruction(Operation Operation, Mode Mode, Access Access);

    private static readonly Instruction[] Instructions = BuildInstructions();

    private static Instruction[] BuildInstructions()
    {
        var table = new Instruction[256];

        void Implied(Operation operation, byte opcode) =>
            table[opcode] = new Instruction(operation, Mode.Implied, Access.None);

        void Special(Operation operation, Mode mode, byte opcode) =>
            table[opcode] = new Instruction(operation, mode, Access.None);

        void Add(Operation operation, Access access, params (Mode Mode, byte Opcode)[] forms)
        {
            foreach (var (mode, opcode) in forms)
            {
                table[opcode] = new Instruction(operation, mode, access);
            }
        }

        // Loads, arithmetic, logic, and compares: these read their operand.
        Add(Operation.Lda, Access.Read,
            (Mode.Immediate, 0xA9), (Mode.ZeroPage, 0xA5), (Mode.ZeroPageX, 0xB5), (Mode.Absolute, 0xAD),
            (Mode.AbsoluteX, 0xBD), (Mode.AbsoluteY, 0xB9), (Mode.IndexedIndirect, 0xA1), (Mode.IndirectIndexed, 0xB1));
        Add(Operation.Ldx, Access.Read,
            (Mode.Immediate, 0xA2), (Mode.ZeroPage, 0xA6), (Mode.ZeroPageY, 0xB6), (Mode.Absolute, 0xAE),
            (Mode.AbsoluteY, 0xBE));
        Add(Operation.Ldy, Access.Read,
            (Mode.Immediate, 0xA0), (Mode.ZeroPage, 0xA4), (Mode.ZeroPageX, 0xB4), (Mode.Absolute, 0xAC),
            (Mode.AbsoluteX, 0xBC));
        Add(Operation.Adc, Access.Read,
            (Mode.Immediate, 0x69), (Mode.ZeroPage, 0x65), (Mode.ZeroPageX, 0x75), (Mode.Absolute, 0x6D),
            (Mode.AbsoluteX, 0x7D), (Mode.AbsoluteY, 0x79), (Mode.IndexedIndirect, 0x61), (Mode.IndirectIndexed, 0x71));
        Add(Operation.Sbc, Access.Read,
            (Mode.Immediate, 0xE9), (Mode.ZeroPage, 0xE5), (Mode.ZeroPageX, 0xF5), (Mode.Absolute, 0xED),
            (Mode.AbsoluteX, 0xFD), (Mode.AbsoluteY, 0xF9), (Mode.IndexedIndirect, 0xE1), (Mode.IndirectIndexed, 0xF1));
        Add(Operation.And, Access.Read,
            (Mode.Immediate, 0x29), (Mode.ZeroPage, 0x25), (Mode.ZeroPageX, 0x35), (Mode.Absolute, 0x2D),
            (Mode.AbsoluteX, 0x3D), (Mode.AbsoluteY, 0x39), (Mode.IndexedIndirect, 0x21), (Mode.IndirectIndexed, 0x31));
        Add(Operation.Ora, Access.Read,
            (Mode.Immediate, 0x09), (Mode.ZeroPage, 0x05), (Mode.ZeroPageX, 0x15), (Mode.Absolute, 0x0D),
            (Mode.AbsoluteX, 0x1D), (Mode.AbsoluteY, 0x19), (Mode.IndexedIndirect, 0x01), (Mode.IndirectIndexed, 0x11));
        Add(Operation.Eor, Access.Read,
            (Mode.Immediate, 0x49), (Mode.ZeroPage, 0x45), (Mode.ZeroPageX, 0x55), (Mode.Absolute, 0x4D),
            (Mode.AbsoluteX, 0x5D), (Mode.AbsoluteY, 0x59), (Mode.IndexedIndirect, 0x41), (Mode.IndirectIndexed, 0x51));
        Add(Operation.Cmp, Access.Read,
            (Mode.Immediate, 0xC9), (Mode.ZeroPage, 0xC5), (Mode.ZeroPageX, 0xD5), (Mode.Absolute, 0xCD),
            (Mode.AbsoluteX, 0xDD), (Mode.AbsoluteY, 0xD9), (Mode.IndexedIndirect, 0xC1), (Mode.IndirectIndexed, 0xD1));
        Add(Operation.Cpx, Access.Read,
            (Mode.Immediate, 0xE0), (Mode.ZeroPage, 0xE4), (Mode.Absolute, 0xEC));
        Add(Operation.Cpy, Access.Read,
            (Mode.Immediate, 0xC0), (Mode.ZeroPage, 0xC4), (Mode.Absolute, 0xCC));
        Add(Operation.Bit, Access.Read,
            (Mode.ZeroPage, 0x24), (Mode.Absolute, 0x2C));

        // Stores: these write a register out.
        Add(Operation.Sta, Access.Write,
            (Mode.ZeroPage, 0x85), (Mode.ZeroPageX, 0x95), (Mode.Absolute, 0x8D), (Mode.AbsoluteX, 0x9D),
            (Mode.AbsoluteY, 0x99), (Mode.IndexedIndirect, 0x81), (Mode.IndirectIndexed, 0x91));
        Add(Operation.Stx, Access.Write,
            (Mode.ZeroPage, 0x86), (Mode.ZeroPageY, 0x96), (Mode.Absolute, 0x8E));
        Add(Operation.Sty, Access.Write,
            (Mode.ZeroPage, 0x84), (Mode.ZeroPageX, 0x94), (Mode.Absolute, 0x8C));

        // Shifts, rotates, increments, and decrements: read, then write back.
        Add(Operation.Asl, Access.ReadModifyWrite,
            (Mode.ZeroPage, 0x06), (Mode.ZeroPageX, 0x16), (Mode.Absolute, 0x0E), (Mode.AbsoluteX, 0x1E));
        Add(Operation.Lsr, Access.ReadModifyWrite,
            (Mode.ZeroPage, 0x46), (Mode.ZeroPageX, 0x56), (Mode.Absolute, 0x4E), (Mode.AbsoluteX, 0x5E));
        Add(Operation.Rol, Access.ReadModifyWrite,
            (Mode.ZeroPage, 0x26), (Mode.ZeroPageX, 0x36), (Mode.Absolute, 0x2E), (Mode.AbsoluteX, 0x3E));
        Add(Operation.Ror, Access.ReadModifyWrite,
            (Mode.ZeroPage, 0x66), (Mode.ZeroPageX, 0x76), (Mode.Absolute, 0x6E), (Mode.AbsoluteX, 0x7E));
        Add(Operation.Inc, Access.ReadModifyWrite,
            (Mode.ZeroPage, 0xE6), (Mode.ZeroPageX, 0xF6), (Mode.Absolute, 0xEE), (Mode.AbsoluteX, 0xFE));
        Add(Operation.Dec, Access.ReadModifyWrite,
            (Mode.ZeroPage, 0xC6), (Mode.ZeroPageX, 0xD6), (Mode.Absolute, 0xCE), (Mode.AbsoluteX, 0xDE));

        // The same shifts and rotates, working on the accumulator.
        Special(Operation.Asl, Mode.Accumulator, 0x0A);
        Special(Operation.Lsr, Mode.Accumulator, 0x4A);
        Special(Operation.Rol, Mode.Accumulator, 0x2A);
        Special(Operation.Ror, Mode.Accumulator, 0x6A);

        // Single-byte instructions that only touch registers or flags.
        Implied(Operation.Clc, 0x18);
        Implied(Operation.Cld, 0xD8);
        Implied(Operation.Cli, 0x58);
        Implied(Operation.Clv, 0xB8);
        Implied(Operation.Sec, 0x38);
        Implied(Operation.Sed, 0xF8);
        Implied(Operation.Sei, 0x78);
        Implied(Operation.Dex, 0xCA);
        Implied(Operation.Dey, 0x88);
        Implied(Operation.Inx, 0xE8);
        Implied(Operation.Iny, 0xC8);
        Implied(Operation.Nop, 0xEA);
        Implied(Operation.Tax, 0xAA);
        Implied(Operation.Tay, 0xA8);
        Implied(Operation.Tsx, 0xBA);
        Implied(Operation.Txa, 0x8A);
        Implied(Operation.Txs, 0x9A);
        Implied(Operation.Tya, 0x98);

        // Branches.
        Special(Operation.Bcc, Mode.Branch, 0x90);
        Special(Operation.Bcs, Mode.Branch, 0xB0);
        Special(Operation.Beq, Mode.Branch, 0xF0);
        Special(Operation.Bmi, Mode.Branch, 0x30);
        Special(Operation.Bne, Mode.Branch, 0xD0);
        Special(Operation.Bpl, Mode.Branch, 0x10);
        Special(Operation.Bvc, Mode.Branch, 0x50);
        Special(Operation.Bvs, Mode.Branch, 0x70);

        // Jumps, subroutines, the stack, and BRK.
        Special(Operation.Jmp, Mode.JumpAbsolute, 0x4C);
        Special(Operation.Jmp, Mode.JumpIndirect, 0x6C);
        Special(Operation.Jsr, Mode.JumpSubroutine, 0x20);
        Special(Operation.Rts, Mode.ReturnSubroutine, 0x60);
        Special(Operation.Rti, Mode.ReturnInterrupt, 0x40);
        Special(Operation.Pha, Mode.Push, 0x48);
        Special(Operation.Php, Mode.Push, 0x08);
        Special(Operation.Pla, Mode.Pull, 0x68);
        Special(Operation.Plp, Mode.Pull, 0x28);
        Special(Operation.Brk, Mode.Interrupt, 0x00);

        return table;
    }
}
