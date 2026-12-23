using PeekPoke.Chips;

namespace PeekPoke.Tests.Chips;

public sealed class CiaTests
{
    private const ushort PortA = 0x0;
    private const ushort PortB = 0x1;
    private const ushort DirectionA = 0x2;
    private const ushort DirectionB = 0x3;
    private const ushort TimerALow = 0x4;
    private const ushort TimerAHigh = 0x5;
    private const ushort TimerBLow = 0x6;
    private const ushort TimerBHigh = 0x7;
    private const ushort Tenths = 0x8;
    private const ushort Seconds = 0x9;
    private const ushort Minutes = 0xA;
    private const ushort Hours = 0xB;
    private const ushort SerialData = 0xC;
    private const ushort Interrupts = 0xD;
    private const ushort ControlA = 0xE;
    private const ushort ControlB = 0xF;

    [Fact]
    public void PortsWithNothingConnectedReadAllHigh()
    {
        var cia = new Cia();

        Assert.Equal(0xFF, cia.Read(PortA));
        Assert.Equal(0xFF, cia.Read(PortB));
    }

    [Fact]
    public void OutputPinsCarryTheDataAndInputPinsCarryTheOutsideWorld()
    {
        var cia = new Cia { PortAInput = 0b1010_1010 };

        cia.Write(DirectionA, 0b1111_0000);
        cia.Write(PortA, 0b0011_0011);

        // Top half is the chip's own data. Bottom half is what's coming in.
        Assert.Equal(0b0011_1111, cia.PortAOutput);
        Assert.Equal(0b0010_1010, cia.Read(PortA));
    }

    [Fact]
    public void OutputPinHeldLowFromOutsideReadsLow()
    {
        var cia = new Cia { PortBInput = 0b1111_1110 };

        cia.Write(DirectionB, 0xFF);
        cia.Write(PortB, 0xFF);

        Assert.Equal(0xFE, cia.Read(PortB));
        Assert.Equal(0xFF, cia.PortBOutput);
    }

    [Fact]
    public void DirectionRegistersReadBack()
    {
        var cia = new Cia();

        cia.Write(DirectionA, 0x5A);
        cia.Write(DirectionB, 0xA5);

        Assert.Equal(0x5A, cia.Read(DirectionA));
        Assert.Equal(0xA5, cia.Read(DirectionB));
    }

    [Fact]
    public void RegistersRepeatEverySixteenAddresses()
    {
        var cia = new Cia();

        cia.Write(0xDC12, 0x5A);

        Assert.Equal(0x5A, cia.Read(0xDCF2));
        Assert.Equal(0x5A, cia.Read(DirectionA));
    }

    [Fact]
    public void SettingAStoppedTimerLoadsItTwoCyclesLater()
    {
        var cia = new Cia();

        cia.Write(TimerALow, 0x34);
        cia.Write(TimerAHigh, 0x12);
        cia.Tick();

        Assert.Equal(0x0000, TimerA(cia));

        cia.Tick();

        Assert.Equal(0x1234, TimerA(cia));
    }

    [Fact]
    public void StartedTimerHoldsForTwoCyclesAndThenCountsEveryCycle()
    {
        var cia = TimerALoadedWith(0x0010);

        cia.Write(ControlA, 0x01);
        Run(cia, 2);

        Assert.Equal(0x0010, TimerA(cia));

        cia.Tick();

        Assert.Equal(0x000F, TimerA(cia));

        Run(cia, 5);

        Assert.Equal(0x000A, TimerA(cia));
    }

    [Fact]
    public void StoppedTimerCountsTwoMoreCyclesBeforeItHolds()
    {
        var cia = TimerALoadedWith(0x0100);
        cia.Write(ControlA, 0x01);
        Run(cia, 10);
        var atStop = TimerA(cia);

        cia.Write(ControlA, 0x00);
        Run(cia, 10);

        Assert.Equal(atStop - 2, TimerA(cia));
    }

    [Fact]
    public void TimerCountsThroughBothBytes()
    {
        var cia = TimerALoadedWith(0x0100);

        cia.Write(ControlA, 0x01);
        Run(cia, 3);

        Assert.Equal(0x00, cia.Read(TimerAHigh));
        Assert.Equal(0xFF, cia.Read(TimerALow));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(100)]
    public void ContinuousTimerComesAroundEveryLatchPlusOneCycles(ushort latch)
    {
        var cia = TimerALoadedWith(latch);
        cia.Write(ControlA, 0x01);

        var underflows = new List<int>();
        for (var cycle = 0; underflows.Count < 4; cycle++)
        {
            cia.Tick();
            if ((cia.Read(Interrupts) & 0x01) != 0)
            {
                underflows.Add(cycle);
            }
        }

        Assert.Equal(latch + 1, underflows[1] - underflows[0]);
        Assert.Equal(latch + 1, underflows[2] - underflows[1]);
        Assert.Equal(latch + 1, underflows[3] - underflows[2]);
    }

    [Fact]
    public void RunningTimerPicksUpANewLatchOnlyWhenItRunsOut()
    {
        var cia = TimerALoadedWith(0x0005);
        cia.Write(ControlA, 0x01);
        Run(cia, 4);

        cia.Write(TimerALow, 0x20);
        cia.Write(TimerAHigh, 0x00);
        Run(cia, 2);

        // Still counting down from the old value.
        Assert.Equal(0x0001, TimerA(cia));

        Run(cia, 2);

        Assert.Equal(0x0020, TimerA(cia));
    }

    [Fact]
    public void OneShotTimerStopsItselfAfterRunningOut()
    {
        var cia = TimerALoadedWith(0x0003);

        cia.Write(ControlA, 0x09);
        Run(cia, 50);

        Assert.Equal(0x08, cia.Read(ControlA));
        Assert.Equal(0x0003, TimerA(cia));
        Assert.Equal(0x01, cia.Read(Interrupts));
    }

    [Fact]
    public void ForceLoadReloadsARunningTimerAndNeverReadsBackAsSet()
    {
        var cia = TimerALoadedWith(0x0050);
        cia.Write(ControlA, 0x01);
        Run(cia, 20);

        cia.Write(ControlA, 0x11);
        Run(cia, 2);

        Assert.Equal(0x0050, TimerA(cia));
        Assert.Equal(0x01, cia.Read(ControlA));
    }

    [Fact]
    public void TimerSetToCountExternalPulsesNeverMovesWithNothingConnected()
    {
        var cia = TimerALoadedWith(0x0010);

        cia.Write(ControlA, 0x21);
        Run(cia, 100);

        Assert.Equal(0x0010, TimerA(cia));
    }

    [Fact]
    public void TimerBCanCountClockCycles()
    {
        var cia = new Cia();
        cia.Write(TimerBLow, 0x10);
        cia.Write(TimerBHigh, 0x00);
        Run(cia, 2);

        cia.Write(ControlB, 0x01);
        Run(cia, 6);

        Assert.Equal(0x000C, TimerB(cia));
    }

    [Theory]
    [InlineData(0x41)]
    [InlineData(0x61)]
    public void TimerBCanCountTimerARunningOut(byte controlB)
    {
        var cia = TimerALoadedWith(0x0009);
        cia.Write(TimerBLow, 0xFF);
        cia.Write(TimerBHigh, 0x00);
        Run(cia, 2);

        cia.Write(ControlB, controlB);
        cia.Write(ControlA, 0x01);

        // Timer A comes around every ten cycles, so a thousand cycles is
        // about a hundred counts for timer B, give or take start-up.
        Run(cia, 1000);

        Assert.InRange(0xFF - TimerB(cia), 98, 100);
    }

    [Fact]
    public void TimerRunningOutSetsItsFlagEvenWhenItsInterruptIsOff()
    {
        var cia = TimerALoadedWith(0x0002);

        cia.Write(ControlA, 0x01);
        Run(cia, 20);

        Assert.False(cia.InterruptLine);
        Assert.Equal(0x01, cia.Read(Interrupts));
    }

    [Fact]
    public void InterruptLineFollowsTheFlagByOneCycle()
    {
        var cia = TimerALoadedWith(0x0002);
        cia.Write(Interrupts, 0x81);

        // Two cycles to get going, two counts down to zero, and the fifth
        // cycle is the one where it runs out.
        cia.Write(ControlA, 0x01);
        Run(cia, 5);

        Assert.False(cia.InterruptLine);

        cia.Tick();

        Assert.True(cia.InterruptLine);
    }

    [Fact]
    public void ReadingTheInterruptRegisterClearsItAndReleasesTheLine()
    {
        var cia = TimerALoadedWith(0x0002);
        cia.Write(Interrupts, 0x81);
        cia.Write(ControlA, 0x09);
        Run(cia, 10);

        Assert.True(cia.InterruptLine);
        Assert.Equal(0x81, cia.Read(Interrupts));
        Assert.False(cia.InterruptLine);
        Assert.Equal(0x00, cia.Read(Interrupts));
    }

    [Fact]
    public void InterruptLineStaysDownUntilTheRegisterIsRead()
    {
        var cia = TimerALoadedWith(0x0002);
        cia.Write(Interrupts, 0x81);
        cia.Write(ControlA, 0x09);

        Run(cia, 500);

        Assert.True(cia.InterruptLine);
    }

    [Fact]
    public void SwitchingOnASourceThatAlreadyFiredAsksForAnInterrupt()
    {
        var cia = TimerALoadedWith(0x0002);
        cia.Write(ControlA, 0x09);
        Run(cia, 10);

        cia.Write(Interrupts, 0x81);

        Assert.False(cia.InterruptLine);

        cia.Tick();

        Assert.True(cia.InterruptLine);
    }

    [Fact]
    public void MaskWritesSwitchSourcesOnAndOffWithoutTouchingTheOthers()
    {
        var cia = TimerALoadedWith(0x0002);
        cia.Write(Interrupts, 0x83);
        cia.Write(Interrupts, 0x01);

        // Timer A is switched off now, so only timer B could interrupt, and
        // timer B isn't running.
        cia.Write(ControlA, 0x09);
        Run(cia, 10);

        Assert.False(cia.InterruptLine);

        cia.Write(TimerBLow, 0x02);
        cia.Write(TimerBHigh, 0x00);
        cia.Write(ControlB, 0x09);
        Run(cia, 10);

        Assert.True(cia.InterruptLine);
        Assert.Equal(0x83, cia.Read(Interrupts));
    }

    [Fact]
    public void ClockCountsTenthsFromSixtyHertzByDefault()
    {
        var cia = new Cia();

        TickClock(cia, 5);

        Assert.Equal(0x00, cia.Read(Tenths));

        TickClock(cia, 1);

        Assert.Equal(0x01, cia.Read(Tenths));
    }

    [Fact]
    public void ClockCanBeToldToExpectFiftyHertz()
    {
        var cia = new Cia();
        cia.Write(ControlA, 0x80);

        TickClock(cia, 5);

        Assert.Equal(0x01, cia.Read(Tenths));
    }

    [Fact]
    public void ClockStartsAtOneOClock()
    {
        var cia = new Cia();

        Assert.Equal(0x01, cia.Read(Hours));
        Assert.Equal(0x00, cia.Read(Minutes));
        Assert.Equal(0x00, cia.Read(Seconds));
        Assert.Equal(0x00, cia.Read(Tenths));
    }

    [Theory]
    [InlineData(0x01, 0x00, 0x00, 0x09, 0x01, 0x00, 0x01, 0x00)]
    [InlineData(0x01, 0x00, 0x09, 0x09, 0x01, 0x00, 0x10, 0x00)]
    [InlineData(0x01, 0x00, 0x59, 0x09, 0x01, 0x01, 0x00, 0x00)]
    [InlineData(0x01, 0x59, 0x59, 0x09, 0x02, 0x00, 0x00, 0x00)]
    [InlineData(0x09, 0x59, 0x59, 0x09, 0x10, 0x00, 0x00, 0x00)]
    [InlineData(0x11, 0x59, 0x59, 0x09, 0x92, 0x00, 0x00, 0x00)]
    [InlineData(0x92, 0x59, 0x59, 0x09, 0x81, 0x00, 0x00, 0x00)]
    [InlineData(0x91, 0x59, 0x59, 0x09, 0x12, 0x00, 0x00, 0x00)]
    [InlineData(0x12, 0x59, 0x59, 0x09, 0x01, 0x00, 0x00, 0x00)]
    public void ClockRollsOverInDecimalOnATwelveHourDial(
        byte hours, byte minutes, byte seconds, byte tenths,
        byte nextHours, byte nextMinutes, byte nextSeconds, byte nextTenths)
    {
        var cia = new Cia();
        SetClock(cia, hours, minutes, seconds, tenths);

        TickClock(cia, 6);

        Assert.Equal(nextHours, cia.Read(Hours));
        Assert.Equal(nextMinutes, cia.Read(Minutes));
        Assert.Equal(nextSeconds, cia.Read(Seconds));
        Assert.Equal(nextTenths, cia.Read(Tenths));
    }

    [Fact]
    public void SettingTheHoursStopsTheClockUntilTheTenthsAreSet()
    {
        var cia = new Cia();

        cia.Write(Hours, 0x05);
        TickClock(cia, 60);

        Assert.Equal(0x05, cia.Read(Hours));
        Assert.Equal(0x00, cia.Read(Seconds));
        Assert.Equal(0x00, cia.Read(Tenths));

        cia.Write(Tenths, 0x00);
        TickClock(cia, 60);

        Assert.Equal(0x05, cia.Read(Hours));
        Assert.Equal(0x01, cia.Read(Seconds));
        Assert.Equal(0x00, cia.Read(Tenths));
    }

    [Fact]
    public void ReadingTheHoursFreezesWhatIsReadUntilTheTenthsAreRead()
    {
        var cia = new Cia();
        SetClock(cia, 0x03, 0x15, 0x30, 0x05);

        Assert.Equal(0x03, cia.Read(Hours));
        TickClock(cia, 60);

        // The clock has moved on a full second, but the program still sees
        // the moment it started reading.
        Assert.Equal(0x15, cia.Read(Minutes));
        Assert.Equal(0x30, cia.Read(Seconds));
        Assert.Equal(0x05, cia.Read(Tenths));

        Assert.Equal(0x31, cia.Read(Seconds));
    }

    [Fact]
    public void AlarmInterruptsWhenTheClockReachesIt()
    {
        var cia = new Cia();
        SetClock(cia, 0x01, 0x00, 0x00, 0x00);
        cia.Write(ControlB, 0x80);
        cia.Write(Hours, 0x01);
        cia.Write(Minutes, 0x00);
        cia.Write(Seconds, 0x00);
        cia.Write(Tenths, 0x03);
        cia.Write(ControlB, 0x00);
        cia.Write(Interrupts, 0x84);

        TickClock(cia, 12);
        cia.Tick();

        Assert.False(cia.InterruptLine);

        TickClock(cia, 6);
        cia.Tick();

        Assert.True(cia.InterruptLine);
        Assert.Equal(0x84, cia.Read(Interrupts));

        // Setting the alarm didn't disturb the clock.
        Assert.Equal(0x03, cia.Read(Tenths));
    }

    [Fact]
    public void SerialDataRegisterHoldsWhatWasWritten()
    {
        var cia = new Cia();

        cia.Write(SerialData, 0xA7);

        Assert.Equal(0xA7, cia.Read(SerialData));
    }

    [Fact]
    public void ResetStopsTheTimersAndTurnsThePortsBackIntoInputs()
    {
        var cia = TimerALoadedWith(0x0002);
        cia.Write(DirectionA, 0xFF);
        cia.Write(PortA, 0x00);
        cia.Write(Interrupts, 0x81);
        cia.Write(ControlA, 0x01);
        Run(cia, 10);

        cia.Reset();
        Run(cia, 10);

        Assert.False(cia.InterruptLine);
        Assert.Equal(0xFF, cia.Read(PortA));
        Assert.Equal(0x00, cia.Read(DirectionA));
        Assert.Equal(0x00, cia.Read(ControlA));
        Assert.Equal(0x00, cia.Read(Interrupts));

        // The latch goes back to $FFFF, which shows once it's loaded.
        cia.Write(ControlA, 0x10);
        Run(cia, 2);

        Assert.Equal(0xFFFF, TimerA(cia));
    }

    private static Cia TimerALoadedWith(ushort latch)
    {
        var cia = new Cia();
        cia.Write(TimerALow, (byte)(latch & 0xFF));
        cia.Write(TimerAHigh, (byte)(latch >> 8));
        Run(cia, 2);
        return cia;
    }

    private static int TimerA(Cia cia) => cia.Read(TimerALow) | (cia.Read(TimerAHigh) << 8);

    private static int TimerB(Cia cia) => cia.Read(TimerBLow) | (cia.Read(TimerBHigh) << 8);

    private static void SetClock(Cia cia, byte hours, byte minutes, byte seconds, byte tenths)
    {
        cia.Write(Hours, hours);
        cia.Write(Minutes, minutes);
        cia.Write(Seconds, seconds);
        cia.Write(Tenths, tenths);
    }

    private static void Run(Cia cia, int cycles)
    {
        for (var cycle = 0; cycle < cycles; cycle++)
        {
            cia.Tick();
        }
    }

    private static void TickClock(Cia cia, int mainsCycles)
    {
        for (var cycle = 0; cycle < mainsCycles; cycle++)
        {
            cia.TickTimeOfDay();
        }
    }
}
