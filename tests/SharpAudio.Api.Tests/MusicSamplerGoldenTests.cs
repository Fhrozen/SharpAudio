// wiki: testing#unit-tests
using System.Security.Cryptography;
using SharpAudio.Core.Services.Music;
using Xunit;

namespace SharpAudio.Api.Tests;

/// <summary>
/// Golden parity for the pure sampler arithmetic, asserted without ONNX. The constants come from
/// <c>tools/music/spike_recapture.py</c> in the spike image. Inputs are the deterministic ramp rather than
/// a seeded RNG, because numpy's PCG64 cannot be reproduced in C# — an integer formula can be, so the
/// checksums below are reproducible from the C# implementation.
/// <para>
/// The reference must evaluate the step in float32 throughout, as C# does. Python floats are doubles, so
/// <c>1.0 - t_next</c> is not the same as C#'s <c>1f - t_next</c>; the values below are the float32 ones
/// (<c>tools/music/probe_step_float32.py</c> prints both).
/// </para>
/// </summary>
public sealed class MusicSamplerGoldenTests
{
    private const int LatentLength = 16;
    private const int IoChannels = 256;

    private static string Checksum(IEnumerable<float> values)
    {
        var bytes = new List<byte>();
        foreach (var value in values)
        {
            bytes.AddRange(BitConverter.GetBytes(value));
        }

        return Convert.ToHexStringLower(SHA256.HashData(bytes.ToArray()))[..16];
    }

    [Fact]
    public void Ramp_matches_the_reference()
    {
        Assert.Equal("76612b9d13d5a99e", Checksum(MusicSampler.Ramp(IoChannels * LatentLength)));
        Assert.Equal("593fdc2193073c51", Checksum(MusicSampler.Ramp(IoChannels * LatentLength, 1)));
        Assert.Equal("6ff9d72aadbe19a8", Checksum(MusicSampler.Ramp(IoChannels * LatentLength, 2)));
    }

    [Fact]
    public void Pingpong_step_matches_the_reference_in_float32()
    {
        var x = MusicSampler.Ramp(IoChannels * LatentLength);
        var ditOutput = MusicSampler.Ramp(IoChannels * LatentLength, 2);
        var noise = MusicSampler.Ramp(IoChannels * LatentLength, 1);

        var stepped = MusicSampler.Step(x, ditOutput, 0.5f, 0.925137f, noise);

        Assert.Equal("e9435609ce5c7904", Checksum(stepped));

        // A real schedule point as t_next, to show the arithmetic is float32 at values where double and
        // float32 disagree on 1 - t_next.
        var pair = MusicSampler.Step(x, ditOutput, 0.5f, 0.98448f, noise);
        Assert.Equal("5de8f57cdfa174e1", Checksum(pair));
    }

    [Fact]
    public void Step_denoises_before_mixing_with_noise()
    {
        // With t_next = 0 the step is exactly the denoised signal, which is the only way to isolate it.
        var x = MusicSampler.Ramp(IoChannels * LatentLength);
        var ditOutput = MusicSampler.Ramp(IoChannels * LatentLength, 2);
        var noise = MusicSampler.Ramp(IoChannels * LatentLength, 1);

        var denoised = MusicSampler.Step(x, ditOutput, 0.5f, 0f, noise);
        for (var i = 0; i < denoised.Length; i++)
        {
            Assert.Equal(x[i] - 0.5f * ditOutput[i], denoised[i]);
        }
    }

    [Fact]
    public void Padding_mask_keeps_the_valid_positions_and_gates_the_rest()
    {
        var mask = MusicSampler.PaddingMask(LatentLength, 1);

        Assert.True(mask[0]);
        Assert.Equal(Enumerable.Range(1, LatentLength - 1),
                     Enumerable.Range(0, LatentLength).Where(i => !mask[i]));
    }

    [Fact]
    public void Padding_mask_marks_exactly_the_valid_positions()
    {
        // The engine's real case: 13 valid of 16, which is what the engine goldens use.
        var mask = MusicSampler.PaddingMask(LatentLength, 13);

        Assert.Equal(13, mask.Count(v => v));
        Assert.Equal(Enumerable.Range(0, 13), Enumerable.Range(0, LatentLength).Where(i => mask[i]));
    }

    [Fact]
    public void Padding_mask_all_valid_is_the_full_length()
    {
        Assert.All(MusicSampler.PaddingMask(LatentLength, LatentLength), Assert.True);
    }
}
