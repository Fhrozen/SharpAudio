// wiki: music#generator-and-pooling
using SharpAudio.Core.Models;

namespace SharpAudio.Core.Services.Music;

/// <summary>Pool contract so the generator can be tested without loading ONNX.</summary>
public interface IMusicEnginePool : IIdleTracking, IDisposable
{
    IMusicEngine GetOrCreateEngine(MusicModelDefinition model, string modelDirectory);
}

/// <summary>Pool of <see cref="IMusicEngine"/> instances, one per model, built lazily from the bundle
/// directory and released when idle. The storage is the shared <see cref="EnginePool{T}"/>; this class
/// supplies the music engine factory. The tokenizer path is fixed because the bundle layout is fixed —
/// it matches the asset list the catalog declares.</summary>
public sealed class MusicEnginePool : IMusicEnginePool
{
    public const string TokenizerRelativePath = "tokenizer/tokenizer.json";

    private readonly EnginePool<IMusicEngine> _pool = new();

    public IMusicEngine GetOrCreateEngine(MusicModelDefinition model, string modelDirectory)
    {
        return _pool.GetOrCreate($"{model.Engine}:{model.Name}", () => CreateEngine(model, modelDirectory));
    }

    public IReadOnlyDictionary<string, DateTime> GetLoadedEngines() => _pool.GetLoadedEngines();

    public bool TryReleaseEngine(string engineKey) => _pool.TryReleaseEngine(engineKey);

    private static IMusicEngine CreateEngine(MusicModelDefinition model, string modelDirectory)
    {
        var tokenizer = GemmaBpeTokenizer.FromFile(Path.Combine(modelDirectory, TokenizerRelativePath));
        return new StableAudioEngine(modelDirectory, tokenizer);
    }

    public void Dispose() => _pool.Dispose();
}
