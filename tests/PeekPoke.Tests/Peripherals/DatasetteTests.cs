using PeekPoke.Media;
using PeekPoke.Peripherals;
using PeekPoke.Tests.Media;

namespace PeekPoke.Tests.Peripherals;

public sealed class DatasetteTests
{
    [Fact]
    public void StartsEmptyWithNothingPressedAndTheReadLineHigh()
    {
        var deck = new Datasette();

        Assert.Null(deck.Tape);
        Assert.False(deck.PlayPressed);
        Assert.False(deck.Turning);
        Assert.True(deck.AtEnd);
        Assert.True(deck.ReadLine);
    }

    [Fact]
    public void TheReadLineDipsForOneCycleAtTheEndOfEachPulse()
    {
        var deck = Playing(24, 40, 16);

        Assert.Equal([24, 64, 80], Dips(deck, 200));
    }

    [Fact]
    public void TheTapeOnlyMovesWithPlayDownAndTheMotorRunning()
    {
        var deck = new Datasette { Tape = Tape(24, 24) };

        Assert.Empty(Dips(deck, 100));

        deck.Play();
        Assert.Empty(Dips(deck, 100));
        Assert.False(deck.Turning);

        deck.MotorOn = true;
        Assert.True(deck.Turning);
        Assert.Equal([24, 48], Dips(deck, 100));

        deck.Rewind();
        deck.Stop();
        Assert.Empty(Dips(deck, 100));
    }

    [Fact]
    public void StoppingTheMotorPartwayThroughAPulseHoldsItsPlace()
    {
        var deck = Playing(40, 24);
        Assert.Empty(Dips(deck, 30));

        deck.MotorOn = false;
        Assert.Empty(Dips(deck, 500));
        Assert.Equal(0, deck.Position);

        deck.MotorOn = true;
        Assert.Equal([10, 34], Dips(deck, 100));
    }

    [Fact]
    public void PositionCountsThePulsesThatHaveGoneBy()
    {
        var deck = Playing(24, 24, 24);

        Dips(deck, 50);

        Assert.Equal(2, deck.Position);
        Assert.False(deck.AtEnd);
    }

    [Fact]
    public void WhenTheTapeRunsOutItStopsTurningButPlayStaysDown()
    {
        var deck = Playing(24, 24);

        Dips(deck, 100);

        Assert.True(deck.AtEnd);
        Assert.False(deck.Turning);
        Assert.True(deck.PlayPressed);
        Assert.True(deck.ReadLine);
        Assert.Empty(Dips(deck, 100));
    }

    [Fact]
    public void RewindingStartsTheTapeOverAndLeavesTheButtonsAlone()
    {
        var deck = Playing(24, 40);
        Dips(deck, 30);

        deck.Rewind();

        Assert.Equal(0, deck.Position);
        Assert.True(deck.PlayPressed);
        Assert.Equal([24, 64], Dips(deck, 100));
    }

    [Fact]
    public void ANewTapeGoesInRewound()
    {
        var deck = Playing(24, 24, 24);
        Dips(deck, 60);

        deck.Tape = Tape(16, 16);

        Assert.Equal(0, deck.Position);
        Assert.Equal([16, 32], Dips(deck, 100));
    }

    [Fact]
    public void TakingTheTapeOutLeavesNothingToPlay()
    {
        var deck = Playing(24, 24);

        deck.Tape = null;

        Assert.True(deck.AtEnd);
        Assert.Empty(Dips(deck, 100));
    }

    [Fact]
    public void ATapeWithNothingOnItIsAtItsEndFromTheStart()
    {
        var deck = new Datasette { Tape = Tape(), MotorOn = true };
        deck.Play();

        Assert.True(deck.AtEnd);
        Assert.Empty(Dips(deck, 100));
    }

    private static TapFile Tape(params int[] pulses)
    {
        var builder = new TapBuilder();
        foreach (var pulse in pulses)
        {
            builder.Pulse(pulse);
        }

        return TapFile.Parse(builder.Build());
    }

    private static Datasette Playing(params int[] pulses)
    {
        var deck = new Datasette { Tape = Tape(pulses), MotorOn = true };
        deck.Play();
        return deck;
    }

    // Runs the deck and says on which cycles, counting from 1, the read
    // line was low.
    private static List<int> Dips(Datasette deck, int cycles)
    {
        var dips = new List<int>();
        for (var cycle = 1; cycle <= cycles; cycle++)
        {
            deck.Tick();
            if (!deck.ReadLine)
            {
                dips.Add(cycle);
            }
        }

        return dips;
    }
}
