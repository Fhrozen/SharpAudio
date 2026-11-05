// wiki: asr-engines#mel-frontend
namespace SharpAudio.Core.Options;

/// <summary>
/// Log-mel frontend parameters shared by the Nemotron and Sortformer paths. Both use 16 kHz audio,
/// a 25 ms window, a 10 ms hop, n_fft 512, 128 mel bands, preemphasis 0.97, Slaney mel scale with
/// area normalization, natural log and an add-type zero guard of 2^-24. They differ only in frame and
/// window alignment, which is why those are options rather than constants.
/// <para>
/// Normalization is "NA" for both models (NeMo's <c>normalize: "NA"</c>), so no per-feature z-score
/// step exists here. <c>dither</c> is training-only in NeMo, so eval mel is deterministic.
/// </para>
/// </summary>
public sealed record MelFrontendOptions(
    int SampleRate = 16000,
    int NFft = 512,
    int HopLength = 160,
    int WinLength = 400,
    int NMels = 128,
    float Preemphasis = 0.97f,
    float LogZeroGuard = 5.96046448e-08f,
    bool PeriodicWindow = false,
    bool CenterFrames = true,
    bool CenterWindow = false)
{
    /// <summary>Sortformer's contract: symmetric Hann, frames centered, window centered within the FFT
    /// frame (NeMo's <c>torch.stft</c> places a shorter window centred inside the n_fft frame).</summary>
    public static MelFrontendOptions Sortformer { get; } = new(CenterWindow: true);

    /// <summary>Nemotron's contract: frames left-aligned, window centered within the FFT frame.</summary>
    public static MelFrontendOptions Nemotron { get; } = new(CenterFrames: false, CenterWindow: true);
}
