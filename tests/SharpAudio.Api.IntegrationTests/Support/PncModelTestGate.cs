// wiki: testing#integration-tests
using SharpAudio.Core.Models;

namespace SharpAudio.Api.IntegrationTests.Support;

/// <summary>Opt-in gate for the golden PnC tests, which need the real assets: PNC_TOKENIZER_MODEL for
/// the <c>spe_32k_lc_en.model</c> file alone, PNC_MODEL_DIR for the whole bundle.</summary>
public static class PncModelTestGate
{
    public static string? ModelPath => Environment.GetEnvironmentVariable("PNC_TOKENIZER_MODEL");

    public static string? ModelDirectory => Environment.GetEnvironmentVariable("PNC_MODEL_DIR");

    public static bool IsEnabled => !string.IsNullOrEmpty(ModelPath) && File.Exists(ModelPath);

    public static bool IsBundleEnabled(PncModelDefinition model) =>
        ModelDirectory is string dir &&
        File.Exists(Path.Combine(dir, model.ConfigPath)) &&
        File.Exists(Path.Combine(dir, model.TokenizerPath)) &&
        File.Exists(Path.Combine(dir, model.OnnxPath));

    public const string SkipReason =
        "Skipped by default: needs the real SentencePiece .model asset. Set PNC_TOKENIZER_MODEL to the " +
        "path of spe_32k_lc_en.model to opt in.";

    public const string BundleSkipReason =
        "Skipped by default: needs the real PnC bundle. Set PNC_MODEL_DIR to the directory holding the " +
        "config.yaml, .model and .onnx named by the catalog entry to opt in.";
}
