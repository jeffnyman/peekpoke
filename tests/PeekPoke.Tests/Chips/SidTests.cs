using PeekPoke.Chips;

namespace PeekPoke.Tests.Chips;

public sealed class SidTests
{
    // Voice 3 is the one a program can listen in on: its oscillator reads
    // back at $D41B and its envelope at $D41C. So most of these use it.
    private const ushort Voice3 = 0xD40E;
    private const ushort Voice2 = 0xD407;
    private const ushort Oscillator3 = 0xD41B;
    private const ushort Envelope3 = 0xD41C;

    private const byte Gate = 0x01;
    private const byte Sync = 0x02;
    private const byte Ring = 0x04;
    private const byte Test = 0x08;
    private const byte Triangle = 0x10;
    private const byte Sawtooth = 0x20;
    private const byte Pulse = 0x40;
    private const byte Noise = 0x80;

    // The oscillator adds its frequency to a 24-bit count every cycle, and
    // a sawtooth is simply that count. What reads back is its top 8 bits.
    [Theory]
    [InlineData(0x1000, 15, 0x00)]
    [InlineData(0x1000, 16, 0x01)]
    [InlineData(0x1000, 32, 0x02)]
    [InlineData(0x8000, 100, 0x32)]
    [InlineData(0x8000, 511, 0xFF)]
    [InlineData(0x8000, 512, 0x00)]
    [InlineData(0xFFFF, 1000, 0xE7)]
    public void SawtoothIsTheOscillatorsCount(int frequency, int cycles, byte expected)
    {
        var sid = StartedFromZero();
        SetFrequency(sid, Voice3, frequency);
        sid.Write(Voice3 + 4, Sawtooth);

        Run(sid, cycles);

        Assert.Equal(expected, sid.Read(Oscillator3));
    }

    // A triangle climbs for the first half of the oscillator's trip around
    // and comes back down for the second half, twice as steeply as the
    // sawtooth since it has to get there and back.
    [Theory]
    [InlineData(1, 0x01)]
    [InlineData(100, 0x64)]
    [InlineData(255, 0xFF)]
    [InlineData(256, 0xFF)]
    [InlineData(300, 0xD3)]
    [InlineData(511, 0x00)]
    [InlineData(513, 0x01)]
    public void TriangleClimbsAndComesBackDown(int cycles, byte expected)
    {
        var sid = StartedFromZero();
        SetFrequency(sid, Voice3, 0x8000);
        sid.Write(Voice3 + 4, Triangle);

        Run(sid, cycles);

        Assert.Equal(expected, sid.Read(Oscillator3));
    }

    // The pulse width is compared against the top 12 bits of the count.
    // Below it the output is all the way down, and from there on it's all
    // the way up. At this frequency those 12 bits go up by 8 a cycle. The
    // comparison takes a cycle to come through, so the output changes a
    // cycle after the count gets there.
    [Theory]
    [InlineData(0x800, 256, 0x00)]
    [InlineData(0x800, 257, 0xFF)]
    [InlineData(0x400, 128, 0x00)]
    [InlineData(0x400, 129, 0xFF)]
    [InlineData(0xC00, 384, 0x00)]
    [InlineData(0xC00, 385, 0xFF)]
    public void PulseIsLowUntilTheCountReachesThePulseWidth(int width, int cycles, byte expected)
    {
        var sid = StartedFromZero();
        SetFrequency(sid, Voice3, 0x8000);
        sid.Write(Voice3 + 2, (byte)width);
        sid.Write(Voice3 + 3, (byte)(width >> 8));
        sid.Write(Voice3 + 4, Pulse);

        Run(sid, cycles);

        Assert.Equal(expected, sid.Read(Oscillator3));
    }

    [Fact]
    public void TestBitHoldsTheOscillatorAtZero()
    {
        var sid = StartedFromZero();
        SetFrequency(sid, Voice3, 0x8000);
        sid.Write(Voice3 + 4, Sawtooth);
        Run(sid, 100);

        sid.Write(Voice3 + 4, Sawtooth | Test);
        Run(sid, 100);

        Assert.Equal(0x00, sid.Read(Oscillator3));

        sid.Write(Voice3 + 4, Sawtooth);
        Run(sid, 100);

        Assert.Equal(0x32, sid.Read(Oscillator3));
    }

    // Noise only changes when bit 19 of the count goes high, and the
    // change takes two cycles to come through. At this frequency bit 19
    // goes high every 256 cycles starting at the 128th, so the output
    // changes at the 130th, the 386th, and so on. The first change can't
    // be seen: the new value reads the same as the old one.
    [Theory]
    [InlineData(129, 0xFE)]
    [InlineData(130, 0xFE)]
    [InlineData(385, 0xFE)]
    [InlineData(386, 0xFC)]
    [InlineData(1153, 0xFC)]
    [InlineData(1154, 0xF8)]
    [InlineData(2177, 0xF8)]
    [InlineData(2178, 0xF0)]
    public void NoiseMovesOnOnlyWhenTheOscillatorClocksIt(int cycles, byte expected)
    {
        var sid = WithNoiseCleared();
        SetFrequency(sid, Voice3, 0x1000);
        sid.Write(Voice3 + 4, Noise);

        Run(sid, cycles);

        Assert.Equal(expected, sid.Read(Oscillator3));
    }

    // Which bits feed back into the shift register, and which come out as
    // sound, decide the whole sequence. These are the 17th to the 64th
    // values after the test bit lets go, worked out by hand from the
    // published wiring: bits 22 and 17 feed back, and bits 20, 18, 14, 11,
    // 9, 5, 2, and 0 come out.
    [Fact]
    public void NoiseFollowsTheSequenceItsWiringGives()
    {
        byte[] expected =
        [
            0xC0, 0x81, 0x81, 0x03, 0x03, 0x03, 0x06, 0x06, 0x04, 0x04, 0x0C, 0x08,
            0x18, 0x18, 0x18, 0x30, 0x30, 0x20, 0x20, 0x61, 0x41, 0xC3, 0xC3, 0xC3,
            0x87, 0x87, 0x07, 0x07, 0x0F, 0x0E, 0x1E, 0x1C, 0x1C, 0x3C, 0x38, 0x38,
            0x38, 0x79, 0x71, 0xF3, 0xE3, 0xE3, 0xE6, 0xC6, 0xC4, 0xC4, 0xCC, 0x89,
        ];

        var sid = WithNoiseCleared();
        SetFrequency(sid, Voice3, 0x1000);
        sid.Write(Voice3 + 4, Noise);
        Run(sid, 130 + (15 * 256));

        var heard = new byte[expected.Length];
        for (var step = 0; step < heard.Length; step++)
        {
            Run(sid, 256);
            heard[step] = sid.Read(Oscillator3);
        }

        Assert.Equal(expected, heard);
    }

    // The test bit stops the noise generator where it is. Letting go of
    // the bit moves it along one step, and what goes in at the bottom is
    // the opposite of its bit 17. These are the first forty values that
    // gives, starting from all ones.
    [Fact]
    public void LettingGoOfTheTestBitStepsTheNoiseGenerator()
    {
        byte[] expected =
        [
            0xFE, 0xFE, 0xFC, 0xFC, 0xFC, 0xF8, 0xF8, 0xF8, 0xF8, 0xF0,
            0xF0, 0xE0, 0xE0, 0xE0, 0xC0, 0xC0, 0xC0, 0xC0, 0x81, 0x81,
            0x03, 0x03, 0x03, 0x07, 0x07, 0x07, 0x07, 0x0F, 0x0F, 0x1F,
            0x1F, 0x1F, 0x3F, 0x3F, 0x3F, 0x3F, 0x7E, 0x7E, 0xFC, 0xFC,
        ];

        var sid = WithNoiseCleared();
        sid.Write(Voice3 + 4, Noise);
        var heard = new byte[expected.Length];
        heard[0] = sid.Read(Oscillator3);

        for (var step = 1; step < heard.Length; step++)
        {
            sid.Write(Voice3 + 4, Noise | Test);
            Run(sid, 10);
            var held = sid.Read(Oscillator3);
            Run(sid, 10);
            Assert.Equal(held, sid.Read(Oscillator3));

            sid.Write(Voice3 + 4, Noise);
            Run(sid, 10);
            heard[step] = sid.Read(Oscillator3);
        }

        Assert.Equal(expected, heard);
    }

    // Held long enough, the test bit fills the noise generator with ones.
    // It isn't quick about it. Programs written against real chips show
    // that two frames of holding isn't enough.
    [Theory]
    [InlineData(40_000, false)]
    [InlineData(1_000_000, true)]
    public void HoldingTheTestBitClearsTheNoiseGeneratorEventually(int cycles, bool cleared)
    {
        var sid = WithNoiseCleared();
        SetFrequency(sid, Voice3, 0xFFFF);
        sid.Write(Voice3 + 4, Noise);
        Run(sid, 20_000);

        sid.Write(Voice3 + 4, Noise | Test);
        Run(sid, cycles);
        sid.Write(Voice3 + 4, Noise);
        SetFrequency(sid, Voice3, 0);
        Run(sid, 10);

        Assert.Equal(cleared, sid.Read(Oscillator3) == 0xFE);
    }

    // The shift register behind the noise is 23 bits long and wired so it
    // takes as long as it possibly could to come back to where it began.
    // Until then, it had better not sit still or settle into a rut.
    [Fact]
    public void NoiseKeepsComingUpWithNewValues()
    {
        var sid = new Sid();
        SetFrequency(sid, Voice3, 0xFFFF);
        sid.Write(Voice3 + 4, Noise);

        var seen = new HashSet<byte>();
        for (var step = 0; step < 4000; step++)
        {
            Run(sid, 16);
            seen.Add(sid.Read(Oscillator3));
        }

        Assert.Equal(256, seen.Count);
    }

    // With sync on, voice 3 starts over every time voice 2 gets halfway
    // around, which here is first at cycle 256.
    [Theory]
    [InlineData(false, 300, 0x12)]
    [InlineData(true, 255, 0x0F)]
    [InlineData(true, 256, 0x00)]
    [InlineData(true, 300, 0x02)]
    public void SyncRestartsAVoiceWhenItsNeighborComesAround(bool sync, int cycles, byte expected)
    {
        var sid = StartedFromZero();
        SetFrequency(sid, Voice2, 0x8000);
        SetFrequency(sid, Voice3, 0x1000);
        sid.Write(Voice3 + 4, (byte)(Sawtooth | (sync ? Sync : 0)));

        Run(sid, cycles);

        Assert.Equal(expected, sid.Read(Oscillator3));
    }

    // Ring modulation flips voice 3's triangle over whenever voice 2 is in
    // the first half of its trip around. Voice 3 isn't moving here, so
    // its triangle would otherwise sit at the bottom.
    [Theory]
    [InlineData(false, 300, 0x00)]
    [InlineData(true, 0, 0xFF)]
    [InlineData(true, 255, 0xFF)]
    [InlineData(true, 256, 0x00)]
    [InlineData(true, 511, 0x00)]
    [InlineData(true, 512, 0xFF)]
    public void RingModulationFlipsTheTriangleWithItsNeighbor(bool ring, int cycles, byte expected)
    {
        var sid = StartedFromZero();
        SetFrequency(sid, Voice2, 0x8000);
        sid.Write(Voice3 + 4, (byte)(Triangle | (ring ? Ring : 0)));

        Run(sid, cycles);

        Assert.Equal(expected, sid.Read(Oscillator3));
    }

    // Select the sawtooth along with the triangle and the triangle never
    // turns around: it keeps climbing through the second half too. What
    // comes out is the bits the two have in common.
    [Fact]
    public void TriangleDoesNotTurnAroundWhenTheSawtoothIsSelectedToo()
    {
        var sid = StartedFromZero();
        SetFrequency(sid, Voice3, 0x8000);
        sid.Write(Voice3 + 4, Triangle | Sawtooth);

        Run(sid, 300);

        Assert.Equal(0x04, sid.Read(Oscillator3));
    }

    // With no waveform selected, nothing drives the output, and it stays
    // where it was. Then it leaks away. How long that takes depends on
    // the chip. A test program written against real ones allows it five
    // seconds.
    [Fact]
    public void WithNoWaveformChosenTheOutputHoldsAndThenFades()
    {
        var sid = StartedFromZero();
        sid.Write(Voice3 + 4, Pulse);
        Run(sid, 10);
        Assert.Equal(0xFF, sid.Read(Oscillator3));

        sid.Write(Voice3 + 4, 0);
        Run(sid, 10);
        Assert.Equal(0xFF, sid.Read(Oscillator3));

        Run(sid, 5 * Sid.PalClockFrequency);
        Assert.Equal(0x00, sid.Read(Oscillator3));
    }

    // A chip that's just been switched on has every other bit of its
    // oscillators set, and its noise generator one step on from all ones.
    // Each waveform gives that away in its own way.
    [Theory]
    [InlineData(0, 0x00)]
    [InlineData(Noise, 0xFE)]
    [InlineData(Pulse, 0xFF)]
    [InlineData(Sawtooth, 0x55)]
    [InlineData(Triangle, 0xAA)]
    public void FreshlySwitchedOnChipStartsFromKnownValues(byte waveform, byte expected)
    {
        var sid = new Sid();

        sid.Write(Voice3 + 4, waveform);
        Run(sid, 4);

        Assert.Equal(expected, sid.Read(Oscillator3));
    }

    // The datasheet gives each of the sixteen attack rates as the time it
    // takes to get from silence to full volume.
    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 8)]
    [InlineData(2, 16)]
    [InlineData(3, 24)]
    [InlineData(4, 38)]
    [InlineData(5, 56)]
    [InlineData(6, 68)]
    [InlineData(7, 80)]
    [InlineData(8, 100)]
    [InlineData(9, 250)]
    [InlineData(10, 500)]
    [InlineData(11, 800)]
    [InlineData(12, 1000)]
    [InlineData(13, 3000)]
    [InlineData(14, 5000)]
    [InlineData(15, 8000)]
    public void AttackTakesAsLongAsTheDatasheetSays(int rate, int milliseconds)
    {
        // The datasheet's times are for a chip clocked at exactly 1 MHz.
        var sid = new Sid(1_000_000);
        sid.Write(Voice3 + 5, (byte)(rate << 4));
        sid.Write(Voice3 + 6, 0xF0);
        sid.Write(Voice3 + 4, Gate);

        var cycles = CyclesUntil(sid, () => sid.Read(Envelope3) == 0xFF);

        Assert.InRange(cycles / 1000.0, milliseconds * 0.8, milliseconds * 1.2);
    }

    // And release as the time to fall from full volume back to silence,
    // which at every rate is three times as long as the attack.
    [Theory]
    [InlineData(0, 6)]
    [InlineData(4, 114)]
    [InlineData(8, 300)]
    [InlineData(11, 2400)]
    public void ReleaseTakesAsLongAsTheDatasheetSays(int rate, int milliseconds)
    {
        var sid = new Sid(1_000_000);
        sid.Write(Voice3 + 6, (byte)(0xF0 | rate));
        sid.Write(Voice3 + 4, Gate);
        CyclesUntil(sid, () => sid.Read(Envelope3) == 0xFF);

        sid.Write(Voice3 + 4, 0);
        var cycles = CyclesUntil(sid, () => sid.Read(Envelope3) == 0x00);

        Assert.InRange(cycles / 1000.0, milliseconds * 0.8, milliseconds * 1.2);
    }

    // The fall isn't a straight line. It's quick at the top and slow at
    // the bottom, so by the halfway point in time it's long past halfway
    // down.
    [Fact]
    public void ReleaseFallsFastAtFirstAndSlowlyAtTheEnd()
    {
        var sid = new Sid(1_000_000);
        sid.Write(Voice3 + 6, 0xF8);
        sid.Write(Voice3 + 4, Gate);
        CyclesUntil(sid, () => sid.Read(Envelope3) == 0xFF);

        sid.Write(Voice3 + 4, 0);
        Run(sid, 150_000);

        Assert.InRange(sid.Read(Envelope3), 0x10, 0x40);
    }

    [Theory]
    [InlineData(0x0, 0x00)]
    [InlineData(0x5, 0x55)]
    [InlineData(0xA, 0xAA)]
    [InlineData(0xF, 0xFF)]
    public void DecayStopsAtTheSustainLevelAndStaysThere(int sustain, byte expected)
    {
        var sid = new Sid();
        sid.Write(Voice3 + 6, (byte)(sustain << 4));
        sid.Write(Voice3 + 4, Gate);

        Run(sid, 20_000);

        Assert.Equal(expected, sid.Read(Envelope3));

        Run(sid, 20_000);

        Assert.Equal(expected, sid.Read(Envelope3));
    }

    // The rest of these pin down the envelope to the cycle. The numbers
    // come from test programs that were checked against real chips, with
    // their set-up taken out: here the chip is new, so its rate counter
    // comes around on cycles 9, 18, 27, and so on, and a step it sets
    // off lands a cycle later.

    // Opening the gate takes four cycles to reach the envelope. A step
    // landing sooner than that still belongs to the release, and at zero
    // a release does nothing.
    [Theory]
    [InlineData(0, 10)]
    [InlineData(3, 10)]
    [InlineData(5, 10)]
    [InlineData(6, 10)]
    [InlineData(7, 19)]
    [InlineData(8, 19)]
    [InlineData(9, 19)]
    [InlineData(15, 19)]
    [InlineData(16, 28)]
    public void GateTakesFourCyclesToStartAnAttack(int gateAfter, int firstStepAt)
    {
        var sid = new Sid();
        Run(sid, gateAfter);
        sid.Write(Voice3 + 4, Gate);

        Assert.Equal(firstStepAt - gateAfter, CyclesUntil(sid, () => sid.Read(Envelope3) == 1));
    }

    // For the one cycle in which an attack starts, the chip goes by the
    // decay rate. If that's the very cycle the counter comes around on,
    // and the decay rate is a slower one, the step is missed, and the
    // counter has to go all the way around before the next: 32,767
    // cycles.
    [Theory]
    [InlineData(4, 10)]
    [InlineData(5, 9 + 32_767 + 1)]
    [InlineData(6, 10)]
    public void AttackGoesByTheDecayRateForItsFirstCycle(int gateAfter, int firstStepAt)
    {
        var sid = new Sid();
        sid.Write(Voice3 + 5, 0x01);
        Run(sid, gateAfter);
        sid.Write(Voice3 + 4, Gate);

        Assert.Equal(firstStepAt - gateAfter, CyclesUntil(sid, () => sid.Read(Envelope3) == 1));
    }

    // Closing the gate takes four cycles as well. A step that lands
    // before then still climbs. One that lands right as the release takes
    // hold was set off as a climb and comes out as a fall. Any later and
    // the release's own slow pace applies. The step in question lands on
    // cycle 154, and would make the level 17.
    [Theory]
    [InlineData(151, 17)]
    [InlineData(150, 15)]
    [InlineData(149, 16)]
    [InlineData(146, 16)]
    public void ClosingTheGateDuringAnAttackCatchesTheStepInFlight(int closeAfter, byte expected)
    {
        var sid = new Sid();
        sid.Write(Voice3 + 4, Gate);
        Run(sid, closeAfter);
        sid.Write(Voice3 + 4, 0);
        Run(sid, 158 - closeAfter);

        Assert.Equal(expected, sid.Read(Envelope3));
    }

    // Once the level is low enough that a fall only steps every other
    // time around, each of those steps takes one more cycle to land.
    [Fact]
    public void SlowedStepsTakeACycleLongerToLand()
    {
        var sid = new Sid();
        sid.Write(Voice3 + 4, Gate);
        CyclesUntil(sid, () => sid.Read(Envelope3) == 0xFF);

        var toSlowdown = CyclesUntil(sid, () => sid.Read(Envelope3) == 0x5D);
        var firstSlowStep = CyclesUntil(sid, () => sid.Read(Envelope3) == 0x5C);
        var secondSlowStep = CyclesUntil(sid, () => sid.Read(Envelope3) == 0x5B);

        Assert.Equal((0xFF - 0x5D) * 9, toSlowdown);
        Assert.Equal(19, firstSlowStep);
        Assert.Equal(18, secondSlowStep);
    }

    // The well-known envelope bug. Slow the rate down, let the counter run
    // past the fast rate's mark, then speed it up again: the counter has
    // to go all the way around, and the envelope stalls for 32,767 cycles.
    [Fact]
    public void RateCounterThatOvershootsGoesAllTheWayAround()
    {
        var sid = new Sid();
        sid.Write(Voice3 + 6, 0x01);
        sid.Write(Voice3 + 4, Gate);
        Run(sid, 27);
        sid.Write(Voice3 + 4, 0);
        Run(sid, 6);
        sid.Write(Voice3 + 4, Gate);
        Assert.Equal(0x03, sid.Read(Envelope3));

        var stalled = CyclesUntil(sid, () => sid.Read(Envelope3) == 0x04);

        Assert.Equal(36 + 32_767 + 1 - 33, stalled);
    }

    // Start an attack when the level is already at the top and the next
    // step carries it over the top and around to zero, where it sticks
    // until the gate is closed and opened again.
    [Fact]
    public void AttackFromTheTopWrapsAroundToZeroAndSticks()
    {
        var sid = new Sid();
        sid.Write(Voice3 + 5, 0x77);
        sid.Write(Voice3 + 4, Gate);
        CyclesUntil(sid, () => sid.Read(Envelope3) == 0xFF);
        Run(sid, 20);

        sid.Write(Voice3 + 4, 0);
        Run(sid, 6);
        sid.Write(Voice3 + 4, Gate);
        Run(sid, 320);
        Assert.Equal(0x00, sid.Read(Envelope3));

        Run(sid, 100_000);
        Assert.Equal(0x00, sid.Read(Envelope3));

        sid.Write(Voice3 + 4, 0);
        Run(sid, 10);
        sid.Write(Voice3 + 4, Gate);
        Run(sid, 1000);
        Assert.NotEqual(0x00, sid.Read(Envelope3));
    }

    [Fact]
    public void EnvelopeStaysSilentUntilTheGateOpens()
    {
        var sid = new Sid();
        sid.Write(Voice3 + 6, 0xF0);

        Run(sid, 5000);

        Assert.Equal(0x00, sid.Read(Envelope3));
    }

    [Fact]
    public void EnvelopeStaysAtZeroOnceReleased()
    {
        var sid = new Sid();
        sid.Write(Voice3 + 6, 0xF0);
        sid.Write(Voice3 + 4, Gate);
        Run(sid, 5000);
        sid.Write(Voice3 + 4, 0);

        Run(sid, 50_000);

        Assert.Equal(0x00, sid.Read(Envelope3));
    }

    // Opening the gate again partway through a release picks the attack
    // up from wherever the level had got to, not from silence.
    [Fact]
    public void OpeningTheGateAgainClimbsFromWhereTheLevelIs()
    {
        var sid = new Sid();
        sid.Write(Voice3 + 5, 0x80);
        sid.Write(Voice3 + 6, 0xF8);
        sid.Write(Voice3 + 4, Gate);
        CyclesUntil(sid, () => sid.Read(Envelope3) == 0xFF);
        sid.Write(Voice3 + 4, 0);
        CyclesUntil(sid, () => sid.Read(Envelope3) == 0x80);

        sid.Write(Voice3 + 4, Gate);
        Run(sid, 2000);

        Assert.InRange(sid.Read(Envelope3), 0x81, 0x90);
    }

    [Fact]
    public void RegistersThatCannotBeReadGiveBackTheLastThingWritten()
    {
        var sid = new Sid();

        sid.Write(0xD418, 0x4F);

        Assert.Equal(0x4F, sid.Read(0xD400));
        Assert.Equal(0x4F, sid.Read(0xD418));
    }

    // What they really give back is whatever last crossed the chip's data
    // lines, and reading one of the registers that can be read counts.
    [Theory]
    [InlineData(0xD400)]
    [InlineData(0xD410)]
    [InlineData(0xD418)]
    [InlineData(0xD41D)]
    [InlineData(0xD41F)]
    public void ReadingARealRegisterLeavesItsValueBehind(int address)
    {
        var sid = new Sid { PotX = 0x5A };
        sid.Write(0xD410, 0xA5);

        Assert.Equal(0x5A, sid.Read(0xD419));
        Assert.Equal(0x5A, sid.Read((ushort)address));
    }

    [Fact]
    public void EveryRealRegisterLeavesItsValueBehind()
    {
        var sid = new Sid { PotY = 0x33 };
        sid.Write(Voice3 + 4, Sawtooth);
        sid.Write(0xD410, 0xA5);

        Assert.Equal(0x33, sid.Read(0xD41A));
        Assert.Equal(0x33, sid.Read(0xD400));

        Assert.Equal(0x55, sid.Read(Oscillator3));
        Assert.Equal(0x55, sid.Read(0xD400));

        sid.Write(0xD410, 0xA5);
        Assert.Equal(0x00, sid.Read(Envelope3));
        Assert.Equal(0x00, sid.Read(0xD400));
    }

    [Fact]
    public void PaddlesReadAsTheHostSetsThem()
    {
        var sid = new Sid();

        Assert.Equal(0xFF, sid.Read(0xD419));
        Assert.Equal(0xFF, sid.Read(0xD41A));

        sid.PotX = 0x40;
        sid.PotY = 0x80;

        Assert.Equal(0x40, sid.Read(0xD419));
        Assert.Equal(0x80, sid.Read(0xD41A));
    }

    [Fact]
    public void RegistersRepeatEveryThirtyTwoAddresses()
    {
        var sid = StartedFromZero();
        SetFrequency(sid, Voice3 + 0x20, 0x8000);
        sid.Write(Voice3 + 0x3E0 + 4, Sawtooth);

        Run(sid, 100);

        Assert.Equal(0x32, sid.Read(Oscillator3 + 0x100));
    }

    [Fact]
    public void ResetSilencesEverything()
    {
        var sid = new Sid();
        SetFrequency(sid, Voice3, 0x8000);
        sid.Write(Voice3 + 6, 0xF0);
        sid.Write(Voice3 + 4, Sawtooth | Gate);
        Run(sid, 5000);

        sid.Reset();
        Run(sid, 100);

        Assert.Equal(0x00, sid.Read(Envelope3));
        Assert.Equal(0x00, sid.Read(0xD400));
    }

    // Reset clears the registers, the frequency among them, so the
    // oscillators stop. It doesn't put them back to the start.
    [Fact]
    public void ResetLeavesTheOscillatorsWhereTheyWere()
    {
        var sid = StartedFromZero();
        SetFrequency(sid, Voice3, 0x8000);
        sid.Write(Voice3 + 4, Sawtooth);
        Run(sid, 100);

        sid.Reset();
        Run(sid, 100);
        sid.Write(Voice3 + 4, Sawtooth);

        Assert.Equal(0x32, sid.Read(Oscillator3));
    }

    [Theory]
    [InlineData(44_100)]
    [InlineData(48_000)]
    [InlineData(22_050)]
    public void OneSecondOfCyclesMakesOneSecondOfSamples(int rate)
    {
        var sid = new Sid { SampleRate = rate };
        var samples = new float[rate];
        var total = 0;

        // Read as it goes, the way a host would, a frame at a time.
        for (var cycle = 0; cycle < Sid.PalClockFrequency; cycle++)
        {
            sid.Tick();
            if (cycle % 19_656 == 0)
            {
                total += sid.ReadSamples(samples);
            }
        }

        total += sid.ReadSamples(samples);

        Assert.InRange(total, rate - 1, rate);
        Assert.Equal(0, sid.SamplesAvailable);
    }

    // Concert A is 440 cycles a second. Count how many times a second of
    // sound climbs through zero, and that's the pitch.
    [Theory]
    [InlineData(Sawtooth)]
    [InlineData(Triangle)]
    [InlineData(Pulse)]
    public void VoicePlaysAtThePitchItsFrequencyRegistersAskFor(byte waveform)
    {
        var sid = StartedFromZero();
        var samples = PlayOneSecond(sid, voice: 0xD400, waveform, volume: 15);

        var climbs = 0;
        for (var index = 1; index < samples.Length; index++)
        {
            if (samples[index - 1] < 0 && samples[index] >= 0)
            {
                climbs++;
            }
        }

        Assert.InRange(climbs, 439, 441);
        Assert.InRange(samples.Max(), 0.1f, 1.0f);
        Assert.InRange(samples.Min(), -1.0f, -0.1f);
    }

    [Fact]
    public void VolumeAtZeroIsSilence()
    {
        var sid = new Sid();

        var samples = PlayOneSecond(sid, voice: 0xD400, Sawtooth, volume: 0);

        Assert.All(samples, sample => Assert.Equal(0f, sample));
    }

    [Fact]
    public void QuieterVolumeIsAQuieterSound()
    {
        var loud = PlayOneSecond(new Sid(), voice: 0xD400, Sawtooth, volume: 15);
        var quiet = PlayOneSecond(new Sid(), voice: 0xD400, Sawtooth, volume: 5);

        // Skip the first tenth of a second, while the output settles.
        var loudest = loud.Skip(4410).Max();
        var quietest = quiet.Skip(4410).Max();

        Assert.InRange(quietest / loudest, 0.30f, 0.37f);
    }

    // Bit 7 of the volume register disconnects voice 3 from the output,
    // so a program can use it as a source of numbers without having to
    // listen to it.
    [Fact]
    public void VoiceThreeCanBeTakenOutOfTheMix()
    {
        var sid = new Sid();

        var samples = PlayOneSecond(sid, voice: Voice3, Sawtooth, volume: 0x8F);

        Assert.All(samples.Skip(22_050), sample => Assert.InRange(sample, -0.001f, 0.001f));
        Assert.NotEqual(0x00, sid.Read(Envelope3));
    }

    // Programs play recorded sound by changing the volume register
    // thousands of times a second with every voice silent. That works
    // because the chip's output doesn't rest at zero.
    [Fact]
    public void ChangingTheVolumeAloneMakesASound()
    {
        var sid = new Sid();
        var samples = new float[4410];

        for (var cycle = 0; cycle < Sid.PalClockFrequency / 10; cycle++)
        {
            if (cycle % 1000 == 0)
            {
                sid.Write(0xD418, (byte)(cycle % 2000 == 0 ? 0x0F : 0x00));
            }

            sid.Tick();
        }

        var count = sid.ReadSamples(samples);

        Assert.InRange(samples.Take(count).Max(), 0.1f, 1.0f);
        Assert.InRange(samples.Take(count).Min(), -1.0f, -0.1f);
    }

    // Left alone, a steady output dies away to nothing, as it does after
    // the capacitor on the real machine's audio output.
    [Fact]
    public void SteadyOutputSettlesToSilence()
    {
        var sid = new Sid();
        sid.Write(0xD418, 0x0F);
        var samples = new float[44_100];

        Run(sid, Sid.PalClockFrequency);
        sid.ReadSamples(samples);

        Assert.InRange(samples[^1], -0.001f, 0.001f);
    }

    [Fact]
    public void SamplesNobodyReadsAreDroppedAfterASecond()
    {
        var sid = new Sid();

        Run(sid, Sid.PalClockFrequency * 3);

        Assert.Equal(44_100, sid.SamplesAvailable);
    }

    [Fact]
    public void ReadingTakesOnlyAsManySamplesAsThereIsRoomFor()
    {
        var sid = new Sid();
        Run(sid, Sid.PalClockFrequency / 10);
        var waiting = sid.SamplesAvailable;

        var taken = sid.ReadSamples(new float[100]);

        Assert.Equal(100, taken);
        Assert.Equal(waiting - 100, sid.SamplesAvailable);
    }

    [Fact]
    public void SampleRateHasToMakeSense()
    {
        var sid = new Sid();

        Assert.Throws<ArgumentOutOfRangeException>(() => sid.SampleRate = 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => sid.SampleRate = Sid.PalClockFrequency + 1);
        Assert.Throws<ArgumentOutOfRangeException>(() => new Sid(0));
    }

    private static void SetFrequency(Sid sid, int voice, int frequency)
    {
        sid.Write((ushort)voice, (byte)frequency);
        sid.Write((ushort)(voice + 1), (byte)(frequency >> 8));
    }

    // A chip whose oscillators have been put back to zero with the test
    // bit, since a new one starts them somewhere else.
    private static Sid StartedFromZero()
    {
        var sid = new Sid();
        foreach (var voice in new[] { 0xD400, Voice2, Voice3 })
        {
            sid.Write((ushort)(voice + 4), Test);
            sid.Tick();
            sid.Write((ushort)(voice + 4), 0);
        }

        return sid;
    }

    // A chip whose third voice has had its test bit held for long enough
    // to fill the noise generator with ones, and then let go.
    private static Sid WithNoiseCleared()
    {
        var sid = new Sid();
        sid.Write(Voice3 + 4, Test);
        Run(sid, 1_000_000);
        sid.Write(Voice3 + 4, 0);
        return sid;
    }

    private static void Run(Sid sid, int cycles)
    {
        for (var cycle = 0; cycle < cycles; cycle++)
        {
            sid.Tick();
        }
    }

    private static int CyclesUntil(Sid sid, Func<bool> done)
    {
        var cycles = 0;
        while (!done())
        {
            sid.Tick();
            if (++cycles > 20_000_000)
            {
                Assert.Fail("It never happened.");
            }
        }

        return cycles;
    }

    // Holds a 440 Hz note at full sustain for a second and hands back the
    // sound.
    private static float[] PlayOneSecond(Sid sid, int voice, byte waveform, byte volume)
    {
        // The frequency register is the pitch times 2 to the 24th, over
        // the clock.
        var frequency = (int)Math.Round(440.0 * (1 << 24) / Sid.PalClockFrequency);
        SetFrequency(sid, voice, frequency);
        sid.Write((ushort)(voice + 3), 0x08);
        sid.Write((ushort)(voice + 6), 0xF0);
        sid.Write((ushort)(voice + 4), (byte)(waveform | Gate));
        sid.Write(0xD418, volume);

        Run(sid, Sid.PalClockFrequency);

        var samples = new float[sid.SamplesAvailable];
        sid.ReadSamples(samples);
        return samples;
    }
}
