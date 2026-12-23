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

    /// <summary>Reads a cell of color RAM.</summary>
    /// <param name="index">The cell, from 0 to 1023.</param>
    /// <returns>The color in the low four bits.</returns>
    byte ReadColor(ushort index);
}
