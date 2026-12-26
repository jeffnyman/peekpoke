using SDL;

using static SDL.SDL3;

namespace PeekPoke.Desktop;

/// <summary>
/// Plays sound through SDL, on whatever the computer's default output
/// is. SDL takes care of turning one channel at our sample rate into
/// whatever the sound card actually wants.
/// </summary>
internal sealed unsafe class SdlAudioOutput : IAudioOutput
{
    private SDL_AudioStream* _stream;

    private SdlAudioOutput(SDL_AudioStream* stream, int sampleRate)
    {
        _stream = stream;
        SampleRate = sampleRate;
    }

    /// <inheritdoc />
    public int SampleRate { get; }

    /// <inheritdoc />
    public int Backlog => _stream is null ? 0 : Math.Max(0, SDL_GetAudioStreamQueued(_stream)) / sizeof(float);

    /// <summary>Opens the default output and starts it playing.</summary>
    /// <param name="sampleRate">How many samples a second will be sent.</param>
    /// <param name="problem">
    /// What went wrong, if it couldn't be opened: no sound card, say, or
    /// SDL itself missing.
    /// </param>
    /// <returns>The output, or null if there isn't one to be had.</returns>
    public static SdlAudioOutput? TryOpen(int sampleRate, out string? problem)
    {
        try
        {
            if (!SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO))
            {
                problem = SDL_GetError();
                return null;
            }

            var spec = new SDL_AudioSpec
            {
                format = SDL_AUDIO_F32,
                channels = 1,
                freq = sampleRate,
            };

            var stream = SDL_OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, &spec, null, 0);
            if (stream is null)
            {
                problem = SDL_GetError();
                SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO);
                return null;
            }

            // A stream opened this way starts out paused.
            SDL_ResumeAudioStreamDevice(stream);

            problem = null;
            return new SdlAudioOutput(stream, sampleRate);
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            problem = error.Message;
            return null;
        }
    }

    /// <inheritdoc />
    public void Play(ReadOnlySpan<float> samples)
    {
        if (_stream is null || samples.IsEmpty)
        {
            return;
        }

        fixed (float* first = samples)
        {
            SDL_PutAudioStreamData(_stream, (nint)first, samples.Length * sizeof(float));
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_stream is null)
        {
            return;
        }

        SDL_DestroyAudioStream(_stream);
        _stream = null;
        SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO);
    }
}
