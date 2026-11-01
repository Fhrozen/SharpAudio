// wiki: testing#integration-tests
using SharpAudio.Core.Models;

namespace SharpAudio.Api.IntegrationTests.Support;

/// <summary>Opt-in gate for the golden music tests, which need the real multi-graph bundle:
/// MUSIC_MODEL_DIR for the directory holding config.json and the four ONNX graphs. Skipped when unset,
/// so nothing is downloaded or committed.</summary>
public static class MusicModelGate
{
    public static string? ModelDirectory => Environment.GetEnvironmentVariable("MUSIC_MODEL_DIR");

    public static bool IsBundleEnabled(MusicModelDefinition model) =>
        ModelDirectory is string dir &&
        model.Assets.All(asset => File.Exists(Path.Combine(dir, asset.RelativePath)));

    public const string BundleSkipReason =
        "Skipped by default: needs the real Stable Audio bundle. Set MUSIC_MODEL_DIR to the directory " +
        "holding config.json and the four ONNX graphs named by the catalog entry to opt in.";
}
