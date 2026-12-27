using PeekPoke.Media;

namespace PeekPoke.Peripherals.Cartridges;

// Simons' BASIC: 16K of ROM in a machine whose own BASIC it extends and
// so can't simply replace. Its first half sits at $8000 the whole time.
// Its second half wants $A000, where BASIC is, so the cartridge takes
// that over only when asked: a write to $DE00 brings the second half
// in, and a read from $DE00 hands the space back to BASIC.
internal sealed class SimonsBasicCartridge : Cartridge
{
    private readonly PlainCartridge _rom;
    private bool _highShowing;

    private SimonsBasicCartridge(PlainCartridge rom) => _rom = rom;

    public override bool GameLine => !_highShowing;

    public override bool ExromLine => false;

    public static SimonsBasicCartridge From(CrtFile image) => new(PlainCartridge.From(image));

    public override byte ReadRomLow(int offset) => _rom.ReadRomLow(offset);

    public override byte ReadRomHigh(int offset) => _rom.ReadRomHigh(offset);

    public override byte? ReadIo1(byte offset)
    {
        if (offset == 0)
        {
            _highShowing = false;
        }

        return null;
    }

    public override void WriteIo1(byte offset, byte value)
    {
        if (offset == 0)
        {
            _highShowing = true;
        }
    }

    public override void Reset() => _highShowing = false;
}
