using PeekPoke.Peripherals;

namespace PeekPoke.Desktop.Tests;

public sealed class TapeDeckTests
{
    private readonly Datasette _deck = new() { MotorOn = true };

    [Fact]
    public void StartsEmptyAndStopped()
    {
        var hands = new TapeDeck(_deck);

        Assert.False(hands.HasTape);
        Assert.False(hands.Playing);
        Assert.False(hands.Moving);
        Assert.Equal("■ tape 0%", hands.Shows);
    }

    [Fact]
    public void ATapeGoesInRewoundWithPlayUp()
    {
        var hands = new TapeDeck(_deck);
        hands.Insert(Tape(4));
        hands.Play();
        Run(20);

        hands.Insert(Tape(10));

        Assert.True(hands.HasTape);
        Assert.False(hands.Playing);
        Assert.Equal(10, _deck.Tape!.Pulses.Length);
        Assert.Equal(0, _deck.Position);
    }

    [Fact]
    public void AFileThatIsNotATapeLeavesTheDeckAsItWas()
    {
        var hands = new TapeDeck(_deck);
        hands.Insert(Tape(4));
        hands.Play();
        var before = _deck.Tape;

        Assert.Throws<ArgumentException>(() => hands.Insert(new byte[64]));

        Assert.Same(before, _deck.Tape);
        Assert.True(hands.Playing);
    }

    [Fact]
    public void PlayDoesNothingWithNoTapeIn()
    {
        var hands = new TapeDeck(_deck);

        hands.Play();
        Assert.False(hands.Playing);

        hands.PlayOrStop();
        Assert.False(hands.Playing);
    }

    [Fact]
    public void TheOneButtonPressesPlayAndThenStop()
    {
        var hands = new TapeDeck(_deck);
        hands.Insert(Tape(4));

        hands.PlayOrStop();
        Assert.True(hands.Playing);
        Assert.True(hands.Moving);

        hands.PlayOrStop();
        Assert.False(hands.Playing);
        Assert.False(hands.Moving);
    }

    [Fact]
    public void TheTapeOnlyMovesWhileTheMachineRunsTheMotor()
    {
        var hands = new TapeDeck(_deck);
        hands.Insert(Tape(4));
        hands.Play();

        _deck.MotorOn = false;

        Assert.True(hands.Playing);
        Assert.False(hands.Moving);
    }

    [Fact]
    public void ShowsHowFarAlongTheTapeIs()
    {
        var hands = new TapeDeck(_deck);
        hands.Insert(Tape(8));
        hands.Play();

        Run(8 * 3);
        Assert.Equal(37, hands.Percent);
        Assert.Equal("▶ tape 37%", hands.Shows);

        Run(8 * 5);
        Assert.Equal("▶ tape 100%", hands.Shows);
    }

    [Fact]
    public void RewindingGoesBackToTheStartAndLetsPlayUp()
    {
        var hands = new TapeDeck(_deck);
        hands.Insert(Tape(8));
        hands.Play();
        Run(40);

        hands.Rewind();

        Assert.Equal(0, hands.Percent);
        Assert.False(hands.Playing);
        Assert.True(hands.HasTape);
    }

    [Fact]
    public void EjectingTakesTheTapeOutAndLetsPlayUp()
    {
        var hands = new TapeDeck(_deck);
        hands.Insert(Tape(8));
        hands.Play();

        hands.Eject();

        Assert.False(hands.HasTape);
        Assert.False(hands.Playing);
        Assert.Null(_deck.Tape);
        Assert.Equal("■ tape 0%", hands.Shows);
    }

    [Fact]
    public void ATapeWithNothingOnItShowsNoProgress()
    {
        var hands = new TapeDeck(_deck);

        hands.Insert(Tape(0));

        Assert.True(hands.HasTape);
        Assert.Equal(0, hands.Percent);
    }

    [Theory]
    [InlineData(0x0400)]
    [InlineData(0x04F0)]
    [InlineData(0x07E8 - 18)]
    public void KnowsWhenTheScreenIsAskingForPlay(int at)
    {
        var ram = new byte[0x10000];
        Array.Fill(ram, (byte)32, 0x0400, 1000);
        Assert.False(TapeDeck.AskedForPlay(ram));

        Message.CopyTo(ram, at);

        Assert.True(TapeDeck.AskedForPlay(ram));
    }

    [Fact]
    public void TheMessageOnlyCountsWhenItIsOnTheScreenAndWhole()
    {
        var ram = new byte[0x10000];
        Message.CopyTo(ram, 0x0300);
        Message.CopyTo(ram, 0x07E8 - 17);
        Message.CopyTo(ram, 0x2000);
        Message.AsSpan(0, 17).CopyTo(ram.AsSpan(0x0500));

        Assert.False(TapeDeck.AskedForPlay(ram));
        Assert.False(TapeDeck.AskedForPlay(new byte[16]));
    }

    // PRESS PLAY ON TAPE as screen codes, worked out here from the
    // letters: A to Z are 1 to 26 and a space is 32.
    private static readonly byte[] Message =
        [.. "PRESS PLAY ON TAPE".Select(letter => letter == ' ' ? (byte)32 : (byte)(letter - 'A' + 1))];

    // A tape of the shortest pulses there are, eight cycles each.
    private static byte[] Tape(int pulses)
    {
        var bytes = new byte[20 + pulses];
        "C64-TAPE-RAW"u8.CopyTo(bytes);
        bytes[12] = 1;
        bytes[16] = (byte)pulses;
        Array.Fill(bytes, (byte)1, 20, pulses);
        return bytes;
    }

    private void Run(int cycles)
    {
        for (var cycle = 0; cycle < cycles; cycle++)
        {
            _deck.Tick();
        }
    }
}
