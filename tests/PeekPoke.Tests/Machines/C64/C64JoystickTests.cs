using PeekPoke.Machines.C64;

namespace PeekPoke.Tests.Machines.C64;

public sealed class C64JoystickTests
{
    [Fact]
    public void StartsOutWithNothingPushedOrPressed()
    {
        Assert.Equal(JoystickSwitches.None, new C64Joystick().Closed);
    }

    [Fact]
    public void SwitchesClosedOneAfterAnotherAddUp()
    {
        var joystick = new C64Joystick();

        joystick.Press(JoystickSwitches.Up);
        joystick.Press(JoystickSwitches.Left | JoystickSwitches.Fire);

        Assert.Equal(JoystickSwitches.Up | JoystickSwitches.Left | JoystickSwitches.Fire, joystick.Closed);
    }

    [Fact]
    public void OpeningASwitchLeavesTheOthersClosed()
    {
        var joystick = new C64Joystick { Closed = JoystickSwitches.Up | JoystickSwitches.Right | JoystickSwitches.Fire };

        joystick.Release(JoystickSwitches.Right);

        Assert.Equal(JoystickSwitches.Up | JoystickSwitches.Fire, joystick.Closed);
    }

    [Fact]
    public void ReleaseAllLetsGoOfEverything()
    {
        var joystick = new C64Joystick { Closed = JoystickSwitches.Down | JoystickSwitches.Fire };

        joystick.ReleaseAll();

        Assert.Equal(JoystickSwitches.None, joystick.Closed);
    }

    [Fact]
    public void SwitchThatDoesNotExistIsRejected()
    {
        var joystick = new C64Joystick();

        Assert.Throws<ArgumentOutOfRangeException>(() => joystick.Press((JoystickSwitches)0x20));
        Assert.Throws<ArgumentOutOfRangeException>(() => joystick.Closed = (JoystickSwitches)0x80);
    }
}
