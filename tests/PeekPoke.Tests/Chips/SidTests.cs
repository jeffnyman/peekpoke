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
        var sid = new Sid();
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
        var sid = new Sid();
        SetFrequency(sid, Voice3, 0x8000);
        sid.Write(Voice3 + 4, Triangle);

        Run(sid, cycles);

        Assert.Equal(expected, sid.Read(Oscillator3));
    }

    // The pulse width is compared against the top 12 bits of the count.
    // Below it the output is all the way down, and from there on it's all
    // the way up. At this frequency those 12 bits go up by 8 a cycle.
    [Theory]
    [InlineData(0x800, 255, 0x00)]
    [InlineData(0x800, 256, 0xFF)]
    [InlineData(0x400, 127, 0x00)]
    [InlineData(0x400, 128, 0xFF)]
    [InlineData(0xC00, 383, 0x00)]
    [InlineData(0xC00, 384, 0xFF)]
    public void PulseIsLowUntilTheCountReachesThePulseWidth(int width, int cycles, byte expected)
    {
        var sid = new Sid();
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
        var sid = new Sid();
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

    // Noise only changes when bit 19 of the count goes high. At this
    // frequency that's once every 256 cycles, starting at the 128th.
    [Fact]
    public void NoiseMovesOnOnlyWhenTheOscillatorClocksIt()
    {
        var sid = new Sid();
        SetFrequency(sid, Voice3, 0x1000);
        sid.Write(Voice3 + 4, Noise);

        Run(sid, 127);
        var before = sid.Read(Oscillator3);
        Run(sid, 1);
        var first = sid.Read(Oscillator3);
        Run(sid, 255);
        var stillFirst = sid.Read(Oscillator3);
        Run(sid, 1);
        var second = sid.Read(Oscillator3);
        Run(sid, 256);
        var third = sid.Read(Oscillator3);

        Assert.Equal(0xFF, before);
        Assert.Equal([0xFE, 0xFE, 0xFE, 0xFC], [first, stillFirst, second, third]);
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
            0xC0, 0xC0, 0x81, 0x81, 0x03, 0x03, 0x03, 0x06, 0x06, 0x04, 0x04, 0x0C,
            0x08, 0x18, 0x18, 0x18, 0x30, 0x30, 0x20, 0x20, 0x61, 0x41, 0xC3, 0xC3,
            0xC3, 0x87, 0x87, 0x07, 0x07, 0x0F, 0x0E, 0x1E, 0x1C, 0x1C, 0x3C, 0x38,
            0x38, 0x38, 0x79, 0x71, 0xF3, 0xE3, 0xE3, 0xE6, 0xC6, 0xC4, 0xC4, 0xCC,
        ];

        var sid = new Sid();
        SetFrequency(sid, Voice3, 0x1000);
        sid.Write(Voice3 + 4, Noise);
        Run(sid, 128 + (15 * 256));

        var heard = new byte[expected.Length];
        for (var step = 0; step < heard.Length; step++)
        {
            Run(sid, 256);
            heard[step] = sid.Read(Oscillator3);
        }

        Assert.Equal(expected, heard);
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
        var sid = new Sid();
        SetFrequency(sid, Voice2, 0x8000);
        SetFrequency(sid, Voice3, 0x1000);
        sid.Write(Voice3 + 4, (byte)(Sawtooth | (sync ? Sync : 0)));

        Run(sid, cycles);

        Assert.Equal(expected, sid.Read(Oscillator3));
    }

    // Ring modulation flips voice 3's triangle over whenever voice 2 is in
    // the second half of its trip around. Voice 3 isn't moving here, so
    // its triangle would otherwise sit at the bottom.
    [Theory]
    [InlineData(false, 300, 0x00)]
    [InlineData(true, 255, 0x00)]
    [InlineData(true, 256, 0xFF)]
    [InlineData(true, 511, 0xFF)]
    [InlineData(true, 512, 0x00)]
    public void RingModulationFlipsTheTriangleWithItsNeighbor(bool ring, int cycles, byte expected)
    {
        var sid = new Sid();
        SetFrequency(sid, Voice2, 0x8000);
        sid.Write(Voice3 + 4, (byte)(Triangle | (ring ? Ring : 0)));

        Run(sid, cycles);

        Assert.Equal(expected, sid.Read(Oscillator3));
    }

    [Fact]
    public void WithNoWaveformChosenTheVoicePutsOutNothing()
    {
        var sid = new Sid();
        SetFrequency(sid, Voice3, 0x8000);

        Run(sid, 300);

        Assert.Equal(0x00, sid.Read(Oscillator3));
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
        var sid = new Sid();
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

        Assert.Equal(0x00, sid.Read(Oscillator3));
        Assert.Equal(0x00, sid.Read(Envelope3));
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
        var sid = new Sid();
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
