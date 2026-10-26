// wiki: testing#unit-tests
using System.Buffers.Binary;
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
    public void Options_default_fallback_is_the_managed_decoder()
    {
        // The wiki and CONFIGURATION.md document Managed as the default, so the code default must agree.
        Assert.Equal(AudioDecoderFallbackMode.Managed, new AudioDecoderOptions().FallbackMode);
        Assert.Equal(AudioDecoderLibrary.EggEncoder, new AudioDecoderOptions().Library);
    }

    [Fact]
    public void Registry_uses_ffmpeg_first_when_the_fallback_mode_is_ffmpeg()
    {
        var managed = new StubDecoder("managed", ["flac"]);
        var ffmpeg = new StubDecoder("ffmpeg", []);
        var registry = new AudioDecoderRegistry([managed], ffmpeg, new AudioDecoderOptions { FallbackMode = AudioDecoderFallbackMode.Ffmpeg });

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
    public async Task Corrupt_input_is_reported_as_invalid_data_not_an_unsupported_format()
    {
        // A recognised WAV header whose data chunk claims more samples than the upload contains: the
        // format is supported, so the failure must be the corrupt-input error, not the unsupported one.
        var wav = WavAudioUtils.WrapPcmAsWav(new byte[160 * 2], sampleRate: 16000);
        var corrupt = wav[..20];

        var ex = await Assert.ThrowsAsync<InvalidDataException>(
            () => new EggEncoderDecoder().DecodeAsync(corrupt, CancellationToken.None));
        Assert.Contains("corrupt", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EggEncoder_declines_an_m4a_upload_whose_sample_rate_has_no_band_table()
    {
        var decoder = new EggEncoderDecoder();

        // The gate lives in CanDecode because that is the only hook the registry has: a decode-time
        // throw would surface as a 400 instead of handing the upload to ffmpeg.
        Assert.False(decoder.CanDecode(BuildM4a(8), "x.m4a")); // 16 kHz
        Assert.True(decoder.CanDecode(BuildM4a(4), "x.m4a"));  // 44.1 kHz
        Assert.True(decoder.CanDecode(BuildM4a(3), "x.m4a"));  // 48 kHz

        // A file with no readable descriptor is not refused: the codec's own parse decides.
        Assert.True(decoder.CanDecode(BuildM4a(8)[..12], "x.m4a"));
    }

    [Fact]
    public void Registry_hands_an_out_of_table_m4a_upload_to_the_fallback()
    {
        var ffmpeg = new StubDecoder("ffmpeg", []);
        var registry = new AudioDecoderRegistry([new EggEncoderDecoder()], ffmpeg, new AudioDecoderOptions { FallbackMode = AudioDecoderFallbackMode.Managed });

        Assert.Equal("ffmpeg", registry.Pick(BuildM4a(8), null)?.Name);
        Assert.Equal("eggencoder", registry.Pick(BuildM4a(4), null)?.Name);
    }

    [Fact]
    public async Task Decode_reports_an_out_of_table_m4a_rate_as_an_unsupported_format()
    {
        var ex = await Assert.ThrowsAsync<NotSupportedException>(
            () => new EggEncoderDecoder().DecodeAsync(BuildM4a(8), CancellationToken.None));
        Assert.Contains("16000", ex.Message);
    }

    /// <summary>Minimal spec-correct M4A: ftyp plus the esds descriptor the rate gate reads. Built in
    /// memory so the test needs no ffmpeg, and the fixed headers match what the walk expects.</summary>
    private static byte[] BuildM4a(int samplingFrequencyIndex)
    {
        // AudioSpecificConfig: object type 2, the 4-bit sampling_frequency_index, then mono.
        var asc = new byte[] { (byte)((2 << 3) | (samplingFrequencyIndex >> 1)), (byte)(((samplingFrequencyIndex & 1) << 7) | (1 << 3)) };
        var config = Descriptor(0x04, [.. new byte[13], .. Descriptor(0x05, asc)]);
        var esds = Descriptor(0x03, [0x00, 0x01, 0x00, .. config]); // ES_ID, flags = 0 so no optional fields
        var entry = Box("mp4a", [.. new byte[28], .. Box("esds", [0, 0, 0, 0, .. esds])]);
        var stsd = Box("stsd", [0, 0, 0, 0, 0, 0, 0, 1, .. entry]); // full box plus entry count
        var stbl = Box("stbl", stsd);
        var minf = Box("minf", stbl); // plain container: no version or flags
        var mdia = Box("mdia", minf);
        var trak = Box("trak", mdia);
        var moov = Box("moov", trak);

        return [.. Box("ftyp", [.. Encoding.UTF8.GetBytes("M4A "), .. new byte[4]]), .. moov];
    }

    private static byte[] Box(string fourcc, byte[] content)
    {
        var box = new byte[8 + content.Length];
        BinaryPrimitives.WriteUInt32BigEndian(box.AsSpan(0, 4), (uint)box.Length);
        Encoding.UTF8.GetBytes(fourcc).CopyTo(box.AsSpan(4, 4));
        content.CopyTo(box.AsSpan(8));
        return box;
    }

    private static byte[] Descriptor(byte tag, byte[] body) => [tag, 0x80, 0x80, 0x80, (byte)body.Length, .. body];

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
