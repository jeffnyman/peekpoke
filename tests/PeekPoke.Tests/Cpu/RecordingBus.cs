using PeekPoke.Cpu;

namespace PeekPoke.Tests.Cpu;

/// <summary>
/// 64K of plain RAM that remembers every access made to it, in order.
/// </summary>
internal sealed class RecordingBus : IBus
{
    public byte[] Memory { get; } = new byte[0x10000];

    public List<BusAccess> Accesses { get; } = [];

    public byte Read(ushort address)
    {
        var value = Memory[address];
        Accesses.Add(new BusAccess(address, value, IsWrite: false));
        return value;
    }

    public void Write(ushort address, byte value)
    {
        Memory[address] = value;
        Accesses.Add(new BusAccess(address, value, IsWrite: true));
    }

    public void Load(ushort address, params byte[] bytes) => bytes.CopyTo(Memory, address);
}

internal readonly record struct BusAccess(ushort Address, byte Value, bool IsWrite)
{
    public override string ToString() => $"{(IsWrite ? "write" : "read")} ${Address:X4}=${Value:X2}";
}
