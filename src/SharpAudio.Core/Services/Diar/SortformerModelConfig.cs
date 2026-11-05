// wiki: diarization#model-config
using SharpAudio.Core.Options;

namespace SharpAudio.Core.Services.Diar;

/// <summary>Per-model Sortformer config read from the checkpoint's model_config.yaml, so a model swap
/// needs no code change. Only what the frontend and the graph actually use is kept.</summary>
public sealed record SortformerModelConfig
{
    public int SampleRate { get; init; } = 16000;

    /// <summary>Mel band count, i.e. the preprocessor's <c>features</c>.</summary>
    public int NMels { get; init; } = 128;

    public int NFft { get; init; } = 512;

    public double WindowSize { get; init; } = 0.025;

    public double WindowStride { get; init; } = 0.01;

    /// <summary>"NA" for Sortformer, so there is no per-feature z-score step.</summary>
    public string Normalize { get; init; } = "NA";

    /// <summary>Training-only in NeMo, so eval mel is deterministic.</summary>
    public double Dither { get; init; } = 1e-05;

    /// <summary>Absent from the checkpoint's config, so this is NeMo's own default.</summary>
    public float Preemphasis { get; init; } = 0.97f;

    /// <summary>NeMo's add-type log zero guard, 2^-24.</summary>
    public float LogZeroGuard { get; init; } = 5.96046448e-08f;

    /// <summary>Conformer dw-striding stem, i.e. mel frames per output frame.</summary>
    public int SubsamplingFactor { get; init; } = 8;

    /// <summary>Positional embedding limit, counted in subsampled encoder frames.</summary>
    public int PosEmbMaxLen { get; init; } = 5000;

    public int NumSpks { get; init; } = 4;

    public int HopLength => (int)(WindowStride * SampleRate);

    public int WinLength => (int)(WindowSize * SampleRate);

    /// <summary>Frame duration after subsampling, i.e. 80 ms.</summary>
    public double FrameMs => WindowStride * SubsamplingFactor * 1000;

    /// <summary>Mel frames the graph can run, i.e. pos_emb_max_len counted before subsampling.</summary>
    public int MaxMelFrames => PosEmbMaxLen * SubsamplingFactor;

    public double MaxDurationSeconds => MaxMelFrames * WindowStride;

    /// <summary>Frontend contract for this model: symmetric Hann, centred frames, window centred inside
    /// the FFT frame.</summary>
    public MelFrontendOptions Frontend => new(SampleRate, NFft, HopLength, WinLength, NMels, Preemphasis, LogZeroGuard, false, true, true);
}
