// wiki: testing#unit-tests
using System.Security.Cryptography;
using SharpAudio.Core.Options;
using SharpAudio.Core.Services;
using Xunit;

namespace SharpAudio.Api.Tests;

/// <summary>
/// Golden parity for the shared log-mel frontend, asserted without ONNX or audio fixtures. The
/// constants come from <c>tools/diar/mel_reference.py</c> in the spike image, which reproduces
/// NeMo's <c>FilterbankFeatures</c> (and the librosa mel filterbank) for the same deterministic
/// inputs. The reference evaluates in double and rounds to float32 at the same points C# does, so
/// the checksums are exact rather than approximate.
/// </summary>
public sealed class MelFrontendGoldenTests
{
    private static string Checksum(IEnumerable<float> values)
    {
        var bytes = new List<byte>();
        foreach (var value in values)
        {
            bytes.AddRange(BitConverter.GetBytes(value));
        }

        return Convert.ToHexStringLower(SHA256.HashData(bytes.ToArray()))[..16];
    }

    private static string Checksum(IEnumerable<IEnumerable<float>> rows) => Checksum(rows.SelectMany(r => r));

    /// <summary>Integer ramp, matching <c>mel_reference.py:ramp</c> so the test needs no fixture.</summary>
    private static float[] Ramp(int count, int mult = 7919)
    {
        var samples = new float[count];
        for (var i = 0; i < count; i++)
        {
            samples[i] = (float)((i * mult % 251) / 251.0 - 0.5);
        }

        return samples;
    }

    [Fact]
    public void Filterbank_matches_librosa_slaney_area_normalization()
    {
        var filterbank = MelSpectrogramExtractor.BuildMelFilterbank(128, 512, 16000);
        Assert.Equal("254971941fad02cc", Checksum(filterbank));
    }

    [Fact]
    public void Sortformer_convention_matches_the_reference()
    {
        var extractor = new MelSpectrogramExtractor(MelFrontendOptions.Sortformer);
        var frames = extractor.Process(Ramp(6400));

        Assert.Equal(40, frames.Length);
        Assert.Equal("789eee94931bfd43", Checksum(frames));
    }

    [Fact]
    public void Nemotron_convention_matches_the_reference()
    {
        var extractor = new MelSpectrogramExtractor(MelFrontendOptions.Nemotron);
        var frames = extractor.Process(Ramp(6400));

        Assert.Equal(40, frames.Length);
        Assert.Equal("789eee94931bfd43", Checksum(frames));
    }

    [Fact]
    public void Streaming_carries_real_left_context_between_calls()
    {
        var extractor = new MelSpectrogramExtractor(MelFrontendOptions.Nemotron);

        var first = extractor.Process(Ramp(3200));
        var second = extractor.Process(Ramp(3200, 65537));

        Assert.Equal("01d4a36f18d0242a", Checksum(first.Concat(second)));
    }

    [Fact]
    public void Centered_frames_pad_zeros_instead_of_carrying_context()
    {
        var extractor = new MelSpectrogramExtractor(MelFrontendOptions.Sortformer);

        var first = extractor.Process(Ramp(3200));
        var second = extractor.Process(Ramp(3200, 65537));

        Assert.Equal("c60e9b2431faf60a", Checksum(first.Concat(second)));
    }

    [Fact]
    public void Centered_frames_pad_half_an_fft_on_both_sides()
    {
        var extractor = new MelSpectrogramExtractor(MelFrontendOptions.Sortformer);

        Assert.Equal(256, extractor.PadLength);
        Assert.Equal(6000, extractor.FrameCount(60 * 16000));

        // torch.stft places a shorter window centred inside the FFT frame, so the window occupies
        // 56..455. A symmetric Hann window is zero at both ends, so check a mid-window sample.
        Assert.Equal(0.0f, extractor.Window[0]);
        Assert.Equal(0.0f, extractor.Window[56]);
        Assert.Equal(0.0f, extractor.Window[456]);
        Assert.NotEqual(0.0f, extractor.Window[256]);

        var nemotron = new MelSpectrogramExtractor(MelFrontendOptions.Nemotron);
        Assert.Equal(0.0f, nemotron.Window[0]);
        Assert.Equal(0.0f, nemotron.Window[56]);
        Assert.NotEqual(0.0f, nemotron.Window[200]);
    }

    [Fact]
    public void Slaney_mel_scale_is_used_not_htk()
    {
        Assert.Equal(14.999999999999998, MelSpectrogramExtractor.HzToMelSlaney(1000.0), 12);
        Assert.Equal(45.245640471924965, MelSpectrogramExtractor.HzToMelSlaney(8000.0), 12);
        Assert.Equal(1000.0, MelSpectrogramExtractor.MelToHzSlaney(15.0), 9);
    }
}
