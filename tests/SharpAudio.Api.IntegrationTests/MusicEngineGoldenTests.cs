// wiki: testing#music-golden-tests
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SharpAudio.Core.Models;
using SharpAudio.Core.Services.Music;
using Xunit;

namespace SharpAudio.Api.IntegrationTests;

/// <summary>
/// Golden parity for the two sampler semantics the C# engine depends on, run against the real DiT graph.
/// Expectations come from <c>tools/music/spike_golden_values.py</c>, which pins the session to one
/// intra-op thread so reduction order cannot change the bits — without that the checksums are not
/// reproducible from C#.
/// <para>
/// <c>t</c> is the raw noise fraction in [0,1], established structurally: the graph feeds it straight
/// into a sinusoidal time embedding (Unsqueeze, Mul by an exponent table, Cos, Concat with the sine
/// half), so a logsnr value would have to be converted before it could be used. The two checksums below
/// prove the readings are distinguishable, so a sampler that passes logsnr directly fails.
/// </para>
/// <para>
/// <c>padding_mask</c> True means the latent position is valid and kept. The graph output cannot settle
/// polarity by itself — rotary position embeddings make rows position-dependent even with constant
/// input — so it was settled by exposing the node that consumes the cast mask: a gated position
/// contributes exactly zero there, a kept position does not. Here the convention is pinned by
/// construction: the C# mask builder produces True = valid, so its output must match the all-valid
/// golden, and a single-valid-position mask must match the single-position golden. An inverted builder
/// would match the all-masked golden instead.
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
            (0.956893f, "50b6a063e14c1e46"),
            (0.925137f, "8b2b211167a99794"),
            (0.873091f, "c2550db33540ef76"),
            (0.792959f, "49ce365d3a3a6704"),
            (0.680733f, "d070cbe21355275c"),
            (0.542752f, "ee41435b7bb5ba90"),
            (0.397885f, "ff45977825aff5e6"),
            (0.268941f, "e750286dda2721ed"),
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
        Assert.Equal("67d56b2252895201", asLogsnr);
        Assert.NotEqual(raw, asLogsnr);
    }

    [SkippableFact]
    public void Padding_mask_true_keeps_a_position()
    {
        Skip.IfNot(Support.MusicModelGate.IsBundleEnabled(Bundle), Support.MusicModelGate.BundleSkipReason);

        using var session = OpenDiT();

        // Built by the engine's own mask builder, so this asserts the convention it uses.
        Assert.Equal("c6bb5c4466f0791d", Run(session, 0.5f, MusicSampler.PaddingMask(LatentLength, LatentLength)));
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
