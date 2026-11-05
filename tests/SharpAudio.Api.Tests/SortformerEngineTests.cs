// wiki: testing#unit-tests
using SharpAudio.Core.Services.Diar;

namespace SharpAudio.Api.Tests;

/// <summary>
/// Golden parity for the Sortformer engine's frontend and normalization, asserted without ONNX: the graph
/// is replaced by a fake predictor so the test only exercises what C# controls. Constants come from
/// <c>tools/diar/mel_reference.py</c> for the same deterministic ramp inputs. Peak normalization has to be
/// computed in float32 because NeMo's <c>process_signal</c> scales a float32 tensor, so the scale is
/// asserted as a value as well as through the sample checksum.
/// </summary>
public sealed class SortformerEngineTests
{
    private static readonly SortformerModelConfig Config = new();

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

    private static float[] Ramp(int count, int mult = 7919)
    {
        var samples = new float[count];
        for (var i = 0; i < count; i++)
        {
            samples[i] = (float)((i * mult % 251) / 251.0 - 0.5);
        }

        return samples;
    }

    // Fake graph: records the mel it was handed and returns one row per subsampled frame, so the test can
    // assert both the frontend output and the frame aggregation the engine relies the graph to do.
    private sealed class FakePredictor : ISortformerPredictor
    {
        public float[][]? LastMel { get; private set; }

        public int SubsamplingFactor { get; init; } = 8;

        public float[][] Predict(float[][] mel)
        {
            LastMel = mel;

            var outFrames = mel.Length / SubsamplingFactor;
            var rows = new float[outFrames][];
            for (var f = 0; f < outFrames; f++)
            {
                var row = new float[4];
                for (var s = 0; s < 4; s++)
                {
                    row[s] = mel[f * SubsamplingFactor][s];
                }

                rows[f] = row;
            }

            return rows;
        }
    }

    [Fact]
    public void Peak_normalization_matches_NeMo_float32_arithmetic()
    {
        var samples = Ramp(3200);
        var normalized = SortformerEngine.PeakNormalize(samples);

        Assert.Equal("7e87d04dbb6a403c", Checksum(normalized));
        Assert.Equal(2.01200795173645f, normalized[0] / samples[0], 5);
    }

    [Fact]
    public void Engine_feeds_the_graph_the_peak_normalized_centred_mel()
    {
        var predictor = new FakePredictor();
        using var engine = new SortformerEngine(predictor, Config);

        var probs = engine.Probs(Ramp(3200));

        Assert.Equal("ffffb4f51b06cc09", Checksum(predictor.LastMel!));
        Assert.Equal(20, predictor.LastMel!.Length);
        Assert.Equal(128, predictor.LastMel![0].Length);

        // The 80 ms aggregation happens inside the graph, so the engine sees one row per output frame.
        Assert.Equal(2, probs.Length);
        Assert.Equal(4, probs[0].Length);
    }

    [Fact]
    public void Audio_longer_than_the_graph_limit_is_rejected_with_a_clear_error()
    {
        var capped = Config with { PosEmbMaxLen = 4 };
        using var engine = new SortformerEngine(new FakePredictor(), capped);

        var error = Assert.Throws<InvalidOperationException>(() => engine.Probs(Ramp(6400)));
        Assert.Contains("40 mel frames", error.Message);
        Assert.Contains("limit of 32", error.Message);
        Assert.Contains("0.32 s", error.Message);
    }

    [Fact]
    public void Audio_at_the_graph_limit_is_accepted()
    {
        var capped = Config with { PosEmbMaxLen = 4 };
        using var engine = new SortformerEngine(new FakePredictor(), capped);

        Assert.Equal(4, engine.Probs(Ramp(32 * 160)).Length);
    }
}
