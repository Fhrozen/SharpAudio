// wiki: asr-engines#universal-audio-input-format-support
namespace SharpAudio.Core.Services.AudioDecoders;

/// <summary>
/// Identifies an upload from its magic bytes, falling back to the file extension. Magic bytes win
/// because a mislabelled extension is common in uploads, and the decoders are chosen per format
/// rather than per file name. Names are lowercase and stable so they can be compared against
/// <see cref="IAudioDecoder.SupportedFormats"/>.
/// </summary>
public static class AudioFormatSniffer
{
    /// <summary>Formats any decoder here can name, used to build the unsupported-format error.</summary>
    public static IReadOnlySet<string> KnownFormats { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "wav", "mp3", "flac", "ogg", "opus", "m4a", "aiff", "au", "caf", "wma", "amr", "wv", "tta", "webm"
    };

    public static string? Sniff(ReadOnlySpan<byte> input, string? fileName)
    {
        var format = sniffMagic(input);
        if (format is not null)
        {
            return format;
        }

        var extension = Path.GetExtension(fileName ?? string.Empty).TrimStart('.').ToLowerInvariant();
        return KnownFormats.Contains(extension) ? extension : null;
    }

    private static string? sniffMagic(ReadOnlySpan<byte> input)
    {
        if (input.Length < 12)
        {
            return null;
        }

        if (input[..4].SequenceEqual("RIFF"u8) && input[8..12].SequenceEqual("WAVE"u8))
        {
            return "wav";
        }

        if (input[..4].SequenceEqual("fLaC"u8))
        {
            return "flac";
        }

        if (input[..4].SequenceEqual("OggS"u8))
        {
            // An Ogg container is Vorbis unless the first packet says otherwise.
            return input.Length >= 36 && input[28..36].SequenceEqual("OpusHead"u8) ? "opus" : "ogg";
        }

        if (input[4..8].SequenceEqual("ftyp"u8))
        {
            return "m4a";
        }

        if (input[..4].SequenceEqual("FORM"u8) && (input[8..12].SequenceEqual("AIFF"u8) || input[8..12].SequenceEqual("AIFC"u8)))
        {
            return "aiff";
        }

        if (input[..4].SequenceEqual("caff"u8))
        {
            return "caf";
        }

        if (input[..4].SequenceEqual(".snd"u8))
        {
            return "au";
        }

        if (input[..4].SequenceEqual("wvpk"u8))
        {
            return "wv";
        }

        if (input[..4].SequenceEqual("TTTA"u8))
        {
            return "tta";
        }

        if (input[..5].SequenceEqual("#!AMR"u8))
        {
            return "amr";
        }

        if (input[..3].SequenceEqual("ID3"u8) || (input[0] == 0xFF && (input[1] & 0xE0) == 0xE0 && input[1] != 0xFF))
        {
            return "mp3";
        }

        if (input[..4].SequenceEqual(new byte[] { 0x1A, 0x45, 0xDF, 0xA3 }))
        {
            return "webm";
        }

        if (input[..4].SequenceEqual(new byte[] { 0x30, 0x26, 0x02, 0x86 }))
        {
            return "wma";
        }

        return null;
    }
}
