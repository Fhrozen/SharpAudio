// wiki: testing#unit-tests
using SharpAudio.Core.Contracts;
using SharpAudio.Core.Models;
using SharpAudio.Core.Services;
using SharpAudio.Core.Services.Diar;

namespace SharpAudio.Api.Tests;

/// <summary>The diarizing decorator, exercised with fakes so no model or worker is involved. The point is
/// that it leaves the ASR text and spans alone and only fills in the speaker, that it does nothing at all
/// when the request did not ask for diarization, and that idle tracking still reaches the inner
/// transcriber it wraps.</summary>
public sealed class DiarizingTranscriberTests
{
    private static DiarModelDefinition DiarModel() => new()
    {
        Name = "diar-checkpoint",
        Engine = "sortformer",
        ModelPath = "sortformer_v2.onnx",
        MaxSpeakers = 4,
    };

    private static TranscriptionResult Result() => new("hello world", null, 1.0, 2.0, 11,
        [new TranscriptionSegment(1, 0.2, 0.8, "hello"), new TranscriptionSegment(2, 1.3, 1.9, "world")]);

    private static SpeakerSegment Turn(int speaker, double start, double end) => new(0, start, end, speaker);

    [Fact]
    public async Task Segments_are_given_the_speaker_of_the_turn_they_overlap_most()
    {
        var inner = new FakeInner(Result());
        var diarizer = new FakeDiarizer([Turn(0, 0.0, 1.0), Turn(1, 1.2, 2.0)]);
        var transcriber = new DiarizingTranscriber(inner, new FakeCatalog(), new FakeCache(), diarizer);

        var result = await transcriber.TranscribeAsync(
            new AsrModelDefinition { Name = "whisper-base" },
            "/tmp/models",
            new AudioTranscriptionRequest { Diarize = true },
            [],
            CancellationToken.None);

        Assert.Equal(0, result.Segments![0].Speaker);
        Assert.Equal(1, result.Segments[1].Speaker);
        Assert.Equal("hello world", result.Text);
        Assert.Equal("/cache/diar-checkpoint", diarizer.LastModelDirectory);
    }

    [Fact]
    public async Task Nothing_is_diarized_when_the_request_does_not_ask_for_it()
    {
        var inner = new FakeInner(Result());
        var diarizer = new FakeDiarizer([Turn(0, 0.0, 1.0)]);
        var transcriber = new DiarizingTranscriber(inner, new FakeCatalog(), new FakeCache(), diarizer);

        var result = await transcriber.TranscribeAsync(
            new AsrModelDefinition { Name = "whisper-base" },
            "/tmp/models",
            new AudioTranscriptionRequest(),
            [],
            CancellationToken.None);

        Assert.False(diarizer.WasCalled);
        Assert.All(result.Segments, segment => Assert.Equal(0, segment.Speaker));
    }

    [Fact]
    public async Task An_unknown_diar_model_leaves_the_result_undiarized()
    {
        var inner = new FakeInner(Result());
        var diarizer = new FakeDiarizer([Turn(0, 0.0, 1.0)]);
        var transcriber = new DiarizingTranscriber(inner, new FakeCatalog(), new FakeCache(), diarizer);

        var result = await transcriber.TranscribeAsync(
            new AsrModelDefinition { Name = "whisper-base" },
            "/tmp/models",
            new AudioTranscriptionRequest { Diarize = true, DiarModel = "does-not-exist" },
            [],
            CancellationToken.None);

        Assert.False(diarizer.WasCalled);
        Assert.Equal(0, result.Segments![0].Speaker);
    }

    [Fact]
    public async Task An_empty_diar_model_uses_the_catalog_default()
    {
        var inner = new FakeInner(Result());
        var diarizer = new FakeDiarizer([Turn(1, 0.2, 0.8)]);
        var transcriber = new DiarizingTranscriber(inner, new FakeCatalog(), new FakeCache(), diarizer);

        var result = await transcriber.TranscribeAsync(
            new AsrModelDefinition { Name = "whisper-base" },
            "/tmp/models",
            new AudioTranscriptionRequest { Diarize = true },
            [],
            CancellationToken.None);

        Assert.Equal("diar-checkpoint", diarizer.LastModel?.Name);
        Assert.Equal(1, result.Segments![0].Speaker);
    }

    [Fact]
    public async Task Streaming_sessions_pass_through_unchanged()
    {
        var inner = new FakeInner(Result());
        var transcriber = new DiarizingTranscriber(inner, new FakeCatalog(), new FakeCache(), new FakeDiarizer([]));

        var session = await transcriber.CreateStreamingSessionAsync(
            new AsrModelDefinition { Name = "whisper-base" },
            "/tmp/models",
            null,
            false,
            false,
            2.0,
            CancellationToken.None);

        Assert.Same(inner.LastSession, session);
    }

    [Fact]
    public void Idle_tracking_reaches_the_inner_transcriber_only()
    {
        var inner = new FakeInner(Result());
        var transcriber = new DiarizingTranscriber(inner, new FakeCatalog(), new FakeCache(), new FakeDiarizer([]));

        // The Sortformer engine lives in the worker process, so the API has no pool of its own to release.
        Assert.True(transcriber.GetLoadedEngines().ContainsKey("inner"));
        Assert.True(transcriber.TryReleaseEngine("inner"));
        Assert.False(transcriber.TryReleaseEngine("sortformer:diar-checkpoint"));
    }

    [Fact]
    public void Dispose_disposes_the_inner_transcriber()
    {
        var inner = new FakeInner(Result());
        var transcriber = new DiarizingTranscriber(inner, new FakeCatalog(), new FakeCache(), new FakeDiarizer([]));

        transcriber.Dispose();

        Assert.True(inner.WasDisposed);
    }

    private sealed class FakeCatalog : IDiarModelCatalog
    {
        public IReadOnlyCollection<DiarModelDefinition> GetSupportedModels() => [DiarModel()];

        public bool TryGetModel(string modelName, out DiarModelDefinition? model)
        {
            model = string.IsNullOrWhiteSpace(modelName) ? DiarModel() : null;
            return model is not null;
        }
    }

    private sealed class FakeCache : IModelCache
    {
        public Task<string> EnsureModelAsync(IModelDefinition model, CancellationToken cancellationToken)
            => Task.FromResult($"/cache/{model.Name}");

        public bool IsModelEnsured(IModelDefinition model) => true;
    }

    private sealed class FakeDiarizer(IReadOnlyList<SpeakerSegment> turns) : IDiarizer
    {
        public bool WasCalled { get; private set; }

        public DiarModelDefinition? LastModel { get; private set; }

        public string? LastModelDirectory { get; private set; }

        public Task<DiarizationResult> DiarizeAsync(
            DiarModelDefinition model,
            string modelDirectory,
            byte[] audioBytes,
            int speakerCount,
            CancellationToken cancellationToken)
        {
            WasCalled = true;
            LastModel = model;
            LastModelDirectory = modelDirectory;
            return Task.FromResult(new DiarizationResult(turns, turns.Count == 0 ? 0 : turns.Max(t => t.Speaker) + 1, 1.0, 2.0));
        }
    }

    private sealed class FakeInner(TranscriptionResult result) : IAsrTranscriber, IIdleTracking, IDisposable
    {
        public bool WasDisposed { get; private set; }

        public IStreamingTranscriptionSession LastSession { get; } = new FakeSession();

        public Task<TranscriptionResult> TranscribeAsync(
            AsrModelDefinition model,
            string modelDirectory,
            AudioTranscriptionRequest request,
            byte[] audioBytes,
            CancellationToken cancellationToken) => Task.FromResult(result);

        public Task<IStreamingTranscriptionSession> CreateStreamingSessionAsync(
            AsrModelDefinition model,
            string modelDirectory,
            string? language,
            bool enableVad,
            bool enableEndpointing,
            double segmentSeconds,
            CancellationToken cancellationToken) => Task.FromResult(LastSession);

        public IReadOnlyDictionary<string, DateTime> GetLoadedEngines() =>
            new Dictionary<string, DateTime> { ["inner"] = DateTime.UtcNow };

        public bool TryReleaseEngine(string engineKey) => engineKey == "inner";

        public void Dispose() => WasDisposed = true;
    }

    private sealed class FakeSession : IStreamingTranscriptionSession
    {
        public int SampleRate => 16000;

        public Task<IReadOnlyList<StreamingUpdate>> ProcessChunkAsync(ReadOnlyMemory<byte> pcm16Chunk, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StreamingUpdate>>([]);

        public Task<string> FinishAsync(CancellationToken cancellationToken) => Task.FromResult(string.Empty);

        public void Dispose() { }
    }
}
