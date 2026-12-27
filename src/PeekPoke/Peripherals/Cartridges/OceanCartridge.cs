using PeekPoke.Media;

namespace PeekPoke.Peripherals.Cartridges;

// Ocean's design, used for their big cartridge games: up to 64 banks of
// 8K, chosen by writing the bank's number to $DE00. Only the low six
// bits count. The chosen bank shows in both of the cartridge's areas at
// once, and the games read it from whichever suits them. The one game
// that fills all 64 banks leaves the second area to the machine.
internal sealed class OceanCartridge : BankedCartridge
{
    public OceanCartridge(CrtFile image)
        : base(image, 64)
    {
        GameLine = image.GameLine;
    }

    public override bool GameLine { get; }

    public override bool ExromLine => false;

    public override byte ReadRomHigh(int offset) => ReadBank(Bank, offset);

    public override void WriteIo1(byte offset, byte value) => Bank = value & 0x3F;
}
