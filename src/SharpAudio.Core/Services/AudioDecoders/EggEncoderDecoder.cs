// wiki: asr-engines#universal-audio-input-format-support
using EggEncoder.Codecs;
using EggEncoder.Codecs.Aac;
using EggEncoder.Codecs.Aiff;
using EggEncoder.Codecs.Alac;
using EggEncoder.Codecs.Au;
using EggEncoder.Codecs.Flac;
using EggEncoder.Codecs.Mov;
using EggEncoder.Codecs.Mp3;
using EggEncoder.Codecs.Opus;
using EggEncoder.Codecs.Tta;
using EggEncoder.Codecs.Vorbis;
using EggEncoder.Codecs.Wav;
using EggEncoder.Codecs.WavPack;
using EggEncoder.Codecs.Wma;

namespace SharpAudio.Core.Services.AudioDecoders;

/// <summary>
/// Default managed decoder: pure managed, no native library, so it works in a minimal image where
/// ffmpeg is absent. Covers the formats ASR uploads actually arrive in (wav, mp3, flac, ogg, opus)
/// plus the ones libsndfile cannot open (AAC/M4A/WMA/ALAC/TTA/WavPack). Every decode runs from the
/// upload's bytes through a <see cref="MemoryStream"/> - no temp files - because each codec exposes a
/// Stream overload that never disposes the caller's stream.
/// </summary>
public sealed class EggEncoderDecoder : IAudioDecoder
{
    private static readonly IReadOnlySet<string> Formats = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "wav", "mp3", "flac", "ogg", "opus", "m4a", "aiff", "au", "caf", "wma", "tta", "wv"
    };

    public string Name => "eggencoder";

    public IReadOnlySet<string> SupportedFormats => Formats;

    public bool CanDecode(ReadOnlySpan<byte> input, string? fileName)
    {
        var format = AudioFormatSniffer.Sniff(input, fileName);
        return format is not null && Formats.Contains(format);
    }

    public Task<byte[]> DecodeAsync(byte[] inputBytes, CancellationToken cancellationToken)
    {
        var format = AudioFormatSniffer.Sniff(inputBytes, null);
        if (format is null || !Formats.Contains(format))
        {
            throw new NotSupportedException($"EggEncoder cannot decode '{format ?? "unknown"}'.");
        }

        var accumulator = new Pcm16MonoAccumulator();
        var onBlock = new AudioBlockDecodedCallback((block, channels, sampleRate, bitsPerSample, _) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            accumulator.Add(block, channels, sampleRate, bitsPerSample);
        });

        var source = new MemoryStream(inputBytes);
        switch (format)
        {
            case "wav":
                DecodeWav(source, onBlock, accumulator, cancellationToken);
                break;
            case "mp3":
                Mp3Decoder.Decode(source, onBlock);
                break;
            case "flac":
                FlacDecoder.Decode(source, onBlock);
                break;
            case "ogg":
                VorbisDecoder.Decode(source, onBlock);
                break;
            case "opus":
                OpusDecoder.Decode(source, onBlock);
                break;
            case "m4a":
                MovDecoder.Decode(source, onBlock);
                break;
            case "aiff":
                DecodeAiff(source, onBlock, cancellationToken);
                break;
            case "au":
                DecodeAu(source, onBlock, cancellationToken);
                break;
            case "caf":
                AlacDecoder.Decode(source, onBlock);
                break;
            case "wma":
                WmaDecoder.Decode(source, onBlock);
                break;
            case "tta":
                TtaDecoder.Decode(source, onBlock);
                break;
            case "wv":
                WavPackDecoder.Decode(source, onBlock);
                break;
            default:
                throw new NotSupportedException($"EggEncoder cannot decode '{format}'.");
        }

        return Task.FromResult(accumulator.ToMono16BitWav());
    }

    private static void DecodeWav(MemoryStream source, AudioBlockDecodedCallback onBlock, Pcm16MonoAccumulator accumulator, CancellationToken cancellationToken)
    {
        using var reader = WavReader.Open(source);
        Pump(reader.Channels, reader.SampleRate, reader.BitsPerSample, reader.TotalSamples, buffer => reader.ReadInterleavedSamples(buffer, buffer.Length / reader.Channels), onBlock, cancellationToken);
    }

    private static void DecodeAiff(Stream source, AudioBlockDecodedCallback onBlock, CancellationToken cancellationToken)
    {
        using var reader = AiffReader.Open(source);
        Pump(reader.Channels, reader.SampleRate, reader.BitsPerSample, reader.TotalSamples, buffer => reader.ReadInterleavedSamples(buffer, buffer.Length / reader.Channels), onBlock, cancellationToken);
    }

    private static void DecodeAu(Stream source, AudioBlockDecodedCallback onBlock, CancellationToken cancellationToken)
    {
        using var reader = AuReader.Open(source);
        Pump(reader.Channels, reader.SampleRate, reader.BitsPerSample, reader.TotalSamples, buffer => reader.ReadInterleavedSamples(buffer, buffer.Length / reader.Channels), onBlock, cancellationToken);
    }

    private static void Pump(int channels, int sampleRate, int bitsPerSample, long totalSamples, Func<int[], int> read, AudioBlockDecodedCallback onBlock, CancellationToken cancellationToken)
    {
        var buffer = new int[4096 * channels];
        int samples;
        while ((samples = read(buffer)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Only what the reader actually filled may be emitted: the rest of the buffer is stale.
            // The count is per channel, so the block is samples * channels integers wide.
            onBlock(buffer[..(samples * channels)], channels, sampleRate, bitsPerSample, totalSamples);
        }
    }
}
