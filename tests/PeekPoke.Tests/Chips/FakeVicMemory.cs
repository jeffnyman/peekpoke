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

    /// <summary>What the CPU has on the data bus, for a test to set.</summary>
    public byte CpuData { get; set; } = 0xFF;

    /// <summary>
    /// Every read the chip made with an address that changed partway
    /// through the cycle.
    /// </summary>
    public List<(ushort Early, ushort Late)> ChangingReads { get; } = [];

    public byte ReadVideo(ushort address) => Video[address & 0x3FFF];

    public byte ReadVideoChanging(ushort early, ushort late)
    {
        ChangingReads.Add((early, late));
        return Video[early & 0x3FFF];
    }

    public byte ReadColor(ushort index) => Color[index & 0x03FF];
}
