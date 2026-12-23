using PeekPoke.Cpu;
using PeekPoke.Media;

namespace PeekPoke.Machines.C64;

/// <summary>
/// Loads files straight into memory when a program asks the KERNAL for
/// them, standing in for a disk drive.
/// </summary>
/// <remarks>
/// <para>
/// The KERNAL publishes a table of entry points at the top of memory, and
/// that table is its contract with the outside world. Loading a file takes
/// three calls: SETLFS at $FFBA to say which device, SETNAM at $FFBD to say
/// which file, and LOAD at $FFD5 to do it. Everything goes in and comes out
/// through CPU registers.
/// </para>
/// <para>
/// This watches the CPU arrive at those three addresses. For the first two
/// it only takes note of the registers and lets the KERNAL carry on. For
/// LOAD, if the device is one it's standing in for, it does the load itself
/// and returns to the caller as the KERNAL would have.
/// </para>
/// <para>
/// It never looks at anything inside the KERNAL: not its code, and not
/// where it keeps its notes in memory. That means it works the same with
/// any KERNAL that honors the published table.
/// </para>
/// </remarks>
internal sealed class KernalLoadTrap
{
    private const ushort SetLfs = 0xFFBA;
    private const ushort SetNam = 0xFFBD;
    private const ushort Load = 0xFFD5;

    private const byte DiskDevice = 8;
    private const byte FileNotFound = 4;
    private const byte CarryFlag = 0x01;

    private readonly Mos6502 _cpu;
    private readonly C64Memory _memory;

    private byte _device;
    private byte _secondaryAddress;
    private byte _nameLength;
    private ushort _nameAddress;

    public KernalLoadTrap(Mos6502 cpu, C64Memory memory)
    {
        _cpu = cpu;
        _memory = memory;
    }

    public IFileSource? Source { get; set; }

    // Called before each CPU cycle. Only acts when the CPU is about to
    // start an instruction at one of the three entry points, with the
    // KERNAL actually switched in. A program that has put RAM there is
    // running its own code, and that's none of this trap's business.
    public void Check()
    {
        if (_cpu.PC < SetLfs || !_cpu.AtInstructionBoundary || !_memory.Port.HiRam)
        {
            return;
        }

        switch (_cpu.PC)
        {
            case SetLfs:
                _device = _cpu.X;
                _secondaryAddress = _cpu.Y;
                break;

            case SetNam:
                _nameLength = _cpu.A;
                _nameAddress = (ushort)(_cpu.X | (_cpu.Y << 8));
                break;

            case Load when Source is not null && _device == DiskDevice:
                LoadFile(Source);
                break;
        }
    }

    private void LoadFile(IFileSource source)
    {
        var name = new byte[_nameLength];
        for (var index = 0; index < name.Length; index++)
        {
            name[index] = _memory.Ram[(ushort)(_nameAddress + index)];
        }

        var file = source.Find(name);
        if (file is null)
        {
            // The KERNAL reports failure with the carry flag set and an
            // error number in A.
            _cpu.A = FileNotFound;
            _cpu.P |= CarryFlag;
            ReturnToCaller();
            return;
        }

        // A secondary address of zero means "put it where I say", and the
        // caller says in X and Y. Anything else means "put it where the
        // file says".
        var start = _secondaryAddress == 0
            ? (ushort)(_cpu.X | (_cpu.Y << 8))
            : file.LoadAddress;

        // A nonzero A asks for a verify, which compares and changes nothing.
        if (_cpu.A == 0)
        {
            var address = start;
            foreach (var value in file.Data)
            {
                _memory.Write(address++, value);
            }
        }

        // Success is carry clear, with X and Y pointing just past the last
        // byte loaded.
        var end = (ushort)(start + file.Data.Length);
        _cpu.X = (byte)end;
        _cpu.Y = (byte)(end >> 8);
        _cpu.P &= unchecked((byte)~CarryFlag);
        ReturnToCaller();
    }

    // Does what the RTS at the end of the KERNAL's routine would have done:
    // pulls the return address off the stack and carries on after it.
    private void ReturnToCaller()
    {
        var low = _memory.Ram[0x0100 | ++_cpu.S];
        var high = _memory.Ram[0x0100 | ++_cpu.S];
        _cpu.PC = (ushort)((low | (high << 8)) + 1);
    }
}
