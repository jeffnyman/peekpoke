using PeekPoke.Cpu;

namespace PeekPoke.Tests.Cpu;

/// <summary>
/// The SO pin, which lets hardware set the overflow flag directly. A disk
/// drive uses it to tell its CPU that a byte has arrived.
/// </summary>
public sealed class Mos6502OverflowPinTests
{
    private const ushort Program = 0xC000;

    [Fact]
    public void ThePinSetsTheOverflowFlagAndNothingElse()
    {
        var cpu = new Mos6502(new RecordingBus()) { P = 0x00 };
        var before = cpu.P;

        cpu.SetOverflow();

        Assert.Equal(before | 0x40, cpu.P);
    }

    [Fact]
    public void AProgramSpinningOnTheFlagGetsOutWhenThePinIsPulsed()
    {
        var bus = new RecordingBus();
        bus.Load(
            Program,
            0xB8,        // CLV
            0x50, 0xFE,  // BVC * (wait here)
            0xA9, 0x42); // LDA #$42
        bus.Load(0xFFFC, 0x00, 0xC0);
        var cpu = new Mos6502(bus);
        cpu.Reset();

        Run(cpu, 100);
        Assert.Equal(0x00, cpu.A);

        cpu.SetOverflow();
        Run(cpu, 10);
        Assert.Equal(0x42, cpu.A);
    }

    private static void Run(Mos6502 cpu, int cycles)
    {
        for (var i = 0; i < cycles; i++)
        {
            cpu.Tick();
        }
    }
}
