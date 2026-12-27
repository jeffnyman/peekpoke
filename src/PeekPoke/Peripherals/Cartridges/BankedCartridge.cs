using PeekPoke.Media;

namespace PeekPoke.Peripherals.Cartridges;

// The common part of the cartridges that hold more ROM than fits and
// show it 8K at a time: the banks, and which one is showing.
internal abstract class BankedCartridge : Cartridge
{
    protected const int BankSize = 0x2000;

    private readonly byte[]?[] _banks;

    protected BankedCartridge(CrtFile image, int bankCount)
    {
        _banks = new byte[]?[bankCount];

        foreach (var chip in image.Chips)
        {
            if (chip.Data.Length == 0)
            {
                continue;
            }

            if (chip.Bank >= bankCount || chip.Data.Length > BankSize)
            {
                throw new ArgumentException(
                    $"This kind of cartridge has up to {bankCount} banks of 8K. The image has {chip.Data.Length:N0} bytes for bank {chip.Bank}.",
                    nameof(image));
            }

            _banks[chip.Bank] = chip.Data.ToArray();
        }
    }

    // Which bank is showing.
    protected int Bank { get; set; }

    public override byte ReadRomLow(int offset) => ReadBank(Bank, offset);

    public override byte ReadRomHigh(int offset) => 0xFF;

    public override void Reset() => Bank = 0;

    protected byte ReadBank(int bank, int offset) =>
        _banks[bank % _banks.Length] is { } rom ? rom[offset % rom.Length] : (byte)0xFF;
}
