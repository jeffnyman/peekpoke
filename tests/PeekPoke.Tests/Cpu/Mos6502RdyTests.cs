using PeekPoke.Cpu;

namespace PeekPoke.Tests.Cpu;

/// <summary>
/// The RDY line, which is how the video chip makes the CPU wait while it
/// borrows the bus.
/// </summary>
public sealed class Mos6502RdyTests
{
    private const ushort Program = 0xC000;

    [Fact]
    public void CpuWaitsWhileRdyIsLow()
    {
        var (cpu, bus) = Start(0xA9, 0x42); // LDA #$42

        cpu.RdyLine = false;
        Run(cpu, 10);

        Assert.Equal(Program, cpu.PC);
        Assert.Equal(0x00, cpu.A);
    }

    // A held CPU isn't idle. It keeps doing the read it's stuck on, which
    // is what leaves that byte sitting on the data bus for the video chip
    // to pick up.
    [Fact]
    public void CpuHeldBetweenInstructionsKeepsReadingTheNextOpcode()
    {
        var (cpu, bus) = Start(0xA9, 0x42); // LDA #$42

        cpu.RdyLine = false;
        Run(cpu, 10);

        Assert.Equal(10, bus.Accesses.Count);
        Assert.All(bus.Accesses, access => Assert.Equal(new BusAccess(Program, 0xA9, IsWrite: false), access));
    }

    [Fact]
    public void CpuCarriesOnFromWhereItStoppedWhenRdyComesBack()
    {
        var (cpu, _) = Start(0xA9, 0x42); // LDA #$42

        cpu.RdyLine = false;
        Run(cpu, 10);
        cpu.RdyLine = true;
        Run(cpu, 2);

        Assert.Equal(0x42, cpu.A);
        Assert.True(cpu.AtInstructionBoundary);
    }

    [Fact]
    public void CpuCanBeStoppedInTheMiddleOfAnInstruction()
    {
        var (cpu, bus) = Start(0xAD, 0x34, 0x12); // LDA $1234
        bus.Memory[0x1234] = 0x99;

        Run(cpu, 2);
        cpu.RdyLine = false;
        Run(cpu, 10);

        Assert.Equal(0x00, cpu.A);
        Assert.Equal(2, bus.Accesses.Count);

        cpu.RdyLine = true;
        Run(cpu, 2);

        Assert.Equal(0x99, cpu.A);
        Assert.Equal(4, bus.Accesses.Count);
    }

    [Fact]
    public void WriteGoesThroughEvenWithRdyLow()
    {
        var (cpu, bus) = Start(0x8D, 0x34, 0x12, 0xEA); // STA $1234, NOP
        cpu.A = 0x77;

        // Three cycles of reading, then the write.
        Run(cpu, 3);
        cpu.RdyLine = false;
        Run(cpu, 10);

        Assert.Equal(0x77, bus.Memory[0x1234]);

        // And then it stops, at the fetch of the next instruction.
        Assert.Single(bus.Accesses, access => access.IsWrite);
        Assert.All(bus.Accesses.Skip(4), access => Assert.Equal(new BusAccess(Program + 3, 0xEA, IsWrite: false), access));
        Assert.Equal(Program + 3, cpu.PC);
    }

    // INC writes twice in a row: the old value back, then the new one.
    [Fact]
    public void BackToBackWritesAllGoThrough()
    {
        var (cpu, bus) = Start(0xEE, 0x34, 0x12); // INC $1234
        bus.Memory[0x1234] = 0x10;

        Run(cpu, 4);
        cpu.RdyLine = false;
        Run(cpu, 10);

        Assert.Equal(0x11, bus.Memory[0x1234]);
        Assert.Equal(2, bus.Accesses.Count(access => access.IsWrite));
        Assert.Equal(Program + 3, cpu.PC);
    }

    // The longest run of writes there is: an interrupt pushing the return
    // address and the status. This is why three cycles' notice is enough.
    [Fact]
    public void ThreeWritesInARowIsTheMostThereCanBe()
    {
        var (cpu, bus) = Start(0x00); // BRK
        bus.Load(0xFFFE, 0x00, 0xD0);

        Run(cpu, 2);
        cpu.RdyLine = false;
        Run(cpu, 10);

        Assert.Equal(5, bus.Accesses.Count);
        Assert.True(bus.Accesses.Skip(2).All(access => access.IsWrite));
        Assert.False(cpu.WritesNextCycle);
    }

    [Fact]
    public void ReadCycleBeforeAWriteStillWaits()
    {
        var (cpu, bus) = Start(0x8D, 0x34, 0x12); // STA $1234
        cpu.A = 0x77;

        Run(cpu, 1);
        cpu.RdyLine = false;
        Run(cpu, 10);

        Assert.Equal(0x00, bus.Memory[0x1234]);
        Assert.Single(bus.Accesses);
    }

    [Fact]
    public void InterruptThatArrivesWhileWaitingIsTakenAfterwards()
    {
        var (cpu, bus) = Start(0xEA, 0xEA, 0xEA);
        bus.Load(0xFFFA, 0x00, 0xE0);

        cpu.RdyLine = false;
        cpu.NmiLine = true;
        Run(cpu, 5);
        cpu.NmiLine = false;
        cpu.RdyLine = true;

        // It finishes the instruction it was on, then goes to the handler.
        Run(cpu, 2 + 7);

        Assert.Equal(0xE000, cpu.PC);
    }

    private static (Mos6502 Cpu, RecordingBus Bus) Start(params byte[] program)
    {
        var bus = new RecordingBus();
        bus.Load(0xFFFC, (byte)(Program & 0xFF), (byte)(Program >> 8));
        bus.Load(Program, program);
        var cpu = new Mos6502(bus);
        cpu.Reset();
        Run(cpu, 7);
        cpu.P = 0x00;
        bus.Accesses.Clear();
        return (cpu, bus);
    }

    private static void Run(Mos6502 cpu, int cycles)
    {
        for (var cycle = 0; cycle < cycles; cycle++)
        {
            cpu.Tick();
        }
    }
}
