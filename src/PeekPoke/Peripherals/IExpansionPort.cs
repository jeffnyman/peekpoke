namespace PeekPoke.Peripherals;

/// <summary>
/// The machine as something on the expansion port sees it while it has
/// the bus to itself: the whole address space, and the line that says
/// whether the video chip wants the bus instead.
/// </summary>
/// <remarks>
/// A cartridge gets one of these each cycle through
/// <see cref="Cartridge.Tick"/>. Reads and writes through it only mean
/// something while the cartridge is holding
/// <see cref="Cartridge.DmaLine"/> low, which is how it takes the bus
/// from the CPU.
/// </remarks>
public interface IExpansionPort
{
    /// <summary>
    /// The state of the BA line: <see langword="true"/> while the bus is
    /// free, and <see langword="false"/> from three cycles before the
    /// video chip takes it until the chip is done.
    /// </summary>
    bool BusAvailable { get; }

    /// <summary>
    /// Whether the video chip has actually taken the bus for this cycle,
    /// which it does once its three cycles of notice on the BA line are
    /// up. Until then the bus still works for whoever was using it.
    /// </summary>
    bool BusTaken { get; }

    /// <summary>
    /// Reads a byte of the machine's memory, with the ROMs and the I/O
    /// area switched in or out the way the program last left them.
    /// </summary>
    /// <param name="address">The address to read.</param>
    /// <returns>The byte there.</returns>
    /// <remarks>
    /// Addresses 0 and 1 read the RAM there. The processor port that the
    /// CPU sees at those two addresses is inside the CPU, where nothing
    /// else can reach it.
    /// </remarks>
    byte Read(ushort address);

    /// <summary>
    /// Writes a byte to the machine's memory, with the I/O area switched
    /// in or out the way the program last left it.
    /// </summary>
    /// <param name="address">The address to write.</param>
    /// <param name="value">The byte to put there.</param>
    void Write(ushort address, byte value);
}
