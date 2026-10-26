// wiki: asr-engines#universal-audio-input-format-support
using NAudio.Wave;
using NAudio.SoundFile;

namespace SharpAudio.Core.Services.AudioDecoders;

/// <summary>
/// Flag-selectable decoder (<c>AUDIO_DECODER_LIBRARY=naudio</c>). NAudio.SoundFile is a thin P/Invoke
/// wrapper over a system libsndfile, so it needs <c>libsndfile1</c> in the image - unlike EggEncoder,
/// which is pure managed. It is the faster path on every format the gate measured, and it decodes
/// byte-identically to ffmpeg within 1 LSB. libsndfile has no AAC/M4A demuxer, so those formats fall
/// through to the registry's fallback.
/// </summary>
public sealed class NaudioDecoder : IAudioDecoder
{
    private static readonly IReadOnlySet<string> Formats = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "wav", "mp3", "flac", "ogg", "opus", "aiff", "au"
    };

    private readonly Lazy<bool> _available;

    public NaudioDecoder() => _available = new Lazy<bool>(CheckAvailable, true);

    public string Name => "naudio";

    public IReadOnlySet<string> SupportedFormats => Formats;

    public bool IsAvailable => _available.Value;

    public bool CanDecode(ReadOnlySpan<byte> input, string? fileName)
    {
        var format = AudioFormatSniffer.Sniff(input, fileName);
        return format is not null && Formats.Contains(format) && _available.Value;
    }

    public Task<byte[]> DecodeAsync(byte[] inputBytes, CancellationToken cancellationToken)
    {
        if (!_available.Value)
        {
            throw new NotSupportedException("libsndfile is not available, so the NAudio decoder cannot run.");
        }

        var accumulator = new Pcm16MonoAccumulator();
        var source = new MemoryStream(inputBytes);

        SoundFileReader reader;
        try
        {
            reader = new SoundFileReader(source);
        }
        catch (SoundFileException ex)
        {
            // The format was already claimed by CanDecode, so a file that fails to open is corrupt
            // input rather than an unsupported format.
            throw new InvalidDataException("libsndfile could not open this audio file.", ex);
        }

        using (reader)
        {
            var channels = reader.WaveFormat.Channels;
            var sampleRate = reader.WaveFormat.SampleRate;
            var buffer = new float[4096 * channels];

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var samples = reader.Read(buffer);
                if (samples <= 0)
                {
                    break;
                }

                accumulator.Add(buffer[..samples], channels, sampleRate);
            }
        }

        return Task.FromResult(accumulator.ToMono16BitWav());
    }

    private static bool CheckAvailable()
    {
        try
        {
            // Touching LibraryVersion is what actually loads libsndfile; a missing library throws here.
            return !string.IsNullOrEmpty(SoundFileCapabilities.LibraryVersion);
        }
        catch (Exception)
        {
            return false;
        }
    }
}
