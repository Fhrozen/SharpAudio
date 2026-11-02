// wiki: music#worker-handler
using SharpAudio.Core.Contracts;
using SharpAudio.Core.Models;
using SharpAudio.Core.Options;
using SharpAudio.Worker.Music.Grpc;

namespace SharpAudio.Core.Services.Music;

/// <summary>
/// The music worker's request pipeline, kept in Core so it can be tested with a fake generator and no
/// ONNX: resolve the model name, apply the same request policy the in-process generator applies, run
/// the generator, and map the result to the proto response. The worker executable is RPC dispatch on
/// top of this, so no policy lives in the process itself.
/// </summary>
public sealed class MusicWorkerHandler
{
    private readonly IMusicModelCatalog _catalog;
    private readonly IMusicGenerator _generator;
    private readonly MusicWorkerOptions _options;
    private string? _activeModelKey;

    public MusicWorkerHandler(IMusicModelCatalog catalog, IMusicGenerator generator, MusicWorkerOptions options)
    {
        _catalog = catalog;
        _generator = generator;
        _options = options;
    }

    /// <summary>Cache key of the model last resolved, i.e. what the worker's HealthCheck reports. The
    /// handler does not own the pool, so the base cannot know this key; report-only, so concurrent
    /// requests may overwrite it.</summary>
    public string? ActiveModelKey => _activeModelKey;

    public async Task<GenerateResponse> GenerateAsync(GenerateRequest request, CancellationToken cancellationToken)
    {
        if (!_catalog.TryGetModel(request.ModelName, out var model) || model is null)
        {
            throw new InvalidOperationException($"Unknown music model '{request.ModelName}'.");
        }

        _activeModelKey = $"{model.Engine}:{model.Name}";

        // The proxy already resolves, so re-resolving is idempotent; a worker that receives raw values
        // applies the same policy, which is why the two routes cannot disagree.
        var resolved = new MusicGenerationRequest
        {
            Model = model.Name,
            Prompt = request.Prompt,
            NegativePrompt = request.NegativePrompt,
            DurationSeconds = _options.ResolveDurationSeconds(request.DurationSeconds),
            Steps = _options.ResolveSteps(request.Steps),
            Seed = _options.ResolveSeed(request.Seed)
        };

        var result = await _generator.GenerateAsync(model, request.ModelPath, resolved, cancellationToken);

        return new GenerateResponse
        {
            AudioBytes = Google.Protobuf.ByteString.CopyFrom(result.AudioBytes),
            ContentType = result.ContentType,
            FileName = result.FileName,
            SampleRate = result.SampleRate,
            Channels = result.Channels,
            ProcessingTimeSeconds = result.ProcessingTimeSeconds,
            AudioDurationSeconds = result.AudioDurationSeconds
        };
    }
}
