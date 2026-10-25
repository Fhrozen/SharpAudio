// wiki: asr-engines#universal-audio-input-format-support
namespace SharpAudio.Core.Services.AudioDecoders;

/// <summary>
/// One audio decoding backend behind a single contract, so <see cref="AudioFormatConverter"/> can
/// pick a managed decoder or ffmpeg per upload. Every implementation must produce the same thing:
/// mono 16-bit PCM WAV, without resampling (the ASR engines expect 16 kHz input and resample
/// themselves, so resampling here would double-work and change results).
/// </summary>
public interface IAudioDecoder
{
    /// <summary>Name used in logs and in the unsupported-format error.</summary>
    string Name { get; }

    /// <summary>Format names (as <see cref="AudioFormatSniffer"/> reports them) this decoder handles.
    /// An empty set means "everything", which is how ffmpeg is treated: it is the fallback, not a
    /// format-specific decoder.</summary>
    IReadOnlySet<string> SupportedFormats { get; }

    /// <summary>Whether this decoder should take the input. Called in preference order, so a decoder
    /// that returns true wins.</summary>
    bool CanDecode(ReadOnlySpan<byte> input, string? fileName);

    /// <summary>Decodes to PCM16 mono WAV. Throws <see cref="InvalidDataException"/> for corrupt
    /// input and <see cref="NotSupportedException"/> for a format this decoder cannot demux.</summary>
    Task<byte[]> DecodeAsync(byte[] inputBytes, CancellationToken cancellationToken);
}
