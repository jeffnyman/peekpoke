namespace PeekPoke.Cpu;

public sealed partial class Mos6502
{
    private enum Operation : byte
    {
        Adc, And, Asl, Bcc, Bcs, Beq, Bit, Bmi, Bne, Bpl, Brk, Bvc, Bvs,
        Clc, Cld, Cli, Clv, Cmp, Cpx, Cpy, Dec, Dex, Dey, Eor, Inc, Inx, Iny,
        Jmp, Jsr, Lda, Ldx, Ldy, Lsr, Nop, Ora, Pha, Php, Pla, Plp, Rol, Ror,
        Rti, Rts, Sbc, Sec, Sed, Sei, Sta, Stx, Sty, Tax, Tay, Tsx, Txa, Txs, Tya,

        // Undocumented.
        Alr, Anc, Ane, Arr, Dcp, Isc, Jam, Las, Lax, Lxa, Rla, Rra, Sax, Sbx,
        Sha, Shx, Shy, Slo, Sre, Tas,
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
        Jam,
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

        AddUndocumented(table);

        return table;
    }

    // None of these were designed. They're what falls out of the decoding
    // logic when it's handed an opcode nobody planned for, and plenty of
    // software came to depend on them anyway.
    private static void AddUndocumented(Instruction[] table)
    {
        void Add(Operation operation, Mode mode, Access access, params byte[] opcodes)
        {
            foreach (var opcode in opcodes)
            {
                table[opcode] = new Instruction(operation, mode, access);
            }
        }

        void AddForms(Operation operation, Access access, params (Mode Mode, byte Opcode)[] forms)
        {
            foreach (var (mode, opcode) in forms)
            {
                table[opcode] = new Instruction(operation, mode, access);
            }
        }

        // A read-modify-write glued to a second operation on the accumulator.
        AddForms(Operation.Slo, Access.ReadModifyWrite,
            (Mode.ZeroPage, 0x07), (Mode.ZeroPageX, 0x17), (Mode.Absolute, 0x0F), (Mode.AbsoluteX, 0x1F),
            (Mode.AbsoluteY, 0x1B), (Mode.IndexedIndirect, 0x03), (Mode.IndirectIndexed, 0x13));
        AddForms(Operation.Rla, Access.ReadModifyWrite,
            (Mode.ZeroPage, 0x27), (Mode.ZeroPageX, 0x37), (Mode.Absolute, 0x2F), (Mode.AbsoluteX, 0x3F),
            (Mode.AbsoluteY, 0x3B), (Mode.IndexedIndirect, 0x23), (Mode.IndirectIndexed, 0x33));
        AddForms(Operation.Sre, Access.ReadModifyWrite,
            (Mode.ZeroPage, 0x47), (Mode.ZeroPageX, 0x57), (Mode.Absolute, 0x4F), (Mode.AbsoluteX, 0x5F),
            (Mode.AbsoluteY, 0x5B), (Mode.IndexedIndirect, 0x43), (Mode.IndirectIndexed, 0x53));
        AddForms(Operation.Rra, Access.ReadModifyWrite,
            (Mode.ZeroPage, 0x67), (Mode.ZeroPageX, 0x77), (Mode.Absolute, 0x6F), (Mode.AbsoluteX, 0x7F),
            (Mode.AbsoluteY, 0x7B), (Mode.IndexedIndirect, 0x63), (Mode.IndirectIndexed, 0x73));
        AddForms(Operation.Dcp, Access.ReadModifyWrite,
            (Mode.ZeroPage, 0xC7), (Mode.ZeroPageX, 0xD7), (Mode.Absolute, 0xCF), (Mode.AbsoluteX, 0xDF),
            (Mode.AbsoluteY, 0xDB), (Mode.IndexedIndirect, 0xC3), (Mode.IndirectIndexed, 0xD3));
        AddForms(Operation.Isc, Access.ReadModifyWrite,
            (Mode.ZeroPage, 0xE7), (Mode.ZeroPageX, 0xF7), (Mode.Absolute, 0xEF), (Mode.AbsoluteX, 0xFF),
            (Mode.AbsoluteY, 0xFB), (Mode.IndexedIndirect, 0xE3), (Mode.IndirectIndexed, 0xF3));

        // Loads and stores that involve A and X together.
        AddForms(Operation.Lax, Access.Read,
            (Mode.ZeroPage, 0xA7), (Mode.ZeroPageY, 0xB7), (Mode.Absolute, 0xAF), (Mode.AbsoluteY, 0xBF),
            (Mode.IndexedIndirect, 0xA3), (Mode.IndirectIndexed, 0xB3));
        AddForms(Operation.Sax, Access.Write,
            (Mode.ZeroPage, 0x87), (Mode.ZeroPageY, 0x97), (Mode.Absolute, 0x8F), (Mode.IndexedIndirect, 0x83));

        // Immediate-mode oddities, including a second copy of SBC.
        Add(Operation.Anc, Mode.Immediate, Access.Read, 0x0B, 0x2B);
        Add(Operation.Alr, Mode.Immediate, Access.Read, 0x4B);
        Add(Operation.Arr, Mode.Immediate, Access.Read, 0x6B);
        Add(Operation.Sbx, Mode.Immediate, Access.Read, 0xCB);
        Add(Operation.Sbc, Mode.Immediate, Access.Read, 0xEB);

        // The unstable ones. On real hardware their results can depend on
        // the individual chip, its temperature, and what else is on the bus.
        // What's here is the behavior that's most commonly observed.
        Add(Operation.Ane, Mode.Immediate, Access.Read, 0x8B);
        Add(Operation.Lxa, Mode.Immediate, Access.Read, 0xAB);
        Add(Operation.Las, Mode.AbsoluteY, Access.Read, 0xBB);
        Add(Operation.Tas, Mode.AbsoluteY, Access.Write, 0x9B);
        Add(Operation.Shx, Mode.AbsoluteY, Access.Write, 0x9E);
        Add(Operation.Shy, Mode.AbsoluteX, Access.Write, 0x9C);
        AddForms(Operation.Sha, Access.Write,
            (Mode.AbsoluteY, 0x9F), (Mode.IndirectIndexed, 0x93));

        // NOPs of every size. The ones with an operand still go through the
        // motions of fetching it.
        Add(Operation.Nop, Mode.Implied, Access.None, 0x1A, 0x3A, 0x5A, 0x7A, 0xDA, 0xFA);
        Add(Operation.Nop, Mode.Immediate, Access.Read, 0x80, 0x82, 0x89, 0xC2, 0xE2);
        Add(Operation.Nop, Mode.ZeroPage, Access.Read, 0x04, 0x44, 0x64);
        Add(Operation.Nop, Mode.ZeroPageX, Access.Read, 0x14, 0x34, 0x54, 0x74, 0xD4, 0xF4);
        Add(Operation.Nop, Mode.Absolute, Access.Read, 0x0C);
        Add(Operation.Nop, Mode.AbsoluteX, Access.Read, 0x1C, 0x3C, 0x5C, 0x7C, 0xDC, 0xFC);

        // And the twelve that lock the CPU up until it's reset.
        Add(Operation.Jam, Mode.Jam, Access.None,
            0x02, 0x12, 0x22, 0x32, 0x42, 0x52, 0x62, 0x72, 0x92, 0xB2, 0xD2, 0xF2);
    }
}
