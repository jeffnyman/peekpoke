using PeekPoke.Cpu;

namespace PeekPoke.Tests.Cpu;

public sealed class Mos6502Tests
{
    [Fact]
    public void ResetLoadsTheProgramCounterFromTheResetVector()
    {
        var bus = new RecordingBus();
        bus.Load(0xFFFC, 0x00, 0xC0);
        var cpu = new Mos6502(bus);

        cpu.Reset();
        RunToBoundary(cpu);

        Assert.Equal(0xC000, cpu.PC);
    }

    [Fact]
    public void ResetTakesSevenCyclesAndNeverWrites()
    {
        var bus = new RecordingBus();
        var cpu = new Mos6502(bus);

        cpu.Reset();
        RunToBoundary(cpu);

        Assert.Equal(7, bus.Accesses.Count);
        Assert.DoesNotContain(bus.Accesses, access => access.IsWrite);
    }

    [Fact]
    public void ResetMovesTheStackPointerDownByThreeAndMasksInterrupts()
    {
        var bus = new RecordingBus();
        var cpu = new Mos6502(bus) { S = 0x00 };

        cpu.Reset();
        RunToBoundary(cpu);

        Assert.Equal(0xFD, cpu.S);
        Assert.Equal(0x04, cpu.P & 0x04);
    }

    [Fact]
    public void ResetAbandonsAnInstructionThatIsUnderway()
    {
        var bus = new RecordingBus();
        bus.Load(0x0000, 0xAD, 0x34, 0x12); // LDA $1234
        bus.Load(0xFFFC, 0x00, 0xC0);
        var cpu = new Mos6502(bus);

        cpu.Tick();
        cpu.Tick();
        cpu.Reset();
        RunToBoundary(cpu);

        Assert.Equal(0xC000, cpu.PC);
    }

    [Fact]
    public void RunsASmallProgram()
    {
        var bus = new RecordingBus();
        bus.Load(0xFFFC, 0x00, 0xC0);
        bus.Load(
            0xC000,
            0xA9, 0x05,        // LDA #$05
            0x18,              // CLC
            0x69, 0x03,        // ADC #$03
            0x8D, 0x00, 0x02); // STA $0200
        var cpu = new Mos6502(bus);
        cpu.Reset();
        RunToBoundary(cpu);
        bus.Accesses.Clear();

        for (var instruction = 0; instruction < 4; instruction++)
        {
            RunToBoundary(cpu);
        }

        Assert.Equal(0x08, bus.Memory[0x0200]);
        Assert.Equal(0xC008, cpu.PC);
        Assert.Equal(2 + 2 + 2 + 4, bus.Accesses.Count);
    }

    [Fact]
    public void StatusAlwaysReadsWithBitFiveSetAndBreakClear()
    {
        var cpu = new Mos6502(new RecordingBus()) { P = 0xFF };

        Assert.Equal(0xEF, cpu.P);

        cpu.P = 0x00;

        Assert.Equal(0x20, cpu.P);
    }

    [Fact]
    public void JamOpcodeLocksTheCpuUntilReset()
    {
        var bus = new RecordingBus();
        bus.Load(0x0000, 0x02);
        bus.Load(0xFFFC, 0x00, 0xC0);
        bus.Load(0xC000, 0xEA); // NOP
        var cpu = new Mos6502(bus);

        for (var cycle = 0; cycle < 100; cycle++)
        {
            cpu.Tick();
        }

        Assert.True(cpu.IsJammed);
        Assert.False(cpu.AtInstructionBoundary);
        Assert.Equal(new BusAccess(0xFFFF, 0x00, IsWrite: false), bus.Accesses[^1]);

        cpu.Reset();
        RunToBoundary(cpu);
        RunToBoundary(cpu);

        Assert.False(cpu.IsJammed);
        Assert.Equal(0xC001, cpu.PC);
    }

    private static void RunToBoundary(Mos6502 cpu)
    {
        do
        {
            cpu.Tick();
        }
        while (!cpu.AtInstructionBoundary);
    }
}
