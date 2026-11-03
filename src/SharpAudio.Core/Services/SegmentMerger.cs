// wiki: asr-engines#vad-and-timestamp-segments
using SharpAudio.Core.Models;

namespace SharpAudio.Core.Services;

/// <summary>Merges segments shorter than a minimum duration into a neighbor so no transcribed
/// text is ever silently dropped.</summary>
public static class SegmentMerger
{
    public static IReadOnlyList<TranscriptionSegment> MergeShortSegments(
        IReadOnlyList<TranscriptionSegment> segments, double minDurationSeconds)
    {
        if (segments.Count <= 1)
        {
            return segments;
        }

        var merged = new List<TranscriptionSegment>();
        foreach (var segment in segments)
        {
            if (merged.Count > 0 && segment.End - segment.Start < minDurationSeconds)
            {
                var previous = merged[^1];
                var words = previous.Words is null && segment.Words is null
                    ? null
                    : (IReadOnlyList<TranscriptionWord>)[.. previous.Words ?? [], .. segment.Words ?? []];
                merged[^1] = previous with { End = segment.End, Text = $"{previous.Text} {segment.Text}".Trim(), Words = words };
            }
            else
            {
                merged.Add(segment);
            }
        }

        // The very first segment had no predecessor to merge into above - merge it forward.
        if (merged.Count > 1 && merged[0].End - merged[0].Start < minDurationSeconds)
        {
            var first = merged[0];
            var second = merged[1];
            var words = first.Words is null && second.Words is null
                ? null
                : (IReadOnlyList<TranscriptionWord>)[.. first.Words ?? [], .. second.Words ?? []];
            merged[1] = second with { Start = first.Start, Text = $"{first.Text} {second.Text}".Trim(), Words = words };
            merged.RemoveAt(0);
        }

        var wordId = 1;
        for (var i = 0; i < merged.Count; i++)
        {
            var words = merged[i].Words?.Select(word => word with { Id = wordId++, SegmentId = i + 1 }).ToList();
            merged[i] = merged[i] with { Id = i + 1, Words = words };
        }

        return merged;
    }
}
