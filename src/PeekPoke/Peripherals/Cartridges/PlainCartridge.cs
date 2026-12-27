using PeekPoke.Media;

namespace PeekPoke.Peripherals.Cartridges;

// A cartridge that is ROM and nothing else: one or two chips wired
// straight to the port, with the GAME and EXROM lines tied to whatever
// the amount of ROM calls for. Most early cartridges are this.
internal sealed class PlainCartridge : Cartridge
{
    private const int AreaSize = 0x2000;

    private readonly byte[]? _low;
    private readonly byte[]? _high;

    public PlainCartridge(byte[]? low, byte[]? high, bool gameLine, bool exromLine)
    {
        _low = low;
        _high = high;
        GameLine = gameLine;
        ExromLine = exromLine;
    }

    public override bool GameLine { get; }

    public override bool ExromLine { get; }

    public static PlainCartridge From(CrtFile image)
    {
        byte[]? low = null;
        byte[]? high = null;

        foreach (var chip in image.Chips)
        {
            var data = chip.Data;
            if (data.Length == 0)
            {
                continue;
            }

            if (chip.LoadAddress == 0x8000 && data.Length <= AreaSize)
            {
                low = data.ToArray();
            }
            else if (chip.LoadAddress == 0x8000 && data.Length == 2 * AreaSize)
            {
                // Some images hold a 16K cartridge as one piece.
                low = data[..AreaSize].ToArray();
                high = data[AreaSize..].ToArray();
            }
            else if (chip.LoadAddress >= 0xA000 && data.Length <= AreaSize)
            {
                high = data.ToArray();
            }
            else
            {
                throw new ArgumentException(
                    $"A plain cartridge has up to 8K of ROM at $8000 and up to 8K at $A000 or $E000. This one has {data.Length:N0} bytes at ${chip.LoadAddress:X4}.",
                    nameof(image));
            }
        }

        return new PlainCartridge(low, high, image.GameLine, image.ExromLine);
    }

    public override byte ReadRomLow(int offset) => Read(_low, offset);

    public override byte ReadRomHigh(int offset) => Read(_high, offset);

    // A chip smaller than the area it sits in repeats to fill it, because
    // its top address lines aren't connected to anything. That puts a 4K
    // chip's contents at the top of the area, where the CPU's vectors
    // are, as well as at the bottom.
    private static byte Read(byte[]? rom, int offset) =>
        rom is null ? (byte)0xFF : rom[offset % rom.Length];
}
