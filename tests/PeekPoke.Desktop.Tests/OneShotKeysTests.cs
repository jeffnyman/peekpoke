using Avalonia.Input;

namespace PeekPoke.Desktop.Tests;

public sealed class OneShotKeysTests
{
    [Fact]
    public void AKeyCountsOnceHoweverLongItIsHeld()
    {
        var keys = new OneShotKeys();

        Assert.True(keys.Press(PhysicalKey.F11));
        Assert.False(keys.Press(PhysicalKey.F11));
        Assert.False(keys.Press(PhysicalKey.F11));
    }

    [Fact]
    public void LettingGoMakesTheNextPressCount()
    {
        var keys = new OneShotKeys();
        keys.Press(PhysicalKey.F11);

        keys.Release(PhysicalKey.F11);

        Assert.True(keys.Press(PhysicalKey.F11));
    }

    [Fact]
    public void EachKeyIsKeptTrackOfByItself()
    {
        var keys = new OneShotKeys();
        keys.Press(PhysicalKey.F11);

        Assert.True(keys.Press(PhysicalKey.F12));

        keys.Release(PhysicalKey.F12);
        Assert.False(keys.Press(PhysicalKey.F11));
    }

    [Fact]
    public void LettingGoOfEverythingForgetsEveryKey()
    {
        var keys = new OneShotKeys();
        keys.Press(PhysicalKey.F11);
        keys.Press(PhysicalKey.F12);

        keys.ReleaseAll();

        Assert.True(keys.Press(PhysicalKey.F11));
        Assert.True(keys.Press(PhysicalKey.F12));
    }

    [Fact]
    public void LettingGoOfAKeyThatWasNeverDownIsHarmless()
    {
        var keys = new OneShotKeys();

        keys.Release(PhysicalKey.F11);

        Assert.True(keys.Press(PhysicalKey.F11));
    }
}
