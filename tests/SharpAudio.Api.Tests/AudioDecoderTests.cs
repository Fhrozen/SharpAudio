// wiki: testing#unit-tests
using System.Text;
using SharpAudio.Core.Options;
using SharpAudio.Core.Services;
using SharpAudio.Core.Services.AudioDecoders;
using Xunit;

namespace SharpAudio.Api.Tests;

/// <summary>
/// Decoder dispatch and the mono/16-bit output contract, run without ffmpeg: every fixture here is
/// built in memory, so these tests pass in an image that has no ffmpeg at all. The ffmpeg process
/// path itself is covered by AudioFormatConverterTests in the integration project, which is gated on
/// ffmpeg's presence.
/// </summary>
public sealed class AudioDecoderTests
{
    [Theory]
    [InlineData("RIFFxxxxWAVE", null, "wav")]
    [InlineData("fLaCxxxxxxxx", null, "flac")]
    [InlineData("OggSxxxxxxxxxxxxxxxxxxxxxxxxxxxx", null, "ogg")]
    // OpusHead is the first Ogg packet, so it starts at offset 28 (27-byte page header + segment table).
    [InlineData("OggSxxxxxxxxxxxxxxxxxxxxxxxxOpusHead", null, "opus")]
    [InlineData("xxxxftypxxxx", null, "m4a")]
    [InlineData("FORMxxxxAIFF", null, "aiff")]
    [InlineData("caffxxxxxxxx", null, "caf")]
    [InlineData(".sndxxxxxxxx", null, "au")]
    [InlineData("wvpkxxxxxxxx", null, "wv")]
    [InlineData("TTTAxxxxxxxx", null, "tta")]
    [InlineData("ID3xxxxxxxxx", null, "mp3")]
    [InlineData("xxxxxxxxxxxx", "song.flac", "flac")]
    [InlineData("xxxxxxxxxxxx", "song.opus", "opus")]
    [InlineData("xxxxxxxxxxxx", null, null)]
    public void Sniff_prefers_magic_bytes_and_falls_back_to_the_extension(string header, string? fileName, string? expected)
    {
        Assert.Equal(expected, AudioFormatSniffer.Sniff(Encoding.UTF8.GetBytes(header), fileName));
    }

    [Fact]
    public void Sniff_needs_a_full_magic_block_before_it_can_match()
    {
        // A truncated upload cannot be identified, which is why the sniffer reports null rather than
        // guessing from a partial header.
        Assert.Null(AudioFormatSniffer.Sniff(Encoding.UTF8.GetBytes("OggS"), null));
    }

    [Fact]
    public void Accumulator_downmixes_and_writes_mono_pcm16()
    {
        var accumulator = new Pcm16MonoAccumulator();
        accumulator.Add(new int[] { 10000, 20000, -30000, 30000 }, channels: 2, sampleRate: 44100, bitsPerSample: 16);

        Assert.Equal(2, accumulator.FrameCount);
        var mono = WavAudioUtils.ReadMonoFloat(accumulator.ToMono16BitWav(), 44100);
        Assert.Equal(15000 / 32768.0, mono[0], 4);
        Assert.Equal(0.0, mono[1], 4);
    }

    [Fact]
    public void Accumulator_shifts_deeper_depths_and_offsets_the_unsigned_8_bit_convention()
    {
        var accumulator = new Pcm16MonoAccumulator();
        // 24-bit samples arrive in their native range, so they need a right shift; 8-bit WAV/AU
        // samples are unsigned, so they need the 128 offset before they can be treated as signed.
        accumulator.Add(new int[] { 8192, 4096 }, channels: 1, sampleRate: 44100, bitsPerSample: 24);
        var shifted = WavAudioUtils.ReadMonoFloat(accumulator.ToMono16BitWav(), 44100);
        Assert.Equal(32.0 / 32768.0, shifted[0], 4);
        Assert.Equal(16.0 / 32768.0, shifted[1], 4);

        var unsigned = new Pcm16MonoAccumulator();
        unsigned.Add(new int[] { 0, 255 }, channels: 1, sampleRate: 44100, bitsPerSample: 8);
        var offset = WavAudioUtils.ReadMonoFloat(unsigned.ToMono16BitWav(), 44100);
        Assert.Equal(-1.0, offset[0], 4);
        Assert.Equal(32512.0 / 32768.0, offset[1], 4);
    }

    [Fact]

    public async Task EggEncoder_decodes_a_stereo_wav_upload_to_mono_pcm16()
    {
        // Two frames of stereo: each frame averages to 15000, so the mono downmix must report that.
        var stereo = WavAudioUtils.WrapPcmAsWav(
            [
                .. BitConverter.GetBytes((short)10000), .. BitConverter.GetBytes((short)20000),
                .. BitConverter.GetBytes((short)10000), .. BitConverter.GetBytes((short)20000),
            ],
            sampleRate: 44100,
            channels: 2);

        var normalized = await new EggEncoderDecoder().DecodeAsync(stereo, CancellationToken.None);

        var mono = WavAudioUtils.ReadMonoFloat(normalized, 44100);
        Assert.Equal(15000 / 32768.0, mono[0], 4);
        Assert.Equal(2 / 44100.0, WavAudioUtils.GetDurationSeconds(normalized), 4);
    }

    [Fact]
    public void Registry_prefers_the_managed_decoder_when_the_fallback_is_managed()
    {
        var managed = new StubDecoder("managed", ["flac"]);
        var ffmpeg = new StubDecoder("ffmpeg", []);
        var registry = new AudioDecoderRegistry([managed], ffmpeg, new AudioDecoderOptions { FallbackMode = AudioDecoderFallbackMode.Managed });

        Assert.Equal("managed", registry.Pick(Encoding.UTF8.GetBytes("fLaCxxxxxxxx"), null)?.Name);
        // A format the managed decoder cannot demux still reaches the fallback in this mode.
        Assert.Equal("ffmpeg", registry.Pick(Encoding.UTF8.GetBytes("ID3xxxxxxxxx"), null)?.Name);
    }

    [Fact]
    public void Registry_uses_ffmpeg_first_when_the_fallback_mode_is_ffmpeg()
    {
        var managed = new StubDecoder("managed", ["flac"]);
        var ffmpeg = new StubDecoder("ffmpeg", []);
        var registry = new AudioDecoderRegistry([managed], ffmpeg, new AudioDecoderOptions());

        Assert.Equal("ffmpeg", registry.Pick(Encoding.UTF8.GetBytes("fLaCxxxxxxxx"), null)?.Name);
    }

    [Fact]
    public void Registry_skips_the_fallback_when_it_is_disabled()
    {
        var managed = new StubDecoder("managed", ["flac"]);
        var registry = new AudioDecoderRegistry([managed], null, new AudioDecoderOptions { FallbackMode = AudioDecoderFallbackMode.None });

        Assert.Equal("managed", registry.Pick(Encoding.UTF8.GetBytes("fLaCxxxxxxxx"), null)?.Name);
        Assert.Null(registry.Pick(Encoding.UTF8.GetBytes("ID3xxxxxxxxx"), null));
    }

    [Fact]
    public async Task Converter_reports_an_unsupported_format_as_an_error_not_a_decode_failure()
    {
        var registry = new AudioDecoderRegistry([new StubDecoder("managed", ["flac"])], null, new AudioDecoderOptions { FallbackMode = AudioDecoderFallbackMode.None });
        var converter = new AudioFormatConverter(registry);

        var ex = await Assert.ThrowsAsync<NotSupportedException>(() => converter.ToPcm16WavAsync(Encoding.UTF8.GetBytes("ID3xxxxxxxxx"), CancellationToken.None, "song.mp3"));
        Assert.Contains("flac", ex.Message);
    }

    [Fact]
    public async Task Converter_returns_an_already_normalised_upload_unchanged()
    {
        var wav = WavAudioUtils.WrapPcmAsWav(new byte[160 * 2], sampleRate: 16000);
        var converter = new AudioFormatConverter(new AudioDecoderRegistry([], null, new AudioDecoderOptions { FallbackMode = AudioDecoderFallbackMode.None }));

        // The fast path must hand back the caller's buffer untouched, so no decoder runs at all.
        Assert.Same(wav, await converter.ToPcm16WavAsync(wav, CancellationToken.None, "already.wav"));
    }

    /// <summary>Stand-in for a real decoder: dispatch is what these tests exercise, so the stub only
    /// needs to answer for its formats and report which one was picked.</summary>
    private sealed class StubDecoder : IAudioDecoder
    {
        private readonly IReadOnlySet<string> _formats;

        // A collection expression cannot target IReadOnlySet, so the stub accepts a sequence and owns the set.
        public StubDecoder(string name, IEnumerable<string> formats)
        {
            Name = name;
            _formats = new HashSet<string>(formats, StringComparer.OrdinalIgnoreCase);
        }

        public string Name { get; }

        public IReadOnlySet<string> SupportedFormats => _formats;

        public bool CanDecode(ReadOnlySpan<byte> input, string? fileName)
        {
            var format = AudioFormatSniffer.Sniff(input, fileName);
            // An empty format set means "everything", which is how the ffmpeg fallback answers.
            return format is not null && (_formats.Count == 0 || _formats.Contains(format));
        }

        public Task<byte[]> DecodeAsync(byte[] inputBytes, CancellationToken cancellationToken) => Task.FromResult(Array.Empty<byte>());
    }
}
