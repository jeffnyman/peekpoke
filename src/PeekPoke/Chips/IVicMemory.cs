namespace PeekPoke.Chips;

/// <summary>
/// Memory as the video chip sees it, which is not how the CPU sees it.
/// </summary>
/// <remarks>
/// The VIC-II has only fourteen address lines, so it sees a 16K window. It
/// also ignores the CPU's banking: it reads RAM directly, with the character
/// ROM appearing in its window at a place of its own. Color RAM comes in on
/// a separate set of four data lines.
/// </remarks>
public interface IVicMemory
{
    /// <summary>Reads a byte from the chip's 16K window.</summary>
    /// <param name="address">A 14-bit address, from $0000 to $3FFF.</param>
    /// <returns>The byte the chip sees there.</returns>
    byte ReadVideo(ushort address);

    /// <summary>
    /// Reads a byte in a cycle where the chip changed the address partway
    /// through, which it does for a moment when bitmap mode or extended
    /// color mode is switched off.
    /// </summary>
    /// <param name="early">The 14-bit address the chip started the cycle with.</param>
    /// <param name="late">The 14-bit address it ended the cycle with.</param>
    /// <returns>The byte the chip sees.</returns>
    /// <remarks>
    /// What comes back depends on the kind of memory. RAM takes its whole
    /// address early in the cycle and never notices the change. A ROM
    /// keeps listening, but gets the low eight bits through a latch that
    /// closed early, so it answers for a mix of the two. Unless told
    /// otherwise, this treats everything as RAM.
    /// </remarks>
    byte ReadVideoChanging(ushort early, ushort late) => ReadVideo(early);

    /// <summary>
    /// The byte the CPU has on the data bus in its half of the current
    /// cycle.
    /// </summary>
    /// <remarks>
    /// The chip sees this when it tries to read during the CPU's half
    /// before the CPU has let go of the bus. Unless told otherwise, the
    /// bus reads as all ones.
    /// </remarks>
    byte CpuData => 0xFF;

    /// <summary>Reads a cell of color RAM.</summary>
    /// <param name="index">The cell, from 0 to 1023.</param>
    /// <returns>The color in the low four bits.</returns>
    byte ReadColor(ushort index);
}
