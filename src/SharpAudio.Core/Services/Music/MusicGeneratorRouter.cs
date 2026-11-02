// wiki: music#generator-and-pooling
using SharpAudio.Core.Contracts;
using SharpAudio.Core.Models;

namespace SharpAudio.Core.Services.Music;

/// <summary>
/// Routes music requests by <c>model.Engine</c>, mirroring <see cref="TtsSynthesizerRouter"/>: a handler
/// per engine, plus an optional fallback for engines no handler claims. In worker mode the fallback is the
/// worker proxy, so every engine goes to a worker process; in in-process mode the fallback is null and an
/// unclaimed engine is an error rather than a silent wrong path. Warmup routes exactly like a request.
/// </summary>
public sealed class MusicGeneratorRouter : IMusicGenerator, IIdleTracking, IEngineWarmer<MusicModelDefinition>, IDisposable
{
    private readonly IReadOnlyDictionary<string, IMusicGenerator> _handlers;
    private readonly IMusicGenerator? _fallback;
    private readonly IdleTrackingAggregate _tracking;

    public MusicGeneratorRouter(IReadOnlyDictionary<string, IMusicGenerator> handlers, IMusicGenerator? fallback = null)
    {
        _handlers = handlers;
        _fallback = fallback;

        var sources = handlers.Values.OfType<IIdleTracking>().ToList();
        if (fallback is IIdleTracking fallbackTracking)
        {
            sources.Add(fallbackTracking);
        }

        _tracking = new IdleTrackingAggregate([.. sources]);
    }

    public Task<MusicGenerationResult> GenerateAsync(
        MusicModelDefinition model,
        string modelDirectory,
        MusicGenerationRequest request,
        CancellationToken cancellationToken)
    {
        return Resolve(model).GenerateAsync(model, modelDirectory, request, cancellationToken);
    }

    public Task<bool> WarmUpAsync(MusicModelDefinition model, string modelDirectory, CancellationToken cancellationToken)
    {
        var handler = Resolve(model);
        if (handler is IEngineWarmer<MusicModelDefinition> warmer)
        {
            return warmer.WarmUpAsync(model, modelDirectory, cancellationToken);
        }

        return Task.FromResult(false);
    }

    private IMusicGenerator Resolve(MusicModelDefinition model)
    {
        if (_handlers.TryGetValue(model.Engine.ToLowerInvariant(), out var handler))
        {
            return handler;
        }

        if (_fallback != null)
        {
            return _fallback;
        }

        throw new InvalidOperationException($"MusicGeneratorRouter has no handler for engine '{model.Engine}'.");
    }

    public IReadOnlyDictionary<string, DateTime> GetLoadedEngines() => _tracking.GetLoadedEngines();

    public bool TryReleaseEngine(string engineKey) => _tracking.TryReleaseEngine(engineKey);

    public void Dispose() => _tracking.Dispose();
}
