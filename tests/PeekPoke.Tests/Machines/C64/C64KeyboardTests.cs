using PeekPoke.Machines.C64;

namespace PeekPoke.Tests.Machines.C64;

public sealed class C64KeyboardTests
{
    // The grid as it's printed in the C64 Programmer's Reference Guide. Each
    // row is one port A wire, bit 0 first, and each entry along it is one
    // port B wire, bit 0 first.
    private static readonly C64Key[][] Grid =
    [
        [C64Key.Delete, C64Key.Return, C64Key.CursorRight, C64Key.F7, C64Key.F1, C64Key.F3, C64Key.F5, C64Key.CursorDown],
        [C64Key.Digit3, C64Key.W, C64Key.A, C64Key.Digit4, C64Key.Z, C64Key.S, C64Key.E, C64Key.LeftShift],
        [C64Key.Digit5, C64Key.R, C64Key.D, C64Key.Digit6, C64Key.C, C64Key.F, C64Key.T, C64Key.X],
        [C64Key.Digit7, C64Key.Y, C64Key.G, C64Key.Digit8, C64Key.B, C64Key.H, C64Key.U, C64Key.V],
        [C64Key.Digit9, C64Key.I, C64Key.J, C64Key.Digit0, C64Key.M, C64Key.K, C64Key.O, C64Key.N],
        [C64Key.Plus, C64Key.P, C64Key.L, C64Key.Minus, C64Key.Period, C64Key.Colon, C64Key.At, C64Key.Comma],
        [C64Key.Pound, C64Key.Asterisk, C64Key.Semicolon, C64Key.Home, C64Key.RightShift, C64Key.EqualsSign, C64Key.UpArrow, C64Key.Slash],
        [C64Key.Digit1, C64Key.LeftArrow, C64Key.Control, C64Key.Digit2, C64Key.Space, C64Key.Commodore, C64Key.Q, C64Key.RunStop],
    ];

    public static TheoryData<C64Key, int, int> GridPositions()
    {
        var data = new TheoryData<C64Key, int, int>();
        for (var wireA = 0; wireA < 8; wireA++)
        {
            for (var wireB = 0; wireB < 8; wireB++)
            {
                data.Add(Grid[wireA][wireB], wireA, wireB);
            }
        }

        return data;
    }

    [Fact]
    public void WithNoKeysDownTheWiresAreLeftAlone()
    {
        var keyboard = new C64Keyboard();

        Assert.Equal((0x00, 0xFF), keyboard.Scan(0x00, 0xFF));
        Assert.Equal((0xA5, 0x5A), keyboard.Scan(0xA5, 0x5A));
    }

    [Theory]
    [MemberData(nameof(GridPositions))]
    public void EachKeyJoinsItsOwnPairOfWires(C64Key key, int wireA, int wireB)
    {
        var keyboard = new C64Keyboard();
        keyboard.Press(key);

        // Pull each port A wire low in turn. Only the key's own wire should
        // get a reaction, and only on the key's own port B wire.
        for (var scanned = 0; scanned < 8; scanned++)
        {
            var (_, portB) = keyboard.Scan((byte)~(1 << scanned), 0xFF);

            Assert.Equal(scanned == wireA ? (byte)~(1 << wireB) : (byte)0xFF, portB);
        }
    }

    [Theory]
    [MemberData(nameof(GridPositions))]
    public void GridCanBeScannedBackward(C64Key key, int wireA, int wireB)
    {
        var keyboard = new C64Keyboard();
        keyboard.Press(key);

        var (portA, _) = keyboard.Scan(0xFF, (byte)~(1 << wireB));

        Assert.Equal((byte)~(1 << wireA), portA);
    }

    [Fact]
    public void PullingEveryWireLowAtOnceShowsWhetherAnythingIsDown()
    {
        var keyboard = new C64Keyboard();

        Assert.Equal(0xFF, keyboard.Scan(0x00, 0xFF).PortB);

        keyboard.Press(C64Key.A);
        keyboard.Press(C64Key.Space);

        Assert.Equal(0b1110_1011, keyboard.Scan(0x00, 0xFF).PortB);
    }

    [Fact]
    public void ReleasedKeyStopsShowing()
    {
        var keyboard = new C64Keyboard();
        keyboard.Press(C64Key.A);
        keyboard.Press(C64Key.S);

        keyboard.Release(C64Key.A);

        Assert.False(keyboard.IsDown(C64Key.A));
        Assert.True(keyboard.IsDown(C64Key.S));
        Assert.Equal(0b1101_1111, keyboard.Scan(0b1111_1101, 0xFF).PortB);
    }

    [Fact]
    public void ReleaseAllLetsGoOfEverything()
    {
        var keyboard = new C64Keyboard();
        keyboard.Press(C64Key.A);
        keyboard.Press(C64Key.RunStop);
        keyboard.Press(C64Key.Restore);

        keyboard.ReleaseAll();

        Assert.False(keyboard.IsDown(C64Key.A));
        Assert.False(keyboard.RestoreDown);
        Assert.Equal(0xFF, keyboard.Scan(0x00, 0xFF).PortB);
    }

    // A, S, and D sit on three corners of a rectangle of wires, and F is
    // on the fourth. With the first three down, scanning F's wire finds a
    // path the long way around: through D to the wire D shares with A,
    // through A to the wire A shares with S, and through S to the wire S
    // shares with F. So F looks pressed when it isn't.
    [Fact]
    public void ThreeKeysOnSharedWiresMakeAFourthAppear()
    {
        var keyboard = new C64Keyboard();
        keyboard.Press(C64Key.A);
        keyboard.Press(C64Key.S);
        keyboard.Press(C64Key.D);

        var (portA, portB) = keyboard.Scan(0b1111_1011, 0xFF);

        // Bit 2 is D, which really is down. Bit 5 is where F would answer.

        Assert.Equal(0b1101_1011, portB);
        Assert.Equal(0b1111_1001, portA);
    }

    [Fact]
    public void RestoreIsNotOnTheGrid()
    {
        var keyboard = new C64Keyboard();

        keyboard.Press(C64Key.Restore);

        Assert.True(keyboard.RestoreDown);
        Assert.True(keyboard.IsDown(C64Key.Restore));
        Assert.Equal(0xFF, keyboard.Scan(0x00, 0xFF).PortB);

        keyboard.Release(C64Key.Restore);

        Assert.False(keyboard.RestoreDown);
    }

    [Fact]
    public void KeyThatDoesNotExistIsRejected()
    {
        var keyboard = new C64Keyboard();

        Assert.Throws<ArgumentOutOfRangeException>(() => keyboard.Press((C64Key)65));
        Assert.Throws<ArgumentOutOfRangeException>(() => keyboard.Release((C64Key)(-1)));
    }
}
