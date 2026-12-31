using PeekPoke.Peripherals;

namespace PeekPoke.Tests.Peripherals;

/// <summary>
/// The machine's side of the expansion port, for tests of things that
/// plug into it: 64K of memory, a bus that's free unless a test says
/// otherwise, and a note of every address written.
/// </summary>
internal sealed class FakeExpansionPort : IExpansionPort
{
    public byte[] Ram { get; } = new byte[0x10000];

    public List<ushort> Written { get; } = [];

    public bool BusAvailable { get; set; } = true;

    public bool BusTaken { get; set; }

    public byte Read(ushort address) => Ram[address];

    public void Write(ushort address, byte value)
    {
        Ram[address] = value;
        Written.Add(address);
    }
}
