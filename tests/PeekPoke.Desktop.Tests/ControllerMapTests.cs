using PeekPoke.Machines.C64;

namespace PeekPoke.Desktop.Tests;

public sealed class ControllerMapTests
{
    // A stick left alone never sits at exactly zero.
    [Theory]
    [InlineData(0, 0)]
    [InlineData(900, -700)]
    [InlineData(-11_999, 11_999)]
    public void StickNearItsCenterClosesNothing(int x, int y) =>
        Assert.Equal(JoystickSwitches.None, ControllerMap.Read(x, y, 0, fire: false));

    [Theory]
    [InlineData(-32_768, 0, JoystickSwitches.Left)]
    [InlineData(32_767, 0, JoystickSwitches.Right)]
    [InlineData(0, -32_768, JoystickSwitches.Up)]
    [InlineData(0, 32_767, JoystickSwitches.Down)]
    [InlineData(-12_000, 0, JoystickSwitches.Left)]
    [InlineData(12_000, 0, JoystickSwitches.Right)]
    [InlineData(0, -12_000, JoystickSwitches.Up)]
    [InlineData(0, 12_000, JoystickSwitches.Down)]
    public void StickPushedFarEnoughClosesThatDirection(int x, int y, JoystickSwitches expected) =>
        Assert.Equal(expected, ControllerMap.Read(x, y, 0, fire: false));

    [Fact]
    public void StickPushedIntoACornerClosesBothDirections() =>
        Assert.Equal(JoystickSwitches.Up | JoystickSwitches.Right, ControllerMap.Read(20_000, -20_000, 0, fire: false));

    [Theory]
    [InlineData(ControllerMap.HatUp, JoystickSwitches.Up)]
    [InlineData(ControllerMap.HatDown, JoystickSwitches.Down)]
    [InlineData(ControllerMap.HatLeft, JoystickSwitches.Left)]
    [InlineData(ControllerMap.HatRight, JoystickSwitches.Right)]
    [InlineData(ControllerMap.HatDown | ControllerMap.HatLeft, JoystickSwitches.Down | JoystickSwitches.Left)]
    public void HatSwitchSteersToo(byte hat, JoystickSwitches expected) =>
        Assert.Equal(expected, ControllerMap.Read(0, 0, hat, fire: false));

    [Fact]
    public void StickAndHatAddUp() =>
        Assert.Equal(
            JoystickSwitches.Up | JoystickSwitches.Left,
            ControllerMap.Read(-30_000, 0, ControllerMap.HatUp, fire: false));

    [Fact]
    public void ButtonFiresWithoutSteering() =>
        Assert.Equal(JoystickSwitches.Fire, ControllerMap.Read(0, 0, 0, fire: true));

    [Fact]
    public void ControllerTurningUpIsAnnouncedByName() =>
        Assert.Equal(
            "Some Stick plugged in. It steers the joystick.",
            ControllerMap.Announce([], ["Some Stick"]));

    [Fact]
    public void ControllerGoingAwayIsAnnouncedByName() =>
        Assert.Equal("Some Stick unplugged.", ControllerMap.Announce(["Some Stick", "A Pad"], ["A Pad"]));

    // Two of the same model have the same name.
    [Fact]
    public void SecondControllerOfTheSameKindStillCounts() =>
        Assert.Equal(
            "A Pad plugged in. It steers the joystick.",
            ControllerMap.Announce(["A Pad"], ["A Pad", "A Pad"]));

    [Fact]
    public void NothingIsSaidWhenNothingChanged() =>
        Assert.Null(ControllerMap.Announce(["A Pad"], ["A Pad"]));
}
