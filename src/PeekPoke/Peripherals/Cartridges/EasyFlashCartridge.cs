using PeekPoke.Media;

namespace PeekPoke.Peripherals.Cartridges;

// EasyFlash: a megabyte of flash memory as two chips of 64 banks each,
// one behind each of the cartridge's two areas, with a bank register at
// $DE00, a control register at $DE02, and 256 bytes of RAM at $DF00.
// This is from the EasyFlash programmer's guide.
//
// The control register's low three bits choose what the machine sees:
//
//   bit 0  GAME: 1 pulls the line low, but only while bit 2 is set
//   bit 1  EXROM: 1 pulls the line low
//   bit 2  MODE: 0 leaves GAME to the jumper on the board
//
// The jumper sits in its boot position here, which holds GAME low. So
// the register's value after a reset, zero, is the Ultimax arrangement,
// and the machine starts from the reset vector at the top of the second
// chip's first bank. Bit 7 is the light on the board.
//
// The flash chips can't be written to yet. The image's contents are
// what they hold.
internal sealed class EasyFlashCartridge : Cartridge
{
    private const int BankSize = 0x2000;
    private const int BankCount = 64;

    private const byte GameBit = 0x01;
    private const byte ExromBit = 0x02;
    private const byte ModeBit = 0x04;

    private readonly byte[]?[] _low = new byte[]?[BankCount];
    private readonly byte[]?[] _high = new byte[]?[BankCount];
    private readonly byte[] _ram = new byte[0x100];

    private int _bank;
    private byte _control;

    public EasyFlashCartridge(CrtFile image)
    {
        foreach (var chip in image.Chips)
        {
            if (chip.Data.Length == 0)
            {
                continue;
            }

            // The second chip's banks are stored under either of the two
            // addresses the machine can show them at.
            var chips = chip.LoadAddress switch
            {
                0x8000 => _low,
                0xA000 or 0xE000 => _high,
                _ => null,
            };

            if (chips is null || chip.Bank >= BankCount || chip.Data.Length > BankSize)
            {
                throw new ArgumentException(
                    $"An EasyFlash has {BankCount} banks of 8K at $8000 and as many at $A000. The image has {chip.Data.Length:N0} bytes for bank {chip.Bank} at ${chip.LoadAddress:X4}.",
                    nameof(image));
            }

            chips[chip.Bank] = chip.Data.ToArray();
        }
    }

    public override bool GameLine => (_control & ModeBit) != 0 && (_control & GameBit) == 0;

    public override bool ExromLine => (_control & ExromBit) == 0;

    public override byte ReadRomLow(int offset) => Read(_low, offset);

    public override byte ReadRomHigh(int offset) => Read(_high, offset);

    public override void WriteIo1(byte offset, byte value)
    {
        // Only one address line reaches the registers, so the pair
        // repeats through the page.
        if ((offset & 0x02) == 0)
        {
            _bank = value & 0x3F;
        }
        else
        {
            _control = value;
        }
    }

    public override byte? ReadIo2(byte offset) => _ram[offset];

    public override void WriteIo2(byte offset, byte value) => _ram[offset] = value;

    // The RAM keeps what it holds through a reset. Programs use it to
    // leave word for whatever starts next.
    public override void Reset()
    {
        _bank = 0;
        _control = 0;
    }

    // A bank the image left out is flash that was never written, which
    // reads as all ones.
    private byte Read(byte[]?[] chips, int offset) =>
        chips[_bank] is { } rom ? rom[offset % rom.Length] : (byte)0xFF;
}
