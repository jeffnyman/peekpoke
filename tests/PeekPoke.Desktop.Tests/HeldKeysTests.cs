using Avalonia.Input;

using PeekPoke.Machines.C64;

namespace PeekPoke.Desktop.Tests;

public sealed class HeldKeysTests
{
    private readonly HeldKeys _keys = new();
    private readonly C64Keyboard _keyboard = new();
    private readonly C64Joystick _joystick1 = new();
    private readonly C64Joystick _joystick2 = new();

    // The key to the right of L on a US keyboard, with shift, is a double
    // quote. A C64 types that with shift and 2.
    [Fact]
    public void DoubleQuoteIsTypedWithShiftAndTwo()
    {
        Press(PhysicalKey.ShiftLeft, null);
        Press(PhysicalKey.Quote, "\"");

        AssertDown(C64Key.LeftShift, C64Key.Digit2);
    }

    // People let go of shift first. The character mustn't turn into a 2.
    [Fact]
    public void CharacterKeepsItsShiftAfterThePersonLetsGoOfTheirs()
    {
        Press(PhysicalKey.ShiftLeft, null);
        Press(PhysicalKey.Quote, "\"");
        Release(PhysicalKey.ShiftLeft);

        AssertDown(C64Key.LeftShift, C64Key.Digit2);

        Release(PhysicalKey.Quote);

        AssertDown();
    }

    // Shift and 8 is an asterisk on a PC. On a C64 the asterisk is a key
    // of its own, and with shift it would be something else.
    [Fact]
    public void AsteriskIsTypedWithoutTheShiftThePersonIsHolding()
    {
        Press(PhysicalKey.ShiftRight, null);
        Press(PhysicalKey.Digit8, "*");

        AssertDown(C64Key.Asterisk);

        Release(PhysicalKey.Digit8);

        AssertDown(C64Key.RightShift);
    }

    [Theory]
    [InlineData("=", C64Key.EqualsSign)]
    [InlineData("+", C64Key.Plus)]
    [InlineData("-", C64Key.Minus)]
    [InlineData("@", C64Key.At)]
    [InlineData(":", C64Key.Colon)]
    [InlineData(";", C64Key.Semicolon)]
    [InlineData(",", C64Key.Comma)]
    [InlineData(".", C64Key.Period)]
    [InlineData("/", C64Key.Slash)]
    [InlineData("^", C64Key.UpArrow)]
    [InlineData("_", C64Key.LeftArrow)]
    [InlineData("£", C64Key.Pound)]
    [InlineData("7", C64Key.Digit7)]
    public void CharactersWithAKeyOfTheirOwnAreTypedUnshifted(string symbol, C64Key expected)
    {
        // Which PC key it was doesn't matter, only what it typed.
        Press(PhysicalKey.ShiftLeft, null);
        Press(PhysicalKey.IntlBackslash, symbol);

        AssertDown(expected);
    }

    [Theory]
    [InlineData("!", C64Key.Digit1)]
    [InlineData("#", C64Key.Digit3)]
    [InlineData("$", C64Key.Digit4)]
    [InlineData("%", C64Key.Digit5)]
    [InlineData("&", C64Key.Digit6)]
    [InlineData("'", C64Key.Digit7)]
    [InlineData("(", C64Key.Digit8)]
    [InlineData(")", C64Key.Digit9)]
    [InlineData("<", C64Key.Comma)]
    [InlineData(">", C64Key.Period)]
    [InlineData("?", C64Key.Slash)]
    [InlineData("[", C64Key.Colon)]
    [InlineData("]", C64Key.Semicolon)]
    public void CharactersTheC64ShiftsForAreTypedShifted(string symbol, C64Key expected)
    {
        Press(PhysicalKey.IntlBackslash, symbol);

        AssertDown(C64Key.LeftShift, expected);
    }

    // With Caps Lock on, a PC reports a capital with no shift held. A
    // shifted letter on a C64 is a graphics character, so letters go by
    // the shift key alone.
    [Fact]
    public void LettersTakeShiftFromTheShiftKeyNotFromTheirCase()
    {
        Press(PhysicalKey.A, "A");

        AssertDown(C64Key.A);

        Press(PhysicalKey.ShiftLeft, null);

        AssertDown(C64Key.A, C64Key.LeftShift);
    }

    // On a French keyboard the Q key is where a US keyboard has A.
    [Fact]
    public void LettersGoByWhatTheKeyTypesNotWhereItIs()
    {
        Press(PhysicalKey.A, "q");

        AssertDown(C64Key.Q);
    }

    [Theory]
    [InlineData(PhysicalKey.Enter, "\r", C64Key.Return)]
    [InlineData(PhysicalKey.Backspace, "\b", C64Key.Delete)]
    [InlineData(PhysicalKey.Escape, null, C64Key.RunStop)]
    [InlineData(PhysicalKey.Home, null, C64Key.Home)]
    [InlineData(PhysicalKey.F5, null, C64Key.F5)]
    [InlineData(PhysicalKey.ArrowDown, null, C64Key.CursorDown)]
    public void KeysThatDoNotTypeACharacterGoByPosition(PhysicalKey key, string? symbol, C64Key expected)
    {
        Press(key, symbol);

        AssertDown(expected);
    }

    // There's no curly brace on a C64, so the key falls back to being
    // whatever C64 key is in its spot.
    [Fact]
    public void CharacterWithNoC64KeyGoesByPosition()
    {
        Press(PhysicalKey.BracketLeft, "{");

        AssertDown(C64Key.At);
    }

    [Fact]
    public void LastCharacterTypedDecidesWhatShiftDoes()
    {
        Press(PhysicalKey.Quote, "\"");
        Press(PhysicalKey.Digit8, "*");

        AssertDown(C64Key.Digit2, C64Key.Asterisk);

        Release(PhysicalKey.Digit8);

        AssertDown(C64Key.LeftShift, C64Key.Digit2);
    }

    [Fact]
    public void RepeatsOfAHeldKeyDoNotChangeWhatItMeans()
    {
        Press(PhysicalKey.ShiftLeft, null);
        Press(PhysicalKey.Quote, "\"");
        Release(PhysicalKey.ShiftLeft);
        Press(PhysicalKey.Quote, "'");

        AssertDown(C64Key.LeftShift, C64Key.Digit2);
    }

    [Fact]
    public void ByPositionEveryKeyIsTheC64KeyInItsSpot()
    {
        _keys.Symbolic = false;
        Press(PhysicalKey.ShiftLeft, null);
        Press(PhysicalKey.Quote, "\"");

        AssertDown(C64Key.LeftShift, C64Key.Semicolon);
    }

    [Fact]
    public void KeyThatMeansNothingToAC64IsTurnedDown()
    {
        Assert.False(_keys.Press(PhysicalKey.PrintScreen, null));
        Assert.False(_keys.Release(PhysicalKey.PrintScreen));
    }

    [Fact]
    public void ReleaseAllLetsGoOfEverything()
    {
        Press(PhysicalKey.A, "a");
        Press(PhysicalKey.NumPad8, "8");
        _keys.ReleaseAll();
        Apply();

        AssertDown();
        Assert.Equal(JoystickSwitches.None, _joystick2.Closed);
    }

    [Fact]
    public void KeypadSteersTheJoystickInPortTwoAndTypesNothing()
    {
        Press(PhysicalKey.NumPad9, "9");
        Press(PhysicalKey.NumPad0, "0");

        AssertDown();
        Assert.Equal(JoystickSwitches.Up | JoystickSwitches.Right | JoystickSwitches.Fire, _joystick2.Closed);
        Assert.Equal(JoystickSwitches.None, _joystick1.Closed);
    }

    // A real joystick steers the same C64 joystick the keypad does.
    [Fact]
    public void RealControllerSteersTheJoystickInTheChosenPort()
    {
        _keys.Controller = JoystickSwitches.Left | JoystickSwitches.Fire;
        _keys.Apply(_keyboard, _joystick1, _joystick2);

        Assert.Equal(JoystickSwitches.Left | JoystickSwitches.Fire, _joystick2.Closed);
        Assert.Equal(JoystickSwitches.None, _joystick1.Closed);

        _keys.JoystickPort = 1;
        _keys.Apply(_keyboard, _joystick1, _joystick2);

        Assert.Equal(JoystickSwitches.Left | JoystickSwitches.Fire, _joystick1.Closed);
        Assert.Equal(JoystickSwitches.None, _joystick2.Closed);
    }

    [Fact]
    public void RealControllerAndKeypadAddUp()
    {
        _keys.Controller = JoystickSwitches.Up;
        Press(PhysicalKey.NumPad0, null);

        Assert.Equal(JoystickSwitches.Up | JoystickSwitches.Fire, _joystick2.Closed);
    }

    [Fact]
    public void RealControllerDoesNothingWhileTheJoystickIsUnplugged()
    {
        _keys.JoystickPort = 0;
        _keys.Controller = JoystickSwitches.Fire;
        _keys.Apply(_keyboard, _joystick1, _joystick2);

        Assert.Equal(JoystickSwitches.None, _joystick1.Closed);
        Assert.Equal(JoystickSwitches.None, _joystick2.Closed);
    }

    // Letting go of the stick has to let go of the C64's.
    [Fact]
    public void RealControllerLetGoLetsGoOfTheJoystick()
    {
        _keys.Controller = JoystickSwitches.Right;
        _keys.Apply(_keyboard, _joystick1, _joystick2);
        _keys.Controller = JoystickSwitches.None;
        _keys.Apply(_keyboard, _joystick1, _joystick2);

        Assert.Equal(JoystickSwitches.None, _joystick2.Closed);
    }

    [Fact]
    public void SwappingMovesTheJoystickToTheOtherPortAndBack()
    {
        Press(PhysicalKey.NumPad0, null);

        _keys.SwapJoystickPort();
        _keys.Apply(_keyboard, _joystick1, _joystick2);

        Assert.Equal(1, _keys.JoystickPort);
        Assert.Equal(JoystickSwitches.Fire, _joystick1.Closed);
        Assert.Equal(JoystickSwitches.None, _joystick2.Closed);

        _keys.SwapJoystickPort();
        _keys.Apply(_keyboard, _joystick1, _joystick2);

        Assert.Equal(2, _keys.JoystickPort);
        Assert.Equal(JoystickSwitches.None, _joystick1.Closed);
        Assert.Equal(JoystickSwitches.Fire, _joystick2.Closed);
    }

    [Fact]
    public void SwappingLeavesAnUnpluggedJoystickUnplugged()
    {
        _keys.JoystickPort = 0;

        _keys.SwapJoystickPort();

        Assert.Equal(0, _keys.JoystickPort);
    }

    [Fact]
    public void JoystickCanBeMovedToPortOneOrUnplugged()
    {
        Press(PhysicalKey.NumPad4, "4");

        _keys.JoystickPort = 1;
        Apply();

        Assert.Equal(JoystickSwitches.Left, _joystick1.Closed);
        Assert.Equal(JoystickSwitches.None, _joystick2.Closed);

        _keys.JoystickPort = 0;
        Apply();

        AssertDown();
        Assert.Equal(JoystickSwitches.None, _joystick1.Closed);
        Assert.Equal(JoystickSwitches.None, _joystick2.Closed);
    }

    [Fact]
    public void ArrowKeysMoveTheCursorUnlessToldToSteer()
    {
        Press(PhysicalKey.ArrowLeft, null);

        AssertDown(C64Key.RightShift, C64Key.CursorRight);
        Assert.Equal(JoystickSwitches.None, _joystick2.Closed);

        _keys.ArrowKeysSteer = true;
        Apply();

        AssertDown();
        Assert.Equal(JoystickSwitches.Left, _joystick2.Closed);
    }

    private void Press(PhysicalKey key, string? symbol)
    {
        Assert.True(_keys.Press(key, symbol));
        Apply();
    }

    private void Release(PhysicalKey key)
    {
        Assert.True(_keys.Release(key));
        Apply();
    }

    private void Apply() => _keys.Apply(_keyboard, _joystick1, _joystick2);

    private void AssertDown(params C64Key[] expected)
    {
        var down = Enum.GetValues<C64Key>().Where(_keyboard.IsDown);
        Assert.Equal(expected.Order(), down.Order());
    }
}
