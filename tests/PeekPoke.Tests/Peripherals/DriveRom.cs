using PeekPoke.Peripherals;

namespace PeekPoke.Tests.Peripherals;

/// <summary>
/// Makes stand-in ROMs for the disk drive out of small hand-assembled
/// programs, so the drive's wiring can be tested without Commodore's ROM.
/// </summary>
internal static class DriveRom
{
    /// <summary>A ROM whose program does nothing but spin in place.</summary>
    public static byte[] Idle() => WithProgram(0x4C, 0x00, 0xC0); // JMP $C000

    /// <summary>
    /// A ROM with the given program at $C000, where the reset vector
    /// points. The interrupt vector points at $FF00, which holds
    /// INC $20 and RTI unless something else is put there.
    /// </summary>
    public static byte[] WithProgram(params byte[] program)
    {
        var rom = new byte[Drive1541.RomSize];
        program.CopyTo(rom, 0);
        byte[] handler = [0xE6, 0x20, 0x40]; // INC $20, RTI
        handler.CopyTo(rom, 0x3F00);
        rom[0x3FFC] = 0x00;
        rom[0x3FFD] = 0xC0;
        rom[0x3FFE] = 0x00;
        rom[0x3FFF] = 0xFF;
        return rom;
    }
}
