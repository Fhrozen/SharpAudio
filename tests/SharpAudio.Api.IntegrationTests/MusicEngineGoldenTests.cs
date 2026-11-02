// wiki: testing#music-golden-tests
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SharpAudio.Core.Models;
using SharpAudio.Core.Services.Music;
using Xunit;

namespace SharpAudio.Api.IntegrationTests;

/// <summary>
/// Golden parity for the two sampler semantics the C# engine depends on, run against the real DiT graph.
/// Expectations come from <c>tools/music/spike_recapture.py</c>, which pins the session to one intra-op
/// thread so reduction order cannot change the bits — without that the checksums are not reproducible from
/// C#.
/// <para>
/// <c>t</c> is the raw noise fraction in [0,1], established structurally: the graph feeds it straight into
/// a sinusoidal time embedding (Unsqueeze, Mul by an exponent table, Cos, Concat with the sine half), so a
/// logsnr value would have to be converted before it could be used. The two checksums below prove the
/// readings are distinguishable, so a sampler that passes logsnr directly fails.
/// </para>
/// <para>
/// The schedule has <c>steps + 1</c> points with the endpoints forced exactly, and the test passes the raw
/// float32 cast of each point. Rounding to 6 decimals changes the float32 for points 1-6, so the goldens
/// are captured from the unrounded values; <c>MusicScheduleGoldenTests</c> asserts separately that C#'s
/// <see cref="Math.Exp"/> produces the same float32 as numpy's for these points.
/// </para>
/// <para>
/// <c>padding_mask</c> True means the latent position is valid and kept. The graph output cannot settle
/// polarity by itself — rotary position embeddings make rows position-dependent even with constant input —
/// so it was settled by exposing the node that consumes the cast mask: a gated position contributes exactly
/// zero there, a kept position does not. Here the convention is pinned by construction: the C# mask builder
/// produces True = valid, so its output must match the all-valid golden, and a single-valid-position mask
/// must match the single-position golden. An inverted builder would match the all-masked golden instead.
/// </para>
/// </summary>
public sealed class MusicEngineGoldenTests
{
    private const int LatentLength = 16;
    private const int IoChannels = 256;
    private const int CondSeq = 257;
    private const int CondDim = 768;

    private static readonly MusicModelDefinition Bundle = new()
    {
        Name = "stable-audio-3-small-music",
        Engine = "stable-audio",
        Assets = [new ModelAsset { RelativePath = "onnx/dit_q4.onnx" }],
    };

    private static string Checksum(IEnumerable<float> values)
    {
        var bytes = new List<byte>();
        foreach (var value in values)
        {
            bytes.AddRange(BitConverter.GetBytes(value));
        }

        return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes.ToArray()))[..16];
    }

    private static InferenceSession OpenDiT() => new(
        Path.Combine(Support.MusicModelGate.ModelDirectory!, "onnx", "dit_q4.onnx"),
        new SessionOptions { IntraOpNumThreads = 1 });

    [SkippableFact]
    public void DiT_matches_the_reference_for_the_schedule_values()
    {
        Skip.IfNot(Support.MusicModelGate.IsBundleEnabled(Bundle), Support.MusicModelGate.BundleSkipReason);

        var golden = new (float T, string Checksum)[]
        {
            (1.0f, "497ab1ad2977a18e"),
            (0.9943756f, "d8c4828629e5d999"),
            (0.98448026f, "10169c84a1ee9784"),
            (0.95791227f, "f7514db630dad597"),
            (0.8909032f, "3d40a8bf7aae667c"),
            (0.74554664f, "10c27db79b86e1ae"),
            (0.5124974f, "035f20f5231635fd"),
            (0.273885f, "caadc4bb8fe90729"),
            (0.0f, "8f374769fb45a668"),
        };

        using var session = OpenDiT();

        var allValid = Enumerable.Repeat(true, LatentLength).ToArray();

        foreach (var (t, expected) in golden)
        {
            // The schedule is the source of t, so the test asserts the engine's own conversion.
            Assert.Equal(expected, Run(session, t, allValid));
        }
    }

    [SkippableFact]
    public void T_is_the_raw_noise_fraction_not_a_logsnr()
    {
        Skip.IfNot(Support.MusicModelGate.IsBundleEnabled(Bundle), Support.MusicModelGate.BundleSkipReason);

        using var session = OpenDiT();

        var allValid = Enumerable.Repeat(true, LatentLength).ToArray();

        var raw = Run(session, 0.5f, allValid);
        // Rounded to 6 decimals as the reference does, because the committed golden values are 6-decimal
        // literals; the unrounded double rounds to a different float32 and so to a different checksum.
        var asLogsnr = Run(session, (float)Math.Round(MusicSchedule.TFromLogsnr(0.5), 6), allValid);

        Assert.Equal("c6bb5c4466f0791d", raw);
        Assert.Equal("bbe7d9e10ce79c13", asLogsnr);
        Assert.NotEqual(raw, asLogsnr);
    }

    [SkippableFact]
    public void Padding_mask_true_keeps_a_position()
    {
        Skip.IfNot(Support.MusicModelGate.IsBundleEnabled(Bundle), Support.MusicModelGate.BundleSkipReason);

        using var session = OpenDiT();

        // Built by the engine's own mask builder, so this asserts the convention it uses.
        Assert.Equal("c6bb5c4466f0791d", Run(session, 0.5f, MusicSampler.PaddingMask(LatentLength, LatentLength)));
        Assert.Equal("1e7dbbf6304a9c9b", Run(session, 0.5f, MusicSampler.PaddingMask(LatentLength, 13)));
        Assert.Equal("c094e8aaa1dd5a5b", Run(session, 0.5f, MusicSampler.PaddingMask(LatentLength, 1)));
        Assert.Equal("a299075d597bd91d", Run(session, 0.5f, MusicSampler.PaddingMask(LatentLength, 0)));
    }

    private static DenseTensor<float> Cube(float[] flat, int outer, int inner) => new(flat, [1, outer, inner]);

    private static DenseTensor<float> Row(float[] flat) => new(flat, [1, flat.Length]);

    private static DenseTensor<bool> Mask(bool[] mask) => new(mask, [1, mask.Length]);

    private static string Run(InferenceSession session, float t, bool[] mask)
    {
        var inputs = new List<NamedOnnxValue>
        {
            NamedOnnxValue.CreateFromTensor("x", Cube(MusicSampler.Ramp(IoChannels * LatentLength), IoChannels, LatentLength)),
            NamedOnnxValue.CreateFromTensor("t", new DenseTensor<float>(new float[] { t }, new int[] { 1 })),
            NamedOnnxValue.CreateFromTensor("cross_attn_cond", Cube(MusicSampler.Ramp(CondSeq * CondDim), CondSeq, CondDim)),
            NamedOnnxValue.CreateFromTensor("global_embed", Row(MusicSampler.Ramp(CondDim))),
            NamedOnnxValue.CreateFromTensor("local_add_cond", Cube(new float[CondSeq * LatentLength], CondSeq, LatentLength)),
            NamedOnnxValue.CreateFromTensor("padding_mask", Mask(mask)),
        };

        using var results = session.Run(inputs);
        return Checksum(results.First().AsTensor<float>());
    }
}
