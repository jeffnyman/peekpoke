using PeekPoke.Machines.C64;
using PeekPoke.Media;
using PeekPoke.Tests.Media;

namespace PeekPoke.Tests.Machines.C64;

/// <summary>
/// Checks how the cassette deck is wired to the machine, with stand-in
/// ROMs, by poking the port and the chip directly.
/// </summary>
public sealed class Commodore64DatasetteTests
{
    private const ushort PortDirection = 0x0000;
    private const ushort Port = 0x0001;
    private const ushort Cia1Interrupts = 0xDC0D;

    [Fact]
    public void PressingPlayShowsOnTheSenseLine()
    {
        var c64 = new Commodore64(TestRoms.Create());
        c64.Tick();
        Assert.Equal(0x10, c64.Memory.Read(Port) & 0x10);

        c64.Datasette.Play();
        c64.Tick();
        Assert.Equal(0x00, c64.Memory.Read(Port) & 0x10);

        c64.Datasette.Stop();
        c64.Tick();
        Assert.Equal(0x10, c64.Memory.Read(Port) & 0x10);
    }

    [Fact]
    public void TheMotorLineRunsTheDecksMotor()
    {
        var c64 = new Commodore64(TestRoms.Create());
        c64.Tick();
        Assert.False(c64.Datasette.MotorOn);

        c64.Memory.Write(PortDirection, 0x2F);
        c64.Memory.Write(Port, 0x07);
        c64.Tick();
        Assert.True(c64.Datasette.MotorOn);

        c64.Memory.Write(Port, 0x27);
        c64.Tick();
        Assert.False(c64.Datasette.MotorOn);
    }

    [Fact]
    public void EachPulseOnTheTapeSetsTheFirstCiasFlagInterrupt()
    {
        var c64 = new Commodore64(TestRoms.Create());
        c64.Datasette.Tape = TapFile.Parse(new TapBuilder().Pulse(400).Pulse(400).Build());
        c64.Datasette.Play();
        c64.Memory.Write(PortDirection, 0x2F);
        c64.Memory.Write(Port, 0x07);
        c64.Memory.Read(Cia1Interrupts);

        c64.Run(399);
        Assert.Equal(0x00, c64.Memory.Read(Cia1Interrupts) & 0x10);

        c64.Run(1);
        Assert.Equal(0x10, c64.Memory.Read(Cia1Interrupts) & 0x10);

        c64.Run(399);
        Assert.Equal(0x00, c64.Memory.Read(Cia1Interrupts) & 0x10);

        c64.Run(1);
        Assert.Equal(0x10, c64.Memory.Read(Cia1Interrupts) & 0x10);
        Assert.True(c64.Datasette.AtEnd);
    }

    [Fact]
    public void NoPulsesArriveWhileTheMotorIsOff()
    {
        var c64 = new Commodore64(TestRoms.Create());
        c64.Datasette.Tape = TapFile.Parse(new TapBuilder().Pulse(400).Build());
        c64.Datasette.Play();
        c64.Memory.Read(Cia1Interrupts);

        c64.Run(2000);

        Assert.Equal(0x00, c64.Memory.Read(Cia1Interrupts) & 0x10);
        Assert.Equal(0, c64.Datasette.Position);
    }

    [Fact]
    public void ResettingTheMachineLeavesTheDeckAsItWas()
    {
        var c64 = new Commodore64(TestRoms.Create());
        c64.Datasette.Tape = TapFile.Parse(new TapBuilder().Pulse(400).Pulse(400).Build());
        c64.Datasette.Play();
        c64.Memory.Write(PortDirection, 0x2F);
        c64.Memory.Write(Port, 0x07);
        c64.Run(500);

        c64.Reset();
        c64.Tick();

        Assert.True(c64.Datasette.PlayPressed);
        Assert.Equal(1, c64.Datasette.Position);
        Assert.False(c64.Datasette.MotorOn);
    }

    [Fact]
    public void WhatThePortDoesToTheWriteLineIsRecorded()
    {
        var c64 = new Commodore64(TestRoms.Create());
        c64.Datasette.Tape = TapFile.Blank();
        c64.Memory.Write(PortDirection, 0x2F);
        c64.Memory.Write(Port, 0x07);
        c64.Datasette.Record();
        c64.Run(10);

        for (var pulse = 0; pulse < 3; pulse++)
        {
            c64.Memory.Write(Port, 0x0F);
            c64.Run(200);
            c64.Memory.Write(Port, 0x07);
            c64.Run(184);
        }

        c64.Memory.Write(Port, 0x0F);
        c64.Run(1);
        c64.Datasette.Stop();

        Assert.Equal([11, 384, 384, 384], c64.Datasette.Tape!.Pulses.ToArray());
    }

    [Fact]
    public void RecordShowsOnTheSenseLineLikeAnyOtherButton()
    {
        var c64 = new Commodore64(TestRoms.Create());
        c64.Datasette.Tape = TapFile.Blank();

        c64.Datasette.Record();
        c64.Tick();

        Assert.Equal(0x00, c64.Memory.Read(Port) & 0x10);
    }
}
