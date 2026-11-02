// wiki: music#schedule-and-sampler
namespace SharpAudio.Core.Services.Music;

/// <summary>
/// The LogSNRShift noise schedule and the padding mask, pure arithmetic with no ONNX dependency.
/// `rate 0` in the shipped config means no sequence-length shift, so the schedule is a straight line
/// in logsnr. `t` is the raw noise fraction in [0,1] — the graph feeds it straight into a sinusoidal
/// time embedding, so the schedule converts logsnr to t here.
/// </summary>
public static class MusicSchedule
{
    public const double AnchorLogsnr = -6.2;
    public const double LogsnrEnd = 2.0;
    public const double Rate = 0.0;
    public const int DefaultSteps = 8;

    /// <summary>Latent positions the decoder is allowed to keep beyond the requested duration, so the
    /// padded tail is not cut off at the very last token.</summary>
    public const double HeadroomSeconds = 5.0;

    /// <summary>Defaults mirror the shipped bundle config; the engine passes the values it read.</summary>
    public const int SampleRate = 44100;
    public const int DownsamplingRatio = 4096;
    public const int AudioAlign = 8192;

    /// <summary>logsnr at point <paramref name="step"/> of a <paramref name="steps"/> step schedule,
    /// i.e. at noise fraction 1 - step/steps.</summary>
    public static double Logsnr(int step, int steps)
    {
        if (Rate != 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(steps), "the shipped config pins rate to 0");
        }

        return AnchorLogsnr + (double)step / steps * (LogsnrEnd - AnchorLogsnr);
    }

    /// <summary>Upstream convention: t = sigmoid(-logsnr), so t = 1 at the first point and 0 at the
    /// last. The endpoints are forced exactly, because the float rounding of the shifted curve would
    /// otherwise land just inside them.</summary>
    public static double[] BuildSchedule(int steps)
    {
        var points = new double[steps + 1];
        for (var i = 0; i <= steps; i++)
        {
            var tOriginal = 1.0 - (double)i / steps;
            var t = TFromLogsnr(Logsnr(i, steps));
            points[i] = tOriginal <= 0.0 ? 0.0 : tOriginal >= 1.0 ? 1.0 : t;
        }

        return points;
    }

    public static double TFromLogsnr(double logsnr) => 1.0 / (1.0 + Math.Exp(logsnr));

    /// <summary>Latent length for a duration: audio_align at the sample rate, doubled.</summary>
    public static int LatentLength(int seconds, int sampleRate = SampleRate, int audioAlign = AudioAlign)
    {
        var frames = (long)Math.Ceiling((seconds + 6) * (double)sampleRate / audioAlign);
        return (int)(frames * 2);
    }

    /// <summary>Latent positions holding the requested audio; the rest of the latent is padding.</summary>
    public static int EffectivePositions(int seconds, int sampleRate = SampleRate, int downsamplingRatio = DownsamplingRatio) =>
        (int)Math.Ceiling(seconds * (double)sampleRate / downsamplingRatio);

    /// <summary>Positions the mask marks valid: effective length plus headroom, clamped to the latent.</summary>
    public static int ValidPositions(int seconds, int sampleRate = SampleRate, int downsamplingRatio = DownsamplingRatio,
                                     int audioAlign = AudioAlign)
    {
        var headroom = (int)(HeadroomSeconds * sampleRate / downsamplingRatio);
        return Math.Min(EffectivePositions(seconds, sampleRate, downsamplingRatio) + headroom,
                        LatentLength(seconds, sampleRate, audioAlign));
    }
}
