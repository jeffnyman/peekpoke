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

    [Fact]
    public void RecordingPutsDownAPulseFromEachRiseOfTheWriteLineToTheNext()
    {
        var deck = Recording();

        // Low for 10, then high 30 and low 20, twice over, then high.
        Write(deck, false, 10);
        Write(deck, true, 30);
        Write(deck, false, 20);
        Write(deck, true, 30);
        Write(deck, false, 25);
        Write(deck, true, 5);
        deck.Stop();

        Assert.Equal([11, 50, 55], deck.Tape!.Pulses.ToArray());
        Assert.True(deck.Changed);
    }

    [Fact]
    public void RecordHoldsPlayDownAndStopLetsBothUp()
    {
        var deck = new Datasette { Tape = TapFile.Blank(), MotorOn = true };

        deck.Record();
        Assert.True(deck.RecordPressed);
        Assert.True(deck.PlayPressed);
        Assert.True(deck.Turning);

        deck.Stop();
        Assert.False(deck.RecordPressed);
        Assert.False(deck.PlayPressed);
    }

    [Fact]
    public void RecordDoesNothingWithNoTapeIn()
    {
        var deck = new Datasette { MotorOn = true };

        deck.Record();

        Assert.False(deck.RecordPressed);
        Assert.False(deck.PlayPressed);
    }

    [Fact]
    public void NothingIsRecordedWhileTheMotorIsOffAndAPulseItStoppedInPicksUpAfter()
    {
        var deck = Recording();
        Write(deck, false, 5);
        Write(deck, true, 10);

        deck.MotorOn = false;
        Write(deck, false, 300);
        Write(deck, true, 300);
        Write(deck, false, 300);
        deck.MotorOn = true;
        Write(deck, false, 10);
        Write(deck, true, 4);
        deck.Stop();

        Assert.Equal([6, 20], deck.Tape!.Pulses.ToArray());
    }

    [Fact]
    public void ARiseWhileTheTapeStoodStillIsNotAPulse()
    {
        var deck = Recording();
        Write(deck, false, 5);

        deck.MotorOn = false;
        Write(deck, true, 50);
        deck.MotorOn = true;
        Write(deck, true, 10);
        Write(deck, false, 10);
        Write(deck, true, 1);
        deck.Stop();

        Assert.Equal([26], deck.Tape!.Pulses.ToArray());
    }

    [Fact]
    public void TheReadLineStaysQuietWhileRecording()
    {
        var deck = new Datasette { Tape = Tape(24, 24, 24), MotorOn = true };

        deck.Record();

        Assert.Empty(Dips(deck, 200));
    }

    [Fact]
    public void RecordingStartsWhereTheHeadIsAndWipesWhatCameAfter()
    {
        var deck = Playing(24, 40, 16, 16);
        Dips(deck, 64);
        Assert.Equal(2, deck.Position);

        deck.Record();
        Write(deck, false, 3);
        Write(deck, true, 7);
        Write(deck, false, 2);
        Write(deck, true, 1);
        deck.Stop();

        Assert.Equal([24, 40, 4, 9], deck.Tape!.Pulses.ToArray());
        Assert.Equal(4, deck.Position);
        Assert.True(deck.AtEnd);
    }

    [Fact]
    public void WhatWasRecordedPlaysBack()
    {
        var deck = Recording();
        Write(deck, true, 20);
        Write(deck, false, 20);
        Write(deck, true, 30);
        Write(deck, false, 30);
        Write(deck, true, 1);

        deck.Rewind();
        Assert.False(deck.RecordPressed);
        Assert.True(deck.PlayPressed);

        Assert.Equal([1, 41, 101], Dips(deck, 300));
    }

    [Fact]
    public void PressingPlayOnItsOwnEndsTheRecordingAndCarriesOnPlaying()
    {
        var deck = Playing(24, 40, 16);
        Dips(deck, 24);
        deck.Record();
        Write(deck, false, 2);
        Write(deck, true, 1);

        deck.Play();

        Assert.False(deck.RecordPressed);
        Assert.True(deck.PlayPressed);
        Assert.Equal([24, 3], deck.Tape!.Pulses.ToArray());
    }

    [Fact]
    public void ATapeThatWasOnlyPlayedHasNotChanged()
    {
        var deck = Playing(24, 40);
        Dips(deck, 100);
        deck.Stop();

        Assert.False(deck.Changed);
    }

    [Fact]
    public void RecordingNothingAtTheEndOfTheTapeChangesNothing()
    {
        var deck = Playing(24, 40);
        Dips(deck, 100);

        deck.Record();
        deck.Stop();

        Assert.False(deck.Changed);
        Assert.Equal([24, 40], deck.Tape!.Pulses.ToArray());
    }

    [Fact]
    public void RecordingNothingPartwayThroughStillWipesTheRest()
    {
        var deck = Playing(24, 40, 16);
        Dips(deck, 24);

        deck.Record();
        deck.Stop();

        Assert.True(deck.Changed);
        Assert.Equal([24], deck.Tape!.Pulses.ToArray());
    }

    [Fact]
    public void ANewTapeHasNotChangedAndLetsRecordUp()
    {
        var deck = Recording();
        Write(deck, true, 5);
        Write(deck, false, 5);
        Write(deck, true, 5);

        deck.Tape = Tape(24);

        Assert.False(deck.Changed);
        Assert.False(deck.RecordPressed);
        Assert.Equal([24], deck.Tape!.Pulses.ToArray());
    }

    [Fact]
    public void ASilenceTooLongForOnePulseIsCutIntoPieces()
    {
        var deck = Recording();

        Write(deck, false, 0xFFFFFF + 10);
        Write(deck, true, 1);
        deck.Stop();

        Assert.Equal([0xFFFFFF, 11], deck.Tape!.Pulses.ToArray());
    }

    private static Datasette Recording()
    {
        var deck = new Datasette { Tape = TapFile.Blank(), MotorOn = true };
        deck.Record();
        return deck;
    }

    private static void Write(Datasette deck, bool level, int cycles)
    {
        deck.WriteLine = level;
        for (var cycle = 0; cycle < cycles; cycle++)
        {
            deck.Tick();
        }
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
