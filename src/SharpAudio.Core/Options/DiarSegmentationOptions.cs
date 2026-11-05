// wiki: diarization#segmentation
namespace SharpAudio.Core.Options;

/// <summary>Per-speaker diarization thresholds, NeMo's tuned values for the Sortformer v2 checkpoint
/// (pyannote binarize order: hysteresis, pad, gap merge, min duration). Model and dataset tuned rather
/// than app settings, so callers pass them straight to <see cref="Services.Diar.DiarSegmenter"/>.</summary>
public sealed record DiarSegmentationOptions
{
    public float Onset { get; init; } = 0.641f;

    public float Offset { get; init; } = 0.561f;

    public double PadOnsetMs { get; init; } = 229;

    public double PadOffsetMs { get; init; } = 79;

    /// <summary>A gap shorter than this is merged with the neighbouring spans.</summary>
    public double MinDurationOffMs { get; init; } = 296;

    /// <summary>A span shorter than this is dropped.</summary>
    public double MinDurationOnMs { get; init; } = 511;

    /// <summary>The shape <see cref="Services.VadSegmenter"/> takes, so diarization reuses it.</summary>
    public VadOptions ToVadOptions() => new VadOptions
    {
        Onset = Onset,
        Offset = Offset,
        PadOnsetMs = PadOnsetMs,
        PadOffsetMs = PadOffsetMs,
        MinDurationOffMs = MinDurationOffMs,
        MinDurationOnMs = MinDurationOnMs
    };
}
