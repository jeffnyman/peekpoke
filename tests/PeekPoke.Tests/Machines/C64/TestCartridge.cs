using PeekPoke.Peripherals;

namespace PeekPoke.Tests.Machines.C64;

/// <summary>
/// A cartridge for tests that care about where its ROM shows up: both
/// areas are filled with one recognizable byte each, the two lines can
/// be set at will, and it remembers what was done to its I/O pages. It
/// can also pull the port's DMA and IRQ lines, and hand a test the
/// machine's side of the port every cycle.
/// </summary>
internal sealed class TestCartridge : Cartridge
{
    public const byte RomLowFill = 0x81;
    public const byte RomHighFill = 0xA1;

    private bool _gameLine = true;
    private bool _exromLine = true;

    public override bool GameLine => _gameLine;

    public override bool ExromLine => _exromLine;

    public byte? Io1Answer { get; set; }

    public byte? Io2Answer { get; set; }

    public List<string> Touched { get; } = [];

    public List<string> Seen { get; } = [];

    public bool PullsDma { get; set; }

    public bool PullsIrq { get; set; }

    public Action<IExpansionPort>? EachCycle { get; set; }

    public int Resets { get; private set; }

    public TestCartridge WithLines(bool exromLine, bool gameLine)
    {
        _exromLine = exromLine;
        _gameLine = gameLine;
        return this;
    }

    // The second area holds the offset's high byte in its second half,
    // so a test can tell which part of it something is looking at.
    public override byte ReadRomLow(int offset) => RomLowFill;

    public override byte ReadRomHigh(int offset) => offset >= 0x1000 ? (byte)(offset >> 8) : RomHighFill;

    public override void WriteRomLow(int offset, byte value) => Touched.Add($"write low:{offset:X4}={value:X2}");

    public override void WriteRomHigh(int offset, byte value) => Touched.Add($"write high:{offset:X4}={value:X2}");

    public override byte? ReadIo1(byte offset)
    {
        Touched.Add($"read 1:{offset:X2}");
        return Io1Answer;
    }

    public override void WriteIo1(byte offset, byte value) => Touched.Add($"write 1:{offset:X2}={value:X2}");

    public override byte? ReadIo2(byte offset)
    {
        Touched.Add($"read 2:{offset:X2}");
        return Io2Answer;
    }

    public override void WriteIo2(byte offset, byte value) => Touched.Add($"write 2:{offset:X2}={value:X2}");

    public override bool DmaLine => !PullsDma;

    public override bool IrqLine => !PullsIrq;

    public override void Tick(IExpansionPort port) => EachCycle?.Invoke(port);

    public override void SeeWrite(ushort address, byte value) => Seen.Add($"{address:X4}={value:X2}");

    public override void Reset() => Resets++;
}
