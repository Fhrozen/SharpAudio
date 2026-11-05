// wiki: testing#sortformer-golden-tests
using Microsoft.ML.OnnxRuntime;
using SharpAudio.Core.Services;
using SharpAudio.Core.Services.Diar;
using Xunit;

namespace SharpAudio.Api.IntegrationTests;

/// <summary>
/// Golden parity for the exported Sortformer graph against the 60 s AMI fixture, run through the engine's
/// own frontend so the whole C# path is exercised. Expectations come from <c>tools/diar/gate_onnx.py</c>,
/// which pins the session to one intra-op thread — the committed checksums depend on reduction order.
/// <para>
/// The graph-level parity is approximate rather than exact: NeMo's <c>FilterbankFeatures</c> accumulates in
/// float32 tensors while the reference and C# accumulate in double, which leaves about 2e-4 on log-mel and
/// shows up as ~1e-6 on the probabilities. The frontend checksum itself is exact against
/// <c>tools/diar/mel_reference.py</c>, so the two are asserted separately.
/// </para>
/// </summary>
public sealed class SortformerEngineGoldenTests
{
    private static string Checksum(IEnumerable<float> values)
    {
        var bytes = new List<byte>();
        foreach (var value in values)
        {
            bytes.AddRange(BitConverter.GetBytes(value));
        }

        return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes.ToArray()))[..16];
    }

    private static string Checksum(IEnumerable<IEnumerable<float>> rows) => Checksum(rows.SelectMany(r => r));

    private static InferenceSession OpenGraph() => new(
        Path.Combine(Support.DiarModelGate.ModelDirectory!, "sortformer_v2.onnx"),
        new Microsoft.ML.OnnxRuntime.SessionOptions { IntraOpNumThreads = 1 });

    [SkippableFact]
    public void Fixture_frontend_matches_the_reference_and_the_graph_produces_the_golden_probs()
    {
        Skip.IfNot(Support.DiarModelGate.IsEnabled, Support.DiarModelGate.SkipReason);

        var samples = WavAudioUtils.ReadMonoFloat(File.ReadAllBytes(Support.DiarModelGate.FixturePath!), 16000);
        Assert.Equal(960000, samples.Length);
        Assert.Equal("96858fdcf0c8854f", Checksum(samples));

        var config = new SortformerModelConfig();
        using var predictor = new OnnxSortformerPredictor(OpenGraph(), config);
        using var engine = new SortformerEngine(predictor, config);
        var probs = engine.Probs(samples);

        Assert.Equal(750, probs.Length);
        Assert.Equal(4, probs[0].Length);
        Assert.Equal("d941ce4fe2400257", Checksum(probs));

        // Mean per speaker, as the reference reports it. Compared rounded, because summing float32 in a
        // different order moves the last digit.
        var means = new[] { 0.265323, 0.257255, 0.108369, 0.000717 };
        for (var s = 0; s < 4; s++)
        {
            Assert.Equal(means[s], probs.Sum(r => r[s]) / probs.Length, 6);
        }
    }

    [SkippableFact]
    public void Graph_transposes_the_mel_and_uses_the_frame_count_not_the_band_count()
    {
        Skip.IfNot(Support.DiarModelGate.IsEnabled, Support.DiarModelGate.SkipReason);

        // A ramp mel keeps rows distinguishable, so a predictor that failed to transpose, or that passed
        // n_mels as features_length, would produce a different checksum.
        var mel = new float[64][];
        for (var f = 0; f < mel.Length; f++)
        {
            var row = new float[128];
            for (var m = 0; m < row.Length; m++)
            {
                row[m] = (float)((f * 13 + m) % 251 / 251.0);
            }

            mel[f] = row;
        }

        using var predictor = new OnnxSortformerPredictor(OpenGraph(), new SortformerModelConfig());
        var probs = predictor.Predict(mel);

        Assert.Equal(8, probs.Length);
        Assert.Equal("383fc26fbf6e8edd", Checksum(probs));
    }
}
