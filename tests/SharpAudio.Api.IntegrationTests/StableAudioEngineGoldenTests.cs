// wiki: testing#engine-golden-test
using SharpAudio.Api.IntegrationTests.Support;
using SharpAudio.Core.Models;
using SharpAudio.Core.Services.Music;
using SharpAudio.Core.Services.Pnc;
using System.Security.Cryptography;
using Xunit;

namespace SharpAudio.Api.IntegrationTests;

/// <summary>
/// Golden parity for the engine's stages, run through the engine's own methods at the smallest latent the
/// graph accepts (t_lat 16, valid 13, seconds 10). Expectations come from
/// <c>tools/music/spike_engine_goldens.py</c>, which pins every session to one intra-op thread.
/// <para>
/// Only the three graphs before the decoder are asserted by checksum. The decoder contains a live
/// <c>RandomNormalLike</c> node — its multiplier initializer is nonzero, so the term is not a no-op — and
/// repeated runs on the same session differ. What remains assertable is what its randomness cannot affect:
/// output length, values inside [-1, 1], and the zeroed padded tail. The clamp itself is asserted on a
/// deterministic input, which is the same code path the engine uses on real decoder output.
/// </para>
/// <para>
/// <c>t</c> is the raw float32 cast of the schedule point, not a 6-decimal literal: rounding changes the
/// float32 for points 1-6, so the goldens below are captured from the unrounded values. They hold only
/// while C#'s <see cref="Math.Exp"/> agrees with numpy's for these nine points, which
/// <c>MusicScheduleGoldenTests</c> asserts separately so a divergence names its own cause.
/// </para>
/// <para>
/// The noise source is injected as a ramp keyed on the call index (call 0 is the initial latent, call k is
/// the noise for step k), because numpy's PCG64 cannot be reproduced in C#.
/// </para>
/// <para>
/// Documented counter-golden from the reference: the same prompt with an all-ones attention mask gives
/// <c>77d7b6313eb5f0ad</c>, so the value asserted below only holds for the real mask the engine builds.
/// </para>
/// </summary>
public sealed class StableAudioEngineGoldenTests
{
    private const int LatentLength = 16;
    private const int ValidPositions = 13;
    private const int Seconds = 10;
    private const int Steps = 8;
    private const string Prompt = "a piano and strings over a slow beat";

    private static readonly MusicModelDefinition Bundle = new()
    {
        Name = "stable-audio-3-small-music",
        Engine = "stable-audio",
        Assets =
        [
            new ModelAsset { RelativePath = "config.json" },
            new ModelAsset { RelativePath = "tokenizer/tokenizer.json" },
            new ModelAsset { RelativePath = "onnx/text_encoder_q4.onnx" },
            new ModelAsset { RelativePath = "onnx/number_conditioner.onnx" },
            new ModelAsset { RelativePath = "onnx/dit_q4.onnx" },
            new ModelAsset { RelativePath = "onnx/decoder_q4.onnx" },
        ],
    };

    private static string Checksum(IEnumerable<float> values)
    {
        var bytes = new List<byte>();
        foreach (var value in values)
        {
            bytes.AddRange(BitConverter.GetBytes(value));
        }

        return Convert.ToHexStringLower(SHA256.HashData(bytes.ToArray()))[..16];
    }

    private static string ChecksumMask(bool[] mask) =>
        Checksum(mask.Select(v => v ? 1f : 0f));

    private static string Directory() => Support.MusicModelGate.ModelDirectory!;

    private static StableAudioEngine OpenEngine() =>
        new(Directory(), GemmaBpeTokenizer.FromFile(Path.Combine(Directory(), "tokenizer", "tokenizer.json")));

    /// <summary>Ramp keyed on the call index, so the committed values match the reference run.</summary>
    private sealed class RampNoiseSource : LatentNoiseSource
    {
        private int _calls;

        public void Next(Span<float> destination)
        {
            var values = MusicSampler.Ramp(destination.Length, _calls++);
            values.CopyTo(destination);
        }
    }

    [SkippableFact]
    public void Text_encoder_matches_the_reference_with_a_real_attention_mask()
    {
        Skip.IfNot(Support.MusicModelGate.IsBundleEnabled(Bundle), Support.MusicModelGate.BundleSkipReason);

        using var engine = OpenEngine();

        Assert.Equal("5ed91f16fb82ff93", Checksum(engine.EncodeText(Prompt)));
    }

    [SkippableFact]
    public void Condition_embedding_and_cross_attention_condition_match_the_reference()
    {
        Skip.IfNot(Support.MusicModelGate.IsBundleEnabled(Bundle), Support.MusicModelGate.BundleSkipReason);

        using var engine = OpenEngine();

        var features = engine.EncodeText(Prompt);
        var embedding = engine.ConditionEmbedding(Seconds);

        Assert.Equal("2e6bc9c327011869", Checksum(embedding));
        Assert.Equal("7f74f06515835127", Checksum(engine.BuildCrossAttnCond(features, embedding)));
    }

    [SkippableFact]
    public void Padding_mask_matches_the_reference_for_the_valid_positions()
    {
        Skip.IfNot(Support.MusicModelGate.IsBundleEnabled(Bundle), Support.MusicModelGate.BundleSkipReason);

        var mask = MusicSampler.PaddingMask(LatentLength, ValidPositions);

        Assert.Equal("4d0f0fa16a8ea4cb", ChecksumMask(mask));
        Assert.Equal(ValidPositions, mask.Count(v => v));
    }

    [SkippableFact]
    public void DiT_loop_matches_the_reference_step_by_step()
    {
        Skip.IfNot(Support.MusicModelGate.IsBundleEnabled(Bundle), Support.MusicModelGate.BundleSkipReason);

        using var engine = OpenEngine();

        var features = engine.EncodeText(Prompt);
        var embedding = engine.ConditionEmbedding(Seconds);
        var cond = engine.BuildCrossAttnCond(features, embedding);
        var mask = MusicSampler.PaddingMask(LatentLength, ValidPositions);

        var golden = new (string Dit, string X)[]
        {
            ("3c80a43940f66fef", "fe01c338fe896612"),
            ("34800bf7d78c9f9c", "6f746f3411f950bb"),
            ("916542b9022b93bc", "9fdaf811ed3e1d84"),
            ("c8a16fc0ac97fbeb", "4752851ad8493168"),
            ("16c36722f1cc3989", "3951adbe837116bf"),
            ("d78447fdf40838ce", "0f27889ca8f9e4f5"),
            ("a25aeab81aee8136", "1c04dce6163f1f27"),
            ("6f71dcc0334aea90", "4087c2e95b7f33cf"),
        };

        // The initial latent comes from the same source, so the call index matches the reference:
        // call 0 is the initial latent, call k is the noise for step k.
        var noise = new RampNoiseSource();
        var x = new float[engine.Config.IoChannels * LatentLength];
        noise.Next(x);
        var schedule = MusicSchedule.BuildSchedule(Steps);

        for (var step = 0; step < Steps; step++)
        {
            var ditOutput = engine.RunDiT(x, cond, embedding, mask, (float)schedule[step]);
            Assert.Equal(golden[step].Dit, Checksum(ditOutput));

            var noiseValues = new float[x.Length];
            noise.Next(noiseValues);
            x = MusicSampler.Step(x, ditOutput, (float)schedule[step], (float)schedule[step + 1], noiseValues);
            Assert.Equal(golden[step].X, Checksum(x));
        }

        // The same values, reached through the engine's own loop rather than step by step.
        var loopNoise = new RampNoiseSource();
        var loopX = new float[engine.Config.IoChannels * LatentLength];
        loopNoise.Next(loopX);
        loopX = engine.RunDiTLoop(loopX, cond, embedding, mask, Steps, loopNoise);
        Assert.Equal("4087c2e95b7f33cf", Checksum(loopX));
    }

    [SkippableFact]
    public void Clamp_and_interleave_match_the_reference_on_a_deterministic_input()
    {
        Skip.IfNot(Support.MusicModelGate.IsBundleEnabled(Bundle), Support.MusicModelGate.BundleSkipReason);

        using var engine = OpenEngine();

        var mask = MusicSampler.PaddingMask(LatentLength, ValidPositions);
        var samples = engine.Config.AudioChannels * LatentLength * engine.Config.DownsamplingRatio;

        Assert.Equal("d131d54f2997d3e2", Checksum(engine.BuildSamples(MusicSampler.Ramp(samples), mask)));

        // A constant outside the range forces clamping, so the test proves the clamp runs rather than
        // merely passing values through.
        var clamped = engine.BuildSamples(Enumerable.Repeat(2.0f, samples).ToArray(), mask);
        Assert.Equal("f2472cd2017ca63d", Checksum(clamped));
        Assert.Contains(1.0f, clamped);
        Assert.DoesNotContain(-1.0f, clamped);

        var negated = engine.BuildSamples(Enumerable.Repeat(-2.0f, samples).ToArray(), mask);
        Assert.Equal("265342a6c2642b30", Checksum(negated));
        Assert.Contains(-1.0f, negated);
    }

    [SkippableFact]
    public void Decoder_output_keeps_the_properties_its_randomness_cannot_affect()
    {
        Skip.IfNot(Support.MusicModelGate.IsBundleEnabled(Bundle), Support.MusicModelGate.BundleSkipReason);

        using var engine = OpenEngine();

        var features = engine.EncodeText(Prompt);
        var embedding = engine.ConditionEmbedding(Seconds);
        var cond = engine.BuildCrossAttnCond(features, embedding);
        var mask = MusicSampler.PaddingMask(LatentLength, ValidPositions);

        var latents = engine.RunDiTLoop(MusicSampler.Ramp(engine.Config.IoChannels * LatentLength),
                                        cond, embedding, mask, Steps, new RampNoiseSource());        var samples = engine.BuildSamples(engine.DecodeLatents(latents, LatentLength), mask);

        var ratio = engine.Config.DownsamplingRatio;
        var channels = engine.Config.AudioChannels;

        Assert.Equal(channels * LatentLength * ratio, samples.Length);
        Assert.All(samples, sample => Assert.InRange(sample, -1f, 1f));

        // The padded tail is zeroed by construction, so it is assertable even though the decoder is not.
        for (var position = ValidPositions; position < LatentLength; position++)
        {
            for (var channel = 0; channel < channels; channel++)
            {
                for (var offset = 0; offset < ratio; offset++)
                {
                    Assert.Equal(0f, samples[(position * ratio + offset) * channels + channel]);
                }
            }
        }
    }
}
