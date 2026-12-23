using PeekPoke.Chips;

namespace PeekPoke.Tests.Chips;

public sealed class VicIITests
{
    [Fact]
    public void FirstTickLandsAtTheTopLeftOfTheFrame()
    {
        var vic = new VicII(new FakeVicMemory());

        vic.Tick();

        Assert.Equal(0, vic.RasterLine);
        Assert.Equal(0, vic.RasterCycle);
    }

    [Fact]
    public void RasterLineIsSixtyThreeCyclesLong()
    {
        var vic = new VicII(new FakeVicMemory());
        vic.Tick();

        Run(vic, 62);

        Assert.Equal(0, vic.RasterLine);
        Assert.Equal(62, vic.RasterCycle);

        vic.Tick();

        Assert.Equal(1, vic.RasterLine);
        Assert.Equal(0, vic.RasterCycle);
    }

    [Fact]
    public void FrameIsThreeHundredTwelveLinesLong()
    {
        var vic = new VicII(new FakeVicMemory());
        vic.Tick();

        Run(vic, (311 * 63) + 62);

        Assert.Equal(311, vic.RasterLine);

        vic.Tick();

        Assert.Equal(0, vic.RasterLine);
        Assert.Equal(0, vic.RasterCycle);
    }

    [Theory]
    [InlineData(0, 0x00, 0x00)]
    [InlineData(1, 0x01, 0x00)]
    [InlineData(255, 0xFF, 0x00)]
    [InlineData(256, 0x00, 0x80)]
    [InlineData(311, 0x37, 0x80)]
    public void RasterPositionReadsBackAcrossTwoRegisters(int line, byte low, byte highBit)
    {
        var vic = new VicII(new FakeVicMemory());
        RunToLine(vic, line);

        Assert.Equal(low, vic.Read(0xD012));
        Assert.Equal(highBit, vic.Read(0xD011) & 0x80);
    }

    [Fact]
    public void WritingTheRasterRegisterDoesNotMoveTheBeam()
    {
        var vic = new VicII(new FakeVicMemory());
        RunToLine(vic, 10);

        vic.Write(0xD012, 200);

        Assert.Equal(10, vic.RasterLine);
        Assert.Equal(10, vic.Read(0xD012));
    }

    [Fact]
    public void RasterInterruptFiresOnTheComparedLineWhenEnabled()
    {
        var vic = new VicII(new FakeVicMemory());
        vic.Tick();
        vic.Write(0xD019, 0x0F);
        vic.Write(0xD012, 100);
        vic.Write(0xD01A, 0x01);

        RunToLine(vic, 99);
        Run(vic, 62);

        Assert.False(vic.IrqLine);

        vic.Tick();

        Assert.Equal(100, vic.RasterLine);
        Assert.True(vic.IrqLine);
        Assert.Equal(0x81, vic.Read(0xD019) & 0x81);
    }

    [Fact]
    public void RasterInterruptOnLineZeroArrivesOneCycleLate()
    {
        var vic = new VicII(new FakeVicMemory());
        vic.Write(0xD01A, 0x01);
        RunToLine(vic, 311);
        vic.Write(0xD019, 0x0F);
        Run(vic, 62);

        vic.Tick();

        Assert.Equal(0, vic.RasterLine);
        Assert.False(vic.IrqLine);

        vic.Tick();

        Assert.True(vic.IrqLine);
    }

    [Fact]
    public void RasterInterruptUsesTheNinthBitFromControlRegisterOne()
    {
        var vic = new VicII(new FakeVicMemory());
        vic.Tick();
        vic.Write(0xD019, 0x0F);
        vic.Write(0xD012, 0x2C);
        vic.Write(0xD011, 0x80);
        vic.Write(0xD01A, 0x01);

        RunToLine(vic, 0x02C);

        Assert.False(vic.IrqLine);

        RunToLine(vic, 0x12C);

        Assert.True(vic.IrqLine);
    }

    [Fact]
    public void RasterConditionIsLatchedEvenWhenItsInterruptIsDisabled()
    {
        var vic = new VicII(new FakeVicMemory());
        vic.Tick();
        vic.Write(0xD019, 0x0F);
        vic.Write(0xD012, 50);

        RunToLine(vic, 50);

        Assert.False(vic.IrqLine);
        Assert.Equal(0x01, vic.Read(0xD019) & 0x81);
    }

    [Fact]
    public void InterruptIsAcknowledgedByWritingAOneToItsBit()
    {
        var vic = new VicII(new FakeVicMemory());
        vic.Tick();
        vic.Write(0xD012, 50);
        vic.Write(0xD01A, 0x01);
        RunToLine(vic, 50);

        vic.Write(0xD019, 0x00);

        Assert.True(vic.IrqLine);

        vic.Write(0xD019, 0x01);

        Assert.False(vic.IrqLine);
        Assert.Equal(0x00, vic.Read(0xD019) & 0x81);
    }

    [Fact]
    public void MovingTheCompareOntoTheCurrentLineFiresRightAway()
    {
        var vic = new VicII(new FakeVicMemory());
        vic.Tick();
        vic.Write(0xD012, 200);
        vic.Write(0xD01A, 0x01);
        RunToLine(vic, 80);
        Run(vic, 20);
        vic.Write(0xD019, 0x0F);

        vic.Write(0xD012, 80);

        Assert.True(vic.IrqLine);
    }

    [Theory]
    [InlineData(0xD016, 0xC0)]
    [InlineData(0xD018, 0x01)]
    [InlineData(0xD019, 0x70)]
    [InlineData(0xD01A, 0xF0)]
    [InlineData(0xD020, 0xF0)]
    [InlineData(0xD021, 0xF0)]
    [InlineData(0xD02E, 0xF0)]
    public void UnconnectedRegisterBitsReadAsOnes(ushort address, byte unconnected)
    {
        var vic = new VicII(new FakeVicMemory());

        vic.Write(address, 0x00);

        Assert.Equal(unconnected, vic.Read(address) & unconnected);
    }

    [Fact]
    public void RegistersPastTheLastRealOneReadAsAllOnes()
    {
        var vic = new VicII(new FakeVicMemory());

        for (ushort address = 0xD02F; address <= 0xD03F; address++)
        {
            vic.Write(address, 0x00);

            Assert.Equal(0xFF, vic.Read(address));
        }
    }

    [Fact]
    public void ColorRegistersKeepFourBits()
    {
        var vic = new VicII(new FakeVicMemory());

        vic.Write(0xD020, 0x3E);

        Assert.Equal(0xFE, vic.Read(0xD020));
    }

    [Theory]
    [InlineData(0xD040)]
    [InlineData(0xD100)]
    [InlineData(0xD3C0)]
    public void RegistersRepeatEverySixtyFourBytes(ushort mirror)
    {
        var vic = new VicII(new FakeVicMemory());

        vic.Write(mirror, 0x42);

        Assert.Equal(0x42, vic.Read(0xD000));
    }

    private static void Run(VicII vic, int cycles)
    {
        for (var cycle = 0; cycle < cycles; cycle++)
        {
            vic.Tick();
        }
    }

    // Runs until the beam has just arrived at the start of the given line.
    private static void RunToLine(VicII vic, int line)
    {
        do
        {
            vic.Tick();
        }
        while (vic.RasterLine != line || vic.RasterCycle != (line == 0 ? 1 : 0));
    }
}
