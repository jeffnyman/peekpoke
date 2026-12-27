using PeekPoke.Chips;

namespace PeekPoke.Tests.Chips;

// What the chip does when a program selects more than one waveform at
// once. The datasheet says not to. Programs do it anyway, because some
// of the combinations make sounds nothing else on the chip can, and
// because of what one of them does to the noise generator.
//
// The numbers these tests expect are ones a real chip gave, except
// where a test says otherwise: they come from the samples and results
// that ship with the VICE project's test programs.
public sealed class SidCombinedWaveformTests
{
    private const ushort Voice3 = 0xD40E;
    private const ushort Oscillator3 = 0xD41B;

    private const byte Test = 0x08;
    private const byte Triangle = 0x10;
    private const byte Sawtooth = 0x20;
    private const byte Pulse = 0x40;
    private const byte Noise = 0x80;

    // The chip ties the selected waveforms' outputs together, line by
    // line, and each line ends up high only if enough of the lines
    // around it are high too. Most of the time not enough are, and what
    // comes out is silence. The cycle counts here are also the top
    // twelve bits of the oscillator's count, since it goes up by one of
    // those per cycle.
    [Theory]
    [InlineData(Triangle | Sawtooth, 0x180, 0x00)]
    [InlineData(Triangle | Sawtooth, 0x400, 0x00)]
    [InlineData(Triangle | Sawtooth, 0x7E0, 0x38)]
    [InlineData(Triangle | Sawtooth, 0x7FF, 0x3F)]
    [InlineData(Sawtooth | Pulse, 0x100, 0x00)]
    [InlineData(Sawtooth | Pulse, 0x1FF, 0x1F)]
    [InlineData(Sawtooth | Pulse, 0x3FF, 0x3F)]
    [InlineData(Triangle | Sawtooth | Pulse, 0x400, 0x00)]
    [InlineData(Triangle | Sawtooth | Pulse, 0x7FE, 0x7E)]
    [InlineData(Triangle | Sawtooth | Pulse, 0x7FF, 0x7F)]
    [InlineData(Triangle | Pulse, 0x1FF, 0x3F)]
    [InlineData(Triangle | Pulse, 0x200, 0x00)]
    [InlineData(Triangle | Pulse, 0x2FF, 0x5F)]
    [InlineData(Triangle | Pulse, 0x7FF, 0xFF)]
    [InlineData(Triangle | Pulse, 0x80F, 0xE0)]
    [InlineData(Triangle | Pulse, 0x81D, 0xC0)]
    [InlineData(Triangle | Pulse, 0xE00, 0x3F)]
    public void WaveformsSelectedTogetherMostlyCancelOut(byte waveforms, int cycles, byte expected)
    {
        var sid = StartedFromZero();
        SetFrequency(sid, 0x1000);
        sid.Write(Voice3 + 4, waveforms);

        Run(sid, cycles);

        Assert.Equal(expected, sid.Read(Oscillator3));
    }

    // When the pulse is one of them and it's low, it wins outright.
    [Theory]
    [InlineData(Triangle | Pulse)]
    [InlineData(Sawtooth | Pulse)]
    [InlineData(Triangle | Sawtooth | Pulse)]
    public void LowPulseSilencesWhateverItIsCombinedWith(byte waveforms)
    {
        var sid = StartedFromZero();
        SetFrequency(sid, 0x1000);
        sid.Write(Voice3 + 2, 0xFF);
        sid.Write(Voice3 + 3, 0x0F);
        sid.Write(Voice3 + 4, waveforms);

        for (var cycle = 0; cycle < 0xFF0; cycle++)
        {
            sid.Tick();
            Assert.Equal(0x00, sid.Read(Oscillator3));
        }
    }

    // The output's top line doubles as the top bit of the oscillator's
    // count whenever the sawtooth is selected. So a combination that
    // holds that line low takes the top bit out of the count, and the
    // sawtooth never gets past halfway: here it comes back around to
    // the same value it had at the halfway mark the first time.
    [Theory]
    [InlineData(Triangle | Sawtooth, 0x7FF, 0xFFF, 0x3F)]
    [InlineData(Sawtooth | Pulse, 0x3FF, 0xBFF, 0x3F)]
    public void SawtoothInACombinationNeverGetsPastHalfway(byte waveforms, int first, int second, byte expected)
    {
        var sid = StartedFromZero();
        SetFrequency(sid, 0x1000);
        sid.Write(Voice3 + 4, waveforms);

        Run(sid, first);
        Assert.Equal(expected, sid.Read(Oscillator3));

        Run(sid, second - first);
        Assert.Equal(expected, sid.Read(Oscillator3));
    }

    // The same thing caught in the act: a plain sawtooth that has made
    // it past halfway loses its top bit the moment something that pulls
    // the top line low is switched in beside it, and doesn't get it
    // back when that's switched out again.
    [Theory]
    [InlineData(Triangle)]
    [InlineData(Pulse)]
    public void PullingTheTopLineLowTakesTheTopBitOffTheCount(byte other)
    {
        var sid = StartedFromZero();
        SetFrequency(sid, 0x0001);
        sid.Write(Voice3 + 2, 0xFF);
        sid.Write(Voice3 + 3, 0x0F);
        sid.Write(Voice3 + 4, Sawtooth);
        while ((sid.Read(Oscillator3) & 0x80) == 0)
        {
            Run(sid, 1000);
        }

        sid.Write(Voice3 + 4, (byte)(Sawtooth | other));
        Run(sid, 4);
        sid.Write(Voice3 + 4, Sawtooth);
        Run(sid, 4);

        Assert.Equal(0x00, sid.Read(Oscillator3) & 0x80);
    }

    // On its own the sawtooth keeps its top bit, naturally.
    [Fact]
    public void PlainSawtoothKeepsItsTopBit()
    {
        var sid = StartedFromZero();
        SetFrequency(sid, 0x1000);
        sid.Write(Voice3 + 4, Sawtooth);

        Run(sid, 0xC00);

        Assert.Equal(0xC0, sid.Read(Oscillator3));
    }

    // Noise tied to another waveform works the other way around from
    // what you'd hope. A line the other waveform holds low doesn't just
    // read as low. It drags the noise generator's own bit down, and the
    // bit stays down after the other waveform is gone. Here the
    // oscillator is stopped at zero, where a triangle or a sawtooth
    // holds every line low.
    //
    // Each case sets one combination with the test bit held, lets go of
    // the test bit into another, and then steps the generator along
    // with noise alone, reading it after each step. A generator nothing
    // had interfered with gives the first row.
    [Theory]
    [InlineData(0x80, 0x80, new byte[] { 0xFE, 0xFC, 0xFC, 0xFC, 0xF8, 0xF8, 0xF8, 0xF8, 0xF0, 0xF0 })]
    [InlineData(0x80, 0x90, new byte[] { 0xFE, 0x6C, 0xD8, 0xB5, 0xD8, 0x6A, 0xB1, 0xF8, 0x07, 0xF0 })]
    [InlineData(0x80, 0xA0, new byte[] { 0xFE, 0x6C, 0xD8, 0xB5, 0xD8, 0x6A, 0xB1, 0xF8, 0x07, 0xF0 })]
    [InlineData(0x80, 0xC0, new byte[] { 0xFE, 0xFC, 0xFC, 0xFC, 0xF8, 0xF8, 0xF8, 0xF8, 0xF0, 0xF0 })]
    [InlineData(0x90, 0x80, new byte[] { 0xFE, 0xFC, 0xFC, 0xFC, 0xF8, 0xF8, 0xF8, 0xF8, 0xF0, 0xF0 })]
    [InlineData(0x90, 0x90, new byte[] { 0x6C, 0x48, 0x91, 0x91, 0x4A, 0x23, 0xB1, 0x07, 0x07, 0x62 })]
    [InlineData(0x90, 0xA0, new byte[] { 0xFE, 0x6C, 0xD8, 0xB5, 0xD8, 0x6A, 0xB1, 0xF8, 0x07, 0xF0 })]
    [InlineData(0x90, 0xC0, new byte[] { 0xFE, 0xFC, 0xFC, 0xFC, 0xF8, 0xF8, 0xF8, 0xF8, 0xF0, 0xF0 })]
    [InlineData(0x90, 0xD0, new byte[] { 0x6C, 0x48, 0x91, 0x91, 0x4A, 0x23, 0xB1, 0x07, 0x07, 0x62 })]
    [InlineData(0xA0, 0xE0, new byte[] { 0x6C, 0x48, 0x91, 0x91, 0x4A, 0x23, 0xB1, 0x07, 0x07, 0x62 })]
    [InlineData(0xC0, 0x80, new byte[] { 0xFE, 0xFC, 0xFC, 0xFC, 0xF8, 0xF8, 0xF8, 0xF8, 0xF0, 0xF0 })]
    [InlineData(0xC0, 0xC0, new byte[] { 0xFE, 0xFC, 0xFC, 0xFC, 0xF8, 0xF8, 0xF8, 0xF8, 0xF0, 0xF0 })]
    [InlineData(0xC0, 0x90, new byte[] { 0xFE, 0x6C, 0xD8, 0xB5, 0xD8, 0x6A, 0xB1, 0xF8, 0x07, 0xF0 })]
    [InlineData(0xD0, 0xC0, new byte[] { 0xFC, 0xF8, 0xF4, 0xF8, 0xE8, 0xF0, 0xF8, 0xC0, 0xF0, 0xE0 })]
    [InlineData(0xD0, 0xE0, new byte[] { 0xFC, 0x68, 0xD0, 0xB1, 0xC8, 0x62, 0xB1, 0xC0, 0x07, 0xE0 })]
    [InlineData(0xF0, 0xF0, new byte[] { 0x6C, 0x48, 0x91, 0x91, 0x4A, 0x23, 0xB1, 0x07, 0x07, 0x62 })]
    public void LinesHeldLowGetWrittenIntoTheNoiseGenerator(byte held, byte released, byte[] expected)
    {
        var sid = WithNoiseFilled();
        sid.Write(Voice3 + 4, (byte)(held | Test));
        Run(sid, 4);
        sid.Write(Voice3 + 4, released);
        Run(sid, 12);

        var read = new byte[expected.Length];
        for (var step = 0; step < read.Length; step++)
        {
            sid.Write(Voice3 + 4, Noise | Test);
            Run(sid, 6);
            sid.Write(Voice3 + 4, Noise);
            Run(sid, 4);
            read[step] = sid.Read(Oscillator3);
        }

        Assert.Equal(expected, read);
    }

    // Noise with the pulse is the odd one. A high pulse doesn't hold
    // any line low, but it does tie all twelve together, and the noise
    // generator only drives eight of them. Even with every one of its
    // bits set, the lowest two sag far enough to read as zero.
    [Fact]
    public void NoiseWithPulseNeverReadsHigherThanTwoFiftyTwo()
    {
        var sid = WithNoiseFilled();

        sid.Write(Voice3 + 4, Noise | Pulse | Test);
        Run(sid, 4);

        Assert.Equal(0xFC, sid.Read(Oscillator3));
    }

    // And with any bit clear, the whole lot collapses.
    [Fact]
    public void NoiseWithPulseCollapsesOnceAnyBitIsClear()
    {
        var sid = WithNoiseFilled();
        sid.Write(Voice3 + 4, Noise | Test);
        Run(sid, 4);
        sid.Write(Voice3 + 4, Noise);
        Run(sid, 4);
        Assert.Equal(0xFE, sid.Read(Oscillator3));

        sid.Write(Voice3 + 4, Noise | Pulse);
        Run(sid, 4);

        Assert.Equal(0x00, sid.Read(Oscillator3));
    }

    // A collapse like that only reads as zero while the generator sits
    // still. It's when the generator steps that the zeros get in. Let
    // it run that way for a moment and it's empty, and an empty
    // generator stays empty: this is how a program that selects noise
    // and pulse together ends up with a voice that won't make noise
    // any more. Holding the test bit for a while is the only way back.
    [Fact]
    public void NoiseLeftRunningWithPulseGoesSilentUntilTheTestBitRevivesIt()
    {
        var sid = WithNoiseFilled();
        SetFrequency(sid, 0xFFFF);
        sid.Write(Voice3 + 4, Noise | Pulse);
        Run(sid, 20_000);

        sid.Write(Voice3 + 4, Noise);
        for (var cycle = 0; cycle < 20_000; cycle++)
        {
            sid.Tick();
            Assert.Equal(0x00, sid.Read(Oscillator3));
        }

        sid.Write(Voice3 + 4, Noise | Test);
        Run(sid, 1_000_000);
        sid.Write(Voice3 + 4, Noise);
        Run(sid, 100);

        Assert.NotEqual(0x00, sid.Read(Oscillator3));
    }

    // Letting go of the test bit steps the generator, which would
    // ordinarily pick the collapse up. It doesn't if the pulse is still
    // selected afterwards. Real chips show both halves of this, and
    // it's here because they do, not because it makes obvious sense.
    // The first row is a real chip's. The second is what this model
    // gives. No test program checks that exact sequence, but one that
    // real chips pass only comes out right with it.
    [Theory]
    [InlineData(Noise | Pulse, new byte[] { 0xFC, 0xFC, 0xFC, 0xF8, 0xF8 })]
    [InlineData(Noise, new byte[] { 0x6C, 0xD8, 0xB5, 0xD8, 0x6A })]
    public void SteppingOutOfACollapseOnlyCountsIfThePulseGoesAway(byte released, byte[] expected)
    {
        var sid = WithNoiseFilled();
        sid.Write(Voice3 + 4, Noise);
        Run(sid, 4);
        sid.Write(Voice3 + 4, Noise | Pulse | Test);
        Run(sid, 4);
        Assert.Equal(0x00, sid.Read(Oscillator3));

        sid.Write(Voice3 + 4, released);
        Run(sid, 4);

        var read = new byte[expected.Length];
        for (var step = 0; step < read.Length; step++)
        {
            sid.Write(Voice3 + 4, Noise | Test);
            Run(sid, 6);
            sid.Write(Voice3 + 4, Noise);
            Run(sid, 4);
            read[step] = sid.Read(Oscillator3);
        }

        Assert.Equal(expected, read);
    }

    // The same collapse, stopped before the generator has stepped,
    // leaves no mark.
    [Fact]
    public void CollapsedLinesLeaveTheGeneratorAloneWhileItSitsStill()
    {
        var sid = WithNoiseFilled();
        sid.Write(Voice3 + 4, Noise | Test);
        Run(sid, 4);
        sid.Write(Voice3 + 4, Noise | Pulse);
        Run(sid, 50);
        Assert.Equal(0x00, sid.Read(Oscillator3));

        sid.Write(Voice3 + 4, Noise);
        Run(sid, 4);

        Assert.Equal(0xFE, sid.Read(Oscillator3));
    }

    // A pulse that's low is a different matter. That holds every line
    // low the ordinary way, and wipes the generator out on the spot.
    [Fact]
    public void NoiseWithALowPulseIsWipedOutAtOnce()
    {
        var sid = WithNoiseFilled();
        sid.Write(Voice3 + 2, 0xFF);
        sid.Write(Voice3 + 3, 0x0F);
        sid.Write(Voice3 + 4, Noise | Test);
        Run(sid, 4);
        sid.Write(Voice3 + 4, Noise | Pulse);
        Run(sid, 4);

        sid.Write(Voice3 + 4, Noise);
        Run(sid, 4);

        Assert.Equal(0x00, sid.Read(Oscillator3));
    }

    private static void SetFrequency(Sid sid, int frequency)
    {
        sid.Write(Voice3, (byte)frequency);
        sid.Write(Voice3 + 1, (byte)(frequency >> 8));
    }

    // A chip whose third oscillator has been put back to zero.
    private static Sid StartedFromZero()
    {
        var sid = new Sid();
        sid.Write(Voice3 + 4, Test);
        sid.Tick();
        sid.Write(Voice3 + 4, 0);
        return sid;
    }

    // A chip whose third voice has had its test bit held long enough to
    // fill the noise generator with ones. The test bit is still held,
    // and the oscillator is stopped at zero.
    private static Sid WithNoiseFilled()
    {
        var sid = new Sid();
        sid.Write(Voice3 + 4, Noise | Test);
        Run(sid, 1_000_000);
        return sid;
    }

    private static void Run(Sid sid, int cycles)
    {
        for (var cycle = 0; cycle < cycles; cycle++)
        {
            sid.Tick();
        }
    }
}
