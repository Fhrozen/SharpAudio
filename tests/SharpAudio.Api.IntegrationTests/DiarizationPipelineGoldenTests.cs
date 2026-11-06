// wiki: testing#diarization-pipeline-golden-test
using System.Globalization;
using Google.Protobuf;
using SharpAudio.Core.Contracts;
using SharpAudio.Core.Models;
using SharpAudio.Core.Options;
using SharpAudio.Core.Services.Diar;
using SharpAudio.Worker.Diar.Grpc;
using Xunit;

namespace SharpAudio.Api.IntegrationTests;

/// <summary>
/// Golden parity for the whole diarization request path on the 60 s AMI
/// fixture: the catalog, the engine pool, the worker handler and the speaker
/// mapper, all run against the exported graph so nothing is faked. The
/// expectations are the segment goldens from the reference postprocessing in
/// <c>out_refs/NeMo-Speech.cpp/src/asr/diar/diar_pipeline.cpp</c> (see
/// <c>DiarSegmenterGoldenTests</c>), so the same 23 turns must survive when
/// the path is driven through the handler instead of the classes directly.
/// </summary>
public sealed class DiarizationPipelineGoldenTests
{
    private static string Checksum(string text) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256
            .HashData(System.Text.Encoding.UTF8.GetBytes(text)))[..16];

    private static string F9(double value) =>
        value.ToString("F9", CultureInfo.InvariantCulture);

    private static DiarWorkerHandler Handler() =>
        new(new DiarModelCatalog(), new DiarEnginePool(), new DiarWorkerOptions());

    private static DiarizeRequest Request() => new()
    {
        ModelName = "diar-checkpoint",
        Engine = "sortformer",
        ModelPath = Path.Combine(Support.DiarModelGate.ModelDirectory!,
            "sortformer_v2.onnx"),
        AudioBytes = ByteString.CopyFrom(
            File.ReadAllBytes(Support.DiarModelGate.FixturePath!)),
        SpeakerCount = 0
    };

    private static List<SpeakerSegment> Turns(DiarizeResponse response) =>
        [.. response.Segments.Select(s =>
            new SpeakerSegment(s.Id, s.Start, s.End, s.Speaker))];

    private static TranscriptionResult Transcript(
        IEnumerable<(int Id, double Start, double End)> segments) =>
        new("transcript", "en", 0, 60, 10,
            [.. segments.Select(s =>
                new TranscriptionSegment(s.Id, s.Start, s.End, "text", 0))]);

    [SkippableFact]
    public void Handler_produces_the_golden_turns_through_the_real_pool()
    {
        Skip.IfNot(Support.DiarModelGate.IsEnabled, Support.DiarModelGate.SkipReason);

        var handler = Handler();
        var response = handler.Diarize(Request(), CancellationToken.None);

        Assert.Equal(23, response.Segments.Count);
        Assert.Equal("caf8708ec9a20a9f", Checksum(string.Join("\n",
            response.Segments.Select(s =>
                $"{F9(s.Start)},{F9(s.End)},{s.Speaker}"))));

        Assert.Equal(60.0, response.AudioDurationSeconds, 3);
        Assert.Equal("sortformer:diar-checkpoint", handler.ActiveModelKey);
    }

    [SkippableFact]
    public void A_transcript_with_one_segment_per_turn_keeps_the_golden_speakers()
    {
        Skip.IfNot(Support.DiarModelGate.IsEnabled, Support.DiarModelGate.SkipReason);

        var turns = Turns(Handler().Diarize(Request(), CancellationToken.None));
        var mapped = SpeakerMapper.Apply(
            Transcript(turns.Select(t => (t.Id, t.Start, t.End))), turns);

        // A segment that sits inside one turn overlaps that turn alone, so the
        // mapping reproduces the mean-argmax golden sequence exactly.
        Assert.Equal("922e7d14c9de95cd", Checksum(string.Join("\n",
            mapped.Segments!.Select(s => s.Speaker))));
    }

    [SkippableFact]
    public void A_segment_spanning_several_turns_gets_the_dominant_speaker()
    {
        Skip.IfNot(Support.DiarModelGate.IsEnabled, Support.DiarModelGate.SkipReason);

        var turns = Turns(Handler().Diarize(Request(), CancellationToken.None));

        // Longer ASR segments than the model's turns, plus one that sits in a
        // gap where no speaker is active.
        var spans = new (int Id, double Start, double End)[]
        {
            (1, 0.651, 2.079),
            (2, 2.331, 10.879),
            (3, 11.451, 19.679),
            (4, 20.0, 21.0),
            (5, 26.571, 36.479),
            (6, 36.731, 43.199),
            (7, 45.211, 60.0),
        };

        var mapped = SpeakerMapper.Apply(Transcript(spans), turns);

        Assert.Equal("687c077ea6f1183b", Checksum(string.Join("\n",
            mapped.Segments!.Select(s =>
                $"{F9(s.Start)},{F9(s.End)},{s.Speaker}"))));

        // The gap segment overlaps no turn, so it is -1 rather than 0.
        Assert.Equal(-1, mapped.Segments![3].Speaker);
    }
}
