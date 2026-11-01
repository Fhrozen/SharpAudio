// wiki: music#schedule-and-sampler
namespace SharpAudio.Core.Services.Music;

/// <summary>
/// The LogSNRShift noise schedule and the pingpong sampler step, pure arithmetic with no ONNX
/// dependency. `rate 0` in the shipped config means no sequence-length shift, so the schedule is a
/// straight line in logsnr. `t` is the raw noise fraction in [0,1] — the graph feeds it straight into
/// a sinusoidal time embedding, so the sampler converts logsnr to t here.
/// </summary>
public static class MusicSchedule
{
    public const double AnchorLogsnr = -6.2;
    public const double LogsnrEnd = 2.0;
    public const double Rate = 0.0;
    public const int DefaultSteps = 8;

    public static double Logsnr(int step, int steps)
    {
        if (Rate != 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(steps), "the shipped config pins rate to 0");
        }

        return AnchorLogsnr + (double)step / (steps - 1) * (LogsnrEnd - AnchorLogsnr);
    }

    /// <summary>SNR = (1 - t)^2 / t^2 for x_t = (1 - t) * x0 + t * x1, so logsnr = 2 * log((1 - t) / t).</summary>
    public static double TFromLogsnr(double logsnr) => 1.0 / (1.0 + Math.Exp(logsnr / 2.0));

    /// <summary>Latent length for a duration: audio_align 8192 at 44100 Hz, doubled.</summary>
    public static int LatentLength(int seconds)
    {
        var frames = (long)Math.Ceiling((seconds + 6) * 44100.0 / 8192.0);
        return (int)(frames * 2);
    }
}
