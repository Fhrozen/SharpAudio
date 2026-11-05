// wiki: diarization#segmentation
using SharpAudio.Core.Models;
using SharpAudio.Core.Options;

namespace SharpAudio.Core.Services.Diar;

/// <summary>Per-speaker segmentation over frame probabilities (one row per 80 ms frame, one column per
/// speaker), reusing <see cref="VadSegmenter"/> with the diarization thresholds. Segments are ordered by
/// start time, which is what NeMo's <c>diar_segments_from_probs</c> does.</summary>
public static class DiarSegmenter
{
    public static IReadOnlyList<SpeakerSegment> Segment(
        IReadOnlyList<IReadOnlyList<float>> probs,
        double frameMs,
        DiarSegmentationOptions options,
        int firstId = 1)
    {
        var speakerCount = probs.Count > 0 ? probs[0].Count : 0;
        var vadOptions = options.ToVadOptions();
        var totalSeconds = probs.Count * frameMs / 1000.0;

        var segments = new List<SpeakerSegment>();
        for (var speaker = 0; speaker < speakerCount; speaker++)
        {
            var column = new List<float>(probs.Count);
            for (var frame = 0; frame < probs.Count; frame++)
            {
                column.Add(probs[frame][speaker]);
            }

            foreach (var span in VadSegmenter.Segment(column, frameMs, vadOptions))
            {
                // NeMo clamps the padded end to the audio duration, which also makes a span that is
                // still open at the end of the buffer end at total rather than at total + padOffset.
                segments.Add(new SpeakerSegment(0, span.Start, Math.Min(span.End, totalSeconds), speaker));
            }
        }

        var ordered = segments.OrderBy(segment => segment.Start).ThenBy(segment => segment.Speaker).ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            ordered[i] = ordered[i] with { Id = firstId + i };
        }

        return ordered;
    }

    /// <summary>Speaker for a time range: argmax of the mean frame probability over the frames the range
    /// covers, as NeMo's <c>speaker_for_time</c>. Returns -1 when there are no frames.</summary>
    public static int SpeakerForRange(IReadOnlyList<IReadOnlyList<float>> probs, double frameMs, double start, double end)
    {
        if (probs.Count == 0 || probs[0].Count == 0)
        {
            return -1;
        }

        var firstFrame = Math.Min(Math.Max((int)(start * 1000 / frameMs), 0), probs.Count - 1);
        var lastFrame = Math.Max(firstFrame + 1, Math.Min((int)Math.Ceiling(end * 1000 / frameMs), probs.Count));

        var speakerCount = probs[0].Count;
        var means = new double[speakerCount];
        for (var frame = firstFrame; frame < lastFrame; frame++)
        {
            for (var speaker = 0; speaker < speakerCount; speaker++)
            {
                means[speaker] += probs[frame][speaker];
            }
        }

        var best = 0;
        for (var speaker = 1; speaker < speakerCount; speaker++)
        {
            if (means[speaker] > means[best])
            {
                best = speaker;
            }
        }

        return best;
    }

    /// <summary>Re-attribute existing segments by mean frame probability, keeping their times and
    /// ordering. Used for ASR segments, whose spans come from the transcriber rather than from the
    /// diarizer's own hysteresis.</summary>
    public static IReadOnlyList<SpeakerSegment> AssignSpeakers(
        IReadOnlyList<SpeakerSegment> segments,
        IReadOnlyList<IReadOnlyList<float>> probs,
        double frameMs,
        int firstId = 1)
    {
        var result = new List<SpeakerSegment>(segments.Count);
        var id = firstId;
        foreach (var segment in segments)
        {
            result.Add(segment with { Id = id, Speaker = SpeakerForRange(probs, frameMs, segment.Start, segment.End) });
            id++;
        }

        return result;
    }
}
