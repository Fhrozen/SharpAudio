// wiki: testing#unit-tests
using SharpAudio.Core.Options;
using SharpAudio.Core.Services.Music;

/// <summary>
/// The music response format policy, asserted with an injected probe so the test does not depend on the
/// binary being present. The point is that the encoder — not the endpoint — decides which formats music can
/// serve, so a request for a format the encoder cannot produce is rejected before generation rather than
/// failing after it. The default probe asks ffmpeg for the MP3 *encoder* rather than for the binary, because
/// the minimal build shipped in the image is LGPL-only: it decodes MP3 but cannot encode it, so its own
/// `-encoders` output is what decides whether MP3 is promiseable.
/// </summary>
public sealed class MusicResponseEncoderTests
{
    private static MusicResponseEncoder EncoderWith(bool ffmpegAvailable) =>
        new(new AudioDecoderOptions(), () => ffmpegAvailable);

    [Fact]
    public void WAV_is_always_supported_and_MP3_only_when_ffmpeg_is_available()
    {
        Assert.Equal(["wav"], EncoderWith(false).SupportedFormats);

        var formats = EncoderWith(true).SupportedFormats;
        Assert.Contains("wav", formats);
        Assert.Contains("mp3", formats);
    }

    [Fact]
    public async Task WAV_input_is_handed_back_unchanged_so_the_fast_path_costs_nothing()
    {
        var encoder = EncoderWith(false);
        var wav = new byte[] { 82, 73, 70, 70 };

        // A copy would be harmless but wasteful; identity is what proves no re-encoding happens.
        Assert.Same(wav, await encoder.EncodeAsync(wav, "wav", CancellationToken.None));
    }

    [Fact]
    public async Task MP3_is_refused_when_ffmpeg_is_absent_rather_than_silently_falling_back_to_WAV()
    {
        var encoder = EncoderWith(false);

        await Assert.ThrowsAsync<NotSupportedException>(() => encoder.EncodeAsync([1], "mp3", CancellationToken.None));
    }

    [Fact]
    public async Task A_format_music_can_never_serve_is_refused_even_when_ffmpeg_is_present()
    {
        var encoder = EncoderWith(true);

        await Assert.ThrowsAsync<NotSupportedException>(() => encoder.EncodeAsync([1], "opus", CancellationToken.None));
    }

    [Fact]
    public void Content_types_match_the_container_the_encoder_produces()
    {
        Assert.Equal("audio/wav", MusicResponseEncoder.ContentTypeFor("wav"));
        Assert.Equal("audio/mpeg", MusicResponseEncoder.ContentTypeFor("MP3"));
    }

    [Fact]
    public void The_probe_reads_the_encoder_list_so_an_LGPL_only_build_does_not_promise_MP3()
    {
        // A full apt build lists libmp3lame; the minimal build shipped in the image is LGPL-only and lists
        // only the MP3 *decoder*, so the probe must not treat the binary's presence as permission to encode.
        var fullBuild = """
            A/V codecs:
              encoders:
                AV libmp3lame               libmp3lame
                A mp3                       mp3 (encoder)
            """;
        var lgplBuild = """
            A/V codecs:
              decoders:
                A mp3                       mp3 (decoder)
            """;

        Assert.True(MusicResponseEncoder.HasMp3Encoder(fullBuild));
        Assert.False(MusicResponseEncoder.HasMp3Encoder(lgplBuild));
    }
}
