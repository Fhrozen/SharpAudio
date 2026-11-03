// wiki: asr-engines#word-level-timestamps
using SharpAudio.Core.Models;
using SharpAudio.Worker.Asr.Grpc;

namespace SharpAudio.Core.Services;

/// <summary>Maps a word-timing model onto the wire contract, kept in Core so the worker mapping can
/// be unit-tested (worker executables are not referenceable from the test projects).</summary>
public static class WordTimingMapping
{
    public static TranscriptionSegmentProto ToSegmentProto(TranscriptionSegment segment, bool includeWords)
    {
        var proto = new TranscriptionSegmentProto
        {
            Id = segment.Id,
            Start = segment.Start,
            End = segment.End,
            Text = segment.Text,
            Speaker = segment.Speaker
        };

        if (!includeWords)
        {
            return proto;
        }

        foreach (var word in segment.Words ?? [])
        {
            proto.Words.Add(new TranscriptionWordProto
            {
                Id = word.Id,
                Start = word.Start,
                End = word.End,
                Text = word.Text,
                SegmentId = word.SegmentId
            });
        }

        return proto;
    }
}
