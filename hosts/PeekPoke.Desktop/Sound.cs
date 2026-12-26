using PeekPoke.Chips;

namespace PeekPoke.Desktop;

/// <summary>
/// Carries sound from the machine's sound chip to the speakers, a
/// frame's worth at a time.
/// </summary>
/// <remarks>
/// <para>
/// The chip makes samples as the machine runs, and the machine runs in
/// bursts: a frame, then nothing until the screen is ready for another.
/// The speakers want a steady stream. So a little sound is kept waiting
/// at the speakers' end, enough to cover the gaps between bursts.
/// </para>
/// <para>
/// Too little waiting and a late frame leaves a gap you can hear. Too
/// much and the sound lags behind the picture. And since the machine is
/// paced by one clock and the sound card by another, the amount waiting
/// drifts. So this watches it. If it runs dry, a short silence goes in
/// first to build it back up. If it piles up too deep, a frame's worth
/// is thrown away to let the speakers catch up.
/// </para>
/// </remarks>
internal sealed class Sound
{
    private readonly IAudioOutput? _output;
    private readonly float[] _samples;
    private readonly float[] _silence;
    private readonly int _deepestBacklog;

    /// <summary>Creates the carrier.</summary>
    /// <param name="output">
    /// Where the sound goes, or null if there's nowhere for it to go.
    /// </param>
    public Sound(IAudioOutput? output)
    {
        _output = output;

        var rate = output?.SampleRate ?? 44_100;
        _samples = new float[rate];

        // About two frames of silence to start from, and no more than
        // about six frames waiting at any time.
        _silence = new float[rate / 25];
        _deepestBacklog = rate / 8;
    }

    /// <summary>Whether the sound is switched off.</summary>
    public bool Muted { get; set; }

    /// <summary>
    /// Takes whatever the chip has made since last time and sends it on
    /// its way. Call it after every frame.
    /// </summary>
    /// <param name="sid">The sound chip.</param>
    public void Carry(Sid sid)
    {
        // Always take the samples, even with nowhere to send them, so
        // that what plays after unmuting is new and not a second old.
        var count = sid.ReadSamples(_samples);

        if (_output is null || Muted || count == 0)
        {
            return;
        }

        var backlog = _output.Backlog;
        if (backlog > _deepestBacklog)
        {
            return;
        }

        if (backlog == 0)
        {
            _output.Play(_silence);
        }

        _output.Play(_samples.AsSpan(0, count));
    }
}
