namespace PeekPoke.Cpu;

/// <summary>
/// The address and data lines a CPU talks to. Whatever sits behind this
/// (RAM, ROM, I/O chips, or a test harness) decides what a read returns
/// and what a write does.
/// </summary>
/// <remarks>
/// A 6502 touches the bus on every single cycle, even when it has nothing
/// useful to do, so an implementation sees exactly one call per CPU cycle.
/// </remarks>
public interface IBus
{
    /// <summary>Reads the byte at the given address.</summary>
    /// <param name="address">The 16-bit address on the bus.</param>
    /// <returns>The byte the bus presents for that address.</returns>
    byte Read(ushort address);

    /// <summary>Writes a byte to the given address.</summary>
    /// <param name="address">The 16-bit address on the bus.</param>
    /// <param name="value">The byte being written.</param>
    void Write(ushort address, byte value);
}
