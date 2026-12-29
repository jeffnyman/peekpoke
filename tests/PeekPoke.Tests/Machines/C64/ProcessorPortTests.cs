using PeekPoke.Machines.C64;

namespace PeekPoke.Tests.Machines.C64;

public sealed class ProcessorPortTests
{
    [Fact]
    public void AfterResetEveryLineIsAnInputAndTheBankingLinesArePulledHigh()
    {
        var port = new ProcessorPort { Direction = 0xFF, Latch = 0x00 };

        port.Reset();

        Assert.Equal(0x00, port.Direction);
        Assert.True(port.LoRam);
        Assert.True(port.HiRam);
        Assert.True(port.CharEn);
    }

    [Fact]
    public void LinesSetAsOutputsCarryTheLatch()
    {
        var port = new ProcessorPort { Direction = 0x07, Latch = 0x05 };

        Assert.True(port.LoRam);
        Assert.False(port.HiRam);
        Assert.True(port.CharEn);
    }

    [Fact]
    public void LinesSetAsInputsIgnoreTheLatch()
    {
        var port = new ProcessorPort { Direction = 0x00, Latch = 0x00 };

        Assert.True(port.LoRam);
        Assert.True(port.HiRam);
        Assert.True(port.CharEn);
    }

    [Fact]
    public void LatchIsRememberedWhileALineIsAnInput()
    {
        var port = new ProcessorPort { Direction = 0x00, Latch = 0x00 };

        Assert.True(port.HiRam);

        port.Direction = 0x07;

        Assert.False(port.HiRam);
    }

    // The values the KERNAL sets at startup, which is the one combination
    // every C64 program can count on having seen.
    [Fact]
    public void KernalStartupValuesReadBackAsWritten()
    {
        var port = new ProcessorPort { Direction = 0x2F, Latch = 0x37 };

        Assert.Equal(0x37, port.Data);
    }

    // What the KERNAL actually writes to $01 is $E7, with the top two bits
    // set. Those bits aren't connected and are left as inputs, so they read
    // back as zero, and the value a program sees is the familiar $37.
    [Fact]
    public void UnconnectedBitsReadAsZeroWhenTheyAreInputs()
    {
        var port = new ProcessorPort { Direction = 0x2F, Latch = 0xE7 };

        Assert.Equal(0x37, port.Data);
    }

    // Bits 3, 6, and 7 have nothing holding them either way as inputs, so
    // they stay at whatever they were last driven to.
    [Theory]
    [InlineData(0xFF, 0xC8)]
    [InlineData(0x00, 0x00)]
    [InlineData(0x80, 0x80)]
    [InlineData(0x08, 0x08)]
    public void FloatingLinesKeepWhatTheyWereLastDrivenTo(byte driven, byte held)
    {
        var port = new ProcessorPort { Direction = 0xFF, Latch = driven };

        port.Direction = 0x00;
        port.Latch = (byte)~driven;

        Assert.Equal(held, port.Data & 0xC8);
    }

    [Fact]
    public void CassetteMotorLineReadsLowAsAnInput()
    {
        var port = new ProcessorPort { Direction = 0xFF, Latch = 0xFF };

        port.Direction = 0x00;

        Assert.Equal(0x00, port.Data & 0x20);
        Assert.Equal(0xDF, port.Data);
    }

    [Fact]
    public void ResetLetsTheFloatingLinesGo()
    {
        var port = new ProcessorPort { Direction = 0xFF, Latch = 0xFF };

        port.Reset();

        Assert.Equal(0x17, port.Data);
    }

    [Fact]
    public void CassetteSenseReadsHighWithNoButtonPressed()
    {
        var port = new ProcessorPort { Direction = 0x2F, Latch = 0x00 };

        Assert.Equal(0x10, port.Data & 0x10);
    }

    [Theory]
    [InlineData(0x2F)]
    [InlineData(0x00)]
    public void CassetteSenseReadsLowWhileAButtonOnTheDeckIsDown(byte direction)
    {
        var port = new ProcessorPort { Direction = direction, Latch = 0xFF, CassetteSense = false };

        Assert.Equal(0x00, port.Data & 0x10);

        port.CassetteSense = true;
        Assert.Equal(0x10, port.Data & 0x10);
    }

    [Fact]
    public void CassetteSenseAsAnOutputReadsTheLatchWhateverTheDeckDoes()
    {
        var port = new ProcessorPort { Direction = 0x3F, Latch = 0x10, CassetteSense = false };

        Assert.Equal(0x10, port.Data & 0x10);
    }

    [Fact]
    public void ResetDoesNotLetGoOfAButtonOnTheDeck()
    {
        var port = new ProcessorPort { CassetteSense = false };

        port.Reset();

        Assert.False(port.CassetteSense);
        Assert.Equal(0x07, port.Data);
    }

    [Theory]
    [InlineData(0x2F, 0x00, true)]
    [InlineData(0x2F, 0x20, false)]
    [InlineData(0x0F, 0x00, false)]
    [InlineData(0x00, 0x00, false)]
    [InlineData(0x20, 0x1F, true)]
    public void TheCassetteMotorRunsWhileItsLineIsAnOutputAndLow(byte direction, byte latch, bool runs)
    {
        var port = new ProcessorPort { Direction = direction, Latch = latch };

        Assert.Equal(runs, port.CassetteMotor);
    }

    [Theory]
    [InlineData(0x08, 0x08, true)]
    [InlineData(0x08, 0x00, false)]
    public void TheCassetteWriteLineCarriesItsBitOfTheLatch(byte direction, byte latch, bool high)
    {
        var port = new ProcessorPort { Direction = direction, Latch = latch };

        Assert.Equal(high, port.CassetteWrite);
    }
}
