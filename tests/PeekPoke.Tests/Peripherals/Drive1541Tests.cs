using PeekPoke.Media;
using PeekPoke.Peripherals;
using PeekPoke.Roms;
using PeekPoke.Tests.Media;

namespace PeekPoke.Tests.Peripherals;

/// <summary>
/// Checks the wiring of the drive using small hand-assembled programs in
/// place of its DOS, or by poking its chips directly, so none of this
/// needs the real ROM.
/// </summary>
public sealed class Drive1541Tests
{
    // The second VIA's registers, as the drive's program sees them.
    private const ushort MechanicsPort = 0x1C00;
    private const ushort HeadData = 0x1C01;
    private const ushort MechanicsDirection = 0x1C02;
    private const ushort HeadDirection = 0x1C03;
    private const ushort MechanicsControl = 0x1C0C;
    private const ushort MechanicsFlags = 0x1C0D;

    // The first VIA's.
    private const ushort BusPort = 0x1800;
    private const ushort BusDirection = 0x1802;
    private const ushort BusControl = 0x180C;
    private const ushort BusInterruptEnable = 0x180E;

    private const byte MotorOn = 0x04;
    private const byte Light = 0x08;

    // CA2 and CB2 both held high: tell me about every byte, and read.
    private const byte ReadEveryByte = 0xEE;

    // CB2 low instead: write.
    private const byte WriteEveryByte = 0xCE;

    [Theory]
    [InlineData(0)]
    [InlineData(8192)]
    [InlineData(16383)]
    [InlineData(32768)]
    public void RejectsARomOfTheWrongSize(int size)
    {
        Assert.Throws<ArgumentException>(() => new Drive1541(new byte[size]));
    }

    [Fact]
    public void LoadsItsRomFromAProvider()
    {
        var drive = Drive1541.Load(new OneRom(DriveRom.WithProgram(
            0xA9, 0x5A,          // LDA #$5A
            0x85, 0x10,          // STA $10
            0x4C, 0x04, 0xC0))); // JMP *

        drive.Run(20);

        Assert.Equal(0x5A, drive.Ram[0x10]);
    }

    [Fact]
    public void RamAndRomAndBothChipsShowUpAgainHigherInMemory()
    {
        var drive = new Drive1541(DriveRom.WithProgram(
            0xA9, 0x11,          // LDA #$11
            0x8D, 0x10, 0x20,    // STA $2010   (RAM again)
            0xAD, 0x00, 0x80,    // LDA $8000   (ROM again: the $A9 this starts with)
            0x85, 0x11,          // STA $11
            0xA9, 0x33,          // LDA #$33
            0x8D, 0x02, 0x38,    // STA $3802   (first VIA again)
            0xA9, 0x44,          // LDA #$44
            0x8D, 0x02, 0x7C,    // STA $7C02   (second VIA again)
            0x4C, 0x14, 0xC0));  // JMP *

        drive.Run(40);

        Assert.Equal(0x11, drive.Ram[0x10]);
        Assert.Equal(0xA9, drive.Ram[0x11]);
        Assert.Equal(0x33, drive.Via1.Read(BusDirection));
        Assert.Equal(0x44, drive.Via2.Read(MechanicsDirection));
    }

    [Fact]
    public void WritingToRomDoesNothing()
    {
        var drive = new Drive1541(DriveRom.WithProgram(
            0xA9, 0x00,          // LDA #$00
            0x8D, 0x00, 0xC0,    // STA $C000
            0xAD, 0x00, 0xC0,    // LDA $C000
            0x85, 0x10,          // STA $10
            0x4C, 0x0A, 0xC0));  // JMP *

        drive.Run(30);

        Assert.Equal(0xA9, drive.Ram[0x10]);
    }

    [Fact]
    public void ADriveThatHasLetGoOfTheBusLeavesTheLinesAlone()
    {
        var drive = OnTheBus();

        Assert.Equal((false, false), drive.UpdateBus(attentionLow: false, clockLow: false, dataLow: false));
        Assert.Equal((true, false), drive.UpdateBus(attentionLow: false, clockLow: true, dataLow: false));
        Assert.Equal((false, true), drive.UpdateBus(attentionLow: false, clockLow: false, dataLow: true));
    }

    [Theory]
    [InlineData(0x08, true, false)]
    [InlineData(0x02, false, true)]
    [InlineData(0x0A, true, true)]
    public void TheDrivePullsClockAndDataLowFromItsPort(byte port, bool clockLow, bool dataLow)
    {
        var drive = OnTheBus();

        drive.Via1.Write(BusPort, port);

        Assert.Equal((clockLow, dataLow), drive.UpdateBus(attentionLow: false, clockLow: false, dataLow: false));
    }

    [Fact]
    public void DataGoesLowByItselfUntilTheDriveAnswersAttention()
    {
        var drive = OnTheBus();

        // Attention arrives and the drive's program hasn't noticed yet.
        Assert.True(drive.UpdateBus(attentionLow: true, clockLow: false, dataLow: false).DataLow);

        // The program answers, which lets go of data again.
        drive.Via1.Write(BusPort, 0x10);
        Assert.False(drive.UpdateBus(attentionLow: true, clockLow: false, dataLow: false).DataLow);

        // Attention goes away and now the answer is the odd one out.
        Assert.True(drive.UpdateBus(attentionLow: false, clockLow: false, dataLow: false).DataLow);
    }

    [Fact]
    public void TheDriveReadsTheBusLinesTurnedUpsideDown()
    {
        var drive = OnTheBus();

        drive.UpdateBus(attentionLow: false, clockLow: false, dataLow: false);
        Assert.Equal(0x00, drive.Via1.Read(BusPort) & 0x85);

        drive.UpdateBus(attentionLow: false, clockLow: true, dataLow: false);
        Assert.Equal(0x04, drive.Via1.Read(BusPort) & 0x85);

        drive.UpdateBus(attentionLow: false, clockLow: false, dataLow: true);
        Assert.Equal(0x01, drive.Via1.Read(BusPort) & 0x85);

        // Attention brings data down with it, since nothing has answered.
        drive.UpdateBus(attentionLow: true, clockLow: false, dataLow: false);
        Assert.Equal(0x81, drive.Via1.Read(BusPort) & 0x85);
    }

    [Theory]
    [InlineData(8, 0x00)]
    [InlineData(9, 0x20)]
    [InlineData(10, 0x40)]
    [InlineData(11, 0x60)]
    public void TheDeviceNumberShowsOnTheJumperPins(int device, byte jumpers)
    {
        var drive = OnTheBus();
        drive.DeviceNumber = device;

        drive.UpdateBus(attentionLow: false, clockLow: false, dataLow: false);

        Assert.Equal(jumpers, drive.Via1.Read(BusPort) & 0x60);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(12)]
    public void TheDeviceNumberHasToBeOneTheJumpersCanMake(int device)
    {
        var drive = new Drive1541(DriveRom.Idle());

        Assert.Throws<ArgumentOutOfRangeException>(() => drive.DeviceNumber = device);
    }

    [Fact]
    public void AttentionCanInterruptTheDrivesProgram()
    {
        var drive = new Drive1541(DriveRom.WithProgram(
            0xA9, 0x01,          // LDA #$01
            0x8D, 0x0C, 0x18,    // STA $180C   (watch CA1 for a rising edge)
            0xA9, 0x82,          // LDA #$82
            0x8D, 0x0E, 0x18,    // STA $180E   (and interrupt on it)
            0x58,                // CLI
            0x4C, 0x0B, 0xC0));  // JMP *
        drive.Run(40);
        Assert.Equal(0, drive.Ram[0x20]);

        drive.UpdateBus(attentionLow: true, clockLow: false, dataLow: false);
        drive.Run(30);

        // The handler counts and returns without answering the chip, so
        // it's straight back in. What matters is that it got there.
        Assert.NotEqual(0, drive.Ram[0x20]);
        Assert.Equal(0x01, drive.Via1.Read(BusControl));
        Assert.Equal(0x82, drive.Via1.Read(BusInterruptEnable));
    }

    [Fact]
    public void TheHeadStartsOverTheDirectoryTrack()
    {
        Assert.Equal(34, new Drive1541(DriveRom.Idle()).HalfTrack);
    }

    [Fact]
    public void TheStepperMovesTheHeadAHalfTrackAtATime()
    {
        var drive = new Drive1541(DriveRom.Idle());
        drive.Via2.Write(MechanicsDirection, 0x6F);

        // Half track 34 is position 2 of the stepper's four.
        Step(drive, 3);
        Assert.Equal(35, drive.HalfTrack);
        Step(drive, 0);
        Assert.Equal(36, drive.HalfTrack);
        Step(drive, 1);
        Assert.Equal(37, drive.HalfTrack);

        Step(drive, 0);
        Assert.Equal(36, drive.HalfTrack);
        Step(drive, 3);
        Assert.Equal(35, drive.HalfTrack);
    }

    [Fact]
    public void AskingForTheOppositePositionMovesNothing()
    {
        var drive = new Drive1541(DriveRom.Idle());
        drive.Via2.Write(MechanicsDirection, 0x6F);

        Step(drive, 0);

        Assert.Equal(34, drive.HalfTrack);
    }

    [Fact]
    public void TheStepperDoesNothingUntilItsPinsAreSetUp()
    {
        var drive = new Drive1541(DriveRom.Idle());

        drive.Run(10);

        Assert.Equal(34, drive.HalfTrack);
        Assert.False(drive.MotorOn);
        Assert.False(drive.LedOn);
    }

    [Fact]
    public void TheHeadStopsAtEitherEndOfItsTravel()
    {
        var drive = new Drive1541(DriveRom.Idle());
        drive.Via2.Write(MechanicsDirection, 0x6F);

        for (var step = 0; step < 100; step++)
        {
            Step(drive, (drive.HalfTrack - 1) & 3);
        }

        Assert.Equal(0, drive.HalfTrack);

        // The stepper has turned past where the head could follow.
        // Bring it back to where the head is before going the other way.
        for (var step = 0; step < 200; step++)
        {
            Step(drive, (drive.HalfTrack + 1) & 3);
        }

        Assert.Equal(83, drive.HalfTrack);
    }

    [Fact]
    public void TheMotorAndTheLightFollowTheirPins()
    {
        var drive = new Drive1541(DriveRom.Idle());
        drive.Via2.Write(MechanicsDirection, 0x6F);

        drive.Via2.Write(MechanicsPort, MotorOn | 0x02);
        Assert.True(drive.MotorOn);
        Assert.False(drive.LedOn);

        drive.Via2.Write(MechanicsPort, Light | 0x02);
        Assert.False(drive.MotorOn);
        Assert.True(drive.LedOn);
    }

    [Fact]
    public void TheBytesAfterASyncMarkComeOffTheDiskInOrder()
    {
        var disk = TestDisk();
        var drive = Spinning(disk, speed: 2);

        // The head starts at the top of track 18 and reads what follows
        // the first sync mark to come by.
        WaitForSync(drive);
        var bytes = ReadBytes(drive, 19);

        var track = disk.Track(34);
        Assert.Equal(track.Slice(AfterSync(track, 0), 19).ToArray(), bytes);
    }

    [Theory]
    [InlineData(3, 26)]
    [InlineData(2, 28)]
    [InlineData(1, 30)]
    [InlineData(0, 32)]
    public void ABytesWorthOfDiskGoesByInTheTimeTheSpeedSettingSays(int speed, int cyclesPerByte)
    {
        var drive = Spinning(TestDisk(), speed);
        WaitForSync(drive);
        ReadBytes(drive, 1);

        // Eight bytes rather than one, since a byte isn't a whole number
        // of cycles at every speed and the odd ones come and go.
        var cycles = 0;
        for (var bytes = 0; bytes < 8 && cycles < 1000;)
        {
            drive.Tick();
            cycles++;
            if (TakeByteReady(drive))
            {
                bytes++;
            }
        }

        Assert.Equal(cyclesPerByte * 8, cycles);
    }

    [Fact]
    public void MovingTheHeadKeepsItAtTheSameAngleAroundTheDisk()
    {
        var disk = TestDisk();
        var drive = Spinning(disk, speed: 2);

        // Half a turn of the disk, then out from track 18 to track 17,
        // which is longer. The next sync mark to come by is the first one
        // past half way around track 17. Counted in bits and not in
        // angle, the head would be 275 bytes short of that and meet an
        // earlier one.
        drive.Run(100_000);
        Step(drive, 1);
        Step(drive, 0);
        Assert.Equal(32, drive.HalfTrack);
        WaitForSync(drive);

        var track = disk.Track(32);
        var byAngle = AfterSync(track, track.Length / 2);
        Assert.NotEqual(byAngle, AfterSync(track, disk.Track(34).Length / 2));
        Assert.Equal(track.Slice(byAngle, 10).ToArray(), ReadBytes(drive, 10));
    }

    [Fact]
    public void TheDiskKeepsTurningWhileTheHeadIsOverAHalfTrackWithNothingOnIt()
    {
        var disk = TestDisk();
        var moved = Spinning(disk, speed: 2);
        var stayed = Spinning(disk, speed: 2);

        // One head goes and sits between tracks for about three sectors'
        // worth of turning and then comes back. The other never leaves.
        // They should come back to the same place on the track.
        Step(moved, 3);
        Assert.Equal(35, moved.HalfTrack);
        moved.Run(30_000);
        Step(moved, 2);
        Assert.Equal(34, moved.HalfTrack);
        stayed.Run(30_002);

        WaitForSync(moved);
        WaitForSync(stayed);
        Assert.Equal(ReadBytes(stayed, 10), ReadBytes(moved, 10));
    }

    [Fact]
    public void AByteSetsTheOverflowFlagOneCycleAfterItArrives()
    {
        var drive = Spinning(TestDisk(), speed: 2);
        WaitForSync(drive);
        drive.Via2.Read(HeadData);

        // The chip latches a byte the moment it's whole, which raises its
        // CA1 flag. The CPU's flag follows on the next cycle.
        var seen = 0;
        for (var cycle = 0; cycle < 2000 && seen < 20; cycle++)
        {
            drive.Tick();
            if ((drive.Via2.Read(MechanicsFlags) & 0x02) == 0)
            {
                continue;
            }

            Assert.Equal(0x00, drive.Cpu.P & 0x40);
            drive.Tick();
            Assert.Equal(0x40, drive.Cpu.P & 0x40);

            drive.Via2.Read(HeadData);
            drive.Cpu.P &= 0xBF;
            seen++;
        }

        Assert.Equal(20, seen);
    }

    [Fact]
    public void TheSyncPinIsLowOnlyWhileASyncMarkGoesBy()
    {
        var drive = Spinning(TestDisk(), speed: 2);
        for (var cycle = 0; cycle < 20_000 && (drive.Via2.Read(MechanicsPort) & 0x80) != 0; cycle++)
        {
            drive.Tick();
        }

        // Five bytes of sync at 28 cycles each, and the 1 the gap in
        // front of them ends on, less the ten bits it takes to recognize
        // a mark. The next one is 24 bytes after the start of this one
        // at the soonest.
        var low = 0;
        for (var cycle = 0; cycle < 28 * 20; cycle++)
        {
            drive.Tick();
            low += (drive.Via2.Read(MechanicsPort) & 0x80) == 0 ? 1 : 0;
        }

        Assert.InRange(low, 105, 113);
    }

    [Fact]
    public void NoByteIsAnnouncedWhileASyncMarkGoesBy()
    {
        var drive = Spinning(TestDisk(), speed: 2);

        for (var cycle = 0; cycle < 28 * 24; cycle++)
        {
            drive.Tick();
            var announced = TakeByteReady(drive);
            Assert.False(announced && (drive.Via2.Read(MechanicsPort) & 0x80) == 0);
        }
    }

    [Fact]
    public void TheDiskStandsStillWithTheMotorOff()
    {
        var drive = Spinning(TestDisk(), speed: 2);
        drive.Via2.Write(MechanicsPort, 0x42);

        drive.Run(5000);

        Assert.False(TakeByteReady(drive));
    }

    [Fact]
    public void BytesGoUnannouncedWhenTheProgramHasNotAskedForThem()
    {
        var drive = Spinning(TestDisk(), speed: 2);
        drive.Via2.Write(MechanicsControl, 0xEC);

        drive.Run(5000);

        Assert.False(TakeByteReady(drive));
    }

    [Fact]
    public void SyncMarksAreNotSeenWhileTheHeadIsSetToWrite()
    {
        var drive = Spinning(TestDisk(), speed: 2);
        drive.Via2.Write(MechanicsControl, 0xCE);

        for (var cycle = 0; cycle < 10_000; cycle++)
        {
            drive.Tick();
            Assert.Equal(0x80, drive.Via2.Read(MechanicsPort) & 0x80);
        }
    }

    [Fact]
    public void AnEmptyDriveNeverSeesASyncMark()
    {
        var drive = Spinning(null, speed: 2);

        for (var cycle = 0; cycle < 250_000; cycle++)
        {
            drive.Tick();
            Assert.Equal(0x80, drive.Via2.Read(MechanicsPort) & 0x80);
        }
    }

    [Fact]
    public void ATrackWithNothingOnItNeverShowsASyncMark()
    {
        var drive = Spinning(TestDisk(), speed: 2);
        Step(drive, 3);

        for (var cycle = 0; cycle < 250_000; cycle++)
        {
            drive.Tick();
            Assert.Equal(0x80, drive.Via2.Read(MechanicsPort) & 0x80);
        }
    }

    [Fact]
    public void TheWriteProtectSensorSeesLightWithNoDiskAndNoneWithOne()
    {
        var drive = Spinning(null, speed: 2);
        drive.Run(400_000);
        Assert.Equal(0x10, drive.Via2.Read(MechanicsPort) & 0x10);

        drive.Disk = TestDisk();
        drive.Run(400_000);
        Assert.Equal(0x00, drive.Via2.Read(MechanicsPort) & 0x10);
    }

    [Fact]
    public void TheWriteProtectSensorSeesLightThroughTheNotchOfADiskThatCanBeWritten()
    {
        var disk = TestDisk();
        disk.WriteProtected = false;
        var drive = Spinning(disk, speed: 2);
        drive.Run(400_000);

        Assert.Equal(0x10, drive.Via2.Read(MechanicsPort) & 0x10);

        disk.WriteProtected = true;
        drive.Tick();
        Assert.Equal(0x00, drive.Via2.Read(MechanicsPort) & 0x10);
    }

    [Fact]
    public void BytesPutOnThePortGoOntoTheDiskWhileTheHeadIsSetToWrite()
    {
        var disk = TestDisk();
        disk.WriteProtected = false;
        var before = disk.Track(34).ToArray();
        var drive = Spinning(disk, speed: 2);
        WaitForSync(drive);
        ReadBytes(drive, 3);

        byte[] sent = [0xA5, 0x3C, 0x96, 0x0F, 0xE1, 0x77];
        WriteBytes(drive, sent);

        // The track is as long as it was, holds the bytes in order, and
        // is otherwise what it was, give or take the byte that was going
        // by on either side when the head changed over.
        var after = disk.Track(34).ToArray();
        Assert.True(disk.Changed);
        Assert.Equal(before.Length, after.Length);
        var at = after.AsSpan().IndexOf(sent);
        Assert.True(at > 0, "The bytes aren't on the track.");
        Assert.Equal(before[..(at - 1)], after[..(at - 1)]);
        Assert.Equal(before[(at + sent.Length + 1)..], after[(at + sent.Length + 1)..]);
        Assert.NotEqual(before[at..(at + sent.Length)], after[at..(at + sent.Length)]);
    }

    [Fact]
    public void WritingStartsWithTheRestOfTheByteThatWasLastRead()
    {
        var disk = TestDisk();
        disk.WriteProtected = false;
        var before = disk.Track(34).ToArray();
        var drive = Spinning(disk, speed: 2);
        WaitForSync(drive);
        var last = ReadBytes(drive, 3)[^1];
        var at = AfterSync(before, 0) + 3;

        // Partway into the next byte, switch over with zeros waiting on
        // the port, and let two bytes' worth of disk go by.
        drive.Run(14);
        drive.Via2.Write(HeadDirection, 0xFF);
        drive.Via2.Write(HeadData, 0x00);
        drive.Via2.Write(MechanicsControl, WriteEveryByte);
        drive.Run(56);
        drive.Via2.Write(MechanicsControl, ReadEveryByte);

        // The byte that was going by keeps its first few bits, and the
        // rest of it is the same bits of the byte before. Then zeros.
        var after = disk.Track(34).ToArray();
        var kept = Enumerable.Range(2, 5).Select(bits => (byte)(0xFF << (8 - bits)));
        Assert.Contains(after[at], kept.Select(mask => (byte)((before[at] & mask) | (last & ~mask))));
        Assert.DoesNotContain(after[at], kept.Select(mask => (byte)(before[at] & mask)));
        Assert.Equal(0x00, after[at + 1]);
    }

    [Fact]
    public void WhatWasWrittenReadsBackOnTheNextTurn()
    {
        var disk = GcrDisk.Blank();
        var drive = Spinning(disk, speed: 2);

        // A sync mark, then four bytes, onto a track with nothing on it.
        WriteBytes(drive, [0xFF, 0xFF, 0xFF, 0x52, 0x54, 0xB5, 0x29]);

        WaitForSync(drive);
        Assert.Equal([0x52, 0x54, 0xB5, 0x29], ReadBytes(drive, 4));
    }

    [Theory]
    [InlineData(0, 6250)]
    [InlineData(1, 6666)]
    [InlineData(2, 7142)]
    [InlineData(3, 7692)]
    public void WritingWhereNothingWasMakesATrackAsLongAsTheSpeedAllows(int speed, int length)
    {
        var disk = GcrDisk.Blank();
        var drive = Spinning(disk, speed);

        WriteBytes(drive, [0x55]);

        Assert.Equal(length, disk.Track(34).Length);
        Assert.Equal(speed, disk.SpeedZone(34));
        Assert.Equal(0, disk.Track(32).Length);
        Assert.Equal(0, disk.Track(36).Length);
    }

    [Fact]
    public void ANewTrackIsWrittenFromTheAngleTheHeadIsAlreadyAt()
    {
        var disk = TestDisk();
        disk.WriteProtected = false;
        var drive = Spinning(disk, speed: 2);

        // A quarter of a turn over track 18, then in half a track to
        // where there's nothing, and write at the fastest speed, which
        // makes a longer track than the one the head just left.
        drive.Run(50_000);
        Step(drive, 3);
        Assert.Equal(35, drive.HalfTrack);
        drive.Via2.Write(MechanicsPort, MotorOn | (3 << 5) | 0x03);
        WriteBytes(drive, [0xFF, 0xFF, 0xFF]);

        var track = disk.Track(35).ToArray();
        Assert.Equal(7692, track.Length);
        Assert.InRange(Array.FindIndex(track, value => value != 0), 7692 / 4, (7692 / 4) + 4);
    }

    [Fact]
    public void AWholeTurnOfWritingFillsTheTrackAndComesBackToWhereItStarted()
    {
        var disk = GcrDisk.Blank();
        var drive = Spinning(disk, speed: 2);

        WriteBytes(drive, [.. Enumerable.Repeat((byte)0x5A, 7142 + 20)]);

        // Some turn of the bits lines up with the pattern, and the byte
        // that was going by at either changeover is the only odd one.
        var bits = string.Concat(disk.Track(34).ToArray().Select(value => Convert.ToString(value, 2).PadLeft(8, '0')));
        var whole = string.Concat(Enumerable.Repeat("01011010", 7142));
        var best = Enumerable.Range(0, 8)
            .Min(turn => bits.Zip(whole[turn..] + whole[..turn]).Count(pair => pair.First != pair.Second));
        Assert.InRange(best, 0, 16);
    }

    [Fact]
    public void AWriteProtectedDiskTakesNothingFromTheHead()
    {
        var disk = TestDisk();
        var before = disk.Track(34).ToArray();
        var drive = Spinning(disk, speed: 2);
        WaitForSync(drive);

        WriteBytes(drive, [0xA5, 0x3C, 0x96, 0x0F, 0xE1, 0x77]);

        Assert.False(disk.Changed);
        Assert.Equal(before, disk.Track(34).ToArray());
    }

    [Fact]
    public void NothingIsWrittenWhileTheMotorIsOff()
    {
        var disk = TestDisk();
        disk.WriteProtected = false;
        var drive = Spinning(disk, speed: 2);
        drive.Via2.Write(MechanicsPort, 0x42);
        drive.Via2.Write(HeadDirection, 0xFF);
        drive.Via2.Write(HeadData, 0xA5);
        drive.Via2.Write(MechanicsControl, WriteEveryByte);

        drive.Run(10_000);

        Assert.False(disk.Changed);
    }

    [Fact]
    public void SwappingDisksLetsLightThroughForAMoment()
    {
        var drive = Spinning(TestDisk(), speed: 2);
        drive.Run(400_000);
        Assert.Equal(0x00, drive.Via2.Read(MechanicsPort) & 0x10);

        drive.Disk = TestDisk();
        drive.Run(1000);
        Assert.Equal(0x10, drive.Via2.Read(MechanicsPort) & 0x10);

        drive.Run(400_000);
        Assert.Equal(0x00, drive.Via2.Read(MechanicsPort) & 0x10);
    }

    [Fact]
    public void ADrivesOwnProgramCanWaitForSyncAndReadBytesTheWayTheRealOneDoes()
    {
        var disk = TestDisk();
        var drive = new Drive1541(DriveRom.WithProgram(
            0xA9, 0x6F,          // C000 LDA #$6F
            0x8D, 0x02, 0x1C,    // C002 STA $1C02   (set the pins up)
            0xA9, 0xEE,          // C005 LDA #$EE
            0x8D, 0x0C, 0x1C,    // C007 STA $1C0C   (read, and announce bytes)
            0xA9, 0x46,          // C00A LDA #$46
            0x8D, 0x00, 0x1C,    // C00C STA $1C00   (motor on, speed 2)
            0x2C, 0x00, 0x1C,    // C00F BIT $1C00
            0x30, 0xFB,          // C012 BMI $C00F   (wait for a sync mark)
            0xB8,                // C014 CLV
            0xA2, 0x00,          // C015 LDX #$00
            0x50, 0xFE,          // C017 BVC *       (wait for a byte)
            0xB8,                // C019 CLV
            0xAD, 0x01, 0x1C,    // C01A LDA $1C01
            0x9D, 0x00, 0x03,    // C01D STA $0300,X
            0xE8,                // C020 INX
            0xE0, 0x13,          // C021 CPX #19
            0xD0, 0xF2,          // C023 BNE $C017
            0x4C, 0x25, 0xC0))   // C025 JMP *
        {
            Disk = disk,
        };

        // Long enough for the disk-change moment to pass and the first
        // sync mark to come around.
        drive.Run(600_000);

        Assert.InRange(drive.Cpu.PC, 0xC025, 0xC027);
        var mark = FirstSyncEnd(drive, disk);
        Assert.Equal(disk.Track(34).Slice(mark, 19).ToArray(), drive.Ram.Slice(0x300, 19).ToArray());
    }

    [Fact]
    public void ResetRestartsTheProgramAndTheChipsButLeavesTheHeadAndTheRam()
    {
        var drive = new Drive1541(DriveRom.WithProgram(
            0xE6, 0x10,          // INC $10
            0x4C, 0x02, 0xC0));  // JMP *
        drive.Run(20);
        drive.Via2.Write(MechanicsDirection, 0x6F);
        Step(drive, 3);
        drive.Via1.Write(BusDirection, 0x1A);

        drive.Reset();
        drive.Run(20);

        Assert.Equal(2, drive.Ram[0x10]);
        Assert.Equal(35, drive.HalfTrack);
        Assert.Equal(0x00, drive.Via1.Read(BusDirection));
        Assert.Equal(0x00, drive.Via2.Read(MechanicsDirection));
    }

    private static GcrDisk TestDisk() => GcrDisk.FromD64(D64Image.Parse(new D64Builder().Named("TEST", "TD").Build()));

    // A drive whose bus pins are set up the way the real program sets
    // them, with nothing pulled.
    private static Drive1541 OnTheBus()
    {
        var drive = new Drive1541(DriveRom.Idle());
        drive.Via1.Write(BusDirection, 0x1A);
        drive.Via1.Write(BusPort, 0x00);
        return drive;
    }

    // A drive with the motor running, reading, and announcing bytes, with
    // the disk-change moment already over.
    private static Drive1541 Spinning(GcrDisk? disk, int speed)
    {
        var drive = new Drive1541(DriveRom.Idle()) { Disk = disk };
        drive.Via2.Write(MechanicsDirection, 0x6F);
        drive.Via2.Write(MechanicsControl, ReadEveryByte);
        drive.Via2.Write(MechanicsPort, 0x02);
        drive.Run(400_000);
        drive.Via2.Write(MechanicsPort, (byte)(MotorOn | (speed << 5) | 0x02));
        TakeByteReady(drive);
        return drive;
    }

    private static void Step(Drive1541 drive, int position)
    {
        var port = drive.Via2.PortBOutput & 0x6C;
        drive.Via2.Write(MechanicsPort, (byte)(port | position));
        drive.Tick();
    }

    // Whether the drive has set the CPU's overflow flag since last asked.
    private static bool TakeByteReady(Drive1541 drive)
    {
        var ready = (drive.Cpu.P & 0x40) != 0;
        drive.Cpu.P &= 0xBF;
        return ready;
    }

    private static void WaitForSync(Drive1541 drive)
    {
        for (var cycle = 0; cycle < 250_000; cycle++)
        {
            drive.Tick();
            if ((drive.Via2.Read(MechanicsPort) & 0x80) == 0)
            {
                TakeByteReady(drive);
                return;
            }
        }

        Assert.Fail("No sync mark came by in a whole turn of the disk.");
    }

    // Writes the way the drive's own program does: turn the port around,
    // switch the head over, and hand it a byte each time it asks.
    private static void WriteBytes(Drive1541 drive, byte[] bytes)
    {
        drive.Via2.Write(HeadDirection, 0xFF);
        drive.Via2.Write(HeadData, bytes[0]);
        drive.Via2.Write(MechanicsControl, WriteEveryByte);
        var next = 1;
        for (var cycle = 0; cycle < 300_000 && next <= bytes.Length; cycle++)
        {
            drive.Tick();
            if (TakeByteReady(drive))
            {
                if (next < bytes.Length)
                {
                    drive.Via2.Write(HeadData, bytes[next]);
                }

                next++;
            }
        }

        // The last byte has only just started on its way out. Give it
        // time to finish before the head goes back to reading.
        for (var cycle = 0; cycle < 300_000 && !TakeByteReady(drive); cycle++)
        {
            drive.Tick();
        }

        drive.Via2.Write(MechanicsControl, ReadEveryByte);
        drive.Via2.Write(HeadDirection, 0x00);
    }

    private static byte[] ReadBytes(Drive1541 drive, int count)
    {
        var bytes = new List<byte>();
        for (var cycle = 0; cycle < 100_000 && bytes.Count < count; cycle++)
        {
            drive.Tick();
            if (TakeByteReady(drive))
            {
                bytes.Add(drive.Via2.Read(HeadData));
            }
        }

        return [.. bytes];
    }

    // The first byte after the first sync mark that starts at or after a
    // place on the track.
    private static int AfterSync(ReadOnlySpan<byte> track, int from)
    {
        for (var at = from; at < track.Length; at++)
        {
            if (track[at == 0 ? track.Length - 1 : at - 1] != 0xFF && track[at] == 0xFF)
            {
                return at + 5;
            }
        }

        Assert.Fail("No sync mark starts between there and the end of the track.");
        return 0;
    }

    // Where on track 18 the bytes the program stored begin: just after
    // whichever sync mark it caught.
    private static int FirstSyncEnd(Drive1541 drive, GcrDisk disk)
    {
        var track = disk.Track(34);
        var wanted = drive.Ram.Slice(0x300, 19);
        for (var at = 5; at < track.Length - 19; at++)
        {
            if (track[at - 1] == 0xFF && track[at] != 0xFF && track.Slice(at, 19).SequenceEqual(wanted))
            {
                return at;
            }
        }

        Assert.Fail("What the program read isn't what follows any sync mark on the track.");
        return 0;
    }

    private sealed class OneRom(byte[] rom) : IRomProvider
    {
        public byte[] Load(RomKind kind) =>
            kind == RomKind.Drive1541 ? rom : throw new RomNotFoundException("Only the drive ROM is here.");
    }
}
