using System.Buffers.Binary;
using System.Text;

namespace PeekPoke.Media;

/// <summary>
/// A cartridge image in the <c>.crt</c> format: the contents of a
/// cartridge's ROM chips, along with a note of what kind of cartridge
/// they came out of.
/// </summary>
/// <remarks>
/// <para>
/// A cartridge isn't only ROM. Most of the bigger ones carry a little
/// logic of their own to switch between more ROM than the machine has
/// room for, and no two makers did that the same way. So the format
/// gives each known design a number, and it's up to whatever reads the
/// file to know what that design does. This class only reads the file.
/// <see cref="PeekPoke.Peripherals.Cartridge.FromCrt"/> turns it into
/// something that can be plugged in.
/// </para>
/// <para>
/// The format came from the CCS64 emulator and was extended by the VICE
/// project, whose manual documents it. Numbers in it are stored high
/// byte first, which is the opposite of everything else on a C64.
/// </para>
/// </remarks>
public sealed class CrtFile
{
    private const string Signature = "C64 CARTRIDGE   ";
    private const int UsualHeader = 0x40;
    private const int ChipHeader = 0x10;

    private CrtFile(string name, int hardwareType, bool exromLine, bool gameLine, IReadOnlyList<CrtChip> chips)
    {
        Name = name;
        HardwareType = hardwareType;
        ExromLine = exromLine;
        GameLine = gameLine;
        Chips = chips;
    }

    /// <summary>The cartridge's name as the file gives it. Often empty.</summary>
    public string Name { get; }

    /// <summary>
    /// The number of the cartridge's design. Zero is a plain cartridge
    /// with no logic of its own.
    /// </summary>
    public int HardwareType { get; }

    /// <summary>
    /// How the cartridge leaves the expansion port's EXROM line when the
    /// machine starts: <see langword="true"/> for high, which is the
    /// line at rest, and <see langword="false"/> for pulled low.
    /// </summary>
    /// <remarks>
    /// The format's documentation warns that plenty of files have this
    /// and <see cref="GameLine"/> wrong for anything but a plain
    /// cartridge, since the other designs each have a starting state of
    /// their own that doesn't depend on the file.
    /// </remarks>
    public bool ExromLine { get; }

    /// <summary>
    /// How the cartridge leaves the expansion port's GAME line when the
    /// machine starts: <see langword="true"/> for high, which is the
    /// line at rest, and <see langword="false"/> for pulled low.
    /// </summary>
    public bool GameLine { get; }

    /// <summary>The chips, in the order the file has them.</summary>
    public IReadOnlyList<CrtChip> Chips { get; }

    /// <summary>Reads a cartridge image from the raw bytes of a <c>.crt</c> file.</summary>
    /// <param name="bytes">The whole file.</param>
    /// <returns>The cartridge image.</returns>
    /// <exception cref="ArgumentException">
    /// The bytes aren't a C64 cartridge image, or the image is cut short
    /// or has no chips in it.
    /// </exception>
    public static CrtFile Parse(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < UsualHeader || Encoding.ASCII.GetString(bytes[..Signature.Length]) != Signature)
        {
            throw new ArgumentException(
                "A C64 cartridge image starts with the words \"C64 CARTRIDGE\", and this doesn't.",
                nameof(bytes));
        }

        // The header says how long it is. A few files in circulation say
        // 32 when they mean 64, so anything shorter than the usual length
        // is taken to be the usual length.
        var headerLength = BinaryPrimitives.ReadUInt32BigEndian(bytes[0x10..]);
        if (headerLength > bytes.Length)
        {
            throw new ArgumentException(
                "This cartridge image says its header is longer than the whole file.",
                nameof(bytes));
        }

        var position = (int)Math.Max(headerLength, UsualHeader);

        var hardwareType = BinaryPrimitives.ReadUInt16BigEndian(bytes[0x16..]);
        var exromLine = bytes[0x18] != 0;
        var gameLine = bytes[0x19] != 0;
        var name = Encoding.ASCII.GetString(bytes[0x20..0x40]).TrimEnd('\0', ' ');

        var chips = new List<CrtChip>();
        while (position < bytes.Length)
        {
            var chip = bytes[position..];
            if (chip.Length < ChipHeader || Encoding.ASCII.GetString(chip[..4]) != "CHIP")
            {
                throw new ArgumentException(
                    $"This cartridge image has something other than a chip at offset {position}.",
                    nameof(bytes));
            }

            var packetLength = BinaryPrimitives.ReadUInt32BigEndian(chip[0x04..]);
            var bank = BinaryPrimitives.ReadUInt16BigEndian(chip[0x0A..]);
            var loadAddress = BinaryPrimitives.ReadUInt16BigEndian(chip[0x0C..]);
            var size = BinaryPrimitives.ReadUInt16BigEndian(chip[0x0E..]);

            if (size > chip.Length - ChipHeader)
            {
                throw new ArgumentException(
                    $"The chip at offset {position} of this cartridge image is cut short: it should have {size} bytes and the file ends after {chip.Length - ChipHeader}.",
                    nameof(bytes));
            }

            chips.Add(new CrtChip(bank, loadAddress, chip.Slice(ChipHeader, size)));

            // The packet's own length is the thing to step by, but a file
            // that gets it wrong shouldn't send this around in circles.
            position += (int)Math.Max(packetLength, (uint)(ChipHeader + size));
        }

        if (chips.Count == 0)
        {
            throw new ArgumentException("This cartridge image has no chips in it.", nameof(bytes));
        }

        return new CrtFile(name, hardwareType, exromLine, gameLine, chips);
    }
}
