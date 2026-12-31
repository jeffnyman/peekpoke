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
    private const int NameLength = 0x20;

    /// <summary>Creates a cartridge image from its parts.</summary>
    /// <param name="name">The cartridge's name: up to 32 plain ASCII characters.</param>
    /// <param name="hardwareType">The number of the cartridge's design.</param>
    /// <param name="exromLine">How the cartridge leaves the EXROM line at the start: <see langword="true"/> for high.</param>
    /// <param name="gameLine">How the cartridge leaves the GAME line at the start: <see langword="true"/> for high.</param>
    /// <param name="chips">The chips, in the order the file should have them. There has to be at least one.</param>
    /// <exception cref="ArgumentException">
    /// The name is too long or isn't plain ASCII, the design number
    /// doesn't fit in the file's two bytes, or there are no chips.
    /// </exception>
    public CrtFile(string name, int hardwareType, bool exromLine, bool gameLine, IEnumerable<CrtChip> chips)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(chips);

        if (name.Length > NameLength || name.Any(letter => letter is < ' ' or > '~'))
        {
            throw new ArgumentException(
                $"A cartridge image's name is up to {NameLength} plain ASCII characters.",
                nameof(name));
        }

        if (hardwareType is < 0 or > ushort.MaxValue)
        {
            throw new ArgumentException(
                $"A cartridge design's number is from 0 to {ushort.MaxValue}.",
                nameof(hardwareType));
        }

        Name = name;
        HardwareType = hardwareType;
        ExromLine = exromLine;
        GameLine = gameLine;
        Chips = [.. chips];

        if (Chips.Count == 0)
        {
            throw new ArgumentException("A cartridge image needs at least one chip in it.", nameof(chips));
        }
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
        // Whatever is in the name field that isn't a plain character
        // is read as a question mark, so the name can always be shown
        // and written back.
        var name = new string([.. Encoding.ASCII.GetString(bytes[0x20..0x40]).TrimEnd('\0', ' ').Select(letter => letter is < ' ' or > '~' ? '?' : letter)]);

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
            var kind = BinaryPrimitives.ReadUInt16BigEndian(chip[0x08..]);
            var bank = BinaryPrimitives.ReadUInt16BigEndian(chip[0x0A..]);
            var loadAddress = BinaryPrimitives.ReadUInt16BigEndian(chip[0x0C..]);
            var size = BinaryPrimitives.ReadUInt16BigEndian(chip[0x0E..]);

            if (size > chip.Length - ChipHeader)
            {
                throw new ArgumentException(
                    $"The chip at offset {position} of this cartridge image is cut short: it should have {size} bytes and the file ends after {chip.Length - ChipHeader}.",
                    nameof(bytes));
            }

            chips.Add(new CrtChip(bank, loadAddress, chip.Slice(ChipHeader, size), kind));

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

    /// <summary>Writes the image out as the bytes of a <c>.crt</c> file.</summary>
    /// <returns>The whole file.</returns>
    /// <exception cref="InvalidOperationException">
    /// A chip has a bank number or a size that doesn't fit in the two
    /// bytes the format gives each.
    /// </exception>
    /// <remarks>
    /// The file says it's version 1.0 of the format, with the usual
    /// 64-byte header. Reading it back with <see cref="Parse"/> gives
    /// the same name, design, lines and chips.
    /// </remarks>
    public byte[] ToBytes()
    {
        var bytes = new byte[UsualHeader + Chips.Sum(chip => ChipHeader + chip.Data.Length)];

        Encoding.ASCII.GetBytes(Signature).CopyTo(bytes, 0);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(0x10), UsualHeader);
        bytes[0x14] = 0x01;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(0x16), (ushort)HardwareType);
        bytes[0x18] = (byte)(ExromLine ? 1 : 0);
        bytes[0x19] = (byte)(GameLine ? 1 : 0);
        Encoding.ASCII.GetBytes(Name).CopyTo(bytes, 0x20);

        var position = UsualHeader;
        foreach (var chip in Chips)
        {
            if (chip.Bank is < 0 or > ushort.MaxValue || chip.Data.Length > ushort.MaxValue || chip.Kind is < 0 or > ushort.MaxValue)
            {
                throw new InvalidOperationException(
                    $"The chip for bank {chip.Bank} has {chip.Data.Length:N0} bytes, and a cartridge image has no way to write that down.");
            }

            var packet = bytes.AsSpan(position, ChipHeader + chip.Data.Length);
            Encoding.ASCII.GetBytes("CHIP").CopyTo(packet);
            BinaryPrimitives.WriteUInt32BigEndian(packet[0x04..], (uint)packet.Length);
            BinaryPrimitives.WriteUInt16BigEndian(packet[0x08..], (ushort)chip.Kind);
            BinaryPrimitives.WriteUInt16BigEndian(packet[0x0A..], (ushort)chip.Bank);
            BinaryPrimitives.WriteUInt16BigEndian(packet[0x0C..], chip.LoadAddress);
            BinaryPrimitives.WriteUInt16BigEndian(packet[0x0E..], (ushort)chip.Data.Length);
            chip.Data.CopyTo(packet[ChipHeader..]);
            position += packet.Length;
        }

        return bytes;
    }
}
