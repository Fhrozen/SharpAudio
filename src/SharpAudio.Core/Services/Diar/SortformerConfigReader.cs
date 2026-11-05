// wiki: diarization#model-config
namespace SharpAudio.Core.Services.Diar;

/// <summary>Reads the subset of the checkpoint's model_config.yaml the engine uses: scalar keys inside
/// the preprocessor, encoder and sortformer_modules blocks. Full YAML is not needed and no YAML
/// dependency is added.</summary>
public static class SortformerConfigReader
{
    public static SortformerModelConfig LoadFile(string path) => Parse(File.ReadAllText(path));

    public static SortformerModelConfig Parse(string yaml)
    {
        var config = new SortformerModelConfig();
        var values = new Dictionary<string, string>();
        var block = "";

        foreach (var raw in yaml.Split('\n'))
        {
            var line = StripComment(raw);
            if (line.Trim().Length == 0)
            {
                continue;
            }

            var trimmed = line.Trim();
            if (!trimmed.Contains(':'))
            {
                continue;
            }

            var key = trimmed[..trimmed.IndexOf(':')].Trim();
            var value = trimmed[(trimmed.IndexOf(':') + 1)..].Trim();

            if (value.Length == 0)
            {
                block = line.StartsWith(" ") ? block : key;
                continue;
            }

            // A key is only read from the block that owns it, so the duplicated sample_rate,
            // window_stride, subsampling_factor and num_spks in the dataset blocks do not win.
            if (block is "" or "preprocessor" or "encoder" or "sortformer_modules")
            {
                values[key] = value;
            }
        }

        return new SortformerModelConfig
        {
            SampleRate = Int(values, "sample_rate", config.SampleRate),
            NMels = Int(values, "features", config.NMels),
            NFft = Int(values, "n_fft", config.NFft),
            WindowSize = Double(values, "window_size", config.WindowSize),
            WindowStride = Double(values, "window_stride", config.WindowStride),
            Normalize = values.TryGetValue("normalize", out var normalize) ? normalize : config.Normalize,
            Dither = Double(values, "dither", config.Dither),
            Preemphasis = Float(values, "preemph", config.Preemphasis),
            SubsamplingFactor = Int(values, "subsampling_factor", config.SubsamplingFactor),
            PosEmbMaxLen = Int(values, "pos_emb_max_len", config.PosEmbMaxLen),
            NumSpks = Int(values, "num_spks", config.NumSpks),
        };
    }

    private static int Int(Dictionary<string, string> values, string key, int fallback) =>
        values.TryGetValue(key, out var value) ? int.Parse(value) : fallback;

    private static double Double(Dictionary<string, string> values, string key, double fallback) =>
        values.TryGetValue(key, out var value) ? double.Parse(value, System.Globalization.CultureInfo.InvariantCulture) : fallback;

    private static float Float(Dictionary<string, string> values, string key, float fallback) =>
        values.TryGetValue(key, out var value) ? float.Parse(value, System.Globalization.CultureInfo.InvariantCulture) : fallback;

    private static string StripComment(string line)
    {
        var hash = line.IndexOf('#');
        return hash < 0 ? line : line[..hash];
    }
}
