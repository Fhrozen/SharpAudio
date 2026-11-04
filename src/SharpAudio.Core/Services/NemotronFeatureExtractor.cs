// wiki: asr-engines#nemotron-engine
using SharpAudio.Core.Options;

namespace SharpAudio.Core.Services;

/// <summary>
/// Streaming log-mel feature extractor for the Nemotron path: the shared
/// <see cref="MelSpectrogramExtractor"/> called with Nemotron's alignment (left-aligned frames, Hann
/// window centered within the FFT frame), plus the previous chunk's trailing mel frames.
///
/// Ported from a validated Python/onnxruntime reference implementation (see
/// pyscripts/nemotron_speech_ort_only.py): processes fixed-size raw-audio chunks statefully,
/// carrying `nFft/2` samples of real left-context audio (not zero padding) and the previous
/// chunk's last `pre_encode_cache_size` log-mel frames across calls, exactly mirroring how the
/// model was streamed/tested.
/// </summary>
public sealed class NemotronFeatureExtractor
{
    private readonly int _preEncodeCacheSize;
    private readonly MelSpectrogramExtractor _frontend;
    private float[][] _melCache = [];

    public NemotronFeatureExtractor(
        int sampleRate, int nFft, int hopLength, int winLength, int nMels,
        float preemphasis, float logEps, int preEncodeCacheSize)
    {
        _preEncodeCacheSize = preEncodeCacheSize;

        var options = new MelFrontendOptions(
            SampleRate: sampleRate, NFft: nFft, HopLength: hopLength, WinLength: winLength,
            NMels: nMels, Preemphasis: preemphasis, LogZeroGuard: logEps,
            CenterFrames: false, CenterWindow: true);

        _frontend = new MelSpectrogramExtractor(options);
        Reset();
    }

    /// <summary>Clears streaming state (left-context audio + mel cache) for a new utterance.</summary>
    public void Reset()
    {
        _frontend.Reset();
        _melCache = new float[_preEncodeCacheSize][];
        for (var i = 0; i < _preEncodeCacheSize; i++)
        {
            _melCache[i] = new float[_frontend.Filterbank.Length];
        }
    }

    /// <summary>
    /// Computes log-mel features for one fixed-size raw-audio chunk, prefixed with the previous
    /// chunk's trailing <c>pre_encode_cache_size</c> log-mel frames. Returns
    /// [pre_encode_cache_size + numNewFrames][nMels].
    /// </summary>
    public float[][] ProcessChunk(float[] chunk)
    {
        var newFrames = _frontend.Process(chunk);

        var full = new float[_preEncodeCacheSize + newFrames.Length][];
        Array.Copy(_melCache, 0, full, 0, _preEncodeCacheSize);
        Array.Copy(newFrames, 0, full, _preEncodeCacheSize, newFrames.Length);

        _melCache = newFrames.Length >= _preEncodeCacheSize
            ? newFrames[^_preEncodeCacheSize..]
            : full[^_preEncodeCacheSize..];

        return full;
    }
}

