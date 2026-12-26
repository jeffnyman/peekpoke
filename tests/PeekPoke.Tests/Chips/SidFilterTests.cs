using PeekPoke.Chips;

namespace PeekPoke.Tests.Chips;

// The filter is checked the way you'd check one on a bench: play a note
// through it, play the same note around it, and compare how loud the two
// come out. What the answer should be comes from the textbook formula for
// a second order filter, worked out here on its own, and from the cutoff
// range in the datasheet.
public sealed class SidFilterTests
{
    private const byte Gate = 0x01;
    private const byte Triangle = 0x10;

    private const byte Voice1ToFilter = 0x01;
    private const byte Voice3ToFilter = 0x04;

    private const byte LowPass = 0x10;
    private const byte BandPass = 0x20;
    private const byte HighPass = 0x40;
    private const byte Voice3Off = 0x80;

    // With the resonance at zero, the filter is as flat as a second order
    // filter gets, and that's a Q of one over the square root of two.
    private const double FlatQ = 0.7071;

    // Well under the cutoff a low-pass filter leaves a note alone. At the
    // cutoff it's down to 71 percent. From there on it falls away by a
    // factor of four for every doubling of the pitch.
    [Theory]
    [InlineData(256, 100)]
    [InlineData(256, 400)]
    [InlineData(256, 1527)]
    [InlineData(256, 3054)]
    [InlineData(64, 404)]
    [InlineData(64, 1616)]
    [InlineData(64, 3232)]
    [InlineData(40, 264)]
    [InlineData(40, 1056)]
    public void LowPassKeepsWhatIsBelowTheCutoff(int setting, double note)
    {
        var ratio = NoteOverCutoff(setting, note);
        var expected = 1 / Bottom(ratio, FlatQ);

        Assert.Equal(expected, Gain(note, setting, resonance: 0, LowPass), expected * 0.08);
    }

    // A high-pass filter is the same thing upside down.
    [Theory]
    [InlineData(256, 3054)]
    [InlineData(256, 1527)]
    [InlineData(256, 764)]
    [InlineData(256, 382)]
    [InlineData(1024, 3000)]
    [InlineData(1024, 1500)]
    [InlineData(1535, 3000)]
    [InlineData(2047, 3000)]
    [InlineData(2047, 1500)]
    public void HighPassKeepsWhatIsAboveTheCutoff(int setting, double note)
    {
        var ratio = NoteOverCutoff(setting, note);
        var expected = ratio * ratio / Bottom(ratio, FlatQ);

        Assert.Equal(expected, Gain(note, setting, resonance: 0, HighPass), expected * 0.08);
    }

    // A band-pass filter is loudest at the cutoff and falls away on both
    // sides, by a factor of two for every doubling.
    [Theory]
    [InlineData(256, 191)]
    [InlineData(256, 764)]
    [InlineData(256, 1527)]
    [InlineData(256, 3054)]
    [InlineData(64, 3232)]
    public void BandPassKeepsWhatIsAroundTheCutoff(int setting, double note)
    {
        var ratio = NoteOverCutoff(setting, note);
        var expected = ratio / Bottom(ratio, FlatQ);

        Assert.Equal(expected, Gain(note, setting, resonance: 0, BandPass), expected * 0.08);
    }

    // Low-pass and high-pass together leave a hole at the cutoff, and
    // pass everything well away from it.
    [Fact]
    public void LowPassAndHighPassTogetherCutOutTheMiddle()
    {
        const byte Notch = LowPass | HighPass;

        Assert.InRange(Gain(1527, 256, resonance: 0, Notch), 0.0, 0.05);
        Assert.InRange(Gain(150, 256, resonance: 0, Notch), 0.9, 1.1);
        Assert.InRange(Gain(404, 64, resonance: 0, Notch), 0.0, 0.05);
        Assert.InRange(Gain(3600, 64, resonance: 0, Notch), 0.9, 1.1);
    }

    // The datasheet has the cutoff going from 30 Hz to 12 kHz in even
    // steps. A flat low-pass filter passes 71 percent of a note that sits
    // right on its cutoff, so that's where to look for it. The chip's
    // highest note is a little under 4 kHz, so this only works for the
    // bottom third of the range. The high-pass cases above cover the rest.
    [Theory]
    [InlineData(0x020)]
    [InlineData(0x040)]
    [InlineData(0x100)]
    [InlineData(0x200)]
    [InlineData(0x280)]
    public void CutoffIsWhereTheDatasheetPutsIt(int setting)
    {
        var cutoff = 30.0 + ((12_000.0 - 30.0) * setting / 2047);

        Assert.Equal(FlatQ, Gain(cutoff, setting, resonance: 0, LowPass), 0.05);
    }

    // The low three bits of the cutoff have a register of their own. Seven
    // steps of it move the cutoff by about 41 Hz, which is a lot when the
    // cutoff is only 30 to begin with.
    [Fact]
    public void LowBitsOfTheCutoffCount()
    {
        Assert.Equal(FlatQ, Gain(30.0 + (11_970.0 * 7 / 2047), 7, resonance: 0, LowPass), 0.05);
        Assert.InRange(Gain(30.0 + (11_970.0 * 7 / 2047), 0, resonance: 0, LowPass), 0.0, 0.25);
    }

    // Resonance makes the filter ring at its cutoff: the more of it, the
    // louder a note there comes through. Away from the cutoff it changes
    // very little.
    [Fact]
    public void ResonanceBoostsWhatIsAtTheCutoff()
    {
        double[] gains =
        [
            Gain(1527, 256, resonance: 0, LowPass),
            Gain(1527, 256, resonance: 5, LowPass),
            Gain(1527, 256, resonance: 10, LowPass),
            Gain(1527, 256, resonance: 15, LowPass),
        ];

        Assert.Equal(FlatQ, gains[0], 0.05);
        Assert.True(gains[0] < gains[1] && gains[1] < gains[2] && gains[2] < gains[3]);
        Assert.InRange(gains[3], 1.2, 2.5);

        Assert.InRange(Gain(150, 256, resonance: 15, LowPass), 0.95, 1.05);
    }

    // A voice that isn't sent to the filter doesn't care what the filter
    // is set to.
    [Fact]
    public void VoiceNotSentToTheFilterIsLeftAlone()
    {
        var around = Loudness(3000, sid => sid.Write(0xD418, 0x0F));
        var ignored = Loudness(3000, sid =>
        {
            sid.Write(0xD416, 0x02);
            sid.Write(0xD417, 0xF6);
            sid.Write(0xD418, LowPass | 0x0F);
        });

        Assert.Equal(around, ignored, around * 0.001);
    }

    // The filter's outputs only reach the speaker when a mode is chosen.
    // Send a voice in with none chosen and it's gone.
    [Fact]
    public void VoiceSentToTheFilterWithNoModeChosenIsNotHeard()
    {
        var around = Loudness(440, sid => sid.Write(0xD418, 0x0F));
        var lost = Loudness(440, sid =>
        {
            sid.Write(0xD416, 0x80);
            sid.Write(0xD417, Voice1ToFilter);
            sid.Write(0xD418, 0x0F);
        });

        Assert.InRange(around, 0.1, 1.0);
        Assert.InRange(lost, 0.0, 0.0005);
    }

    // The switch that takes voice 3 out of the mix sits on the path that
    // goes around the filter. Through the filter, voice 3 is still heard.
    [Fact]
    public void VoiceThreeOffOnlyWorksAroundTheFilter()
    {
        var silenced = Loudness(440, voice: 0xD40E, configure: sid => sid.Write(0xD418, Voice3Off | 0x0F));
        var heard = Loudness(440, voice: 0xD40E, configure: sid =>
        {
            sid.Write(0xD416, 0xFF);
            sid.Write(0xD417, Voice3ToFilter);
            sid.Write(0xD418, Voice3Off | LowPass | 0x0F);
        });

        Assert.InRange(silenced, 0.0, 0.0005);
        Assert.InRange(heard, 0.1, 1.0);
    }

    // The bits say which voice goes through: one each, in order.
    [Theory]
    [InlineData(0xD400, 0x01, true)]
    [InlineData(0xD400, 0x06, false)]
    [InlineData(0xD407, 0x02, true)]
    [InlineData(0xD407, 0x05, false)]
    [InlineData(0xD40E, 0x04, true)]
    [InlineData(0xD40E, 0x03, false)]
    public void EachVoiceHasItsOwnWayIntoTheFilter(int voice, byte routing, bool filtered)
    {
        // A high note into a low-pass filter set low: nearly all of it
        // goes missing if it goes through.
        var around = Loudness(3000, voice, sid => sid.Write(0xD418, 0x0F));
        var through = Loudness(3000, voice, sid =>
        {
            sid.Write(0xD416, 0x08);
            sid.Write(0xD417, routing);
            sid.Write(0xD418, LowPass | 0x0F);
        });

        if (filtered)
        {
            Assert.InRange(through / around, 0.0, 0.05);
        }
        else
        {
            Assert.Equal(around, through, around * 0.001);
        }
    }

    [Fact]
    public void ResetTakesTheFilterOutOfTheWay()
    {
        var sid = new Sid();
        sid.Write(0xD416, 0x08);
        sid.Write(0xD417, 0xF7);
        sid.Write(0xD418, LowPass | 0x0F);
        Play(sid, 0xD400, 3000);

        sid.Reset();
        sid.Write(0xD418, 0x0F);
        var after = Fundamental(Play(sid, 0xD400, 3000), sid.SampleRate, Pitch(3000));

        var fresh = Loudness(3000, sid => sid.Write(0xD418, 0x0F));
        Assert.Equal(fresh, after, fresh * 0.01);
    }

    // How far above or below the cutoff a note is, with the cutoff where
    // the datasheet says that setting puts it.
    private static double NoteOverCutoff(int setting, double note) =>
        note / (30.0 + ((12_000.0 - 30.0) * setting / 2047));

    // The bottom half of a second order filter's response, at a pitch
    // given as a multiple of the cutoff.
    private static double Bottom(double ratio, double q) =>
        Math.Sqrt(Math.Pow(1 - (ratio * ratio), 2) + Math.Pow(ratio / q, 2));

    // How much of a note the filter lets through: 1 is all of it.
    private static double Gain(double note, int cutoffSetting, byte resonance, byte mode)
    {
        var around = Loudness(note, sid => sid.Write(0xD418, 0x0F));
        var through = Loudness(note, sid =>
        {
            sid.Write(0xD415, (byte)(cutoffSetting & 0x07));
            sid.Write(0xD416, (byte)(cutoffSetting >> 3));
            sid.Write(0xD417, (byte)((resonance << 4) | Voice1ToFilter));
            sid.Write(0xD418, (byte)(mode | 0x0F));
        });

        return through / around;
    }

    private static double Loudness(double note, Action<Sid> configure) =>
        Loudness(note, 0xD400, configure);

    private static double Loudness(double note, int voice, Action<Sid> configure)
    {
        var sid = new Sid();
        configure(sid);
        return Fundamental(Play(sid, voice, note), sid.SampleRate, Pitch(note));
    }

    // The frequency register is the pitch times 2 to the 24th, over the
    // clock. It only holds whole numbers, so the pitch that comes out is
    // a shade off the one asked for.
    private static int FrequencySetting(double note) =>
        (int)Math.Round(note * (1 << 24) / Sid.PalClockFrequency);

    private static double Pitch(double note) =>
        (double)FrequencySetting(note) * Sid.PalClockFrequency / (1 << 24);

    // Holds a triangle wave at full sustain for half a second and hands
    // back the last three tenths, by which time everything has settled.
    private static float[] Play(Sid sid, int voice, double note)
    {
        var frequency = FrequencySetting(note);
        Assert.InRange(frequency, 1, 0xFFFF);
        sid.Write((ushort)voice, (byte)frequency);
        sid.Write((ushort)(voice + 1), (byte)(frequency >> 8));
        sid.Write((ushort)(voice + 5), 0x00);
        sid.Write((ushort)(voice + 6), 0xF0);
        sid.Write((ushort)(voice + 4), Triangle | Gate);

        for (var cycle = 0; cycle < Sid.PalClockFrequency / 2; cycle++)
        {
            sid.Tick();
        }

        var samples = new float[sid.SamplesAvailable];
        sid.ReadSamples(samples);
        return samples[(sid.SampleRate / 5)..];
    }

    // How strong the note itself is in the sound, leaving out its
    // overtones: line the sound up against a sine and a cosine at that
    // pitch and see how much of each is in there.
    private static double Fundamental(float[] samples, int sampleRate, double pitch)
    {
        // Use a whole number of the note's cycles, so the ends match up.
        var cycles = Math.Floor(samples.Length * pitch / sampleRate);
        var count = (int)Math.Round(cycles * sampleRate / pitch);

        double sine = 0, cosine = 0;
        for (var index = 0; index < count; index++)
        {
            var angle = 2 * Math.PI * pitch * index / sampleRate;
            sine += samples[index] * Math.Sin(angle);
            cosine += samples[index] * Math.Cos(angle);
        }

        return 2 * Math.Sqrt((sine * sine) + (cosine * cosine)) / count;
    }
}
