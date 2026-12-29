using PeekPoke.Media;

namespace PeekPoke.Tests.Media;

public sealed class TapFileTests
{
    [Fact]
    public void EachByteIsAPulseEightTimesAsManyCyclesLong()
    {
        var tape = TapFile.Parse(new TapBuilder().Raw(0x30, 0x42, 0x56, 0x01, 0xFF).Build());

        Assert.Equal([0x180, 0x210, 0x2B0, 8, 2040], tape.Pulses.ToArray());
        Assert.Equal(1, tape.Version);
    }

    [Fact]
    public void InVersionOneAZeroIsFollowedByTheExactLength()
    {
        var tape = TapFile.Parse(new TapBuilder().Raw(0x30, 0x00, 0x39, 0x30, 0x01, 0x42).Build());

        Assert.Equal([0x180, 0x013039, 0x210], tape.Pulses.ToArray());
    }

    [Fact]
    public void InVersionZeroAZeroIsSilenceAddedToTheNextPulse()
    {
        var tape = TapFile.Parse(new TapBuilder().Version(0).Raw(0x30, 0x00, 0x00, 0x42, 0x30).Build());

        Assert.Equal([0x180, 2048 + 2048 + 0x210, 0x180], tape.Pulses.ToArray());
        Assert.Equal(0, tape.Version);
    }

    [Fact]
    public void SilenceAtTheVeryEndOfAVersionZeroTapeIsDropped()
    {
        var tape = TapFile.Parse(new TapBuilder().Version(0).Raw(0x30, 0x00, 0x00).Build());

        Assert.Equal([0x180], tape.Pulses.ToArray());
    }

    [Fact]
    public void ALongPulseCutOffByTheEndOfTheFileIsDropped()
    {
        var tape = TapFile.Parse(new TapBuilder().Raw(0x30, 0x00, 0x39, 0x30).Build());

        Assert.Equal([0x180], tape.Pulses.ToArray());
    }

    [Fact]
    public void ALongPulseOfNoLengthIsLeftOut()
    {
        var tape = TapFile.Parse(new TapBuilder().Raw(0x30, 0x00, 0x00, 0x00, 0x00, 0x42).Build());

        Assert.Equal([0x180, 0x210], tape.Pulses.ToArray());
    }

    [Fact]
    public void ALengthInTheHeaderThatIsTooShortCutsTheTapeThere()
    {
        var tape = TapFile.Parse(new TapBuilder().Raw(0x30, 0x42, 0x56).ClaimingLength(2).Build());

        Assert.Equal([0x180, 0x210], tape.Pulses.ToArray());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    public void ALengthInTheHeaderThatIsTooLongIsIgnored(int claimed)
    {
        var tape = TapFile.Parse(new TapBuilder().Raw(0x30, 0x42, 0x56).ClaimingLength(claimed).Build());

        Assert.Equal(claimed == 0 ? 0 : 3, tape.Pulses.Length);
    }

    [Fact]
    public void ATapeWithNothingOnItHasNoPulses()
    {
        Assert.Equal(0, TapFile.Parse(new TapBuilder().Build()).Pulses.Length);
    }

    [Fact]
    public void RejectsAFileThatIsNotATape()
    {
        var bytes = new TapBuilder().Raw(0x30).Build();
        bytes[0] = (byte)'X';

        Assert.Throws<ArgumentException>(() => TapFile.Parse(bytes));
        Assert.Throws<ArgumentException>(() => TapFile.Parse("C64-TAPE-RAW"u8));
    }

    [Fact]
    public void RejectsAVersionMeantForAnotherMachine()
    {
        Assert.Throws<ArgumentException>(() => TapFile.Parse(new TapBuilder().Version(2).Raw(0x30).Build()));
    }
}
