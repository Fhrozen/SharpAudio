// wiki: asr-engines#universal-audio-input-format-support
namespace SharpAudio.Core.Options;

/// <summary>
/// Which decoder <see cref="Services.AudioFormatConverter"/> uses for uploads that are not already
/// PCM16 mono 16 kHz. Managed decoders are tried first; ffmpeg is the fallback for formats they
/// cannot demux. Env overrides (<c>AUDIO_DECODER_LIBRARY</c>, <c>AUDIO_DECODER_FALLBACK</c>,
/// <c>FFMPEG_PATH</c>) are applied in <c>Program.cs</c> so a container can change behaviour without
/// an appsettings file.
/// </summary>
public sealed class AudioDecoderOptions
{
    public const string SectionName = "AudioDecoderOptions";

    /// <summary>Managed decoder to prefer. Both are behind the same <c>IAudioDecoder</c> contract.</summary>
    public AudioDecoderLibrary Library { get; init; } = AudioDecoderLibrary.EggEncoder;

    /// <summary>What happens when the managed decoder cannot handle the input format.</summary>
    public AudioDecoderFallbackMode FallbackMode { get; init; } = AudioDecoderFallbackMode.Managed;

    /// <summary>ffmpeg executable, used only when <see cref="FallbackMode"/> is ffmpeg.</summary>
    public string FfmpegPath { get; init; } = "ffmpeg";
}

public enum AudioDecoderLibrary
{
    EggEncoder,
    NAudio
}

public enum AudioDecoderFallbackMode
{
    /// <summary>Managed decoder first, ffmpeg when it cannot demux the input.</summary>
    Managed,

    /// <summary>ffmpeg for everything except the already-normalised fast path.</summary>
    Ffmpeg,

    /// <summary>No ffmpeg: unsupported formats fail with a clear error instead of a 500.</summary>
    None
}
