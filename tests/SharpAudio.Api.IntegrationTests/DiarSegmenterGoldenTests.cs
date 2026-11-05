// wiki: testing#sortformer-golden-tests
using System.Globalization;
using SharpAudio.Core.Options;
using SharpAudio.Core.Services;
using SharpAudio.Core.Services.Diar;
using Xunit;

namespace SharpAudio.Api.IntegrationTests;

/// <summary>
/// Golden parity for <c>DiarSegmenter</c> on the 60 s AMI fixture, run through the engine's own frontend
/// so the whole C# path is exercised. Expectations come from the reference segmentation in
/// <c>out_refs/NeMo-Speech.cpp/src/asr/diar/diar_pipeline.cpp</c> applied to the probabilities the pinned
/// one-thread session produces, so the checksums depend on reduction order.
/// <para>
/// The segment list is exact rather than approximate: the probabilities themselves differ from NeMo's
/// torch run by ~1e-6 (float32 vs double accumulation in the frontend), but every segment boundary sits
/// far from the onset/offset thresholds, so the same 23 segments survive. The reference transcript in
/// <c>test_files/diar/ami_en2002d_2132.json</c> is not asserted against, since the model's own turn-taking
/// differs from the human annotation on a few short overlaps.
/// </para>
/// </summary>
public sealed class DiarSegmenterGoldenTests
{
    private static string Checksum(string text) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(text)))[..16];

    private static string F9(double value) => value.ToString("F9", CultureInfo.InvariantCulture);

    private static Microsoft.ML.OnnxRuntime.InferenceSession OpenGraph() => new(
        Path.Combine(Support.DiarModelGate.ModelDirectory!, "sortformer_v2.onnx"),
        new Microsoft.ML.OnnxRuntime.SessionOptions { IntraOpNumThreads = 1 });

    [SkippableFact]
    public void Fixture_segments_match_the_reference_postprocessing()
    {
        Skip.IfNot(Support.DiarModelGate.IsEnabled, Support.DiarModelGate.SkipReason);

        var samples = WavAudioUtils.ReadMonoFloat(File.ReadAllBytes(Support.DiarModelGate.FixturePath!), 16000);
        var config = new SortformerModelConfig();
        using var predictor = new OnnxSortformerPredictor(OpenGraph(), config);
        using var engine = new SortformerEngine(predictor, config);
        var probs = engine.Probs(samples);

        var segments = DiarSegmenter.Segment(probs, config.FrameMs, new DiarSegmentationOptions());

        Assert.Equal(23, segments.Count);
        Assert.Equal("caf8708ec9a20a9f", Checksum(string.Join("\n",
            segments.Select(s => $"{F9(s.Start)},{F9(s.End)},{s.Speaker}"))));

        // The first turn, and the two overlapping turns at the end where the last segment is clamped
        // to the duration of the audio instead of extending by padOffset.
        Assert.Equal(0.651, segments[0].Start, 9);
        Assert.Equal(2.079, segments[0].End, 9);
        Assert.Equal(0, segments[0].Speaker);
        Assert.Equal(57.371, segments[21].Start, 9);
        Assert.Equal(60.0, segments[21].End, 9);
        Assert.Equal(1, segments[21].Speaker);
        Assert.Equal(59.451, segments[22].Start, 9);
        Assert.Equal(60.0, segments[22].End, 9);
        Assert.Equal(2, segments[22].Speaker);
    }

    [SkippableFact]
    public void Fixture_mean_argmax_speaker_matches_the_reference()
    {
        Skip.IfNot(Support.DiarModelGate.IsEnabled, Support.DiarModelGate.SkipReason);

        var samples = WavAudioUtils.ReadMonoFloat(File.ReadAllBytes(Support.DiarModelGate.FixturePath!), 16000);
        var config = new SortformerModelConfig();
        using var predictor = new OnnxSortformerPredictor(OpenGraph(), config);
        using var engine = new SortformerEngine(predictor, config);
        var probs = engine.Probs(samples);

        var segments = DiarSegmenter.Segment(probs, config.FrameMs, new DiarSegmentationOptions());
        var reassigned = DiarSegmenter.AssignSpeakers(segments, probs, config.FrameMs);

        Assert.Equal("922e7d14c9de95cd", Checksum(string.Join("\n", reassigned.Select(s => s.Speaker))));

        // Mean-argmax does not always agree with the per-speaker hysteresis: the two short overlaps where
        // another speaker dominates the padded span are reassigned, which is why the reference postprocessing
        // re-derives the speaker rather than trusting the segment's own column.
        Assert.Equal(2, segments[9].Speaker);
        Assert.Equal(1, reassigned[9].Speaker);
        Assert.Equal(2, segments[22].Speaker);
        Assert.Equal(1, reassigned[22].Speaker);
        Assert.Equal(segments.Select(s => s.Start), reassigned.Select(s => s.Start));
        Assert.Equal(segments.Select(s => s.End), reassigned.Select(s => s.End));
    }
}
