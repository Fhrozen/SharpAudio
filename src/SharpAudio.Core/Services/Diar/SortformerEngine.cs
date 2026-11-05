// wiki: diarization#sortformer-engine
using Microsoft.ML.OnnxRuntime;
using SharpAudio.Core.Services;

namespace SharpAudio.Core.Services.Diar;

/// <summary>Frame probabilities for one utterance: one row per 80 ms frame, one column per speaker.
/// Disposable because an engine owns its inference session.</summary>
public interface ISortformerEngine : IDisposable
{
    SortformerModelConfig Config { get; }

    /// <summary>Frame probabilities as [output frames][speakers] for <paramref name="samples"/>.</summary>
    float[][] Probs(float[] samples);
}

/// <summary>Frontend plus graph wiring. Two things the graph contract forces:
/// <list type="bullet">
/// <item>NeMo's offline path peak-normalizes the audio before the frontend
/// (<c>1 / (max + eps)</c>), so the engine does it in float32 to match;</item>
/// <item><c>pos_emb_max_len</c> is a code-level limit rather than a static graph shape, so ORT happily
/// runs past it and the engine has to enforce it itself with a clear error.</item>
/// </list>
/// Single-owner like the other engines: the frontend carries left-context state between calls, so one
/// engine instance serves one caller at a time.</summary>
public sealed class SortformerEngine : ISortformerEngine
{
    private readonly ISortformerPredictor _predictor;
    private readonly MelSpectrogramExtractor _frontend;
    private bool _disposed;

    public SortformerModelConfig Config { get; }

    public SortformerEngine(ISortformerPredictor predictor, SortformerModelConfig config)
    {
        _predictor = predictor;
        Config = config;
        _frontend = new MelSpectrogramExtractor(config.Frontend);
    }

    public static SortformerEngine LoadFile(string modelPath, SortformerModelConfig config)
    {
        var options = new Microsoft.ML.OnnxRuntime.SessionOptions
        {
            LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR,
            IntraOpNumThreads = 1,
        };

        return new SortformerEngine(new OnnxSortformerPredictor(new InferenceSession(modelPath, options), config), config);
    }

    public float[][] Probs(float[] samples)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var frames = _frontend.FrameCount(samples.Length);
        if (frames > Config.MaxMelFrames)
        {
            throw new InvalidOperationException(
                $"Audio is too long for the Sortformer graph: {frames} mel frames exceeds the model's " +
                $"limit of {Config.MaxMelFrames}, i.e. {Config.MaxDurationSeconds:0.##} s.");
        }

        var mel = _frontend.Process(PeakNormalize(samples));
        return _predictor.Predict(mel);
    }

    /// <summary>NeMo's offline normalization, computed in float32 so the scale is bit-exact.</summary>
    public static float[] PeakNormalize(float[] samples)
    {
        if (samples.Length == 0)
        {
            return samples;
        }

        var max = samples.Max();
        var scale = 1.0f / (max + 1e-3f);
        var normalized = new float[samples.Length];
        for (var i = 0; i < samples.Length; i++)
        {
            normalized[i] = samples[i] * scale;
        }

        return normalized;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_predictor is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }
}
