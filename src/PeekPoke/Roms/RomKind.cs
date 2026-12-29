namespace PeekPoke.Roms;

/// <summary>
/// The ROM images a machine can ask a <see cref="IRomProvider"/> for.
/// </summary>
public enum RomKind
{
    /// <summary>The Commodore 64 BASIC ROM. 8K, mapped at $A000.</summary>
    C64Basic,

    /// <summary>The Commodore 64 KERNAL ROM. 8K, mapped at $E000.</summary>
    C64Kernal,

    /// <summary>The Commodore 64 character generator ROM. 4K, mapped at $D000.</summary>
    C64Character,

    /// <summary>
    /// The 1541 disk drive's DOS ROM. 16K, mapped at $C000 inside the
    /// drive. The drive shipped with it on two 8K chips; this is the two
    /// joined together, lower half first.
    /// </summary>
    Drive1541,
}
