// wiki: asr-engines#universal-audio-input-format-support
using SharpAudio.Core.Services.AudioDecoders;

namespace SharpAudio.Core.Services;

/// <summary>
/// Normalizes arbitrary uploaded audio (FLAC, MP3, OGG, WEBM, M4A, WAV, ...) to PCM16 mono WAV so
/// neither ASR engine needs to understand more than one input format. The decode is delegated to
/// <see cref="AudioDecoderRegistry"/>: managed decoders handle the formats they can, ffmpeg remains
/// the fallback for containers they cannot demux. Both ASR engines only ever need to understand one
/// input format this way.
/// </summary>
public sealed class AudioFormatConverter
{
    private readonly AudioDecoderRegistry _decoders;

    public AudioFormatConverter(AudioDecoderRegistry decoders)
    {
        _decoders = decoders;
    }

    /// <summary>Decodes to mono 16-bit PCM WAV. Already-normalised uploads are returned unchanged,
    /// so the fast path costs nothing.</summary>
    public async Task<byte[]> ToPcm16WavAsync(byte[] inputBytes, CancellationToken cancellationToken, string? fileName = null)
    {
        // Process startup costs more than the decode itself for a short clip, and the frontend
        // records in exactly this format.
        if (WavAudioUtils.IsPcm16Mono16kWav(inputBytes))
        {
            return inputBytes;
        }

        var decoder = _decoders.Pick(inputBytes, fileName);
        if (decoder is null)
        {
            var formats = string.Join(", ", _decoders.DescribeSupportedFormats().Order());
            throw new NotSupportedException(
                $"Unsupported audio format{(fileName is null ? string.Empty : $" '{fileName}'")}. Supported: {formats}.");
        }

        return await decoder.DecodeAsync(inputBytes, cancellationToken);
    }
}


