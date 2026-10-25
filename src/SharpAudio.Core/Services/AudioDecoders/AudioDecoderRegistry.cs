// wiki: asr-engines#universal-audio-input-format-support
using SharpAudio.Core.Options;

namespace SharpAudio.Core.Services.AudioDecoders;

/// <summary>
/// Chooses the decoder for an upload: managed decoders in preference order (magic bytes first,
/// extension second), then ffmpeg for anything they cannot demux. The registry is the only place
/// that knows the preference order, so adding a decoder is a registration change rather than a
/// change to the request path.
/// </summary>
public sealed class AudioDecoderRegistry
{
    private readonly IReadOnlyList<IAudioDecoder> _decoders;
    private readonly IAudioDecoder? _fallback;
    private readonly AudioDecoderFallbackMode _fallbackMode;

    public AudioDecoderRegistry(IEnumerable<IAudioDecoder> decoders, IAudioDecoder? fallback, AudioDecoderOptions options)
    {
        _decoders = decoders.ToList();
        _fallback = fallback;
        _fallbackMode = _fallback is null ? AudioDecoderFallbackMode.None : options.FallbackMode;
    }

    /// <summary>Null when nothing can take the input, which the caller reports as an unsupported
    /// format rather than a decode failure.</summary>
    public IAudioDecoder? Pick(byte[] inputBytes, string? fileName)
    {
        // Ffmpeg mode means ffmpeg owns everything the fast path does not cover, so it is consulted
        // before the managed decoders. Managed mode keeps them first and uses ffmpeg only for the
        // formats they cannot demux.
        if (_fallbackMode == AudioDecoderFallbackMode.Ffmpeg && _fallback?.CanDecode(inputBytes, fileName) == true)
        {
            return _fallback;
        }

        foreach (var decoder in _decoders)
        {
            if (decoder.CanDecode(inputBytes, fileName))
            {
                return decoder;
            }
        }

        if (_fallbackMode != AudioDecoderFallbackMode.None && _fallback?.CanDecode(inputBytes, fileName) == true)
        {
            return _fallback;
        }

        return null;
    }

    /// <summary>Formats the configured decoders can name, for the unsupported-format error.</summary>
    public IReadOnlySet<string> DescribeSupportedFormats()
    {
        var formats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var decoder in _decoders)
        {
            foreach (var format in decoder.SupportedFormats)
            {
                formats.Add(format);
            }
        }

        if (_fallbackMode != AudioDecoderFallbackMode.None)
        {
            foreach (var format in AudioFormatSniffer.KnownFormats)
            {
                formats.Add(format);
            }
        }

        return formats;
    }
}
