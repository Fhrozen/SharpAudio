// wiki: music#engine
using System.Text.Json;

namespace SharpAudio.Core.Services.Music;

/// <summary>
/// The bundle's own <c>config.json</c>: the shapes the engine needs, plus the ONNX file for each graph,
/// taken from the manifest's <c>model</c> field rather than hardcoded. Schedule constants live in
/// <see cref="MusicSchedule"/>, which is the committed parity source; this is the shape half.
/// </summary>
public sealed class MusicBundleConfig
{
    public int SampleRate { get; init; }
    public int IoChannels { get; init; }
    public int DownsamplingRatio { get; init; }
    public int CondDim { get; init; }
    public int TextMaxLength { get; init; }
    public int CrossAttnSeqLen { get; init; }
    public int AudioAlign { get; init; }
    public int DefaultSeconds { get; init; }
    public int DefaultSteps { get; init; }

    /// <summary>Audio channels the decoder emits, i.e. the stereo width of the output.</summary>
    public int AudioChannels { get; init; }

    /// <summary>Seconds the number conditioner accepts; a duration outside it is clamped before the graph
    /// sees it.</summary>
    public int MinSeconds { get; init; }
    public int MaxSeconds { get; init; }

    /// <summary>Graph name to ONNX file name, relative to the bundle.</summary>
    public required IReadOnlyDictionary<string, string> GraphFiles { get; init; }

    public static MusicBundleConfig LoadFile(string path)
    {
        var document = JsonDocument.Parse(File.ReadAllText(path));
        var root = document.RootElement;

        var graphs = new Dictionary<string, string>();
        foreach (var graph in root.GetProperty("graphs").EnumerateObject())
        {
            // The manifest names the graph it belongs to, so the ONNX file is derived from it rather
            // than assumed.
            graphs[graph.Name] = graph.Value.GetProperty("manifest").GetString()!
                .Replace("_chunks.json", ".onnx");
        }

        return new MusicBundleConfig
        {
            SampleRate = root.GetProperty("sample_rate").GetInt32(),
            IoChannels = root.GetProperty("io_channels").GetInt32(),
            DownsamplingRatio = root.GetProperty("downsampling_ratio").GetInt32(),
            CondDim = root.GetProperty("cond_dim").GetInt32(),
            TextMaxLength = root.GetProperty("text_max_length").GetInt32(),
            CrossAttnSeqLen = root.GetProperty("cross_attn_seq_len").GetInt32(),
            AudioAlign = root.GetProperty("audio_align").GetInt32(),
            DefaultSeconds = root.GetProperty("default_seconds").GetInt32(),
            DefaultSteps = root.GetProperty("default_steps").GetInt32(),
            AudioChannels = root.GetProperty("graphs").GetProperty("decoder")
                .GetProperty("audio_channels").GetInt32(),
            MinSeconds = root.GetProperty("graphs").GetProperty("number_conditioner")
                .GetProperty("min_val").GetInt32(),
            MaxSeconds = root.GetProperty("graphs").GetProperty("number_conditioner")
                .GetProperty("max_val").GetInt32(),
            GraphFiles = graphs,
        };
    }
}
