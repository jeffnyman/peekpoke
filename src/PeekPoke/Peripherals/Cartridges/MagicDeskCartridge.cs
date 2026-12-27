using PeekPoke.Media;

namespace PeekPoke.Peripherals.Cartridges;

// The Magic Desk design, also used by Domark and HES: banks of 8K at
// $8000, chosen by writing the bank's number to $DE00. Writing with the
// top bit set switches the cartridge off altogether and gives the
// machine its RAM back, until the next reset or the next write without
// it.
internal sealed class MagicDeskCartridge : BankedCartridge
{
    private bool _off;

    public MagicDeskCartridge(CrtFile image)
        : base(image, 128)
    {
    }

    public override bool GameLine => true;

    public override bool ExromLine => _off;

    public override void WriteIo1(byte offset, byte value)
    {
        Bank = value & 0x7F;
        _off = (value & 0x80) != 0;
    }

    public override void Reset()
    {
        base.Reset();
        _off = false;
    }
}
