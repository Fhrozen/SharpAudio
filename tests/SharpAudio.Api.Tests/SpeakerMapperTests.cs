// wiki: testing#unit-tests
using SharpAudio.Core.Models;
using SharpAudio.Core.Services.Diar;

namespace SharpAudio.Api.Tests;

/// <summary>Speaker attribution by largest time overlap, which is what the API-side decorator applies to
/// ASR segments. The cases that matter are the ones a single-turn lookup cannot show: multiple turns for
/// the same speaker must accumulate, a tie must go to the lower speaker id, and a segment that overlaps
/// nothing must be distinguishable from "diarization was not requested".</summary>
public sealed class SpeakerMapperTests
{
    private static SpeakerSegment Turn(int speaker, double start, double end) => new(0, start, end, speaker);

    [Fact]
    public void Speaker_of_the_turn_with_the_largest_overlap_wins()
    {
        IReadOnlyList<SpeakerSegment> turns = [Turn(0, 0.0, 1.0), Turn(1, 0.8, 3.0)];

        // Overlaps 0.4 s with speaker 0 and 1.2 s with speaker 1.
        Assert.Equal(1, SpeakerMapper.SpeakerForSegment(turns, 0.6, 2.0));
    }

    [Fact]
    public void Overlap_is_summed_across_turns_of_the_same_speaker()
    {
        IReadOnlyList<SpeakerSegment> turns = [Turn(0, 0.0, 1.0), Turn(1, 1.2, 1.6), Turn(0, 2.0, 2.4)];

        // Speaker 0 accumulates 0.4 + 0.4 = 0.8 s against speaker 1's single 0.4 s turn.
        Assert.Equal(0, SpeakerMapper.SpeakerForSegment(turns, 0.6, 2.4));
    }

    [Fact]
    public void Equal_overlap_goes_to_the_lower_speaker_id()
    {
        IReadOnlyList<SpeakerSegment> turns = [Turn(2, 0.0, 1.0), Turn(1, 0.0, 1.0)];

        Assert.Equal(1, SpeakerMapper.SpeakerForSegment(turns, 0.2, 0.8));
    }

    [Fact]
    public void Segment_that_overlaps_no_turn_has_no_speaker()
    {
        IReadOnlyList<SpeakerSegment> turns = [Turn(0, 0.0, 1.0)];

        IReadOnlyList<SpeakerSegment> noTurns = [];

        // -1 is "no overlap", which the response must not confuse with 0 = not requested.
        Assert.Equal(-1, SpeakerMapper.SpeakerForSegment(turns, 1.5, 2.0));
        Assert.Equal(-1, SpeakerMapper.SpeakerForSegment(noTurns, 0.0, 1.0));
    }

    [Fact]
    public void Touching_turns_do_not_count_as_overlap()
    {
        IReadOnlyList<SpeakerSegment> turns = [Turn(0, 0.0, 1.0)];

        Assert.Equal(-1, SpeakerMapper.SpeakerForSegment(turns, 1.0, 1.5));
    }

    [Fact]
    public void Apply_sets_every_segment_speaker_from_its_turns()
    {
        IReadOnlyList<SpeakerSegment> turns = [Turn(0, 0.0, 1.0), Turn(1, 1.2, 2.0)];
        var result = new TranscriptionResult("hi", null, 1.0, 2.0, 2,
            [new TranscriptionSegment(1, 0.2, 0.8, "hi"), new TranscriptionSegment(2, 1.3, 1.9, "there")]);

        var applied = SpeakerMapper.Apply(result, turns);

        Assert.Equal(0, applied.Segments![0].Speaker);
        Assert.Equal(1, applied.Segments[1].Speaker);
        Assert.Equal("hi", applied.Text);
    }

    [Fact]
    public void Apply_keeps_the_result_when_it_carries_no_segments()
    {
        var result = new TranscriptionResult("hi", null, 1.0, 2.0, 2, null);

        Assert.Same(result, SpeakerMapper.Apply(result, new[] { Turn(0, 0.0, 1.0) }));
    }
}
