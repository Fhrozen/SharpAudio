// wiki: asr-engines#mel-frontend
using System.Numerics;
using SharpAudio.Core.Options;

namespace SharpAudio.Core.Services;

/// <summary>
/// The log-mel frontend shared by the Nemotron and Sortformer paths: preemphasis, framed radix-2 FFT,
/// Slaney mel filterbank with area normalization, and natural log with an add-type zero guard.
/// Stateful so the streaming path can carry real left-context audio between chunks; the offline
/// Sortformer path calls <see cref="Reset"/> and processes the whole utterance in one call.
/// <para>
/// Self-contained (no external DSP library). Frame and window alignment is the only place the two
/// models differ, so it comes from <see cref="MelFrontendOptions"/>.
/// </para>
/// </summary>
public sealed class MelSpectrogramExtractor
{
    private float[] _leftContext = [];

    public MelSpectrogramExtractor(MelFrontendOptions options)
    {
        Options = options;

        Window = new float[options.NFft];
        var hann = HannWindow(options.WinLength, options.PeriodicWindow);
        var offset = options.CenterWindow ? (options.NFft - options.WinLength) / 2 : 0;
        Array.Copy(hann, 0, Window, offset, options.WinLength);

        Filterbank = BuildMelFilterbank(options.NMels, options.NFft, options.SampleRate);
        Reset();
    }

    public MelFrontendOptions Options { get; }

    /// <summary>Length nFft Hann window, placed at the option's offset within the FFT frame.</summary>
    public float[] Window { get; }

    /// <summary>[nMels][nFft/2+1] Slaney mel filterbank with area normalization.</summary>
    public float[][] Filterbank { get; }

    /// <summary>The zero padding on each side of a centered frame, i.e. n_fft / 2.</summary>
    public int PadLength => Options.NFft / 2;

    /// <summary>Number of frames produced for <c>sampleCount</c> samples.</summary>
    public int FrameCount(int sampleCount) => sampleCount / Options.HopLength;

    /// <summary>Clears carried left-context audio for a new utterance.</summary>
    public void Reset()
    {
        _leftContext = new float[PadLength];
    }

    /// <summary>
    /// Log-mel frames for one chunk of raw samples, as [frames][nMels]. The chunk is pre-emphasized
    /// against the left context carried from the previous call, and the trailing samples of the last
    /// frame are zeros.
    /// </summary>
    public float[][] Process(float[] samples)
    {
        var pad = PadLength;
        var nMels = Filterbank.Length;

        var x = new double[_leftContext.Length + samples.Length];
        Array.Copy(_leftContext, x, _leftContext.Length);
        for (var i = 0; i < samples.Length; i++)
        {
            x[_leftContext.Length + i] = samples[i];
        }

        var emphasized = new double[x.Length];
        emphasized[0] = x[0];
        for (var i = 1; i < x.Length; i++)
        {
            emphasized[i] = x[i] - Options.Preemphasis * x[i - 1];
        }

        var numFrames = FrameCount(samples.Length);
        var frames = new float[numFrames][];
        var fftBuffer = new Complex[Options.NFft];
        var powerBins = Options.NFft / 2 + 1;
        var power = new double[powerBins];

        for (var f = 0; f < numFrames; f++)
        {
            var start = f * Options.HopLength;

            for (var i = 0; i < Options.NFft; i++)
            {
                var sampleIndex = start + i;
                var sample = sampleIndex < emphasized.Length ? emphasized[sampleIndex] : 0.0;
                fftBuffer[i] = new Complex(sample * Window[i], 0);
            }

            Fft(fftBuffer);

            for (var k = 0; k < powerBins; k++)
            {
                power[k] = fftBuffer[k].Real * fftBuffer[k].Real + fftBuffer[k].Imaginary * fftBuffer[k].Imaginary;
            }

            var mel = new float[nMels];
            for (var m = 0; m < nMels; m++)
            {
                double sum = 0;
                var filter = Filterbank[m];
                for (var k = 0; k < powerBins; k++)
                {
                    sum += filter[k] * power[k];
                }

                mel[m] = (float)Math.Log(sum + Options.LogZeroGuard);
            }

            frames[f] = mel;
        }

        // The left-aligned convention carries the raw (non-emphasized) tail forward as the next call's
        // left context. The centered convention pads zeros instead, so it keeps the zeros from Reset.
        if (!Options.CenterFrames)
        {
            _leftContext = samples.Length >= pad ? samples[^pad..] : samples;
        }

        return frames;
    }

    public static float[] HannWindow(int length, bool periodic)
    {
        var window = new float[length];
        var n = periodic ? length : length - 1;
        for (var i = 0; i < length; i++)
        {
            window[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n));
        }

        return window;
    }

    /// <summary>Slaney mel scale (librosa default), NOT the classic HTK formula.</summary>
    public static double HzToMelSlaney(double hz)
    {
        const double fSp = 200.0 / 3.0;
        const double minLogHz = 1000.0;
        var minLogMel = minLogHz / fSp;
        var logstep = Math.Log(6.4) / 27.0;
        return hz >= minLogHz ? minLogMel + Math.Log(Math.Max(hz, 1e-10) / minLogHz) / logstep : hz / fSp;
    }

    public static double MelToHzSlaney(double mel)
    {
        const double fSp = 200.0 / 3.0;
        const double minLogHz = 1000.0;
        var minLogMel = minLogHz / fSp;
        var logstep = Math.Log(6.4) / 27.0;
        return mel >= minLogMel ? minLogHz * Math.Exp(logstep * (mel - minLogMel)) : mel * fSp;
    }

    /// <summary>Slaney-style triangular mel filterbank with area normalization (librosa defaults).</summary>
    public static float[][] BuildMelFilterbank(int nMels, int nFft, int sampleRate)
    {
        var nFreqs = nFft / 2 + 1;
        var fftFreqs = new double[nFreqs];
        for (var k = 0; k < nFreqs; k++)
        {
            fftFreqs[k] = k * (sampleRate / 2.0) / (nFreqs - 1);
        }

        var melPoints = new double[nMels + 2];
        var melMin = HzToMelSlaney(0);
        var melMax = HzToMelSlaney(sampleRate / 2.0);
        for (var i = 0; i < melPoints.Length; i++)
        {
            melPoints[i] = melMin + (melMax - melMin) * i / (nMels + 1);
        }

        var melHz = new double[nMels + 2];
        for (var i = 0; i < melHz.Length; i++)
        {
            melHz[i] = MelToHzSlaney(melPoints[i]);
        }

        var fdiff = new double[nMels + 1];
        for (var i = 0; i < fdiff.Length; i++)
        {
            fdiff[i] = melHz[i + 1] - melHz[i];
        }

        var filterbank = new float[nMels][];
        for (var m = 0; m < nMels; m++)
        {
            var filter = new float[nFreqs];
            for (var k = 0; k < nFreqs; k++)
            {
                var lower = (melHz[m] - fftFreqs[k]) * -1 / fdiff[m];
                var upper = (melHz[m + 2] - fftFreqs[k]) / fdiff[m + 1];
                filter[k] = (float)Math.Max(0, Math.Min(lower, upper));
            }

            var enorm = 2.0 / (melHz[m + 2] - melHz[m]);
            for (var k = 0; k < nFreqs; k++)
            {
                filter[k] *= (float)enorm;
            }

            filterbank[m] = filter;
        }

        return filterbank;
    }

    private static void Fft(Complex[] buffer)
    {
        var n = buffer.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1)
            {
                j ^= bit;
            }

            j ^= bit;
            if (i < j)
            {
                (buffer[i], buffer[j]) = (buffer[j], buffer[i]);
            }
        }

        for (var len = 2; len <= n; len <<= 1)
        {
            var angle = -2 * Math.PI / len;
            var wLen = new Complex(Math.Cos(angle), Math.Sin(angle));

            for (var start = 0; start < n; start += len)
            {
                var w = Complex.One;
                for (var i = 0; i < len / 2; i++)
                {
                    var u = buffer[start + i];
                    var v = buffer[start + i + len / 2] * w;
                    buffer[start + i] = u + v;
                    buffer[start + i + len / 2] = u - v;
                    w *= wLen;
                }
            }
        }
    }
}
