// wiki: testing#unit-tests
using System.Security.Cryptography;
using SharpAudio.Core.Services.Music;
using Xunit;

namespace SharpAudio.Api.Tests;

/// <summary>
/// Golden parity for the pure sampler arithmetic, asserted without ONNX. The constants come from
/// <c>tools/music/spike_golden_values.py</c> in the spike image. Inputs are the deterministic ramp
/// rather than a seeded RNG, because numpy's PCG64 cannot be reproduced in C# — an integer formula can
/// be, so the checksums below are reproducible from the C# implementation.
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
    public void Pingpong_step_matches_the_reference()
    {
        var x = MusicSampler.Ramp(IoChannels * LatentLength);
        var ditOutput = MusicSampler.Ramp(IoChannels * LatentLength, 2);
        var noise = MusicSampler.Ramp(IoChannels * LatentLength, 1);

        var stepped = MusicSampler.Step(x, ditOutput, 0.5f, 0.925137f, noise);

        Assert.Equal("e9435609ce5c7904", Checksum(stepped));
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
    public void Padding_mask_all_valid_is_the_full_length()
    {
        Assert.All(MusicSampler.PaddingMask(LatentLength, LatentLength), Assert.True);
    }
}
