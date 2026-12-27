using PeekPoke.Media;

namespace PeekPoke.Peripherals.Cartridges;

// Dinamic's design: 16 banks of 8K at $8000, with the bank chosen by
// reading from an address in the $DE00 page. The address's number is
// the bank's.
internal sealed class DinamicCartridge : BankedCartridge
{
    public DinamicCartridge(CrtFile image)
        : base(image, 16)
    {
    }

    public override bool GameLine => true;

    public override bool ExromLine => false;

    public override byte? ReadIo1(byte offset)
    {
        Bank = offset & 0x0F;
        return null;
    }
}
