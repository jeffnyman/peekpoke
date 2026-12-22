namespace PeekPoke.Roms;

/// <summary>
/// Thrown when an <see cref="IRomProvider"/> is asked for a ROM it doesn't
/// have.
/// </summary>
public class RomNotFoundException : Exception
{
    /// <summary>Creates the exception with a default message.</summary>
    public RomNotFoundException()
        : base("The requested ROM image could not be found.")
    {
    }

    /// <summary>Creates the exception with the given message.</summary>
    /// <param name="message">What went wrong.</param>
    public RomNotFoundException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and the error behind it.</summary>
    /// <param name="message">What went wrong.</param>
    /// <param name="innerException">The error that led to this one.</param>
    public RomNotFoundException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
