// wiki: asr-engines#universal-audio-input-format-support
using SharpAudio.Core.Services;

namespace SharpAudio.Core.Services.AudioDecoders;

/// <summary>
/// Accumulates decoded blocks into mono 16-bit little-endian PCM. Shared by every managed decoder so
/// the downmix, bit-depth scaling and clamping exist once: decoders hand back samples in their own
/// native range, and the ASR path only ever wants mono 16-bit. No resampling happens here - the ASR
/// engines resample to 16 kHz themselves, so resampling at this stage would double-work and change
/// results.
/// </summary>
public sealed class Pcm16MonoAccumulator
{
    private const int InitialCapacity = 16 * 1024;

    private byte[] _pcm = new byte[InitialCapacity];
    private int _length;
    private int _channels = 1;
    private int _sampleRate;

    public int SampleRate => _sampleRate;
    public int Channels => _channels;
    public int FrameCount => _length / 2;

    /// <summary>Adds one interleaved block of samples in the source's native bit depth.</summary>
    public void Add(ReadOnlySpan<int> block, int channels, int sampleRate, int bitsPerSample)
    {
        _channels = channels;
        _sampleRate = sampleRate;

        var frameCount = block.Length / channels;
        EnsureCapacity(_length + frameCount * 2);

        var shift = bitsPerSample - 16;
        // Only the 8-bit convention is unsigned (WAV/AU 8-bit is unsigned, AIFF's is signed);
        // every deeper depth is signed, so the samples need no offset, only a shift.
        var offset = bitsPerSample < 16 && NativeMin(bitsPerSample) >= 0 ? 128 : 0;

        for (var frame = 0; frame < frameCount; frame++)
        {
            long sum = 0;
            for (var channel = 0; channel < channels; channel++)
            {
                var sample = block[frame * channels + channel] - offset;
                sum += shift >= 0 ? sample >> shift : sample << -shift;
            }

            var mono = (int)Math.Clamp(sum / channels, short.MinValue, short.MaxValue);
            _pcm[_length++] = (byte)(mono & 0xFF);
            _pcm[_length++] = (byte)((mono >> 8) & 0xFF);
        }
    }

    /// <summary>Adds one interleaved block of normalised float samples (-1.0..1.0).</summary>
    public void Add(ReadOnlySpan<float> block, int channels, int sampleRate)
    {
        _channels = channels;
        _sampleRate = sampleRate;

        var frameCount = block.Length / channels;
        EnsureCapacity(_length + frameCount * 2);

        for (var frame = 0; frame < frameCount; frame++)
        {
            double sum = 0;
            for (var channel = 0; channel < channels; channel++)
            {
                sum += Math.Clamp(block[frame * channels + channel], -1.0f, 1.0f);
            }

            var mono = (int)Math.Clamp(Math.Round(sum / channels * 32768.0), short.MinValue, short.MaxValue);
            _pcm[_length++] = (byte)(mono & 0xFF);
            _pcm[_length++] = (byte)((mono >> 8) & 0xFF);
        }
    }

    public byte[] ToMono16BitWav() => WavAudioUtils.WrapPcmAsWav(_pcm.AsSpan(0, _length), _sampleRate);

    private void EnsureCapacity(int required)
    {
        if (required <= _pcm.Length)
        {
            return;
        }

        var capacity = _pcm.Length;
        while (capacity < required)
        {
            capacity *= 2;
        }

        Array.Resize(ref _pcm, capacity);
    }

    private static long NativeMin(int bits) => bits == 8 ? 0 : -(1L << (bits - 1));
}
