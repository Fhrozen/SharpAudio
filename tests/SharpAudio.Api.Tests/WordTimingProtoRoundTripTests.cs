// wiki: testing#unit-tests
using Google.Protobuf;
using SharpAudio.Core.Models;
using SharpAudio.Core.Services;
using SharpAudio.Worker.Asr.Grpc;

namespace SharpAudio.Api.Tests;

public sealed class WordTimingProtoRoundTripTests
{
    [Fact]
    public void Segment_and_word_protos_round_trip_the_model_fields()
    {
        var segment = new TranscriptionSegmentProto
        {
            Id = 3,
            Start = 1.5,
            End = 4.25,
            Text = "hello world",
            Speaker = 2
        };
        segment.Words.Add(new TranscriptionWordProto { Id = 1, Start = 1.5, End = 2.75, Text = "hello", SegmentId = 3 });
        segment.Words.Add(new TranscriptionWordProto { Id = 2, Start = 2.75, End = 4.25, Text = "world", SegmentId = 3 });

        var bytes = segment.ToByteArray();
        var parsed = TranscriptionSegmentProto.Parser.ParseFrom(bytes);

        Assert.Equal(segment.Id, parsed.Id);
        Assert.Equal(segment.Speaker, parsed.Speaker);
        Assert.Equal(2, parsed.Words.Count);
        Assert.Equal(1, parsed.Words[0].Id);
        Assert.Equal(2.75, parsed.Words[1].Start);
        Assert.Equal("world", parsed.Words[1].Text);
        Assert.Equal(3, parsed.Words[1].SegmentId);
    }

    [Fact]
    public void Request_carries_the_include_words_flag_on_the_wire()
    {
        var request = new TranscribeRequest { ModelName = "whisper-base", IncludeWords = true };

        var parsed = TranscribeRequest.Parser.ParseFrom(request.ToByteArray());

        Assert.True(parsed.IncludeWords);
    }

    [Fact]
    public void Worker_mapping_leaves_words_empty_when_the_request_does_not_ask_for_them()
    {
        var model = new TranscriptionSegment(1, 0.0, 1.0, "hi", 0, [new TranscriptionWord(1, 0.0, 1.0, "hi", 1)]);

        var proto = WordTimingMapping.ToSegmentProto(model, includeWords: false);

        Assert.Empty(proto.Words);
        Assert.Equal(1, proto.Id);
    }
}
