// wiki: testing#integration-tests
namespace SharpAudio.Api.IntegrationTests.Support;

/// <summary>Opt-in gate for the golden Sortformer tests, which need the exported graph and the audio
/// fixture: DIAR_MODEL_DIR for the directory holding sortformer_v2.onnx, DIAR_TEST_WAV for the 16 kHz
/// mono fixture. Skipped when unset, so nothing is downloaded or committed.</summary>
public static class DiarModelGate
{
    public static string? ModelDirectory => Environment.GetEnvironmentVariable("DIAR_MODEL_DIR");

    public static string? FixturePath => Environment.GetEnvironmentVariable("DIAR_TEST_WAV");

    public static bool IsEnabled =>
        ModelDirectory is string dir && File.Exists(Path.Combine(dir, "sortformer_v2.onnx")) &&
        FixturePath is string wav && File.Exists(wav);

    public const string SkipReason =
        "Skipped by default: needs the exported Sortformer graph and the audio fixture. Set DIAR_MODEL_DIR " +
        "to the directory holding sortformer_v2.onnx and DIAR_TEST_WAV to a 16 kHz mono WAV to opt in.";
}
