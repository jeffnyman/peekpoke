using PeekPoke.Chips;

namespace PeekPoke.Desktop.Tests;

public sealed class SoundTests
{
    private const int CyclesInAFrame = 19_656;

    [Fact]
    public void FramesWorthOfSoundGoesToTheSpeakers()
    {
        var speakers = new FakeSpeakers { Backlog = 2000 };
        var sound = new Sound(speakers);
        var sid = PlayingANote();

        RunAFrame(sid);
        sound.Carry(sid);

        Assert.InRange(speakers.Played.Count, 879, 880);
        Assert.Contains(speakers.Played, sample => sample != 0f);
        Assert.Equal(0, sid.SamplesAvailable);
    }

    // The same sound, in the same order, as reading the chip directly.
    [Fact]
    public void SoundArrivesUnchanged()
    {
        var speakers = new FakeSpeakers { Backlog = 2000 };
        var sound = new Sound(speakers);
        var heard = PlayingANote();
        var direct = PlayingANote();

        for (var frame = 0; frame < 3; frame++)
        {
            RunAFrame(heard);
            sound.Carry(heard);
            RunAFrame(direct);
        }

        var expected = new float[direct.SamplesAvailable];
        direct.ReadSamples(expected);

        Assert.Equal(expected, speakers.Played);
    }

    // With nothing waiting at the speakers, the next late frame would
    // leave a gap. A short silence first gives some room.
    [Fact]
    public void EmptySpeakersGetASilenceFirst()
    {
        var speakers = new FakeSpeakers { Backlog = 0 };
        var sound = new Sound(speakers);
        var sid = PlayingANote();

        RunAFrame(sid);
        sound.Carry(sid);

        // 44,100 over 25 is 1,764: two frames, near enough.
        Assert.InRange(speakers.Played.Count, 1764 + 879, 1764 + 880);
        Assert.All(speakers.Played.Take(1764), sample => Assert.Equal(0f, sample));
        Assert.Contains(speakers.Played.Skip(1764), sample => sample != 0f);
    }

    // An eighth of a second is as much as is allowed to pile up.
    [Theory]
    [InlineData(5512, true)]
    [InlineData(5513, false)]
    [InlineData(40_000, false)]
    public void SoundIsDroppedWhenTooMuchIsWaiting(int backlog, bool played)
    {
        var speakers = new FakeSpeakers { Backlog = backlog };
        var sound = new Sound(speakers);
        var sid = PlayingANote();

        RunAFrame(sid);
        sound.Carry(sid);

        Assert.Equal(played, speakers.Played.Count > 0);
        Assert.Equal(0, sid.SamplesAvailable);
    }

    [Fact]
    public void MutedSoundGoesNowhere()
    {
        var speakers = new FakeSpeakers { Backlog = 0 };
        var sound = new Sound(speakers) { Muted = true };
        var sid = PlayingANote();

        RunAFrame(sid);
        sound.Carry(sid);

        Assert.Empty(speakers.Played);
        Assert.Equal(0, sid.SamplesAvailable);
    }

    // What plays after unmuting is what the chip is doing now, not what
    // it was doing while nobody was listening.
    [Fact]
    public void UnmutingPicksUpFromNow()
    {
        var speakers = new FakeSpeakers { Backlog = 2000 };
        var sound = new Sound(speakers) { Muted = true };
        var sid = PlayingANote();

        for (var frame = 0; frame < 10; frame++)
        {
            RunAFrame(sid);
            sound.Carry(sid);
        }

        sound.Muted = false;
        RunAFrame(sid);
        sound.Carry(sid);

        Assert.InRange(speakers.Played.Count, 879, 880);
    }

    [Fact]
    public void WithNoSpeakersTheChipIsStillEmptied()
    {
        var sound = new Sound(null);
        var sid = PlayingANote();

        RunAFrame(sid);
        sound.Carry(sid);

        Assert.Equal(0, sid.SamplesAvailable);
    }

    private static Sid PlayingANote()
    {
        var sid = new Sid();
        sid.Write(0xD400, 0x00);
        sid.Write(0xD401, 0x20);
        sid.Write(0xD406, 0xF0);
        sid.Write(0xD404, 0x21);
        sid.Write(0xD418, 0x0F);
        return sid;
    }

    private static void RunAFrame(Sid sid)
    {
        for (var cycle = 0; cycle < CyclesInAFrame; cycle++)
        {
            sid.Tick();
        }
    }

    private sealed class FakeSpeakers : IAudioOutput
    {
        public int SampleRate => 44_100;

        public int Backlog { get; set; }

        public List<float> Played { get; } = [];

        public void Play(ReadOnlySpan<float> samples) => Played.AddRange(samples);

        public void Dispose()
        {
        }
    }
}
