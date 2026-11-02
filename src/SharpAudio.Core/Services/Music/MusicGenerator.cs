// wiki: music#generator-and-pooling
using SharpAudio.Core.Contracts;
using SharpAudio.Core.Models;
using SharpAudio.Core.Options;

namespace SharpAudio.Core.Services.Music;

/// <summary>
/// In-process music generator: resolves the request against <see cref="MusicWorkerOptions"/>, builds or
/// reuses the pooled engine for the model, and encodes the engine's interleaved float output as a PCM16
/// WAV. Clamping lives here rather than in the engine because it is request policy, not graph arithmetic —
/// the engine clamps to the number conditioner's own range, which is a different limit, so the generator
/// applies both and the trim length matches what the engine actually produced.
/// </summary>
public sealed class MusicGenerator : IMusicGenerator, IIdleTracking, IEngineWarmer<MusicModelDefinition>, IDisposable
{
    public const string StableAudioEngine = "stable-audio";

    private readonly IMusicEnginePool _pool;
    private readonly MusicWorkerOptions _options;

    public MusicGenerator(IMusicEnginePool pool, MusicWorkerOptions options)
    {
        _pool = pool;
        _options = options;
    }

    public Task<MusicGenerationResult> GenerateAsync(
        MusicModelDefinition model,
        string modelDirectory,
        MusicGenerationRequest request,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(model.Engine, StableAudioEngine, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"MusicGenerator cannot handle engine '{model.Engine}'.");
        }

        var startTime = DateTime.UtcNow;
        var engine = _pool.GetOrCreateEngine(model, modelDirectory);
        var config = engine.Config;

        var seconds = Math.Clamp(_options.ResolveDurationSeconds(request.DurationSeconds), config.MinSeconds, config.MaxSeconds);
        var steps = _options.ResolveSteps(request.Steps);
        var seed = _options.ResolveSeed(request.Seed);

        cancellationToken.ThrowIfCancellationRequested();
        var samples = engine.Generate(request.Prompt, seconds, steps, new SeededGaussian(seed));

        // The engine returns the whole latent, including the headroom it zeroes. Upstream cuts the output
        // to the requested duration, so the caller gets exactly what they asked for rather than the
        // padded latent length.
        var trimmed = TrimToDuration(samples, seconds, config.SampleRate, config.AudioChannels);
        var wav = WavAudioUtils.EncodeFloatAsWav(trimmed, config.SampleRate, config.AudioChannels);

        return Task.FromResult(new MusicGenerationResult(
            wav,
            "audio/wav",
            $"{model.Name}.wav",
            config.SampleRate,
            config.AudioChannels,
            (DateTime.UtcNow - startTime).TotalSeconds,
            WavAudioUtils.GetPcmDurationSeconds(trimmed.Length * 2, config.SampleRate, config.AudioChannels)));
    }

    public Task<bool> WarmUpAsync(MusicModelDefinition model, string modelDirectory, CancellationToken cancellationToken)
    {
        if (!string.Equals(model.Engine, StableAudioEngine, StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(false);
        }

        _pool.GetOrCreateEngine(model, modelDirectory);
        return Task.FromResult(true);
    }

    /// <summary>Trim to the requested duration in samples, per channel, on interleaved input.</summary>
    private static float[] TrimToDuration(float[] samples, int seconds, int sampleRate, int channels)
    {
        var length = seconds * sampleRate * channels;
        return length >= samples.Length ? samples : samples[..length];
    }

    public IReadOnlyDictionary<string, DateTime> GetLoadedEngines() => _pool.GetLoadedEngines();

    public bool TryReleaseEngine(string engineKey) => _pool.TryReleaseEngine(engineKey);

    public void Dispose() => _pool.Dispose();
}
