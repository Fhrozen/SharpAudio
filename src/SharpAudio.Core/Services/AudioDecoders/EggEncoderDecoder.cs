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

    // EggEncoder applies its 44.1/48 kHz band tables at every rate, so other rates decode wrong.
    private static readonly int[] AacSampleRates = [44100, 48000];

    // ISO 14496-3 sampling_frequency_index, used to read the rate out of the esds descriptor.
    private static readonly int[] IsoAacSampleRates =
        [96000, 88200, 64000, 48000, 44100, 32000, 24000, 22050, 16000, 12000, 11025, 8000, 7350];

    public string Name => "eggencoder";

    public IReadOnlySet<string> SupportedFormats => Formats;

    public bool CanDecode(ReadOnlySpan<byte> input, string? fileName)
    {
        var format = AudioFormatSniffer.Sniff(input, fileName);
        if (format is null || !Formats.Contains(format))
        {
            return false;
        }

        return format != "m4a" || AacRateIsInTable(input);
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
                var rate = ReadAacSampleRate(inputBytes);
                if (rate is not null && !AacSampleRates.Contains(rate.Value))
                {
                    throw new NotSupportedException($"EggEncoder's AAC decoder has no scalefactor-band table for {rate} Hz.");
                }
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

    private static bool AacRateIsInTable(ReadOnlySpan<byte> input)
    {
        var rate = ReadAacSampleRate(input);
        // A descriptor that cannot be read is not a reason to refuse: the codec's own parse decides.
        return rate is null || AacSampleRates.Contains(rate.Value);
    }

    private static int? ReadAacSampleRate(ReadOnlySpan<byte> input)
    {
        var moov = FindBox(input, "moov"u8);
        if (moov.IsEmpty)
        {
            return null;
        }

        int pos = 0;
        while (pos + 8 <= moov.Length)
        {
            long size = ReadUInt32Be(moov, pos);
            if (size < 8 || pos + size > moov.Length)
            {
                break;
            }

            if (moov.Slice(pos + 4, 4).SequenceEqual("trak"u8))
            {
                var rate = ReadRateFromTrak(moov.Slice(pos + 8, (int)size - 8));
                if (rate is not null)
                {
                    return rate;
                }
            }

            pos += (int)size;
        }

        return null;
    }

    private static int? ReadRateFromTrak(ReadOnlySpan<byte> trak)
    {
        // Fixed prefixes differ per level: stsd is a full box plus entry count, the mp4a entry has 28.
        var minf = FindBox(FindBox(trak, "mdia"u8), "minf"u8);
        if (minf.IsEmpty)
        {
            return null;
        }

        var stsd = FindBox(FindBox(minf, "stbl"u8), "stsd"u8);
        if (stsd.Length <= 16)
        {
            return null;
        }

        var entry = FindBox(stsd.Slice(8), "mp4a"u8);
        if (entry.Length <= 28)
        {
            return null;
        }

        var esds = FindBox(entry.Slice(28), "esds"u8);
        return esds.IsEmpty ? null : ReadSamplingFrequency(esds);
    }

    private static ReadOnlySpan<byte> FindBox(ReadOnlySpan<byte> parent, ReadOnlySpan<byte> fourcc, int depth = 8)
    {
        if (depth == 0)
        {
            return default;
        }

        int pos = 0;
        while (pos + 8 <= parent.Length)
        {
            long size = ReadUInt32Be(parent, pos);
            if (size < 8 || pos + size > parent.Length)
            {
                return default;
            }

            var body = parent.Slice(pos + 8, (int)size - 8);
            if (parent.Slice(pos + 4, 4).SequenceEqual(fourcc))
            {
                return body;
            }

            // Container boxes have no fixed child layout, so the descent is searched one level at a time.
            var nested = FindBox(body, fourcc, depth - 1);
            if (!nested.IsEmpty)
            {
                return nested;
            }

            pos += (int)size;
        }

        return default;
    }

    private static int ReadDescriptorSize(ReadOnlySpan<byte> esds, ref int pos)
    {
        // Descriptor sizes use the expanded form, where continuation bytes carry a high bit.
        int size = 0;
        int b;
        do
        {
            if (pos >= esds.Length)
            {
                return -1;
            }

            b = esds[pos++];
            size = (size << 7) | (b & 0x7F);
        } while ((b & 0x80) != 0);

        return size;
    }

    private static int? ReadSamplingFrequency(ReadOnlySpan<byte> esds)
    {
        // esds is a full box: version plus three flag bytes, then the descriptor tree. Descriptors have
        // fixed fields before their children, so a plain tag+size walk lands on objectTypeIndication
        // (0x40) instead of the config. The nesting is fixed by ISO 14496-1: ES_Descriptor (0x03) ->
        // DecoderConfigDescriptor (0x04) -> DecoderSpecificInfo (0x05), whose content is the config.
        int pos = 4;
        int tag = esds[pos++];
        int size = ReadDescriptorSize(esds, ref pos);
        if (tag != 0x03 || size < 3 || pos + size > esds.Length)
        {
            return null;
        }

        int end = pos + size;
        pos += 2; // ES_ID
        int flags = esds[pos++];
        if ((flags & 0x80) != 0)
        {
            pos += 2; // dependsOnSceneDescriptor
        }

        if ((flags & 0x40) != 0)
        {
            pos += 1 + esds[pos]; // URL string length
        }

        if ((flags & 0x20) != 0)
        {
            pos += 2; // profileLevel
        }

        if (pos >= end)
        {
            return null;
        }

        tag = esds[pos++];
        size = ReadDescriptorSize(esds, ref pos);
        if (tag != 0x04 || size < 13 || pos + size > esds.Length)
        {
            return null;
        }

        int innerEnd = pos + size;
        pos += 13; // objectTypeIndication, streamType, bufferSizeDB, maxBitrate, avgBitrate
        while (pos < innerEnd)
        {
            tag = esds[pos++];
            size = ReadDescriptorSize(esds, ref pos);
            if (size < 0 || pos + size > esds.Length)
            {
                return null;
            }

            if (tag == 0x05)
            {
                return ReadAscFrequency(esds.Slice(pos, size));
            }

            pos += size;
        }

        return null;
    }

    private static int? ReadAscFrequency(ReadOnlySpan<byte> asc)
    {
        int bit = 0;
        int objectType = ReadBits(asc, ref bit, 5);
        if (objectType != 2)
        {
            // Only AAC-LC is in scope here; anything else the codec will reject on its own terms.
            return null;
        }

        int index = ReadBits(asc, ref bit, 4);
        if (index < 0)
        {
            return null;
        }

        if (index == 15)
        {
            int explicitRate = ReadBits(asc, ref bit, 32);
            return explicitRate > 0 ? explicitRate : null;
        }

        return index < IsoAacSampleRates.Length ? IsoAacSampleRates[index] : null;
    }

    private static int ReadBits(ReadOnlySpan<byte> data, ref int bitPos, int count)
    {
        if (bitPos + count > data.Length * 8)
        {
            return -1;
        }

        long value = 0;
        for (int i = 0; i < count; i++)
        {
            int at = bitPos + i;
            value = (value << 1) | (long)(data[at / 8] >> (7 - at % 8) & 1);
        }

        bitPos += count;
        return (int)value;
    }

    private static long ReadUInt32Be(ReadOnlySpan<byte> data, int offset) =>
        (long)data[offset] << 24 | (long)data[offset + 1] << 16 | (long)data[offset + 2] << 8 | (long)data[offset + 3];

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
