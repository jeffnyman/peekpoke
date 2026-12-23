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

    [Fact]
    public void CassetteSenseReadsHighWithNoButtonPressed()
    {
        var port = new ProcessorPort { Direction = 0x2F, Latch = 0x00 };

        Assert.Equal(0x10, port.Data & 0x10);
    }
}
