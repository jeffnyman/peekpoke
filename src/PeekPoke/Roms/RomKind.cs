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
}
