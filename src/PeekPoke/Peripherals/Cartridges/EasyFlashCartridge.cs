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
// The chips are flash memory, so a program can erase and rewrite them,
// which is how games keep high scores and saved positions in the
// cartridge. The machine only passes writes on to a cartridge in the
// Ultimax arrangement, so that's where programs do it from, and there
// the second chip is at $E000.
internal sealed class EasyFlashCartridge : Cartridge
{
    private const int BankSize = 0x2000;
    private const int BankCount = 64;

    private const int HardwareType = 32;
    private const int FlashKind = 2;

    private const byte GameBit = 0x01;
    private const byte ExromBit = 0x02;
    private const byte ModeBit = 0x04;

    private readonly FlashChip _low = new();
    private readonly FlashChip _high = new();
    private readonly byte[] _ram = new byte[0x100];

    private readonly string _name;

    private int _bank;
    private byte _control;

    public EasyFlashCartridge(CrtFile image)
    {
        _name = image.Name;

        foreach (var chip in image.Chips)
        {
            if (chip.Data.Length == 0)
            {
                continue;
            }

            // The second chip's banks are stored under either of the two
            // addresses the machine can show them at.
            var flash = chip.LoadAddress switch
            {
                0x8000 => _low,
                0xA000 or 0xE000 => _high,
                _ => null,
            };

            if (flash is null || chip.Bank >= BankCount || chip.Data.Length > BankSize)
            {
                throw new ArgumentException(
                    $"An EasyFlash has {BankCount} banks of 8K at $8000 and as many at $A000. The image has {chip.Data.Length:N0} bytes for bank {chip.Bank} at ${chip.LoadAddress:X4}.",
                    nameof(image));
            }

            flash.Fill(chip.Bank * BankSize, chip.Data);
        }
    }

    public override bool Changed
    {
        get => _low.Changed || _high.Changed;
        set => _low.Changed = _high.Changed = value;
    }

    public override bool GameLine => (_control & ModeBit) != 0 && (_control & GameBit) == 0;

    public override bool ExromLine => (_control & ExromBit) == 0;

    public override byte ReadRomLow(int offset) => _low.Read(Address(offset));

    public override byte ReadRomHigh(int offset) => _high.Read(Address(offset));

    public override void WriteRomLow(int offset, byte value) => _low.Write(Address(offset), value);

    public override void WriteRomHigh(int offset, byte value) => _high.Write(Address(offset), value);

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

    // The image of an EasyFlash has the two chips' banks turn about,
    // with each bank marked as flash memory and the second chip's given
    // the $A000 address. A bank that's all ones is flash nobody has
    // written, and is left out, which is what keeps these files from
    // all being a megabyte.
    public override CrtFile ToCrt()
    {
        var chips = new List<CrtChip>();
        for (var bank = 0; bank < BankCount; bank++)
        {
            foreach (var (flash, loadAddress) in new[] { (_low, (ushort)0x8000), (_high, (ushort)0xA000) })
            {
                var contents = flash.Contents(bank * BankSize, BankSize);
                if (contents.ContainsAnyExcept((byte)0xFF))
                {
                    chips.Add(new CrtChip(bank, loadAddress, contents, FlashKind));
                }
            }
        }

        // An image has to have a chip in it, even for a cartridge
        // that's been wiped clean.
        if (chips.Count == 0)
        {
            chips.Add(new CrtChip(0, 0x8000, _low.Contents(0, BankSize), FlashKind));
        }

        return new CrtFile(_name, HardwareType, exromLine: true, gameLine: false, chips);
    }

    // The RAM keeps what it holds through a reset. Programs use it to
    // leave word for whatever starts next. The flash chips keep what
    // they hold too, but a command left half given is dropped, since a
    // chip stuck waiting for the rest of one wouldn't read back the
    // program that starts the machine. Whether the board's reset line
    // really reaches the chips I don't know.
    public override void Reset()
    {
        _bank = 0;
        _control = 0;
        _low.Reset();
        _high.Reset();
    }

    // Where in a chip an address in the bank that's showing is.
    private int Address(int offset) => (_bank * BankSize) + (offset & (BankSize - 1));
}
