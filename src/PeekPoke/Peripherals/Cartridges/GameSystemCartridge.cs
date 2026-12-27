using PeekPoke.Media;

namespace PeekPoke.Peripherals.Cartridges;

// The design from the C64 Game System's bundled cartridge, also used
// by System 3: 64 banks of 8K at $8000. There's no register. Touching
// an address in the $DE00 page, reading or writing, chooses the bank
// with that address's number.
internal sealed class GameSystemCartridge : BankedCartridge
{
    public GameSystemCartridge(CrtFile image)
        : base(image, 64)
    {
    }

    public override bool GameLine => true;

    public override bool ExromLine => false;

    public override byte? ReadIo1(byte offset)
    {
        Bank = offset & 0x3F;
        return null;
    }

    public override void WriteIo1(byte offset, byte value) => Bank = offset & 0x3F;
}
