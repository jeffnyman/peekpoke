using PeekPoke.Chips;

namespace PeekPoke.Tests.Chips;

/// <summary>
/// A plain 16K of RAM plus color RAM for the video chip to read, with no
/// character ROM in the way, so a test can put anything anywhere.
/// </summary>
internal sealed class FakeVicMemory : IVicMemory
{
    public byte[] Video { get; } = new byte[0x4000];

    public byte[] Color { get; } = new byte[0x0400];

    public byte ReadVideo(ushort address) => Video[address & 0x3FFF];

    public byte ReadColor(ushort index) => Color[index & 0x03FF];
}
