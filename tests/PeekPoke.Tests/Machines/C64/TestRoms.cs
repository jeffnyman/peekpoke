using PeekPoke.Machines.C64;

namespace PeekPoke.Tests.Machines.C64;

/// <summary>
/// Stand-in ROMs for tests that care about where a ROM shows up rather than
/// what's in it. Each one is filled with a single recognizable byte.
/// </summary>
internal static class TestRoms
{
    public const byte BasicFill = 0xBA;
    public const byte KernalFill = 0xEA;
    public const byte CharacterFill = 0xC4;

    public static C64RomSet Create() => new(
        Filled(C64RomSet.BasicSize, BasicFill),
        Filled(C64RomSet.KernalSize, KernalFill),
        Filled(C64RomSet.CharacterSize, CharacterFill));

    public static byte[] Filled(int size, byte value)
    {
        var image = new byte[size];
        Array.Fill(image, value);
        return image;
    }
}
