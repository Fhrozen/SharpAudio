// wiki: diarization#worker-handler
using SharpAudio.Core.Models;
using SharpAudio.Core.Options;
using SharpAudio.Core.Services;
using SharpAudio.Worker.Diar.Grpc;

namespace SharpAudio.Core.Services.Diar;

/// <summary>
/// The diarization worker's request pipeline, kept in Core so it can be tested with a fake pool and no
/// ONNX: resolve the model name, apply the request policy, run the engine, segment the frame
/// probabilities, and map the result to the proto response. The worker executable is RPC dispatch on top
/// of this, so no policy lives in the process itself.
/// </summary>
public sealed class DiarWorkerHandler
{
    private readonly IDiarModelCatalog _catalog;
    private readonly IDiarEnginePool _pool;
    private readonly DiarWorkerOptions _options;
    private string? _activeModelKey;

    public DiarWorkerHandler(IDiarModelCatalog catalog, IDiarEnginePool pool, DiarWorkerOptions options)
    {
        _catalog = catalog;
        _pool = pool;
        _options = options;
    }

    /// <summary>Cache key of the model last resolved, i.e. what the worker's HealthCheck reports. The
    /// handler does not own the pool, so the base cannot know this key; report-only, so concurrent
    /// requests may overwrite it.</summary>
    public string? ActiveModelKey => _activeModelKey;

    public DiarizeResponse Diarize(DiarizeRequest request, CancellationToken cancellationToken)
    {
        if (!_catalog.TryGetModel(request.ModelName, out var model) || model is null)
        {
            throw new InvalidOperationException($"Unknown diarization model '{request.ModelName}'.");
        }

        _activeModelKey = $"{model.Engine}:{model.Name}";

        // The proxy already resolves, so re-resolving is idempotent; a worker that receives raw values
        // applies the same policy, which is why the two routes cannot disagree.
        var speakerLimit = ResolveSpeakerLimit(request.SpeakerCount, model.MaxSpeakers);
        var maxDurationSeconds = request.MaxDurationSeconds > 0 ? request.MaxDurationSeconds : _options.MaxDurationSeconds;

        var engine = _pool.GetOrCreateEngine(model, request.ModelPath);

        var samples = WavAudioUtils.ReadMonoFloat(request.AudioBytes.ToByteArray(), engine.Config.SampleRate);
        var durationSeconds = samples.Length / (double)engine.Config.SampleRate;
        if (durationSeconds > maxDurationSeconds)
        {
            throw new InvalidOperationException(
                $"Audio is too long for diarization: {durationSeconds:0.##} s exceeds the limit of " +
                $"{maxDurationSeconds:0.##} s.");
        }

        var startTime = DateTime.UtcNow;
        var probs = LimitColumns(engine.Probs(samples), speakerLimit);
        var processingTimeSeconds = (DateTime.UtcNow - startTime).TotalSeconds;

        var segments = DiarSegmenter.Segment(probs, engine.Config.FrameMs, new DiarSegmentationOptions());

        var response = new DiarizeResponse
        {
            ProcessingTimeSeconds = processingTimeSeconds,
            AudioDurationSeconds = durationSeconds
        };

        foreach (var segment in segments)
        {
            response.Segments.Add(new SpeakerSegmentProto
            {
                Id = segment.Id,
                Start = segment.Start,
                End = segment.End,
                Speaker = segment.Speaker
            });
        }

        return response;
    }

    /// <summary>Zero means detect, i.e. every column the model produces; a requested count caps which
    /// columns are segmented. The graph always emits <see cref="DiarModelDefinition.MaxSpeakers"/> columns,
    /// so a larger request cannot be honoured and is capped instead of rejected.</summary>
    private static int ResolveSpeakerLimit(int requested, int maxSpeakers) =>
        requested <= 0 ? maxSpeakers : Math.Min(requested, maxSpeakers);

    private static IReadOnlyList<IReadOnlyList<float>> LimitColumns(
        IReadOnlyList<IReadOnlyList<float>> probs,
        int speakerLimit)
    {
        if (probs.Count == 0 || probs[0].Count <= speakerLimit)
        {
            return probs;
        }

        return [.. probs.Select(row => (IReadOnlyList<float>)row.Take(speakerLimit).ToList())];
    }
}
