using PeekPoke.Peripherals;

namespace PeekPoke.Tests.Peripherals;

// The unit on its own, with a stand-in for the machine on the other
// side of the port. A command written to its register is picked up on
// the next cycle, and from there it moves a byte a cycle.
public sealed class RamExpansionUnitTests
{
    private const byte ToUnit = 0x90;
    private const byte FromUnit = 0x91;
    private const byte Swap = 0x92;
    private const byte Compare = 0x93;
    private const byte AndReload = 0x20;

    [Theory]
    [InlineData(128)]
    [InlineData(256)]
    [InlineData(512)]
    [InlineData(1024)]
    [InlineData(2048)]
    [InlineData(4096)]
    [InlineData(8192)]
    [InlineData(16384)]
    public void ComesInTheSizesThatWereMade(int kilobytes)
    {
        var unit = new RamExpansionUnit(kilobytes);

        Assert.Equal(kilobytes, unit.Kilobytes);
        Assert.Equal(kilobytes * 1024, unit.Memory.Length);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(64)]
    [InlineData(384)]
    [InlineData(32768)]
    public void TurnsDownASizeThatWasNot(int kilobytes)
    {
        Assert.Throws<ArgumentException>(() => new RamExpansionUnit(kilobytes));
    }

    // It leaves both of the port's memory lines alone, so the machine's
    // memory map is what it was.
    [Fact]
    public void MapsNothingIntoTheMachine()
    {
        var unit = new RamExpansionUnit(512);

        Assert.True(unit.GameLine);
        Assert.True(unit.ExromLine);
        Assert.True(unit.DmaLine);
        Assert.True(unit.IrqLine);
        Assert.Null(unit.ToCrt());
    }

    [Fact]
    public void RegistersStartOutAsTheReferenceGivesThem()
    {
        var unit = new RamExpansionUnit(512);

        byte[] expected = [0x10, 0x10, 0x00, 0x00, 0x00, 0x00, 0xF8, 0xFF, 0xFF, 0x1F, 0x3F];
        for (var register = 0; register < expected.Length; register++)
        {
            Assert.Equal(expected[register], unit.ReadIo2((byte)register));
        }

        for (var register = 0x0B; register < 0x20; register++)
        {
            Assert.Equal((byte)0xFF, unit.ReadIo2((byte)register));
        }
    }

    // Bit 4 of the status register is a jumper on the board that says
    // which memory chips are fitted. Only the 128K unit has it open.
    [Theory]
    [InlineData(128, 0x00)]
    [InlineData(256, 0x10)]
    [InlineData(512, 0x10)]
    [InlineData(2048, 0x10)]
    public void StatusSaysWhetherItIsTheSmallUnit(int kilobytes, byte status)
    {
        Assert.Equal(status, new RamExpansionUnit(kilobytes).ReadIo2(0x00));
    }

    [Fact]
    public void RegistersRepeatEveryThirtyTwoAddresses()
    {
        var unit = new RamExpansionUnit(512);

        unit.WriteIo2(0x22, 0x34);
        unit.WriteIo2(0xE3, 0x12);

        Assert.Equal((byte)0x34, unit.ReadIo2(0x02));
        Assert.Equal((byte)0x12, unit.ReadIo2(0x43));
        Assert.Equal((byte)0xFF, unit.ReadIo2(0x4B));
    }

    // Bits a register has no use for read back as ones.
    [Theory]
    [InlineData(512, 0x06, 0x00, 0xF8)]
    [InlineData(512, 0x06, 0xFF, 0xFF)]
    [InlineData(128, 0x06, 0x05, 0xFD)]
    [InlineData(1024, 0x06, 0x00, 0xF0)]
    [InlineData(1024, 0x06, 0x1A, 0xFA)]
    [InlineData(16384, 0x06, 0x00, 0x00)]
    [InlineData(16384, 0x06, 0xA5, 0xA5)]
    [InlineData(512, 0x09, 0x00, 0x1F)]
    [InlineData(512, 0x09, 0xA0, 0xBF)]
    [InlineData(512, 0x0A, 0x00, 0x3F)]
    [InlineData(512, 0x0A, 0x80, 0xBF)]
    public void UnusedRegisterBitsReadAsOnes(int kilobytes, byte register, byte written, byte read)
    {
        var unit = new RamExpansionUnit(kilobytes);

        unit.WriteIo2(register, written);

        Assert.Equal(read, unit.ReadIo2(register));
    }

    [Fact]
    public void CopiesABlockFromTheMachineIntoItsOwnMemory()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();
        byte[] block = [0x11, 0x22, 0x33];
        block.CopyTo(port.Ram, 0x1000);

        Point(unit, machine: 0x1000, unitAddress: 0x21234, length: 3);
        unit.WriteIo2(0x01, ToUnit);
        var cycles = RunToTheEnd(unit, port);

        Assert.Equal(3, cycles);
        Assert.Equal(block, unit.Memory.Slice(0x21234, 3).ToArray());
        Assert.Empty(port.Written);
    }

    [Fact]
    public void CopiesABlockFromItsOwnMemoryIntoTheMachine()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();
        unit.Memory[0x7FFFE] = 0x44;
        unit.Memory[0x7FFFF] = 0x55;
        unit.Memory[0x00000] = 0x66;
        unit.Memory[0x00001] = 0x77;

        Point(unit, machine: 0xC000, unitAddress: 0x7FFFE, length: 4);
        unit.WriteIo2(0x01, FromUnit);

        // The block runs off the end of the memory. The counter is 19
        // bits wide, so it carries on from the start.
        var cycles = RunToTheEnd(unit, port);

        Assert.Equal(4, cycles);
        Assert.Equal([0x44, 0x55, 0x66, 0x77], port.Ram[0xC000..0xC004]);
        Assert.Equal((byte)0x02, unit.ReadIo2(0x04));
        Assert.Equal((byte)0xF8, unit.ReadIo2(0x06));
    }

    // A swap needs two cycles for each byte: one to read the machine's,
    // one to write both.
    [Fact]
    public void SwapsABlockWithTheMachineAtTwoCyclesAByte()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();
        byte[] machines = [0x01, 0x02, 0x03];
        byte[] units = [0xA1, 0xA2, 0xA3];
        machines.CopyTo(port.Ram, 0x2000);
        units.CopyTo(unit.Memory[0x100..]);

        Point(unit, machine: 0x2000, unitAddress: 0x100, length: 3);
        unit.WriteIo2(0x01, Swap);
        var cycles = RunToTheEnd(unit, port);

        Assert.Equal(6, cycles);
        Assert.Equal(units, port.Ram[0x2000..0x2003]);
        Assert.Equal(machines, unit.Memory.Slice(0x100, 3).ToArray());
    }

    // The registers count along with the transfer and are left where it
    // stopped: both addresses one past the block, and the length at 1,
    // not 0. The command loses its go bit and gains bit 4.
    [Fact]
    public void LeavesTheRegistersWhereTheTransferStopped()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();

        Point(unit, machine: 0x10FE, unitAddress: 0x3FFFD, length: 5);
        unit.WriteIo2(0x01, 0x80 | 0x40 | 0x10 | 0x0C);
        RunToTheEnd(unit, port);

        Assert.Equal(0x1103, Machine(unit));
        Assert.Equal(0x40002, UnitAddress(unit));
        Assert.Equal(1, Length(unit));
        Assert.Equal((byte)0x5C, unit.ReadIo2(0x01));
    }

    [Fact]
    public void ReloadsTheRegistersAfterwardsWhenAskedTo()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();

        Point(unit, machine: 0x10FE, unitAddress: 0x3FFFD, length: 5);
        unit.WriteIo2(0x01, ToUnit | AndReload);
        RunToTheEnd(unit, port);

        Assert.Equal(0x10FE, Machine(unit));
        Assert.Equal(0x3FFFD, UnitAddress(unit));
        Assert.Equal(5, Length(unit));
        Assert.Equal((byte)0x30, unit.ReadIo2(0x01));
    }

    // The chip's best-known oddity. Each address and the length is a
    // counter with a copy beside it of what was last written. A write
    // to either half loads the whole counter from the copy, so the half
    // that wasn't written jumps back to its old value as well.
    [Fact]
    public void WritingHalfOfACounterBringsTheOtherHalfBackToo()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();
        Point(unit, machine: 0x10FE, unitAddress: 0x02FF, length: 0x0304);
        unit.WriteIo2(0x0A, 0x00);
        unit.WriteIo2(0x01, ToUnit);
        RunToTheEnd(unit, port);
        Assert.Equal(0x1402, Machine(unit));
        Assert.Equal(0x0603, UnitAddress(unit));
        Assert.Equal(1, Length(unit));

        unit.WriteIo2(0x02, 0x34);
        unit.WriteIo2(0x05, 0x77);
        unit.WriteIo2(0x08, 0x09);

        Assert.Equal(0x1034, Machine(unit));
        Assert.Equal(0x77FF, UnitAddress(unit));
        Assert.Equal(0x0904, Length(unit));
    }

    [Fact]
    public void LengthOfZeroIsAWholeSixtyFourK()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();
        Array.Fill(port.Ram, (byte)0x3C);

        Point(unit, machine: 0x0000, unitAddress: 0x10000, length: 0);
        unit.WriteIo2(0x01, ToUnit);
        var cycles = RunToTheEnd(unit, port);

        Assert.Equal(65_536, cycles);
        Assert.DoesNotContain(unit.Memory.Slice(0x10000, 0x10000).ToArray(), value => value != 0x3C);
    }

    // With the unit's address held still, a copy out of it fills a
    // block in the machine with one byte.
    [Fact]
    public void HoldingTheUnitAddressFillsABlockWithOneByte()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();
        unit.Memory[0x500] = 0xEE;

        Point(unit, machine: 0x3000, unitAddress: 0x500, length: 4);
        unit.WriteIo2(0x0A, 0x40);
        unit.WriteIo2(0x01, FromUnit);
        RunToTheEnd(unit, port);

        Assert.Equal([0xEE, 0xEE, 0xEE, 0xEE, 0x00], port.Ram[0x3000..0x3005]);
        Assert.Equal(0x3004, Machine(unit));
        Assert.Equal(0x500, UnitAddress(unit));
    }

    // And with the machine's held still, a block pours into one address:
    // a register, usually.
    [Fact]
    public void HoldingTheMachineAddressPoursABlockIntoOnePlace()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();
        byte[] block = [0x01, 0x02, 0x03];
        block.CopyTo(unit.Memory[0x500..]);

        Point(unit, machine: 0xD020, unitAddress: 0x500, length: 3);
        unit.WriteIo2(0x0A, 0x80);
        unit.WriteIo2(0x01, FromUnit);
        RunToTheEnd(unit, port);

        Assert.Equal([0xD020, 0xD020, 0xD020], port.Written);
        Assert.Equal(0x03, port.Ram[0xD020]);
        Assert.Equal(0xD020, Machine(unit));
        Assert.Equal(0x503, UnitAddress(unit));
    }

    [Fact]
    public void ReachingTheEndOfTheBlockShowsInTheStatusUntilItIsRead()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();

        Point(unit, machine: 0x1000, unitAddress: 0, length: 2);
        unit.WriteIo2(0x01, ToUnit);
        RunToTheEnd(unit, port);

        Assert.Equal((byte)0x50, unit.ReadIo2(0x00));
        Assert.Equal((byte)0x10, unit.ReadIo2(0x00));
    }

    [Fact]
    public void ComparingTwoBlocksThatMatchFindsNothing()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();
        byte[] block = [0x09, 0x08, 0x07, 0x06];
        block.CopyTo(port.Ram, 0x1000);
        block.CopyTo(unit.Memory[0x800..]);

        Point(unit, machine: 0x1000, unitAddress: 0x800, length: 4);
        unit.WriteIo2(0x01, Compare);
        var cycles = RunToTheEnd(unit, port);

        Assert.Equal(4, cycles);
        Assert.Equal((byte)0x50, unit.ReadIo2(0x00));
        Assert.Equal(1, Length(unit));
    }

    // A compare stops at the first pair that differs, a cycle after it
    // found them, with the addresses pointing just past the pair.
    [Fact]
    public void ComparingStopsJustPastTheFirstDifference()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();
        byte[] block = [0x09, 0x08, 0x07, 0x06, 0x05, 0x04];
        block.CopyTo(port.Ram, 0x1000);
        block.CopyTo(unit.Memory[0x800..]);
        unit.Memory[0x801] = 0xFF;

        Point(unit, machine: 0x1000, unitAddress: 0x800, length: 6);
        unit.WriteIo2(0x01, Compare);
        var cycles = RunToTheEnd(unit, port);

        Assert.Equal(3, cycles);
        Assert.Equal((byte)0x30, unit.ReadIo2(0x00));
        Assert.Equal(0x1002, Machine(unit));
        Assert.Equal(0x802, UnitAddress(unit));
        Assert.Equal(4, Length(unit));
    }

    // The ends of a block are where it gets strange, and the reference
    // spells it out. A difference in the very last pair is both things
    // at once. A difference in the pair before it leaves the length at
    // 1 either way, and counts as the end of the block only if the last
    // pair, which the chip glances at on its way out, matches.
    [Theory]
    [InlineData(5, -1, 0x70, 6)]
    [InlineData(4, -1, 0x70, 6)]
    [InlineData(4, 5, 0x30, 6)]
    [InlineData(3, -1, 0x30, 5)]
    public void ComparingNearTheEndOfABlock(int differs, int alsoDiffers, byte status, int cyclesExpected)
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();
        byte[] block = [0x09, 0x08, 0x07, 0x06, 0x05, 0x04];
        block.CopyTo(port.Ram, 0x1000);
        block.CopyTo(unit.Memory[0x800..]);
        unit.Memory[0x800 + differs] ^= 0xFF;
        if (alsoDiffers >= 0)
        {
            unit.Memory[0x800 + alsoDiffers] ^= 0xFF;
        }

        Point(unit, machine: 0x1000, unitAddress: 0x800, length: 6);
        unit.WriteIo2(0x01, Compare);
        var cycles = RunToTheEnd(unit, port);

        Assert.Equal(cyclesExpected, cycles);
        Assert.Equal(status, unit.ReadIo2(0x00));
        Assert.Equal(differs >= 4 ? 1 : 2, Length(unit));
    }

    // Nothing but a read clears the status flags, so they add up.
    [Fact]
    public void StatusFlagsPileUpUntilTheyAreRead()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();
        port.Ram[0x1000] = 0x01;
        unit.Memory[0x800] = 0x02;

        Point(unit, machine: 0x1000, unitAddress: 0x800, length: 4);
        unit.WriteIo2(0x01, Compare);
        RunToTheEnd(unit, port);
        Point(unit, machine: 0x1000, unitAddress: 0x900, length: 2);
        unit.WriteIo2(0x01, ToUnit);
        RunToTheEnd(unit, port);

        Assert.Equal((byte)0x70, unit.ReadIo2(0x00));
    }

    [Theory]
    [InlineData(0xC0, true)]
    [InlineData(0xE0, true)]
    [InlineData(0xA0, false)]
    [InlineData(0x40, false)]
    [InlineData(0x80, false)]
    public void EndOfBlockPullsTheInterruptLineWhenTheMaskAllowsIt(byte mask, bool pulled)
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();

        Point(unit, machine: 0x1000, unitAddress: 0, length: 2);
        unit.WriteIo2(0x09, mask);
        unit.WriteIo2(0x01, ToUnit);
        RunToTheEnd(unit, port);

        Assert.Equal(!pulled, unit.IrqLine);
        Assert.Equal((byte)(pulled ? 0xD0 : 0x50), unit.ReadIo2(0x00));
        Assert.True(unit.IrqLine);
    }

    [Fact]
    public void CompareErrorPullsTheInterruptLineWhenTheMaskAllowsIt()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();
        port.Ram[0x1000] = 0x01;
        unit.Memory[0x800] = 0x02;

        Point(unit, machine: 0x1000, unitAddress: 0x800, length: 4);
        unit.WriteIo2(0x09, 0xA0);
        unit.WriteIo2(0x01, Compare);
        RunToTheEnd(unit, port);

        Assert.False(unit.IrqLine);
        Assert.Equal((byte)0xB0, unit.ReadIo2(0x00));
        Assert.True(unit.IrqLine);
    }

    // The flags are there whether or not anyone asked for an interrupt,
    // so asking afterwards gets one straight away.
    [Fact]
    public void AllowingTheInterruptAfterTheFactRaisesItThen()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();
        Point(unit, machine: 0x1000, unitAddress: 0, length: 2);
        unit.WriteIo2(0x01, ToUnit);
        RunToTheEnd(unit, port);
        Assert.True(unit.IrqLine);

        unit.WriteIo2(0x09, 0xC0);

        Assert.False(unit.IrqLine);
    }

    // With bit 4 of the command clear the unit waits for a write to
    // $FF00, which a program can make with the I/O area switched out.
    [Fact]
    public void CommandWithoutBitFourWaitsForAWriteToFF00()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();
        port.Ram[0x1000] = 0x77;
        Point(unit, machine: 0x1000, unitAddress: 0x40, length: 1);
        unit.WriteIo2(0x01, 0x80);

        Run(unit, port, 10);
        unit.SeeWrite(0xFEFF, 0x00);
        unit.SeeWrite(0xDF00, 0x00);
        Run(unit, port, 10);

        Assert.True(unit.DmaLine);
        Assert.NotEqual(0x77, unit.Memory[0x40]);
        Assert.Equal((byte)0x80, unit.ReadIo2(0x01));

        unit.SeeWrite(0xFF00, 0x00);
        var cycles = RunToTheEnd(unit, port);

        Assert.Equal(1, cycles);
        Assert.Equal(0x77, unit.Memory[0x40]);
        Assert.Equal((byte)0x10, unit.ReadIo2(0x01));
    }

    [Fact]
    public void WriteToFF00MeansNothingWithoutACommandWaiting()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();
        Point(unit, machine: 0x1000, unitAddress: 0x40, length: 1);
        unit.WriteIo2(0x01, 0x00);

        unit.SeeWrite(0xFF00, 0x00);
        Run(unit, port, 3);

        Assert.True(unit.DmaLine);
        Assert.Equal(0x1000, Machine(unit));
    }

    // While it's moving bytes the unit holds the DMA line down, and its
    // registers aren't there for anything else on the bus.
    [Fact]
    public void HoldsTheBusAndHidesItsRegistersWhileItWorks()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();
        Point(unit, machine: 0x1000, unitAddress: 0, length: 3);
        unit.WriteIo2(0x01, ToUnit);
        Assert.True(unit.DmaLine);

        unit.Tick(port);

        Assert.False(unit.DmaLine);
        Assert.Null(unit.ReadIo2(0x02));
        unit.WriteIo2(0x02, 0x99);

        RunToTheEnd(unit, port);

        Assert.True(unit.DmaLine);
        Assert.Equal(0x1003, Machine(unit));
    }

    [Fact]
    public void ResetDropsATransferAndTheRegistersButKeepsTheMemory()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();
        port.Ram[0x1000] = 0x42;
        Point(unit, machine: 0x1000, unitAddress: 0x40, length: 0x100);
        unit.WriteIo2(0x09, 0xE0);
        unit.WriteIo2(0x0A, 0xC0);
        unit.WriteIo2(0x01, ToUnit);
        Run(unit, port, 2);

        unit.Reset();
        Run(unit, port, 5);

        Assert.True(unit.DmaLine);
        Assert.Equal(0x42, unit.Memory[0x40]);
        byte[] expected = [0x10, 0x10, 0x00, 0x00, 0x00, 0x00, 0xF8, 0xFF, 0xFF, 0x1F, 0x3F];
        for (var register = 0; register < expected.Length; register++)
        {
            Assert.Equal(expected[register], unit.ReadIo2((byte)register));
        }
    }

    // Chips that have never been written come up in stripes, and some
    // programs count on a fresh unit not being all zeros.
    [Fact]
    public void FreshMemoryComesUpInStripes()
    {
        var unit = new RamExpansionUnit(512);

        Assert.Equal([0xFF, 0x00, 0x00, 0xFF, 0xFF, 0x00], unit.Memory[..6].ToArray());
        Assert.Equal([0x00, 0xFF, 0xFF, 0x00, 0x00, 0xFF], unit.Memory.Slice(0x20000, 6).ToArray());
    }

    // The 128K unit has two banks. Its counter still has three bank
    // bits, so the two show up four times over, and it alone steps from
    // the end of its second bank straight back to the start of its
    // first.
    [Fact]
    public void SmallUnitGoesRoundAfterItsSecondBank()
    {
        var unit = new RamExpansionUnit(128);
        var port = new FakeExpansionPort();
        port.Ram[0x1000] = 0xAA;
        port.Ram[0x1001] = 0xBB;

        Point(unit, machine: 0x1000, unitAddress: 0x1FFFF, length: 2);
        unit.WriteIo2(0x01, ToUnit);
        RunToTheEnd(unit, port);

        Assert.Equal(0xAA, unit.Memory[0x1FFFF]);
        Assert.Equal(0xBB, unit.Memory[0x00000]);
        Assert.Equal(0x00001, UnitAddress(unit));
    }

    [Fact]
    public void SmallUnitShowsItsTwoBanksInEveryPairOfBanks()
    {
        var unit = new RamExpansionUnit(128);
        var port = new FakeExpansionPort();
        unit.Memory[0x10123] = 0x5E;

        Point(unit, machine: 0x1000, unitAddress: 0x50123, length: 1);
        unit.WriteIo2(0x01, FromUnit);
        RunToTheEnd(unit, port);

        Assert.Equal(0x5E, port.Ram[0x1000]);
    }

    // The 256K unit is the 512K board with half the sockets empty. A
    // write to the empty half goes nowhere, and a read gives back
    // whatever byte the chip had in hand, which after a copy out of the
    // unit is the byte after the last one copied.
    [Fact]
    public void MiddleUnitHasNothingInItsUpperHalf()
    {
        var unit = new RamExpansionUnit(256);
        var port = new FakeExpansionPort();
        port.Ram[0x1000] = 0x5A;

        Point(unit, machine: 0x1000, unitAddress: 0x40000, length: 1);
        unit.WriteIo2(0x01, ToUnit);
        RunToTheEnd(unit, port);
        port.Ram[0x1000] = 0x00;
        Point(unit, machine: 0x1000, unitAddress: 0x00010, length: 1);
        unit.WriteIo2(0x01, ToUnit);
        RunToTheEnd(unit, port);
        Point(unit, machine: 0x2000, unitAddress: 0x40000, length: 1);
        unit.WriteIo2(0x01, FromUnit);
        RunToTheEnd(unit, port);

        Assert.Equal(0x00, port.Ram[0x2000]);
    }

    [Fact]
    public void MiddleUnitsEmptyHalfGivesBackTheByteAfterTheLastOneRead()
    {
        var unit = new RamExpansionUnit(256);
        var port = new FakeExpansionPort();
        unit.Memory[0x10] = 0x31;
        unit.Memory[0x11] = 0x32;

        Point(unit, machine: 0x1000, unitAddress: 0x00010, length: 1);
        unit.WriteIo2(0x01, FromUnit);
        RunToTheEnd(unit, port);
        Point(unit, machine: 0x2000, unitAddress: 0x70000, length: 1);
        unit.WriteIo2(0x01, FromUnit);
        RunToTheEnd(unit, port);

        Assert.Equal(0x31, port.Ram[0x1000]);
        Assert.Equal(0x32, port.Ram[0x2000]);
    }

    // The video chip comes first. While it has the bus, a transfer
    // waits where it is.
    [Fact]
    public void TransferWaitsWhileTheVideoChipHasTheBus()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();
        byte[] block = [0x11, 0x22, 0x33, 0x44];
        block.CopyTo(port.Ram, 0x1000);
        Point(unit, machine: 0x1000, unitAddress: 0, length: 4);
        unit.WriteIo2(0x01, ToUnit);
        unit.Tick(port);

        port.BusAvailable = false;
        Run(unit, port, 3);
        port.BusTaken = true;
        Run(unit, port, 40);

        Assert.False(unit.DmaLine);
        Assert.Equal([0x11, 0x00, 0x00, 0xFF], unit.Memory[..4].ToArray());

        port.BusAvailable = true;
        port.BusTaken = false;
        Assert.Equal(3, RunToTheEnd(unit, port));
        Assert.Equal(block, unit.Memory[..4].ToArray());
    }

    [Fact]
    public void TransferDoesNotBeginWhileTheVideoChipHasTheBus()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort { BusAvailable = false };
        unit.Tick(port);
        Point(unit, machine: 0x1000, unitAddress: 0, length: 2);
        unit.WriteIo2(0x01, FromUnit);

        Run(unit, port, 10);

        Assert.False(unit.DmaLine);
        Assert.Empty(port.Written);

        port.BusAvailable = true;
        Assert.Equal(2, RunToTheEnd(unit, port));
        Assert.Equal([0x1000, 0x1001], port.Written);
    }

    // The chip gives three cycles of notice before it takes the bus,
    // and the bus still works through them. A copy out of the unit
    // makes use of the first, so it loses one cycle fewer than a copy
    // into it does.
    [Fact]
    public void CopyOutOfTheUnitUsesTheFirstCycleOfTheVideoChipsNotice()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();
        Point(unit, machine: 0x1000, unitAddress: 0, length: 5);
        unit.WriteIo2(0x01, FromUnit);
        unit.Tick(port);

        port.BusAvailable = false;
        Run(unit, port, 3);

        Assert.Equal([0x1000, 0x1001], port.Written);

        port.BusAvailable = true;
        Assert.Equal(3, RunToTheEnd(unit, port));
    }

    // Except for the last byte of a block, which waits.
    [Fact]
    public void LastByteOutOfTheUnitWaitsForTheBusAllTheSame()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();
        Point(unit, machine: 0x1000, unitAddress: 0, length: 2);
        unit.WriteIo2(0x01, FromUnit);
        unit.Tick(port);

        port.BusAvailable = false;
        Run(unit, port, 3);

        Assert.Equal([0x1000], port.Written);

        port.BusAvailable = true;
        Assert.Equal(1, RunToTheEnd(unit, port));
        Assert.Equal([0x1000, 0x1001], port.Written);
    }

    // And the first, when the notice begins on the very cycle the
    // transfer would have: it's written, but the transfer doesn't count
    // as begun, so it's written again once the bus is back.
    [Fact]
    public void FirstByteOutOfTheUnitIsWrittenTwiceWhenTheNoticeBeginsWithIt()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();
        unit.Tick(port);
        Point(unit, machine: 0x1000, unitAddress: 0, length: 2);
        unit.WriteIo2(0x01, FromUnit);

        port.BusAvailable = false;
        Run(unit, port, 3);

        Assert.Equal([0x1000], port.Written);

        port.BusAvailable = true;
        Assert.Equal(2, RunToTheEnd(unit, port));
        Assert.Equal([0x1000, 0x1000, 0x1001], port.Written);
    }

    // A swap keeps taking its two steps in turn through the notice, but
    // nothing is written: each time the reading step comes round it
    // reads the machine's byte afresh. Whichever step it had got to
    // when the bus really went is where it picks up.
    [Fact]
    public void SwapKeepsReadingThroughTheNoticeAndWritesNothing()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();
        port.Ram[0x1000] = 0x01;
        port.Ram[0x1001] = 0x02;
        unit.Memory[0] = 0xA1;
        unit.Memory[1] = 0xA2;
        Point(unit, machine: 0x1000, unitAddress: 0, length: 3);
        unit.WriteIo2(0x01, Swap);
        Run(unit, port, 2);

        port.BusAvailable = false;
        Run(unit, port, 2);

        Assert.Equal([0x1000], port.Written);
        Assert.Equal(0xA2, unit.Memory[1]);

        port.Ram[0x1001] = 0x99;
        Run(unit, port, 1);
        port.BusTaken = true;
        Run(unit, port, 40);
        port.BusAvailable = true;
        port.BusTaken = false;
        Run(unit, port, 1);

        Assert.Equal([0x1000, 0x1001], port.Written);
        Assert.Equal(0x99, unit.Memory[1]);
        Assert.Equal(0xA2, port.Ram[0x1001]);
    }

    // The last byte of a block is the one a swap does write during the
    // notice.
    [Fact]
    public void SwapWritesTheLastByteOfABlockDuringTheNotice()
    {
        var unit = new RamExpansionUnit(512);
        var port = new FakeExpansionPort();
        port.Ram[0x1000] = 0x01;
        unit.Memory[0] = 0xA1;
        Point(unit, machine: 0x1000, unitAddress: 0, length: 1);
        unit.WriteIo2(0x01, Swap);
        unit.Tick(port);

        port.BusAvailable = false;
        unit.Tick(port);

        Assert.Equal(0xA1, port.Ram[0x1000]);
        Assert.Equal(0x01, unit.Memory[0]);
    }

    private static void Point(RamExpansionUnit unit, ushort machine, int unitAddress, ushort length)
    {
        unit.WriteIo2(0x02, (byte)machine);
        unit.WriteIo2(0x03, (byte)(machine >> 8));
        unit.WriteIo2(0x04, (byte)unitAddress);
        unit.WriteIo2(0x05, (byte)(unitAddress >> 8));
        unit.WriteIo2(0x06, (byte)(unitAddress >> 16));
        unit.WriteIo2(0x07, (byte)length);
        unit.WriteIo2(0x08, (byte)(length >> 8));
    }

    private static void Run(RamExpansionUnit unit, FakeExpansionPort port, int cycles)
    {
        for (var cycle = 0; cycle < cycles; cycle++)
        {
            unit.Tick(port);
        }
    }

    // Runs until the unit lets go of the bus and says how many cycles
    // it held it for.
    private static int RunToTheEnd(RamExpansionUnit unit, FakeExpansionPort port)
    {
        var held = 0;
        for (var cycle = 0; cycle < 200_000; cycle++)
        {
            unit.Tick(port);
            if (unit.DmaLine)
            {
                return held;
            }

            held++;
        }

        throw new InvalidOperationException("The unit never let go of the bus.");
    }

    private static int Machine(RamExpansionUnit unit) =>
        unit.ReadIo2(0x02)!.Value | (unit.ReadIo2(0x03)!.Value << 8);

    private static int UnitAddress(RamExpansionUnit unit) =>
        unit.ReadIo2(0x04)!.Value | (unit.ReadIo2(0x05)!.Value << 8) | ((unit.ReadIo2(0x06)!.Value & 0x07) << 16);

    private static int Length(RamExpansionUnit unit) =>
        unit.ReadIo2(0x07)!.Value | (unit.ReadIo2(0x08)!.Value << 8);
}
