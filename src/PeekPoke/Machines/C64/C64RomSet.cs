using PeekPoke.Roms;

namespace PeekPoke.Machines.C64;

/// <summary>
/// The three ROM images a Commodore 64 needs, checked for size.
/// </summary>
public sealed class C64RomSet
{
    /// <summary>The size of the BASIC ROM: 8K.</summary>
    public const int BasicSize = 0x2000;

    /// <summary>The size of the KERNAL ROM: 8K.</summary>
    public const int KernalSize = 0x2000;

    /// <summary>The size of the character generator ROM: 4K.</summary>
    public const int CharacterSize = 0x1000;

    /// <summary>Creates a ROM set from three images.</summary>
    /// <param name="basic">The BASIC ROM. Has to be exactly 8K.</param>
    /// <param name="kernal">The KERNAL ROM. Has to be exactly 8K.</param>
    /// <param name="character">The character generator ROM. Has to be exactly 4K.</param>
    /// <exception cref="ArgumentException">
    /// One of the images is the wrong size.
    /// </exception>
    /// <remarks>
    /// The images are copied, so changing the arrays afterward doesn't change
    /// the ROM set.
    /// </remarks>
    public C64RomSet(ReadOnlySpan<byte> basic, ReadOnlySpan<byte> kernal, ReadOnlySpan<byte> character)
    {
        Basic = Checked(basic, BasicSize, nameof(basic), "BASIC");
        Kernal = Checked(kernal, KernalSize, nameof(kernal), "KERNAL");
        Character = Checked(character, CharacterSize, nameof(character), "character");
    }

    /// <summary>The BASIC ROM.</summary>
    public ReadOnlyMemory<byte> Basic { get; }

    /// <summary>The KERNAL ROM.</summary>
    public ReadOnlyMemory<byte> Kernal { get; }

    /// <summary>The character generator ROM.</summary>
    public ReadOnlyMemory<byte> Character { get; }

    /// <summary>Loads all three ROMs from a provider.</summary>
    /// <param name="provider">Where to get the ROM images.</param>
    /// <returns>The loaded and size-checked ROM set.</returns>
    /// <exception cref="RomNotFoundException">
    /// The provider is missing one of the ROMs.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// One of the images is the wrong size.
    /// </exception>
    public static C64RomSet Load(IRomProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        return new C64RomSet(
            provider.Load(RomKind.C64Basic),
            provider.Load(RomKind.C64Kernal),
            provider.Load(RomKind.C64Character));
    }

    private static byte[] Checked(ReadOnlySpan<byte> image, int size, string parameter, string name)
    {
        if (image.Length != size)
        {
            throw new ArgumentException(
                $"The {name} ROM has to be exactly {size} bytes, but this one is {image.Length}.", parameter);
        }

        return image.ToArray();
    }
}
