// wiki: diarization#model-catalog
using SharpAudio.Core.Models;
using SharpAudio.Core.Services;

namespace SharpAudio.Core.Services.Diar;

public interface IDiarModelCatalog : IModelLookup<DiarModelDefinition>
{
}

/// <summary>Diarization model catalog: reads the "diarModels" section of config.json so a checkpoint swap
/// needs no code change. Storage and lookup come from <see cref="ModelCatalogBase{T}"/>; this class adds
/// the default-model fallback for an empty name. The default name is the cache directory the model files
/// are hosted in, so <c>EnsureModelAsync</c> resolves to the same path the gated tests use.</summary>
public sealed class DiarModelCatalog : ModelCatalogBase<DiarModelDefinition>, IDiarModelCatalog
{
    private readonly DiarModelDefinition _defaultModel;

    public DiarModelCatalog() : this((string?)null)
    {
    }

    /// <summary>Optional explicit config path; otherwise MODEL_CONFIG_PATH or the default config.json.</summary>
    public DiarModelCatalog(string? configPath) : this(ResolveModels(configPath))
    {
    }

    private DiarModelCatalog(IReadOnlyList<DiarModelDefinition> models) : base(models)
    {
        _defaultModel = models[0];
    }

    private static IReadOnlyList<DiarModelDefinition> ResolveModels(string? configPath)
    {
        var configured = LoadConfiguredModels(configPath);
        return configured.Count > 0 ? configured : GetDefaultModels();
    }

    /// <summary>Resolves a model by name; an empty name falls back to the default model.</summary>
    public override bool TryGetModel(string modelName, out DiarModelDefinition? model)
    {
        if (string.IsNullOrWhiteSpace(modelName))
        {
            model = _defaultModel;
            return true;
        }

        return base.TryGetModel(modelName, out model);
    }

    private static IReadOnlyList<DiarModelDefinition> LoadConfiguredModels(string? configPath)
    {
        var json = ModelCatalogConfigReader.Read(
            configPath ?? Environment.GetEnvironmentVariable("MODEL_CONFIG_PATH"), "Diar");
        if (json is null)
        {
            return [];
        }

        var parsed = ModelCatalogConfigReader.Deserialize<DiarModelCatalogConfig>(json);
        return [.. parsed?.DiarModels?.Where(m => !string.IsNullOrWhiteSpace(m.Name)) ?? []];
    }

    private static IReadOnlyList<DiarModelDefinition> GetDefaultModels() =>
    [
        new DiarModelDefinition
        {
            Name = "diar-checkpoint",
            DisplayName = "Sortformer v2",
            Description = "Offline streaming Sortformer v2 diarization model (ONNX, 4 speakers).",
            Engine = "sortformer",
            ModelPath = "sortformer_v2.onnx",
            MaxSpeakers = 4,
        },
    ];

    private sealed class DiarModelCatalogConfig
    {
        public IReadOnlyList<DiarModelDefinition> DiarModels { get; init; } = [];
    }
}
