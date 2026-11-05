// wiki: testing#unit-tests
using SharpAudio.Core.Models;
using SharpAudio.Core.Options;
using SharpAudio.Core.Services.Diar;

namespace SharpAudio.Api.Tests;

public sealed class DiarSegmenterTests
{
    private const double FrameMs = 80;

    private static float[][] Probs(params float[][] rows) => rows;

    [Fact]
    public void Segment_segments_each_speaker_column_independently_and_orders_by_start()
    {
        var probs = Probs(
            [0.2f, 0.2f], [0.2f, 0.2f], [0.2f, 0.2f],
            [0.7f, 0.2f], [0.7f, 0.2f], [0.7f, 0.2f],
            [0.2f, 0.2f], [0.2f, 0.2f],
            [0.2f, 0.7f], [0.2f, 0.7f], [0.2f, 0.7f],
            [0.2f, 0.2f]);

        var segments = DiarSegmenter.Segment(probs, FrameMs, new DiarSegmentationOptions());

        Assert.Equal(2, segments.Count);
        Assert.Equal(1, segments[0].Id);
        Assert.Equal(0.011, segments[0].Start, 9); // frame 3 padded back by 229 ms
        Assert.Equal(0.559, segments[0].End, 9);   // frame 6 drops below offset, so it is not part of the span
        Assert.Equal(0, segments[0].Speaker);
        Assert.Equal(2, segments[1].Id);
        Assert.Equal(0.411, segments[1].Start, 9);
        Assert.Equal(0.959, segments[1].End, 9);
        Assert.Equal(1, segments[1].Speaker);
    }

    [Fact]
    public void Segment_merges_a_short_gap_within_a_speaker_and_never_across_speakers()
    {
        // Speaker 0 has two spans whose padded gap is 12 ms, below min_duration_off.
        // Speaker 1 has a span inside that gap, which must stay separate.
        var probs = Probs(
            [0.2f, 0.2f], [0.2f, 0.2f], [0.2f, 0.2f],
            [0.7f, 0.2f], [0.7f, 0.7f], [0.7f, 0.7f],
            [0.2f, 0.7f], [0.2f, 0.7f], [0.2f, 0.2f], [0.2f, 0.2f],
            [0.7f, 0.2f], [0.7f, 0.2f], [0.7f, 0.2f],
            [0.2f, 0.2f]);

        var segments = DiarSegmenter.Segment(probs, FrameMs, new DiarSegmentationOptions());

        Assert.Equal(2, segments.Count);
        Assert.Equal(0.011, segments[0].Start, 9);
        Assert.Equal(1.119, segments[0].End, 9); // merged, so the gap is not a boundary
        Assert.Equal(0, segments[0].Speaker);
        Assert.Equal(0.091, segments[1].Start, 9);
        Assert.Equal(0.719, segments[1].End, 9);
        Assert.Equal(1, segments[1].Speaker);
    }

    [Fact]
    public void Segment_drops_a_span_shorter_than_min_duration_on()
    {
        // Two frames of speaker 0 = 160 ms raw, 399 ms padded, below 511 ms.
        var dropped = Probs([0.2f, 0.2f], [0.2f, 0.2f], [0.7f, 0.2f], [0.7f, 0.2f], [0.2f, 0.2f]);
        Assert.Empty(DiarSegmenter.Segment(dropped, FrameMs, new DiarSegmentationOptions()));

        var kept = Probs(
            [0.7f, 0.2f], [0.7f, 0.2f], [0.7f, 0.2f], [0.7f, 0.2f], [0.7f, 0.2f], [0.7f, 0.2f],
            [0.2f, 0.2f], [0.2f, 0.7f], [0.2f, 0.7f], [0.2f, 0.7f], [0.2f, 0.2f]);
        var segments = DiarSegmenter.Segment(kept, FrameMs, new DiarSegmentationOptions());

        Assert.Equal(2, segments.Count);
        Assert.Equal(0.0, segments[0].Start, 9);
        Assert.Equal(0.559, segments[0].End, 9);
        Assert.Equal(0, segments[0].Speaker);
        Assert.Equal(0.331, segments[1].Start, 9);
        Assert.Equal(0.879, segments[1].End, 9);
        Assert.Equal(1, segments[1].Speaker);
    }

    [Fact]
    public void Segment_clamps_a_padded_end_to_the_duration_of_the_audio()
    {
        // Speaker 0 is still active at the last frame, so the span ends at the total
        // duration rather than at total + padOffset.
        var probs = Probs(
            [0.2f], [0.2f], [0.2f], [0.2f],
            [0.7f], [0.7f], [0.7f], [0.7f], [0.7f], [0.7f]);

        var segments = DiarSegmenter.Segment(probs, FrameMs, new DiarSegmentationOptions());

        Assert.Single(segments);
        Assert.Equal(0.091, segments[0].Start, 9);
        Assert.Equal(0.8, segments[0].End, 9); // 10 frames * 80 ms, not 0.879
    }

    [Fact]
    public void Segment_numbers_ids_from_firstId_in_start_order()
    {
        var probs = Probs(
            [0.2f, 0.2f], [0.2f, 0.2f], [0.2f, 0.2f],
            [0.7f, 0.2f], [0.7f, 0.2f], [0.7f, 0.2f], [0.2f, 0.2f],
            [0.2f, 0.7f], [0.2f, 0.7f], [0.2f, 0.7f], [0.2f, 0.2f]);

        var segments = DiarSegmenter.Segment(probs, FrameMs, new DiarSegmentationOptions(), firstId: 5);

        Assert.Equal([5, 6], segments.Select(s => s.Id));
        Assert.Equal([0, 1], segments.Select(s => s.Speaker));
    }

    [Fact]
    public void Segment_returns_nothing_for_an_empty_probability_list()
    {
        Assert.Empty(DiarSegmenter.Segment(Probs(), FrameMs, new DiarSegmentationOptions()));
    }

    [Fact]
    public void SpeakerForRange_uses_the_mean_over_the_covered_frames_not_a_majority_of_frames()
    {
        // Frame 0 alone favours speaker 0, but the mean over frames 0-2 favours speaker 1.
        var probs = Probs([0.9f, 0.5f], [0.1f, 0.5f], [0.1f, 0.5f]);

        Assert.Equal(1, DiarSegmenter.SpeakerForRange(probs, FrameMs, 0.0, 0.24));
        Assert.Equal(0, DiarSegmenter.SpeakerForRange(probs, FrameMs, 0.0, 0.08));
    }

    [Fact]
    public void SpeakerForRange_keeps_the_first_speaker_on_a_tie()
    {
        var probs = Probs([0.5f, 0.5f], [0.5f, 0.5f]);

        Assert.Equal(0, DiarSegmenter.SpeakerForRange(probs, FrameMs, 0.0, 0.16));
    }

    [Fact]
    public void SpeakerForRange_clamps_a_range_outside_the_frame_window()
    {
        var probs = Probs([0.9f, 0.1f], [0.9f, 0.1f], [0.1f, 0.1f], [0.1f, 0.9f]);

        Assert.Equal(1, DiarSegmenter.SpeakerForRange(probs, FrameMs, 1.0, 1.2)); // clamped to the last frame
        Assert.Equal(0, DiarSegmenter.SpeakerForRange(probs, FrameMs, -0.1, 0.08)); // clamped to the first frame
    }

    [Fact]
    public void SpeakerForRange_returns_minus_one_when_there_are_no_frames()
    {
        Assert.Equal(-1, DiarSegmenter.SpeakerForRange(Probs(), FrameMs, 0.0, 1.0));
        Assert.Equal(-1, DiarSegmenter.SpeakerForRange(Probs(new float[0]), FrameMs, 0.0, 1.0));
    }

    [Fact]
    public void AssignSpeakers_reattributes_by_mean_probability_and_keeps_times_and_order()
    {
        var probs = Probs([0.9f, 0.5f, 0.1f], [0.1f, 0.5f, 0.1f], [0.1f, 0.4f, 0.5f]);
        var segments = new List<SpeakerSegment>
        {
            new(0, 0.0, 0.24, 0),
            new(0, 0.24, 0.32, 2),
        };

        var result = DiarSegmenter.AssignSpeakers(segments, probs, FrameMs, firstId: 10);

        Assert.Equal(2, result.Count);
        Assert.Equal(10, result[0].Id);
        Assert.Equal(1, result[0].Speaker); // the mean favours speaker 1 even though the span came from speaker 0
        Assert.Equal(0.0, result[0].Start, 9);
        Assert.Equal(0.24, result[0].End, 9);
        Assert.Equal(11, result[1].Id);
        Assert.Equal(2, result[1].Speaker); // only frame 2 covers this span, and it favours speaker 2
        Assert.Equal(0.24, result[1].Start, 9);
        Assert.Equal(0.32, result[1].End, 9);
    }
}
