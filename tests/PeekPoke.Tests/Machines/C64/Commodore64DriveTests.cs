using PeekPoke.Machines.C64;
using PeekPoke.Peripherals;
using PeekPoke.Tests.Peripherals;

namespace PeekPoke.Tests.Machines.C64;

/// <summary>
/// Checks how a disk drive is wired to the machine, with stand-in ROMs on
/// both sides.
/// </summary>
public sealed class Commodore64DriveTests
{
    private const ushort SerialPort = 0xDD00;
    private const ushort SerialDirection = 0xDD02;

    [Fact]
    public void AMachineHasNoDriveUntilItIsGivenOne()
    {
        Assert.Null(new Commodore64(TestRoms.Create()).Drive);
    }

    [Theory]
    [InlineData(0x08, 0x80)]
    [InlineData(0x10, 0x04)]
    [InlineData(0x20, 0x01)]
    public void WhatTheMachinePullsLowTheDriveSees(byte pulled, byte seen)
    {
        var (c64, drive) = Connected();
        c64.Tick();
        Assert.Equal(0x00, drive.Via1.Read(0x1800) & seen);

        c64.Memory.Write(SerialPort, pulled);
        c64.Tick();

        Assert.Equal(seen, drive.Via1.Read(0x1800) & seen);
    }

    [Theory]
    [InlineData(0x08, 0x40)]
    [InlineData(0x02, 0x80)]
    public void WhatTheDrivePullsLowTheMachineSees(byte pulled, byte line)
    {
        var (c64, drive) = Connected();
        c64.Tick();
        Assert.Equal(line, c64.Memory.Read(SerialPort) & line);

        drive.Via1.Write(0x1800, pulled);
        c64.Run(2);

        Assert.Equal(0x00, c64.Memory.Read(SerialPort) & line);
    }

    // The two tests below work the timing out for themselves, in
    // millionths of a machine cycle. The machine's cycles end on the
    // whole millions. The drive's clock is faster, a flat megahertz to
    // the machine's 985,248 Hz, so its cycles end every 985,248. A change
    // made at one end takes 450,000 to show at the other, and each side
    // only looks at the end of a cycle of its own.
    private const long MachineCycle = 1_000_000;
    private const long DriveCycle = 985_248;
    private const long Crossing = 450_000;

    [Fact]
    public void AChangeTheMachineMakesReachesTheDriveALittleUnderHalfACycleLater()
    {
        for (var written = 2; written < 160; written++)
        {
            var (c64, drive) = Connected();
            c64.Run(written);
            c64.Memory.Write(SerialPort, 0x10);

            // The first of the drive's cycles to end late enough, and
            // the machine cycle that one ends in.
            var hears = ((written * MachineCycle) + Crossing + DriveCycle - 1) / DriveCycle;
            var during = ((hears * DriveCycle) + MachineCycle - 1) / MachineCycle;

            c64.Run(during - written - 1);
            Assert.True((drive.Via1.Read(0x1800) & 0x04) == 0, $"Written after cycle {written}, the drive saw it too soon.");
            c64.Tick();
            Assert.True((drive.Via1.Read(0x1800) & 0x04) != 0, $"Written after cycle {written}, the drive saw it too late.");
        }
    }

    [Fact]
    public void AChangeTheDriveMakesReachesTheMachineALittleUnderHalfACycleLater()
    {
        for (var written = 2; written < 160; written++)
        {
            var (c64, drive) = Connected();
            c64.Run(written);
            drive.Via1.Write(0x1800, 0x08);

            // The change counts from the end of the drive's next cycle,
            // and the machine sees it at the end of the first of its own
            // cycles after it has crossed.
            var made = ((written * MachineCycle) / DriveCycle) + 1;
            var seen = ((made * DriveCycle) + Crossing + MachineCycle - 1) / MachineCycle;

            c64.Run(seen - written - 1);
            Assert.True((c64.Memory.Read(SerialPort) & 0x40) != 0, $"Written after cycle {written}, the machine saw it too soon.");
            c64.Tick();
            Assert.True((c64.Memory.Read(SerialPort) & 0x40) == 0, $"Written after cycle {written}, the machine saw it too late.");
        }
    }

    [Fact]
    public void AttentionBringsDataLowBeforeTheDrivesProgramHasDoneAnything()
    {
        var (c64, _) = Connected();

        // There and back again takes a cycle or two.
        c64.Memory.Write(SerialPort, 0x08);
        c64.Run(3);

        Assert.Equal(0x00, c64.Memory.Read(SerialPort) & 0x80);
    }

    [Fact]
    public void WithNoDriveTheMachineReadsBackOnlyItsOwnDoing()
    {
        var c64 = new Commodore64(TestRoms.Create());
        c64.Memory.Write(SerialDirection, 0x3F);

        c64.Memory.Write(SerialPort, 0x08);
        c64.Tick();
        Assert.Equal(0xC0, c64.Memory.Read(SerialPort) & 0xC0);

        c64.Memory.Write(SerialPort, 0x10);
        c64.Tick();
        Assert.Equal(0x80, c64.Memory.Read(SerialPort) & 0xC0);
    }

    [Fact]
    public void TheDrivesClockRunsAMillionCyclesToTheMachines985248()
    {
        var (c64, drive) = Connected();

        // Start the drive's second timer from $FFFF and let it count the
        // drive's cycles. A sixteenth of a second is 61,578 cycles for
        // the machine and 62,500 for the drive. The timer holds its
        // starting value for one cycle before it counts.
        drive.Via1.Write(0x1808, 0xFF);
        drive.Via1.Write(0x1809, 0xFF);
        c64.Run(61_578);

        var counted = 0xFFFF - (drive.Via1.Read(0x1808) | (drive.Via1.Read(0x1809) << 8));
        Assert.Equal(62_500 - 1, counted);
    }

    [Fact]
    public void ResettingTheMachineResetsTheDriveToo()
    {
        var (c64, drive) = Connected();

        c64.Reset();

        Assert.Equal(0x00, drive.Via1.Read(0x1802));
    }

    // A machine and a drive with their bus pins set up the way their real
    // programs set them, and nothing pulled.
    private static (Commodore64 Machine, Drive1541 Drive) Connected()
    {
        var drive = new Drive1541(DriveRom.Idle());
        drive.Via1.Write(0x1802, 0x1A);
        drive.Via1.Write(0x1800, 0x00);

        var c64 = new Commodore64(TestRoms.Create()) { Drive = drive };
        c64.Memory.Write(SerialDirection, 0x3F);
        c64.Memory.Write(SerialPort, 0x00);
        return (c64, drive);
    }
}
