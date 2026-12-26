namespace PeekPoke.Desktop;

/// <summary>
/// Somewhere to send sound: the computer's speakers, by way of whatever
/// audio library is doing the work.
/// </summary>
/// <remarks>
/// Avalonia has nothing for audio, so the app brings its own. Keeping it
/// behind this means the rest of the app doesn't know or care which
/// library that is, and the tests can stand in a fake one.
/// </remarks>
internal interface IAudioOutput : IDisposable
{
    /// <summary>How many samples a second it wants.</summary>
    int SampleRate { get; }

    /// <summary>
    /// How many samples it has been given and hasn't played yet.
    /// </summary>
    int Backlog { get; }

    /// <summary>
    /// Adds samples to the end of what's waiting to be played. Each is
    /// one channel of sound between -1 and 1.
    /// </summary>
    /// <param name="samples">The samples to play.</param>
    void Play(ReadOnlySpan<float> samples);
}
