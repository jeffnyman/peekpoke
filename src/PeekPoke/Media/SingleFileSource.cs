namespace PeekPoke.Media;

/// <summary>
/// A file source holding exactly one program, which it hands over whatever
/// name is asked for. It's the equivalent of dragging a <c>.prg</c> onto
/// the machine.
/// </summary>
public sealed class SingleFileSource : IFileSource
{
    private readonly PrgFile _file;

    /// <summary>Creates a source that serves the given program.</summary>
    /// <param name="file">The program to serve.</param>
    public SingleFileSource(PrgFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        _file = file;
    }

    /// <inheritdoc />
    public PrgFile? Find(ReadOnlySpan<byte> name) => _file;
}
