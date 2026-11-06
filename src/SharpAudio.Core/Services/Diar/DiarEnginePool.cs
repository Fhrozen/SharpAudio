// wiki: diarization#engine-pool
using SharpAudio.Core.Models;
using SharpAudio.Core.Services;

namespace SharpAudio.Core.Services.Diar;

/// <summary>Pool contract so the worker handler can be tested without loading ONNX. The path is the graph
/// file itself, which is what the proxy sends in <c>model_path</c>.</summary>
public interface IDiarEnginePool : IIdleTracking, IDisposable
{
    ISortformerEngine GetOrCreateEngine(DiarModelDefinition model, string modelPath);
}

/// <summary>Pool of <see cref="ISortformerEngine"/> instances, one per model, built lazily from the graph
/// path and released when idle. Storage is the shared <see cref="EnginePool{T}"/>; this class only supplies
/// the Sortformer factory. Registered in the diar worker's DI, not the API's, because a worker process owns
/// its engines.</summary>
public sealed class DiarEnginePool : IDiarEnginePool
{
    private readonly EnginePool<ISortformerEngine> _pool = new();

    public ISortformerEngine GetOrCreateEngine(DiarModelDefinition model, string modelPath)
    {
        return _pool.GetOrCreate($"{model.Engine}:{model.Name}", () => CreateEngine(modelPath));
    }

    public IReadOnlyDictionary<string, DateTime> GetLoadedEngines() => _pool.GetLoadedEngines();

    public bool TryReleaseEngine(string engineKey) => _pool.TryReleaseEngine(engineKey);

    private static ISortformerEngine CreateEngine(string modelPath)
    {
        // The hosted checkpoint ships no model_config.yaml, so the defaults are the checkpoint values.
        return SortformerEngine.LoadFile(modelPath, new SortformerModelConfig());
    }

    public void Dispose() => _pool.Dispose();
}
