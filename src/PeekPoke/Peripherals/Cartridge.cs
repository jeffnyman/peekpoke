using PeekPoke.Media;
using PeekPoke.Peripherals.Cartridges;

namespace PeekPoke.Peripherals;

/// <summary>
/// Something plugged into the C64's expansion port that puts ROM into
/// the machine's memory: a game, a language, a utility.
/// </summary>
/// <remarks>
/// <para>
/// The port gives a cartridge three ways into the machine. Two lines,
/// GAME and EXROM, tell the machine to make room: pulling them low in
/// different combinations swaps parts of RAM and the built-in ROMs for
/// the cartridge's own. Two select signals, ROML and ROMH, then tell the
/// cartridge when the CPU wants a byte from one of the two 8K areas it
/// can fill. And two pages of the I/O area, at $DE00 and $DF00, are set
/// aside for whatever logic the cartridge has, which is usually a
/// register that chooses which part of a big ROM is showing.
/// </para>
/// <para>
/// This class is that view from the port. To plug a cartridge image in,
/// get one from <see cref="FromCrt"/> and hand it to
/// <see cref="PeekPoke.Machines.C64.Commodore64.Cartridge"/>. To build
/// hardware of your own, derive from this.
/// </para>
/// </remarks>
public abstract class Cartridge
{
    /// <summary>
    /// The state of the GAME line: <see langword="true"/> for high,
    /// which is where it rests, and <see langword="false"/> while the
    /// cartridge pulls it low.
    /// </summary>
    public abstract bool GameLine { get; }

    /// <summary>
    /// The state of the EXROM line: <see langword="true"/> for high,
    /// which is where it rests, and <see langword="false"/> while the
    /// cartridge pulls it low.
    /// </summary>
    public abstract bool ExromLine { get; }

    /// <summary>
    /// Reads from the first of the cartridge's two ROM areas, the one
    /// the machine shows at $8000-$9FFF.
    /// </summary>
    /// <param name="offset">How far into the area, from 0 to $1FFF.</param>
    /// <returns>The byte there.</returns>
    public abstract byte ReadRomLow(int offset);

    /// <summary>
    /// Reads from the second of the cartridge's two ROM areas, which the
    /// machine shows at $A000-$BFFF, or at $E000-$FFFF when only the
    /// GAME line is low.
    /// </summary>
    /// <param name="offset">How far into the area, from 0 to $1FFF.</param>
    /// <returns>The byte there.</returns>
    public abstract byte ReadRomHigh(int offset);

    /// <summary>
    /// Writes to the first of the cartridge's two ROM areas. Most
    /// cartridges hold plain ROM and take no notice.
    /// </summary>
    /// <param name="offset">How far into the area, from 0 to $1FFF.</param>
    /// <param name="value">The byte written.</param>
    /// <remarks>
    /// The machine only selects the cartridge for a write while the
    /// GAME line alone is low. With any other setting of the two lines
    /// a write to these addresses goes to the machine's own RAM and the
    /// cartridge never hears of it.
    /// </remarks>
    public virtual void WriteRomLow(int offset, byte value)
    {
    }

    /// <summary>
    /// Writes to the second of the cartridge's two ROM areas, at
    /// $E000-$FFFF. Most cartridges hold plain ROM and take no notice.
    /// </summary>
    /// <param name="offset">How far into the area, from 0 to $1FFF.</param>
    /// <param name="value">The byte written.</param>
    /// <remarks>
    /// As with <see cref="WriteRomLow"/>, this only happens while the
    /// GAME line alone is low.
    /// </remarks>
    public virtual void WriteRomHigh(int offset, byte value)
    {
    }

    /// <summary>Reads from the cartridge's first I/O page, $DE00-$DEFF.</summary>
    /// <param name="offset">Which address in the page, from 0 to $FF.</param>
    /// <returns>
    /// The byte the cartridge answers with, or <see langword="null"/> if
    /// it has nothing there, in which case the CPU reads whatever was
    /// left on the bus.
    /// </returns>
    public virtual byte? ReadIo1(byte offset) => null;

    /// <summary>Writes to the cartridge's first I/O page, $DE00-$DEFF.</summary>
    /// <param name="offset">Which address in the page, from 0 to $FF.</param>
    /// <param name="value">The byte written.</param>
    public virtual void WriteIo1(byte offset, byte value)
    {
    }

    /// <summary>Reads from the cartridge's second I/O page, $DF00-$DFFF.</summary>
    /// <param name="offset">Which address in the page, from 0 to $FF.</param>
    /// <returns>
    /// The byte the cartridge answers with, or <see langword="null"/> if
    /// it has nothing there.
    /// </returns>
    public virtual byte? ReadIo2(byte offset) => null;

    /// <summary>Writes to the cartridge's second I/O page, $DF00-$DFFF.</summary>
    /// <param name="offset">Which address in the page, from 0 to $FF.</param>
    /// <param name="value">The byte written.</param>
    public virtual void WriteIo2(byte offset, byte value)
    {
    }

    /// <summary>
    /// The state of the DMA line: <see langword="true"/> for high, which
    /// is where it rests, and <see langword="false"/> while the cartridge
    /// pulls it low to take the bus away from the CPU.
    /// </summary>
    /// <remarks>
    /// With the line low the CPU stops at its next read, the way it does
    /// for the video chip, and it's cut off from the bus at once: a write
    /// it was in the middle of goes nowhere. The cartridge can then read
    /// and write the machine's memory itself, from <see cref="Tick"/>.
    /// </remarks>
    public virtual bool DmaLine => true;

    /// <summary>
    /// The state of the port's IRQ line: <see langword="true"/> for high,
    /// which is where it rests, and <see langword="false"/> while the
    /// cartridge pulls it low to interrupt the CPU.
    /// </summary>
    public virtual bool IrqLine => true;

    /// <summary>
    /// Called once every clock cycle, in the half of the cycle that
    /// belongs to the CPU and just before the CPU gets its turn.
    /// </summary>
    /// <param name="port">The machine, as seen from the port.</param>
    public virtual void Tick(IExpansionPort port)
    {
    }

    /// <summary>
    /// Called with every write the CPU makes, wherever it's going. The
    /// address lines all run to the port, so a cartridge can watch for
    /// a write to an address that isn't its own.
    /// </summary>
    /// <param name="address">The address written to.</param>
    /// <param name="value">The byte written.</param>
    public virtual void SeeWrite(ushort address, byte value)
    {
    }

    /// <summary>
    /// Whether a program has changed what the cartridge holds since it
    /// was made or last saved. Only a cartridge with memory that can be
    /// written ever says yes. After saving what <see cref="ToCrt"/>
    /// gives, set this back to <see langword="false"/>.
    /// </summary>
    public virtual bool Changed
    {
        get => false;
        set { }
    }

    /// <summary>
    /// The cartridge as an image again, with whatever a program has
    /// written into it since it was plugged in.
    /// </summary>
    /// <returns>
    /// The image, or <see langword="null"/> for a cartridge that holds
    /// nothing a program can change, where the image it was made from
    /// is still all there is to it.
    /// </returns>
    public virtual CrtFile? ToCrt() => null;

    /// <summary>
    /// Called when the machine is reset. The reset line runs through the
    /// expansion port, and a cartridge with logic of its own goes back
    /// to its starting state.
    /// </summary>
    public virtual void Reset()
    {
    }

    /// <summary>
    /// Makes a cartridge out of a cartridge image, with whatever logic
    /// its design calls for.
    /// </summary>
    /// <param name="image">The cartridge image.</param>
    /// <returns>A cartridge ready to plug in.</returns>
    /// <exception cref="NotSupportedException">
    /// The image is of a cartridge design this library doesn't know how
    /// to be yet.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// The image's chips don't fit the design it says it is.
    /// </exception>
    /// <remarks>
    /// The designs it knows: plain cartridges of 8K and 16K, plain
    /// Ultimax cartridges, Simons' BASIC, Ocean, the C64 Game System,
    /// Dinamic, Magic Desk, and EasyFlash. Between them those cover
    /// most cartridge games. A program can write to an EasyFlash's
    /// flash memory, and <see cref="ToCrt"/> gives the cartridge back
    /// as an image with what was written. Freezer cartridges aren't
    /// here yet. A RAM expansion isn't an image at all: make a
    /// <see cref="RamExpansionUnit"/> and plug that in.
    /// </remarks>
    public static Cartridge FromCrt(CrtFile image)
    {
        ArgumentNullException.ThrowIfNull(image);

        return image.HardwareType switch
        {
            0 => PlainCartridge.From(image),
            4 => SimonsBasicCartridge.From(image),
            5 => new OceanCartridge(image),
            15 => new GameSystemCartridge(image),
            17 => new DinamicCartridge(image),
            19 => new MagicDeskCartridge(image),
            32 => new EasyFlashCartridge(image),
            _ => throw new NotSupportedException(
                $"This is a type {image.HardwareType} cartridge, which PeekPoke doesn't know how to be yet."),
        };
    }
}
