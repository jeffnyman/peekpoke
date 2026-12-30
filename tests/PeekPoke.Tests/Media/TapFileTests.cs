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

    [Fact]
    public void ABlankTapeHasNothingOnIt()
    {
        Assert.Equal(0, TapFile.Blank().Pulses.Length);
    }

    [Fact]
    public void ATapeCanBeMadeFromItsPulses()
    {
        var tape = TapFile.FromPulses([384, 528, 100_000]);

        Assert.Equal([384, 528, 100_000], tape.Pulses.ToArray());
        Assert.Equal(1, tape.Version);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(0x1000000)]
    public void APulseThatCouldNotBeWrittenToAFileIsRefused(int pulse)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TapFile.FromPulses([384, pulse]));
    }

    [Fact]
    public void TheLongestPulseAFileCanHoldIsAllowed()
    {
        Assert.Equal(0xFFFFFF, TapFile.FromPulses([0xFFFFFF]).Pulses[0]);
    }

    [Fact]
    public void WritesOrdinaryPulsesAsOneRoundedByteAndTheRestTheLongWay()
    {
        var bytes = TapFile.FromPulses([384, 2043, 2044, 380, 387, 388, 3, 0x123456]).ToBytes();

        Assert.Equal("C64-TAPE-RAW"u8.ToArray(), bytes[..12]);
        Assert.Equal(1, bytes[12]);
        Assert.Equal([0, 0, 0], bytes[13..16]);
        Assert.Equal([17, 0, 0, 0], bytes[16..20]);
        Assert.Equal(
            [0x30, 0xFF, 0x00, 0xFC, 0x07, 0x00, 0x30, 0x30, 0x31, 0x00, 0x03, 0x00, 0x00, 0x00, 0x56, 0x34, 0x12],
            bytes[20..]);
    }

    [Fact]
    public void WhatIsWrittenReadsBackToWithinTheFormatsEightCycles()
    {
        int[] pulses = [8, 384, 2040, 2041, 2048, 7, 1, 0xFFFFFF, 528, 381];

        var back = TapFile.Parse(TapFile.FromPulses(pulses).ToBytes());

        Assert.Equal([8, 384, 2040, 2040, 2048, 8, 1, 0xFFFFFF, 528, 384], back.Pulses.ToArray());
    }

    [Fact]
    public void AVersionZeroTapeIsWrittenOutAsVersionOneWithItsSilenceKept()
    {
        var old = TapFile.Parse(new TapBuilder().Version(0).Raw(0x30, 0x00, 0x42).Build());

        var back = TapFile.Parse(old.ToBytes());

        Assert.Equal(1, back.Version);
        Assert.Equal([0x180, 2048 + 0x210], back.Pulses.ToArray());
    }

    [Fact]
    public void ABlankTapeWritesOutAsJustAHeader()
    {
        Assert.Equal(20, TapFile.Blank().ToBytes().Length);
    }
}
