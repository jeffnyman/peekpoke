using PeekPoke.Chips;

namespace PeekPoke.Tests.Chips;

public sealed class ViaTests
{
    private const ushort PortB = 0x0;
    private const ushort PortA = 0x1;
    private const ushort DirectionB = 0x2;
    private const ushort DirectionA = 0x3;
    private const ushort Timer1Low = 0x4;
    private const ushort Timer1High = 0x5;
    private const ushort Timer1LatchLow = 0x6;
    private const ushort Timer1LatchHigh = 0x7;
    private const ushort Timer2Low = 0x8;
    private const ushort Timer2High = 0x9;
    private const ushort Shift = 0xA;
    private const ushort Auxiliary = 0xB;
    private const ushort Peripheral = 0xC;
    private const ushort Flags = 0xD;
    private const ushort Enable = 0xE;
    private const ushort PortANoHandshake = 0xF;

    [Fact]
    public void PortsWithNothingConnectedReadAllHigh()
    {
        var via = new Via();

        Assert.Equal(0xFF, via.Read(PortA));
        Assert.Equal(0xFF, via.Read(PortB));
    }

    [Fact]
    public void OutputPinsCarryTheDataAndInputPinsCarryTheOutsideWorld()
    {
        var via = new Via { PortAInput = 0b1010_1010 };

        via.Write(DirectionA, 0b1111_0000);
        via.Write(PortA, 0b0011_0011);

        Assert.Equal(0b0011_1111, via.PortAOutput);
        Assert.Equal(0b0010_1010, via.Read(PortA));
    }

    [Fact]
    public void PortAReadsThePinEvenWhenItIsAnOutput()
    {
        var via = new Via { PortAInput = 0b1111_1110 };

        via.Write(DirectionA, 0xFF);
        via.Write(PortA, 0xFF);

        Assert.Equal(0xFE, via.Read(PortA));
    }

    [Fact]
    public void PortBReadsBackWhatWasWrittenToAnOutputWhateverThePinDoes()
    {
        var via = new Via { PortBInput = 0b1111_0000 };

        via.Write(DirectionB, 0b0000_1111);
        via.Write(PortB, 0b0000_0101);

        // The outside world holds the low four pins down, but they are
        // outputs, so the read shows the register.
        Assert.Equal(0b1111_0101, via.Read(PortB));
        Assert.Equal(0b1111_0000, via.PortB);
    }

    [Fact]
    public void DirectionRegistersReadBack()
    {
        var via = new Via();

        via.Write(DirectionA, 0x5A);
        via.Write(DirectionB, 0xA5);

        Assert.Equal(0x5A, via.Read(DirectionA));
        Assert.Equal(0xA5, via.Read(DirectionB));
    }

    [Fact]
    public void TheShiftRegisterHoldsWhatWasWritten()
    {
        var via = new Via();

        via.Write(Shift, 0x3C);

        Assert.Equal(0x3C, via.Read(Shift));
    }

    [Fact]
    public void Timer1ShowsItsStartValueForOneCycleAndThenCountsDown()
    {
        var via = new Via();
        via.Write(Timer1Low, 0x05);
        via.Write(Timer1High, 0x00);

        via.Tick();
        Assert.Equal(5, Timer1(via));
        via.Tick();
        Assert.Equal(4, Timer1(via));
        via.Tick();
        Assert.Equal(3, Timer1(via));
    }

    [Fact]
    public void Timer1RaisesItsFlagTwoCyclesAfterTheCountItWasGiven()
    {
        var via = new Via();
        via.Write(Timer1Low, 0x03);
        via.Write(Timer1High, 0x00);

        // Shows 3, 2, 1, 0 and then steps to $FFFF.
        Run(via, 4);
        Assert.Equal(0, Timer1(via));
        Assert.Equal(0, via.Read(Flags) & Via.Timer1Interrupt);

        via.Tick();
        Assert.Equal(Via.Timer1Interrupt, via.Read(Flags) & Via.Timer1Interrupt);
        Assert.Equal(0xFFFF, Timer1(via));
    }

    [Fact]
    public void Timer1InOneShotModeRaisesItsFlagOnlyOnce()
    {
        var via = new Via();
        via.Write(Timer1Low, 0x02);
        via.Write(Timer1High, 0x00);
        Run(via, 4);
        Assert.Equal(Via.Timer1Interrupt, via.Read(Flags) & Via.Timer1Interrupt);

        via.Write(Flags, Via.Timer1Interrupt);
        Run(via, 200);

        Assert.Equal(0, via.Read(Flags) & Via.Timer1Interrupt);
    }

    [Fact]
    public void Timer1InFreeRunningModeComesAroundEveryCountPlusTwoCycles()
    {
        var via = new Via();
        via.Write(Auxiliary, 0x40);
        via.Write(Timer1Low, 0x08);
        via.Write(Timer1High, 0x00);

        var fired = new List<int>();
        for (var cycle = 1; cycle <= 40; cycle++)
        {
            via.Tick();
            if ((via.Read(Flags) & Via.Timer1Interrupt) != 0)
            {
                fired.Add(cycle);
                via.Write(Flags, Via.Timer1Interrupt);
            }
        }

        Assert.Equal([10, 20, 30, 40], fired);
    }

    [Fact]
    public void WritingTheTimer1LatchLeavesTheCountInProgressAlone()
    {
        var via = new Via();
        via.Write(Auxiliary, 0x40);
        via.Write(Timer1Low, 0x10);
        via.Write(Timer1High, 0x00);
        Run(via, 3);

        via.Write(Timer1LatchLow, 0x02);
        via.Write(Timer1LatchHigh, 0x00);
        Assert.Equal(0x0E, Timer1(via));
        Assert.Equal(0x02, via.Read(Timer1LatchLow));

        // 14 more cycles to reach zero, one to run out, one to reload.
        Run(via, 16);
        Assert.Equal(0x02, Timer1(via));
    }

    [Fact]
    public void ReadingTheLowByteOfTimer1ClearsItsFlag()
    {
        var via = new Via();
        via.Write(Timer1Low, 0x01);
        via.Write(Timer1High, 0x00);
        Run(via, 3);
        Assert.Equal(Via.Timer1Interrupt, via.Read(Flags) & Via.Timer1Interrupt);

        via.Read(Timer1High);
        Assert.Equal(Via.Timer1Interrupt, via.Read(Flags) & Via.Timer1Interrupt);

        via.Read(Timer1Low);
        Assert.Equal(0, via.Read(Flags) & Via.Timer1Interrupt);
    }

    [Fact]
    public void StartingTimer1AgainClearsItsFlag()
    {
        var via = new Via();
        via.Write(Timer1Low, 0x01);
        via.Write(Timer1High, 0x00);
        Run(via, 3);

        via.Write(Timer1High, 0x00);

        Assert.Equal(0, via.Read(Flags) & Via.Timer1Interrupt);
    }

    [Fact]
    public void Timer1CanShowAOneShotOnPortBBit7()
    {
        var via = new Via();
        via.Write(Auxiliary, 0x80);
        Assert.Equal(0x80, via.PortBOutput & 0x80);

        via.Write(Timer1Low, 0x02);
        via.Write(Timer1High, 0x00);
        Assert.Equal(0x00, via.PortBOutput & 0x80);

        Run(via, 3);
        Assert.Equal(0x00, via.PortBOutput & 0x80);
        via.Tick();
        Assert.Equal(0x80, via.PortBOutput & 0x80);
    }

    [Fact]
    public void Timer1FreeRunningFlipsPortBBit7EachTimeAround()
    {
        var via = new Via();
        via.Write(Auxiliary, 0xC0);
        via.Write(Timer1Low, 0x02);
        via.Write(Timer1High, 0x00);

        var levels = new List<int>();
        for (var cycle = 0; cycle < 12; cycle++)
        {
            via.Tick();
            levels.Add(via.Read(PortB) >> 7);
        }

        // Starting the timer pulls the pin low, and from then on it
        // flips over each time the timer runs out.
        Assert.Equal([0, 0, 0, 1, 1, 1, 1, 0, 0, 0, 0, 1], levels);
    }

    [Fact]
    public void ATimerWhoseOneShotIsSpentStaysQuietEvenWhenSwitchedToFreeRunning()
    {
        var via = new Via();
        via.Write(Timer1Low, 0x01);
        via.Write(Timer1High, 0x00);
        Run(via, 3);
        Assert.Equal(Via.Timer1Interrupt, via.Read(Flags) & Via.Timer1Interrupt);
        via.Write(Flags, Via.Timer1Interrupt);

        // The counter keeps going around every three cycles, but it has
        // had its one shot, and changing the mode doesn't give it another.
        via.Write(Auxiliary, 0x40);
        Run(via, 60);
        Assert.Equal(0, via.Read(Flags) & Via.Timer1Interrupt);

        // Writing the counter does.
        via.Write(Timer1High, 0x00);
        Run(via, 3);
        Assert.Equal(Via.Timer1Interrupt, via.Read(Flags) & Via.Timer1Interrupt);
        via.Write(Flags, Via.Timer1Interrupt);
        Run(via, 3);
        Assert.Equal(Via.Timer1Interrupt, via.Read(Flags) & Via.Timer1Interrupt);
    }

    [Fact]
    public void ATimerThatHasNeverBeenStartedRaisesNothingInFreeRunningMode()
    {
        var via = new Via();
        via.Write(Timer1LatchLow, 0x01);
        via.Write(Timer1LatchHigh, 0x00);
        via.Write(Auxiliary, 0x40);

        Run(via, 0x20000);

        Assert.Equal(0, via.Read(Flags) & Via.Timer1Interrupt);
    }

    [Fact]
    public void AFreeRunningTimerSwitchedToOneShotGoesOffOnceMoreAndThenStops()
    {
        var via = new Via();
        via.Write(Auxiliary, 0x40);
        via.Write(Timer1Low, 0x01);
        via.Write(Timer1High, 0x00);
        Run(via, 3);
        via.Write(Flags, Via.Timer1Interrupt);

        via.Write(Auxiliary, 0x00);
        Run(via, 3);
        Assert.Equal(Via.Timer1Interrupt, via.Read(Flags) & Via.Timer1Interrupt);
        via.Write(Flags, Via.Timer1Interrupt);

        Run(via, 60);
        Assert.Equal(0, via.Read(Flags) & Via.Timer1Interrupt);
    }

    [Fact]
    public void StartingTimer1WithItsOutputOffLeavesThePinHighAndTheTimeOutBringsItLow()
    {
        var via = new Via();
        via.Write(Timer1Low, 0x02);
        via.Write(Timer1High, 0x00);

        // Switching the output on after the timer has started shows a
        // pin that was never pulled low. When the timer runs out the pin
        // flips over all the same, which this time means down.
        via.Write(Auxiliary, 0x80);
        Assert.Equal(0x80, via.PortBOutput & 0x80);
        Run(via, 3);
        Assert.Equal(0x80, via.PortBOutput & 0x80);
        via.Tick();
        Assert.Equal(0x00, via.PortBOutput & 0x80);

        // And there it stays: the one shot is spent.
        Run(via, 60);
        Assert.Equal(0x00, via.PortBOutput & 0x80);
    }

    [Fact]
    public void ATimerThatIsNotArmedLeavesItsPinAlone()
    {
        var via = new Via();
        via.Write(Timer1LatchLow, 0x01);
        via.Write(Timer1LatchHigh, 0x00);
        via.Write(Auxiliary, 0xC0);

        for (var cycle = 0; cycle < 60; cycle++)
        {
            via.Tick();
            Assert.Equal(0x80, via.PortBOutput & 0x80);
        }
    }

    [Fact]
    public void AFreeRunningTimerDoesNotMoveItsPinWhileItsOutputIsOff()
    {
        var via = new Via();
        via.Write(Auxiliary, 0x40);
        via.Write(Timer1Low, 0x01);
        via.Write(Timer1High, 0x00);

        // Whether it has run out an odd or an even number of times, the
        // pin is found resting high when the output is switched on.
        Run(via, 3);
        via.Write(Auxiliary, 0xC0);
        Assert.Equal(0x80, via.PortBOutput & 0x80);

        via.Write(Auxiliary, 0x40);
        Run(via, 3);
        via.Write(Auxiliary, 0xC0);
        Assert.Equal(0x80, via.PortBOutput & 0x80);
    }

    [Fact]
    public void SwitchingTheTimersOutputOffLetsItsPinGoBackHigh()
    {
        var via = new Via();
        via.Write(Auxiliary, 0x80);
        via.Write(Timer1Low, 0xFF);
        via.Write(Timer1High, 0xFF);
        Assert.Equal(0x00, via.PortBOutput & 0x80);

        via.Write(Auxiliary, 0x00);
        via.Write(Auxiliary, 0x80);

        Assert.Equal(0x80, via.PortBOutput & 0x80);
    }

    [Fact]
    public void Timer2CountsDownOnceAndThenKeepsGoingWithoutAnotherFlag()
    {
        var via = new Via();
        via.Write(Timer2Low, 0x03);
        via.Write(Timer2High, 0x00);

        Run(via, 4);
        Assert.Equal(0, Timer2(via));
        Assert.Equal(0, via.Read(Flags) & Via.Timer2Interrupt);

        via.Tick();
        Assert.Equal(Via.Timer2Interrupt, via.Read(Flags) & Via.Timer2Interrupt);
        Assert.Equal(0xFFFF, Timer2(via));

        via.Write(Flags, Via.Timer2Interrupt);
        Run(via, 0x10000);
        Assert.Equal(0xFFFF, Timer2(via));
        Assert.Equal(0, via.Read(Flags) & Via.Timer2Interrupt);
    }

    [Fact]
    public void ReadingTheLowByteOfTimer2ClearsItsFlag()
    {
        var via = new Via();
        via.Write(Timer2Low, 0x00);
        via.Write(Timer2High, 0x00);
        Run(via, 2);
        Assert.Equal(Via.Timer2Interrupt, via.Read(Flags) & Via.Timer2Interrupt);

        via.Read(Timer2Low);

        Assert.Equal(0, via.Read(Flags) & Via.Timer2Interrupt);
    }

    [Fact]
    public void Timer2TakesACycleToNoticeAChangeOfWhatItCounts()
    {
        var via = new Via();
        via.Write(Auxiliary, 0x20);
        via.Write(Timer2Low, 0x10);
        via.Write(Timer2High, 0x00);
        Run(via, 5);
        Assert.Equal(0x10, Timer2(via));

        // Told to count cycles, it sits out one more and then starts.
        via.Write(Auxiliary, 0x00);
        via.Tick();
        Assert.Equal(0x10, Timer2(via));
        via.Tick();
        Assert.Equal(0x0F, Timer2(via));

        // Told to count pulses again, it counts one more cycle and then
        // stops.
        via.Write(Auxiliary, 0x20);
        via.Tick();
        Assert.Equal(0x0E, Timer2(via));
        Run(via, 5);
        Assert.Equal(0x0E, Timer2(via));
    }

    [Theory]
    [InlineData(0x04)]
    [InlineData(0x10)]
    [InlineData(0x14)]
    public void WhileTimer2PacesTheShiftRegisterItsLowByteStartsOverAndTheHighByteCountsTheLaps(byte mode)
    {
        var via = new Via();
        via.Write(Auxiliary, mode);
        via.Write(Timer2Low, 0x03);
        via.Write(Timer2High, 0x01);

        // One cycle held, three down to $0100, one to start the low byte
        // over, which takes the high byte down, and three down again.
        Run(via, 5);
        Assert.Equal(0x0003, Timer2(via));
        Run(via, 3);
        Assert.Equal(0x0000, Timer2(via));
        Assert.Equal(0, via.Read(Flags) & Via.Timer2Interrupt);

        // Now the high byte has nothing left, and that's the time-out:
        // after nine cycles, where counting down from $0103 takes 261.
        via.Tick();
        Assert.Equal(Via.Timer2Interrupt, via.Read(Flags) & Via.Timer2Interrupt);
        Assert.Equal(0xFF03, Timer2(via));
    }

    [Fact]
    public void Timer2CanCountFallingEdgesOnPortBBit6()
    {
        var via = new Via();
        via.Write(Auxiliary, 0x20);
        via.Write(Timer2Low, 0x02);
        via.Write(Timer2High, 0x00);

        Run(via, 50);
        Assert.Equal(2, Timer2(via));

        for (var pulse = 0; pulse < 2; pulse++)
        {
            via.PortBInput = 0xBF;
            via.Tick();
            via.PortBInput = 0xFF;
            via.Tick();
        }

        Assert.Equal(0, Timer2(via));
        Assert.Equal(0, via.Read(Flags) & Via.Timer2Interrupt);

        via.PortBInput = 0xBF;
        via.Tick();
        Assert.Equal(Via.Timer2Interrupt, via.Read(Flags) & Via.Timer2Interrupt);
    }

    [Fact]
    public void TheInterruptLineNeedsBothTheFlagAndItsEnableBit()
    {
        var via = new Via();
        via.Write(Timer1Low, 0x00);
        via.Write(Timer1High, 0x00);
        Run(via, 2);
        Assert.False(via.InterruptLine);
        Assert.Equal(Via.Timer1Interrupt, via.Read(Flags));

        via.Write(Enable, 0x80 | Via.Timer1Interrupt);
        Assert.True(via.InterruptLine);
        Assert.Equal(0x80 | Via.Timer1Interrupt, via.Read(Flags));

        via.Write(Enable, Via.Timer1Interrupt);
        Assert.False(via.InterruptLine);
    }

    [Fact]
    public void TheEnableRegisterSetsAndClearsBitsAndReadsWithItsTopBitSet()
    {
        var via = new Via();

        via.Write(Enable, 0x80 | 0x42);
        via.Write(Enable, 0x80 | 0x01);
        Assert.Equal(0x80 | 0x43, via.Read(Enable));

        via.Write(Enable, 0x02);
        Assert.Equal(0x80 | 0x41, via.Read(Enable));
    }

    [Theory]
    [InlineData(0x00, false)]
    [InlineData(0x01, true)]
    public void Ca1RaisesItsFlagOnTheEdgeItWasToldToWatchFor(byte control, bool rising)
    {
        var via = new Via();
        via.Write(Peripheral, control);

        via.Ca1 = rising;
        via.Ca1 = !rising;
        via.Ca1 = rising;

        // The line started high, so a rising edge needs it to fall first.
        Assert.Equal(Via.Ca1Interrupt, via.Read(Flags));

        via.Write(Flags, Via.Ca1Interrupt);
        via.Ca1 = !rising;
        Assert.Equal(0, via.Read(Flags));
    }

    [Fact]
    public void ReadingOrWritingPortAClearsTheCa1AndCa2Flags()
    {
        var via = new Via();
        via.Ca1 = false;
        via.Ca2Input = false;
        Assert.Equal(Via.Ca1Interrupt | Via.Ca2Interrupt, via.Read(Flags));

        via.Read(PortA);
        Assert.Equal(0, via.Read(Flags));

        via.Ca1 = true;
        via.Ca1 = false;
        via.Write(PortA, 0x00);
        Assert.Equal(0, via.Read(Flags));
    }

    [Fact]
    public void TheNoHandshakeCopyOfPortALeavesTheFlagsAlone()
    {
        var via = new Via { PortAInput = 0x5A };
        via.Ca1 = false;

        Assert.Equal(0x5A, via.Read(PortANoHandshake));
        via.Write(PortANoHandshake, 0x00);

        Assert.Equal(Via.Ca1Interrupt, via.Read(Flags));
    }

    [Fact]
    public void AnIndependentCa2FlagSurvivesPortAAccess()
    {
        var via = new Via();
        via.Write(Peripheral, 0b0000_0010);
        via.Ca2Input = false;

        via.Read(PortA);
        Assert.Equal(Via.Ca2Interrupt, via.Read(Flags));

        via.Write(Flags, Via.Ca2Interrupt);
        Assert.Equal(0, via.Read(Flags));
    }

    [Fact]
    public void Ca2CanWatchForARisingEdge()
    {
        var via = new Via();
        via.Write(Peripheral, 0b0000_0100);

        via.Ca2Input = false;
        Assert.Equal(0, via.Read(Flags));

        via.Ca2Input = true;
        Assert.Equal(Via.Ca2Interrupt, via.Read(Flags));
    }

    [Fact]
    public void Cb1AndCb2RaiseTheirFlagsAndPortBAccessClearsThem()
    {
        var via = new Via();
        via.Cb1 = false;
        via.Cb2Input = false;
        Assert.Equal(Via.Cb1Interrupt | Via.Cb2Interrupt, via.Read(Flags));

        via.Read(PortB);

        Assert.Equal(0, via.Read(Flags));
    }

    [Fact]
    public void PortALatchingKeepsTheByteThatWasThereAtTheCa1Edge()
    {
        var via = new Via { PortAInput = 0x11 };
        via.Write(Auxiliary, 0x01);

        via.Ca1 = false;
        via.PortAInput = 0x22;

        // The first read gets the snapshot and clears the flag. After
        // that the port shows the pins again.
        Assert.Equal(0x11, via.Read(PortA));
        Assert.Equal(0x22, via.Read(PortA));
    }

    [Fact]
    public void ALaterCa1EdgeReplacesTheSnapshot()
    {
        var via = new Via { PortAInput = 0x11 };
        via.Write(Auxiliary, 0x01);

        via.Ca1 = false;
        via.Ca1 = true;
        via.PortAInput = 0x22;
        via.Ca1 = false;
        via.PortAInput = 0x33;

        Assert.Equal(0x22, via.Read(PortA));
    }

    [Fact]
    public void WithoutLatchingPortAAlwaysShowsThePins()
    {
        var via = new Via { PortAInput = 0x11 };

        via.Ca1 = false;
        via.PortAInput = 0x22;

        Assert.Equal(0x22, via.Read(PortA));
    }

    [Fact]
    public void PortBLatchingKeepsTheInputsThatWereThereAtTheCb1Edge()
    {
        var via = new Via { PortBInput = 0x11 };
        via.Write(Auxiliary, 0x02);

        via.Cb1 = false;
        via.PortBInput = 0x22;

        Assert.Equal(0x11, via.Read(PortB));
        Assert.Equal(0x22, via.Read(PortB));
    }

    [Fact]
    public void ControlLinesSetAsInputsAreNotDriven()
    {
        var via = new Via();

        Assert.True(via.Ca2Output);
        Assert.True(via.Cb2Output);
    }

    [Fact]
    public void Ca2AndCb2CanBeHeldLowOrHigh()
    {
        var via = new Via();

        via.Write(Peripheral, 0b1100_1100);
        Assert.False(via.Ca2Output);
        Assert.False(via.Cb2Output);

        via.Write(Peripheral, 0b1110_1110);
        Assert.True(via.Ca2Output);
        Assert.True(via.Cb2Output);
    }

    [Fact]
    public void Ca2HandshakeGoesLowOnPortAAccessAndBackUpOnTheCa1Edge()
    {
        var via = new Via();
        via.Write(Peripheral, 0b0000_1000);
        Assert.True(via.Ca2Output);

        via.Read(PortA);
        Run(via, 10);
        Assert.False(via.Ca2Output);

        via.Ca1 = false;
        Assert.True(via.Ca2Output);
    }

    [Fact]
    public void Ca2PulseGoesLowForOneCycleAfterPortAAccess()
    {
        var via = new Via();
        via.Write(Peripheral, 0b0000_1010);

        via.Write(PortA, 0x00);
        Assert.False(via.Ca2Output);
        via.Tick();
        Assert.False(via.Ca2Output);
        via.Tick();
        Assert.True(via.Ca2Output);
    }

    [Fact]
    public void Cb2HandshakeAnswersWritesToPortBButNotReads()
    {
        var via = new Via();
        via.Write(Peripheral, 0b1000_0000);

        via.Read(PortB);
        Assert.True(via.Cb2Output);

        via.Write(PortB, 0x00);
        Assert.False(via.Cb2Output);

        via.Cb1 = false;
        Assert.True(via.Cb2Output);
    }

    [Fact]
    public void ResetMakesEverythingAnInputAndSwitchesInterruptsOffButKeepsTheTimers()
    {
        var via = new Via();
        via.Write(DirectionA, 0xFF);
        via.Write(DirectionB, 0xFF);
        via.Write(PortA, 0x00);
        via.Write(PortB, 0x00);
        via.Write(Peripheral, 0b1100_1100);
        via.Write(Enable, 0xFF);
        via.Write(Timer1Low, 0x34);
        via.Write(Timer1High, 0x12);
        via.Tick();
        via.Ca1 = false;

        via.Reset();

        Assert.Equal(0xFF, via.PortAOutput);
        Assert.Equal(0xFF, via.PortBOutput);
        Assert.True(via.Ca2Output);
        Assert.True(via.Cb2Output);
        Assert.False(via.InterruptLine);
        Assert.Equal(0x00, via.Read(Flags));
        Assert.Equal(0x80, via.Read(Enable));
        Assert.Equal(0x1234, Timer1(via));
        Assert.Equal(0x34, via.Read(Timer1LatchLow));
        Assert.Equal(0x12, via.Read(Timer1LatchHigh));
    }

    [Fact]
    public void RegistersRepeatEverySixteenAddresses()
    {
        var via = new Via();

        via.Write(0x1C03, 0x77);

        Assert.Equal(0x77, via.Read(DirectionA));
        Assert.Equal(0x77, via.Read(0x1803));
    }

    private static void Run(Via via, int cycles)
    {
        for (var i = 0; i < cycles; i++)
        {
            via.Tick();
        }
    }

    // Reading a timer's low byte clears its flag, so a test that cares
    // about the flag checks it before calling these.
    private static int Timer1(Via via) => via.Read(Timer1Low) | (via.Read(Timer1High) << 8);

    private static int Timer2(Via via) => via.Read(Timer2Low) | (via.Read(Timer2High) << 8);
}
