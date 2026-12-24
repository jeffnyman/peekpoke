using PeekPoke.Cpu;

namespace PeekPoke.Tests.Cpu;

/// <summary>
/// The single-step suite runs one instruction at a time, so it has nothing
/// to say about interrupts. These tests cover that ground by hand, with most
/// of the attention on exactly when an interrupt gets recognized.
/// </summary>
public sealed class Mos6502InterruptTests
{
    private const ushort Program = 0xC000;
    private const ushort IrqHandler = 0xD000;
    private const ushort NmiHandler = 0xE000;

    private const byte Nop = 0xEA;
    private const byte FlagInterruptDisable = 0x04;
    private const byte FlagBreak = 0x10;

    [Fact]
    public void IrqIsTakenWhenTheCurrentInstructionEnds()
    {
        var (cpu, bus) = Start(Nop, Nop);
        cpu.P = 0x00;

        cpu.IrqLine = true;
        RunToBoundary(cpu);
        var cycles = RunToBoundary(cpu);

        Assert.Equal(IrqHandler, cpu.PC);
        Assert.Equal(7, cycles);
        Assert.Equal(FlagInterruptDisable, cpu.P & FlagInterruptDisable);
    }

    [Fact]
    public void IrqPushesTheReturnAddressAndStatusWithBreakClear()
    {
        var (cpu, bus) = Start(Nop, Nop);
        cpu.P = 0x00;

        cpu.IrqLine = true;
        RunToBoundary(cpu);
        RunToBoundary(cpu);

        Assert.Equal(0xFA, cpu.S);
        Assert.Equal(0xC0, bus.Memory[0x01FD]);
        Assert.Equal(0x01, bus.Memory[0x01FC]);
        Assert.Equal(0x20, bus.Memory[0x01FB]);
    }

    [Fact]
    public void IrqIsIgnoredWhileInterruptsAreDisabled()
    {
        var (cpu, _) = Start(Nop, Nop);

        cpu.IrqLine = true;
        RunToBoundary(cpu);
        RunToBoundary(cpu);

        Assert.Equal(Program + 2, cpu.PC);
    }

    [Fact]
    public void IrqArrivingOnAnInstructionsLastCycleWaitsForTheNextOne()
    {
        var (cpu, _) = Start(Nop, Nop);
        cpu.P = 0x00;

        cpu.Tick();
        cpu.IrqLine = true;
        cpu.Tick();
        RunToBoundary(cpu);

        Assert.Equal(Program + 2, cpu.PC);

        RunToBoundary(cpu);

        Assert.Equal(IrqHandler, cpu.PC);
    }

    [Fact]
    public void IrqThatGoesAwayBeforeItIsRecognizedIsNeverTaken()
    {
        var (cpu, _) = Start(Nop, Nop, Nop);
        cpu.P = 0x00;

        cpu.Tick();
        cpu.IrqLine = true;
        cpu.Tick();
        cpu.IrqLine = false;
        RunToBoundary(cpu);
        RunToBoundary(cpu);

        Assert.Equal(Program + 3, cpu.PC);
    }

    [Fact]
    public void NmiIsTakenEvenWhileInterruptsAreDisabled()
    {
        var (cpu, _) = Start(Nop, Nop);

        cpu.NmiLine = true;
        RunToBoundary(cpu);
        var cycles = RunToBoundary(cpu);

        Assert.Equal(NmiHandler, cpu.PC);
        Assert.Equal(7, cycles);
    }

    [Fact]
    public void NmiFiresOncePerEdgeHoweverLongTheLineIsHeld()
    {
        var (cpu, _) = Start(Nop, Nop);

        cpu.NmiLine = true;
        RunToBoundary(cpu);
        RunToBoundary(cpu);
        RunToBoundary(cpu);
        RunToBoundary(cpu);

        Assert.Equal(NmiHandler + 2, cpu.PC);

        cpu.NmiLine = false;
        RunToBoundary(cpu);
        cpu.NmiLine = true;
        RunToBoundary(cpu);
        RunToBoundary(cpu);

        Assert.Equal(NmiHandler, cpu.PC);
    }

    [Fact]
    public void NmiPulseShorterThanAnInstructionIsStillRemembered()
    {
        var (cpu, _) = Start(0xAD, 0x00, 0x02, Nop); // LDA $0200

        cpu.Tick();
        cpu.NmiLine = true;
        cpu.Tick();
        cpu.NmiLine = false;
        RunToBoundary(cpu);
        RunToBoundary(cpu);

        Assert.Equal(NmiHandler, cpu.PC);
    }

    [Fact]
    public void CliLetsOneMoreInstructionRunBeforeAWaitingIrq()
    {
        var (cpu, _) = Start(0x58, Nop, Nop); // CLI

        cpu.IrqLine = true;
        RunToBoundary(cpu);
        RunToBoundary(cpu);

        Assert.Equal(Program + 2, cpu.PC);

        RunToBoundary(cpu);

        Assert.Equal(IrqHandler, cpu.PC);
    }

    [Fact]
    public void SeiDoesNotStopAnIrqThatWasAlreadyWaiting()
    {
        var (cpu, bus) = Start(0x78, Nop); // SEI
        cpu.P = 0x00;

        cpu.IrqLine = true;
        RunToBoundary(cpu);
        RunToBoundary(cpu);

        Assert.Equal(IrqHandler, cpu.PC);
        Assert.Equal(FlagInterruptDisable, bus.Memory[0x01FB] & FlagInterruptDisable);
    }

    [Fact]
    public void TakenBranchOnTheSamePageDelaysAnIrqThatArrivesMidBranch()
    {
        var (cpu, _) = Start(0xD0, 0x00, Nop, Nop); // BNE to the next instruction
        cpu.P = 0x00;

        cpu.Tick();
        cpu.IrqLine = true;
        cpu.Tick();
        cpu.Tick();

        Assert.True(cpu.AtInstructionBoundary);
        Assert.Equal(Program + 2, cpu.PC);

        RunToBoundary(cpu);

        Assert.Equal(Program + 3, cpu.PC);

        RunToBoundary(cpu);

        Assert.Equal(IrqHandler, cpu.PC);
    }

    [Fact]
    public void OrdinaryThreeCycleInstructionTakesThatSameIrqRightAway()
    {
        var (cpu, _) = Start(0xA5, 0x10, Nop, Nop); // LDA $10
        cpu.P = 0x00;

        cpu.Tick();
        cpu.IrqLine = true;
        cpu.Tick();
        cpu.Tick();

        Assert.True(cpu.AtInstructionBoundary);

        RunToBoundary(cpu);

        Assert.Equal(IrqHandler, cpu.PC);
    }

    [Fact]
    public void TakenBranchOnTheSamePageStillTakesAnIrqThatArrivedBeforeIt()
    {
        var (cpu, _) = Start(0xD0, 0x00, Nop, Nop); // BNE to the next instruction
        cpu.P = 0x00;

        cpu.IrqLine = true;
        RunToBoundary(cpu);
        RunToBoundary(cpu);

        Assert.Equal(IrqHandler, cpu.PC);
    }

    [Fact]
    public void BranchThatCrossesAPageChecksForInterruptsAgainOnItsLastCycle()
    {
        var bus = new RecordingBus();
        LoadVectors(bus, reset: 0xC0FD);
        bus.Load(0xC0FD, 0xD0, 0x01); // BNE from $C0FF to $C100
        bus.Load(0xC100, Nop, Nop);
        var cpu = new Mos6502(bus);
        cpu.Reset();
        RunToBoundary(cpu);
        cpu.P = 0x00;

        cpu.Tick();
        cpu.Tick();
        cpu.IrqLine = true;
        cpu.Tick();
        cpu.Tick();

        Assert.True(cpu.AtInstructionBoundary);
        Assert.Equal(0xC100, cpu.PC);

        RunToBoundary(cpu);

        Assert.Equal(IrqHandler, cpu.PC);
    }

    [Fact]
    public void NmiArrivingDuringBrkTakesOverItsVector()
    {
        var (cpu, bus) = Start(0x00, Nop); // BRK

        cpu.Tick();
        cpu.NmiLine = true;
        RunToBoundary(cpu);

        // It lands in the NMI handler, but what got pushed still says BRK.
        Assert.Equal(NmiHandler, cpu.PC);
        Assert.Equal(FlagBreak, bus.Memory[0x01FB] & FlagBreak);
        Assert.Equal(0xC0, bus.Memory[0x01FD]);
        Assert.Equal(0x02, bus.Memory[0x01FC]);

        // And the NMI counts as handled. It doesn't fire a second time.
        RunToBoundary(cpu);
        RunToBoundary(cpu);

        Assert.Equal(NmiHandler + 2, cpu.PC);
    }

    // The vector is picked as the status is pushed, on the fifth cycle, from
    // what the CPU had seen by the end of the fourth. The line here is
    // raised going into a cycle and noticed at the end of it.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void NmiNoticedByTheFourthCycleOfBrkTakesOverItsVector(int cyclesBeforeNmi)
    {
        var (cpu, _) = Start(0x00, Nop); // BRK

        for (var cycle = 0; cycle < cyclesBeforeNmi; cycle++)
        {
            cpu.Tick();
        }

        cpu.NmiLine = true;
        RunToBoundary(cpu);

        Assert.Equal(NmiHandler, cpu.PC);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void NmiNoticedAnyLaterWaitsUntilBrkHasReachedItsOwnHandler(int cyclesBeforeNmi)
    {
        var (cpu, bus) = Start(0x00, Nop); // BRK

        for (var cycle = 0; cycle < cyclesBeforeNmi; cycle++)
        {
            cpu.Tick();
        }

        cpu.NmiLine = true;
        RunToBoundary(cpu);

        // BRK finishes as itself and its handler gets one instruction in.
        Assert.Equal(IrqHandler, cpu.PC);

        RunToBoundary(cpu);
        RunToBoundary(cpu);

        // Then the NMI, which interrupted the handler, not the BRK: the
        // return address is inside the handler and break isn't set.
        Assert.Equal(NmiHandler, cpu.PC);
        Assert.Equal(0xD0, bus.Memory[0x01FA]);
        Assert.Equal(0x01, bus.Memory[0x01F9]);
        Assert.Equal(0, bus.Memory[0x01F8] & FlagBreak);
    }

    [Fact]
    public void BrkOnItsOwnGoesThroughTheIrqVectorWithBreakSet()
    {
        var (cpu, bus) = Start(0x00, Nop); // BRK

        RunToBoundary(cpu);

        Assert.Equal(IrqHandler, cpu.PC);
        Assert.Equal(FlagBreak, bus.Memory[0x01FB] & FlagBreak);
    }

    [Fact]
    public void FirstInstructionOfAHandlerRunsBeforeAnotherInterruptIsTaken()
    {
        var (cpu, _) = Start(Nop, Nop);
        cpu.P = 0x00;

        cpu.IrqLine = true;
        RunToBoundary(cpu);
        for (var cycle = 0; cycle < 6; cycle++)
        {
            cpu.Tick();
        }

        cpu.IrqLine = false;
        cpu.NmiLine = true;
        cpu.Tick();

        Assert.True(cpu.AtInstructionBoundary);
        Assert.Equal(IrqHandler, cpu.PC);

        RunToBoundary(cpu);

        Assert.Equal(IrqHandler + 1, cpu.PC);

        RunToBoundary(cpu);

        Assert.Equal(NmiHandler, cpu.PC);
    }

    [Fact]
    public void RtiReturnsToWhereTheInterruptHappenedWithInterruptsBackOn()
    {
        var (cpu, bus) = Start(Nop, Nop, Nop);
        bus.Load(IrqHandler, 0x40); // RTI
        cpu.P = 0x00;

        cpu.IrqLine = true;
        RunToBoundary(cpu);
        RunToBoundary(cpu);
        cpu.IrqLine = false;
        RunToBoundary(cpu);

        Assert.Equal(Program + 1, cpu.PC);
        Assert.Equal(0, cpu.P & FlagInterruptDisable);
        Assert.Equal(0xFD, cpu.S);
    }

    [Fact]
    public void ResetForgetsAnNmiThatWasWaiting()
    {
        var (cpu, _) = Start(Nop, Nop, Nop);

        cpu.Tick();
        cpu.NmiLine = true;
        cpu.Tick();
        cpu.NmiLine = false;
        cpu.Reset();
        RunToBoundary(cpu);
        RunToBoundary(cpu);
        RunToBoundary(cpu);

        Assert.Equal(Program + 2, cpu.PC);
    }

    // Builds a machine with a program at $C000 and handlers full of NOPs,
    // then runs the reset sequence so the CPU is sitting at the first
    // instruction. Coming out of reset, interrupts are disabled and the
    // stack pointer is $FD.
    private static (Mos6502 Cpu, RecordingBus Bus) Start(params byte[] program)
    {
        var bus = new RecordingBus();
        LoadVectors(bus, reset: Program);
        bus.Load(Program, program);
        var cpu = new Mos6502(bus);
        cpu.Reset();
        RunToBoundary(cpu);
        return (cpu, bus);
    }

    private static void LoadVectors(RecordingBus bus, ushort reset)
    {
        LoadVector(bus, 0xFFFA, NmiHandler);
        LoadVector(bus, 0xFFFC, reset);
        LoadVector(bus, 0xFFFE, IrqHandler);
        bus.Load(IrqHandler, Nop, Nop, Nop, Nop);
        bus.Load(NmiHandler, Nop, Nop, Nop, Nop);
    }

    private static void LoadVector(RecordingBus bus, ushort vector, ushort target) =>
        bus.Load(vector, (byte)(target & 0xFF), (byte)(target >> 8));

    private static int RunToBoundary(Mos6502 cpu)
    {
        var cycles = 0;
        do
        {
            cpu.Tick();
            cycles++;
        }
        while (!cpu.AtInstructionBoundary);

        return cycles;
    }
}
