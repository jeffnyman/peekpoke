namespace PeekPoke.Chips;

/// <summary>
/// The sixteen colors of the VIC-II as red, green, and blue, for hosts
/// that want to put <see cref="VicII.Frame"/> on a screen.
/// </summary>
/// <remarks>
/// <para>
/// The chip itself has no idea what red, green, and blue are. It puts out
/// a brightness and a color signal for a television to make sense of, and
/// every television made something a little different of them. So there
/// is no one right answer here, only well-argued ones.
/// </para>
/// <para>
/// These values are the ones Philip Timmermann published in 2001, after
/// measuring the chip's output and working the colors out from the
/// brightness levels and color angles he found. They've been the usual
/// answer ever since. A host is free to use its own.
/// </para>
/// </remarks>
public static class VicIIPalette
{
    private static readonly int[] Rgb =
    [
        0x000000, // Black
        0xFFFFFF, // White
        0x68372B, // Red
        0x70A4B2, // Cyan
        0x6F3D86, // Purple
        0x588D43, // Green
        0x352879, // Blue
        0xB8C76F, // Yellow
        0x6F4F25, // Orange
        0x433900, // Brown
        0x9A6759, // Light red
        0x444444, // Dark gray
        0x6C6C6C, // Gray
        0x9AD284, // Light green
        0x6C5EB5, // Light blue
        0x959595, // Light gray
    ];

    /// <summary>
    /// The colors, in the chip's own numbering. Each is red, green, and
    /// blue packed as <c>0xRRGGBB</c>.
    /// </summary>
    public static ReadOnlySpan<int> Colors => Rgb;

    /// <summary>
    /// Turns a frame of color numbers into pixels a bitmap can take: one
    /// 32-bit value each, fully opaque, as <c>0xAARRGGBB</c>. On the
    /// little-endian machines .NET runs on, that's what most graphics
    /// libraries call BGRA.
    /// </summary>
    /// <param name="frame">The color numbers, as <see cref="VicII.Frame"/> gives them.</param>
    /// <param name="pixels">Where to put the pixels. Has to be at least as long as the frame.</param>
    /// <exception cref="ArgumentException">
    /// There's less room for pixels than there are color numbers.
    /// </exception>
    public static void ToArgb(ReadOnlySpan<byte> frame, Span<int> pixels)
    {
        if (pixels.Length < frame.Length)
        {
            throw new ArgumentException(
                $"The frame has {frame.Length} pixels, but there's only room for {pixels.Length}.", nameof(pixels));
        }

        for (var index = 0; index < frame.Length; index++)
        {
            pixels[index] = unchecked((int)0xFF000000) | Rgb[frame[index] & 0x0F];
        }
    }
}
