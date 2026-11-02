// wiki: music#model-catalog
using SharpAudio.Core.Models;
using SharpAudio.Core.Services;

namespace SharpAudio.Core.Services.Music;

public interface IMusicModelCatalog : IModelLookup<MusicModelDefinition>
{
}

/// <summary>Music model catalog: reads the "musicModels" section of config.json so a bundle swap needs
/// no code change. Storage and lookup come from <see cref="ModelCatalogBase{T}"/>. A music model is a
/// directory of graphs rather than a single file, so its assets are the files a session needs: the four
/// graphs, the external data each one references, the tokenizer and the license texts.</summary>
public sealed class MusicModelCatalog : ModelCatalogBase<MusicModelDefinition>, IMusicModelCatalog
{
    public MusicModelCatalog() : this((string?)null)
    {
    }

    /// <summary>Optional explicit config path; otherwise MODEL_CONFIG_PATH or the default config.json.</summary>
    public MusicModelCatalog(string? configPath) : base(ResolveModels(configPath))
    {
    }

    private static IReadOnlyList<MusicModelDefinition> ResolveModels(string? configPath)
    {
        var configured = LoadConfiguredModels(configPath);
        return configured.Count > 0 ? configured : GetDefaultModels();
    }

    private static IReadOnlyList<MusicModelDefinition> LoadConfiguredModels(string? configPath)
    {
        var json = ModelCatalogConfigReader.Read(
            configPath ?? Environment.GetEnvironmentVariable("MODEL_CONFIG_PATH"), "music");
        if (json is null)
        {
            return [];
        }

        var parsed = ModelCatalogConfigReader.Deserialize<MusicModelCatalogConfig>(json);
        return [.. parsed?.MusicModels?.Where(m => !string.IsNullOrWhiteSpace(m.Name)) ?? []];
    }

    private static IReadOnlyList<MusicModelDefinition> GetDefaultModels() =>
    [
        new()
        {
            Name = "stable-audio-3-small-music",
            DisplayName = "Stable Audio 3 Small Music",
            Description = "Stability AI Stable Audio 3 small music model (int4 ONNX, four graphs, " +
                          "Gemma text encoder). Used under the Stability AI Community License; the text " +
                          "encoder is subject to the Gemma Terms of Use.",
            Engine = "stable-audio",
            ModelPath = "",
            SupportedLanguages = [],
            Assets = [.. DefaultPaths.Select(p => new ModelAsset { RelativePath = p, Url = $"{Repo}/resolve/main/{p}" })]
        }
    ];

    private static readonly string Repo = "https://huggingface.co/lsb/stable-audio-3-small-music-onnx";

    /// <summary>What a session needs, verified by loading each graph from a scratch directory: the graph
    /// file plus the external data its initializers reference. The `*_chunks.json` manifests are not read
    /// at runtime, so they are not assets. The license texts are here because attribution ships with the
    /// bundle.</summary>
    private static readonly string[] DefaultPaths =
    [
        "config.json",
        "tokenizer/tokenizer.json",
        "onnx/text_encoder_q4.onnx",
        "onnx/text_encoder_q4_chunk_0.data",
        "onnx/text_encoder_q4_chunk_1.data",
        "onnx/text_encoder_q4_chunk_2.data",
        "onnx/dit_q4.onnx",
        "onnx/dit_q4_chunk_0.data",
        "onnx/dit_q4_chunk_1.data",
        "onnx/dit_q4_chunk_2.data",
        "onnx/dit_q4_chunk_3.data",
        "onnx/decoder_q4.onnx",
        "onnx/decoder_q4_chunk_0.data",
        "onnx/number_conditioner.onnx",
        "LICENSE.md",
        "LICENSE_GEMMA.md",
        "NOTICE",
    ];

    private sealed class MusicModelCatalogConfig
    {
        public IReadOnlyList<MusicModelDefinition> MusicModels { get; init; } = [];
    }
}
