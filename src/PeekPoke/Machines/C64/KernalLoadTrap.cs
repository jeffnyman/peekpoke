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
/// that table is its contract with the outside world. LOAD is the one at
/// $FFD5. This watches for the CPU arriving there, and if the load is from
/// a device it's standing in for, it does the load itself and returns to
/// the caller as the KERNAL would have.
/// </para>
/// <para>
/// Which file and which device aren't passed to LOAD. A program sets them
/// up beforehand, and the KERNAL keeps them in five fixed places near the
/// bottom of memory. The well-behaved way to set them is to call SETLFS and
/// SETNAM. But those places are in every published memory map of the
/// machine, and plenty of programs skip the calls and write to them
/// directly. So that's where this reads them from, at the moment of the
/// load, which gets the right answer however they were set.
/// </para>
/// <para>
/// A load leaves something behind in the same way. The address just past
/// the last byte loaded comes back in X and Y, and the KERNAL also leaves
/// it at $AE/$AF, another of those published places. Programs that unpack
/// themselves when they start often pick it up from there to find out
/// where they end, so this puts it there too.
/// </para>
/// <para>
/// That makes those locations ($B7, $B9, $BA and $BB/$BC read, $AE/$AF
/// written), along with the LOAD entry point, the whole of what this needs
/// from a KERNAL. It never looks at the KERNAL's code or at any other
/// address inside the ROM.
/// </para>
/// </remarks>
internal sealed class KernalLoadTrap
{
    private const ushort Load = 0xFFD5;

    // Where the KERNAL keeps what SETNAM and SETLFS were told.
    private const int NameLength = 0xB7;
    private const int SecondaryAddress = 0xB9;
    private const int Device = 0xBA;
    private const int NameAddress = 0xBB;

    // Where the KERNAL leaves the address just past the end of a load.
    private const int EndAddress = 0xAE;

    private const byte DiskDevice = 8;
    private const byte FileNotFound = 4;
    private const byte CarryFlag = 0x01;

    private readonly Mos6502 _cpu;
    private readonly C64Memory _memory;

    public KernalLoadTrap(Mos6502 cpu, C64Memory memory)
    {
        _cpu = cpu;
        _memory = memory;
    }

    public IFileSource? Source { get; set; }

    // Called before each CPU cycle. Only acts when the CPU is about to
    // start an instruction at the LOAD entry point, with the KERNAL
    // actually switched in. A program that has put RAM there is running its
    // own code, and that's none of this trap's business.
    public void Check()
    {
        if (_cpu.PC != Load || Source is null || !_cpu.AtInstructionBoundary || !_memory.KernalVisible)
        {
            return;
        }

        if (_memory.Ram[Device] == DiskDevice)
        {
            LoadFile(Source);
        }
    }

    private void LoadFile(IFileSource source)
    {
        var nameAddress = _memory.Ram[NameAddress] | (_memory.Ram[NameAddress + 1] << 8);
        var name = new byte[_memory.Ram[NameLength]];
        for (var index = 0; index < name.Length; index++)
        {
            name[index] = _memory.Ram[(ushort)(nameAddress + index)];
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
        var start = _memory.Ram[SecondaryAddress] == 0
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
        // byte loaded, and the same address left in memory.
        var end = (ushort)(start + file.Data.Length);
        _cpu.X = (byte)end;
        _cpu.Y = (byte)(end >> 8);
        _memory.Ram[EndAddress] = (byte)end;
        _memory.Ram[EndAddress + 1] = (byte)(end >> 8);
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
