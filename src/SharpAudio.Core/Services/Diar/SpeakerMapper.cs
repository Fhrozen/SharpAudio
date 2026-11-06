// wiki: diarization#speaker-mapping
using SharpAudio.Core.Models;

namespace SharpAudio.Core.Services.Diar;

/// <summary>Maps transcription segments onto diarization turns by the largest time overlap. Speakers are
/// considered in ascending order with strict comparison, so ties go to the lower speaker id. -1 means the
/// segment overlaps no diar turn, which is distinct from 0 meaning "diarization was not requested".</summary>
public static class SpeakerMapper
{
    /// <summary>Speaker of the diar turn overlapping <paramref name="start"/>..<paramref name="end"/> the most,
    /// summed over that speaker's turns; -1 when there is no overlap at all.</summary>
    public static int SpeakerForSegment(IReadOnlyList<SpeakerSegment> turns, double start, double end)
    {
        var bestSpeaker = -1;
        double bestOverlap = 0;

        foreach (var speaker in turns.Select(turn => turn.Speaker).Distinct().OrderBy(speaker => speaker))
        {
            double overlap = 0;
            foreach (var turn in turns)
            {
                if (turn.Speaker != speaker)
                {
                    continue;
                }

                var from = Math.Max(start, turn.Start);
                var to = Math.Min(end, turn.End);
                if (to > from)
                {
                    overlap += to - from;
                }
            }

            if (overlap > bestOverlap)
            {
                bestOverlap = overlap;
                bestSpeaker = speaker;
            }
        }

        return bestSpeaker;
    }

    /// <summary>Returns a copy of <paramref name="result"/> with every segment's speaker set from
    /// <paramref name="turns"/>. Segments are left untouched when the result carries none.</summary>
    public static TranscriptionResult Apply(TranscriptionResult result, IReadOnlyList<SpeakerSegment> turns)
    {
        if (result.Segments is null)
        {
            return result;
        }

        var segments = new List<TranscriptionSegment>(result.Segments.Count);
        foreach (var segment in result.Segments)
        {
            segments.Add(segment with { Speaker = SpeakerForSegment(turns, segment.Start, segment.End) });
        }

        return result with { Segments = segments };
    }
}
