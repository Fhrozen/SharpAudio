// wiki: testing#unit-tests
using Google.Protobuf;
using SharpAudio.Core.Models;
using SharpAudio.Core.Options;
using SharpAudio.Core.Services;
using SharpAudio.Core.Services.Diar;
using SharpAudio.Worker.Diar.Grpc;

/// <summary>The diarization worker pipeline, exercised with a fake catalog and pool so no ONNX is loaded.
/// What is asserted is the policy the proxy cannot be trusted to have applied: model resolution against
/// the worker's own catalog, the speaker cap, the duration cap, and the mapping of segments onto the proto
/// response.</summary>
public sealed class DiarWorkerHandlerTests
{
    private static DiarModelDefinition Model(int maxSpeakers = 4) => new()
    {
        Name = "diar-checkpoint",
        Engine = "sortformer",
        ModelPath = "sortformer_v2.onnx",
        MaxSpeakers = maxSpeakers,
    };

    /// <summary>24 frames of probabilities: speaker 2 active on frames 0-5, speaker 0 on 8-13, speaker 1
    /// on 16-21, speaker 3 never above onset. Each active run is six frames, so every span clears the
    /// 511 ms min-duration threshold once padded.</summary>
    private static float[][] Probs()
    {
        var rows = new float[24][];
        for (var frame = 0; frame < rows.Length; frame++)
        {
            rows[frame] = [0.2f, 0.2f, 0.2f, 0.2f];
        }

        for (var frame = 0; frame < 6; frame++) rows[frame][2] = 0.7f;
        for (var frame = 8; frame < 14; frame++) rows[frame][0] = 0.7f;
        for (var frame = 16; frame < 22; frame++) rows[frame][1] = 0.7f;

        return rows;
    }

    private static byte[] Wav(int sampleCount) =>
        WavAudioUtils.WrapPcm16MonoAsWav(new byte[sampleCount * 2], sampleRate: 16000);

    private sealed class FakeCatalog : IDiarModelCatalog
    {
        public IReadOnlyCollection<DiarModelDefinition> GetSupportedModels() => [Model()];

        public bool TryGetModel(string modelName, out DiarModelDefinition? model)
        {
            model = modelName == "diar-checkpoint" ? Model() : null;
            return model is not null;
        }
    }

    private sealed class FakeEngine(float[][] probs) : ISortformerEngine
    {
        public SortformerModelConfig Config { get; } = new();

        public float[][] Probs(float[] samples) => probs;

        public void Dispose()
        {
        }
    }

    private sealed class FakePool(float[][] probs) : IDiarEnginePool
    {
        public string? LastModelPath { get; private set; }

        public ISortformerEngine GetOrCreateEngine(DiarModelDefinition model, string modelPath)
        {
            LastModelPath = modelPath;
            return new FakeEngine(probs);
        }

        public IReadOnlyDictionary<string, DateTime> GetLoadedEngines() =>
            new Dictionary<string, DateTime> { ["sortformer:diar-checkpoint"] = DateTime.UtcNow };

        public bool TryReleaseEngine(string engineKey) => engineKey.StartsWith("sortformer:");

        public void Dispose()
        {
        }
    }

    private static (DiarWorkerHandler handler, FakePool pool) NewHandler(float[][] probs, DiarWorkerOptions? options = null)
    {
        var pool = new FakePool(probs);
        return (new DiarWorkerHandler(new FakeCatalog(), pool, options ?? new DiarWorkerOptions()), pool);
    }

    [Fact]
    public void Segments_are_mapped_onto_the_proto_response_in_start_order()
    {
        var (handler, pool) = NewHandler(Probs());

        var response = handler.Diarize(new DiarizeRequest
        {
            ModelName = "diar-checkpoint",
            ModelPath = "/cache/diar-checkpoint/sortformer_v2.onnx",
            AudioBytes = ByteString.CopyFrom(Wav(16000)),
        }, CancellationToken.None);

        Assert.Equal("/cache/diar-checkpoint/sortformer_v2.onnx", pool.LastModelPath);
        Assert.Equal(1.0, response.AudioDurationSeconds);
        Assert.Equal(3, response.Segments.Count);
        Assert.Equal(1, response.Segments[0].Id);
        Assert.Equal(0.0, response.Segments[0].Start, 9);
        Assert.Equal(0.559, response.Segments[0].End, 9);
        Assert.Equal(2, response.Segments[0].Speaker);
        Assert.Equal(3, response.Segments[2].Id);
        Assert.Equal(1.051, response.Segments[2].Start, 9);
        Assert.Equal(1.839, response.Segments[2].End, 9);
        Assert.Equal(1, response.Segments[2].Speaker);
    }

    [Fact]
    public void Requested_speaker_count_caps_which_columns_are_segmented()
    {
        var (handler, _) = NewHandler(Probs());

        var response = handler.Diarize(new DiarizeRequest
        {
            ModelName = "diar-checkpoint",
            AudioBytes = ByteString.CopyFrom(Wav(16000)),
            SpeakerCount = 2,
        }, CancellationToken.None);

        // Speaker 2's column is cut off, so only speakers 0 and 1 can produce segments.
        Assert.Equal(2, response.Segments.Count);
        Assert.All(response.Segments, segment => Assert.True(segment.Speaker < 2));
    }

    [Fact]
    public void Zero_speaker_count_means_detect_and_keeps_every_column()
    {
        var (handler, _) = NewHandler(Probs());

        var response = handler.Diarize(new DiarizeRequest
            { ModelName = "diar-checkpoint", AudioBytes = ByteString.CopyFrom(Wav(16000)), SpeakerCount = 0 },
            CancellationToken.None);

        Assert.Contains(2, response.Segments.Select(segment => segment.Speaker));
    }

    [Fact]
    public void A_requested_speaker_count_above_the_model_limit_is_capped_not_rejected()
    {
        var (handler, _) = NewHandler(Probs());

        var response = handler.Diarize(new DiarizeRequest
            { ModelName = "diar-checkpoint", AudioBytes = ByteString.CopyFrom(Wav(16000)), SpeakerCount = 8 },
            CancellationToken.None);

        Assert.Equal(3, response.Segments.Count);
    }

    [Fact]
    public void Audio_above_the_duration_cap_is_an_error()
    {
        var options = new DiarWorkerOptions { MaxDurationSeconds = 1.0 };
        var (handler, _) = NewHandler(Probs(), options);

        var ex = Assert.Throws<InvalidOperationException>(() => handler.Diarize(
            new DiarizeRequest { ModelName = "diar-checkpoint", AudioBytes = ByteString.CopyFrom(Wav(32000)) },
            CancellationToken.None));

        Assert.Contains("too long", ex.Message);
        Assert.Contains("1 s", ex.Message);
    }

    [Fact]
    public void A_per_request_duration_cap_overrides_the_worker_option()
    {
        var options = new DiarWorkerOptions { MaxDurationSeconds = 400 };
        var (handler, _) = NewHandler(Probs(), options);

        Assert.Throws<InvalidOperationException>(() => handler.Diarize(
            new DiarizeRequest
            {
                ModelName = "diar-checkpoint",
                AudioBytes = ByteString.CopyFrom(Wav(32000)),
                MaxDurationSeconds = 1.0,
            },
            CancellationToken.None));
    }

    [Fact]
    public void Unknown_model_name_is_an_error_rather_than_a_silent_default()
    {
        var (handler, _) = NewHandler(Probs());

        Assert.Throws<InvalidOperationException>(() => handler.Diarize(
            new DiarizeRequest { ModelName = "nope", AudioBytes = ByteString.CopyFrom(Wav(16000)) },
            CancellationToken.None));
    }

    [Fact]
    public void Active_model_key_is_reported_for_the_health_check_after_a_request()
    {
        var (handler, _) = NewHandler(Probs());

        Assert.Null(handler.ActiveModelKey);

        handler.Diarize(new DiarizeRequest
            { ModelName = "diar-checkpoint", AudioBytes = ByteString.CopyFrom(Wav(16000)) },
            CancellationToken.None);

        Assert.Equal("sortformer:diar-checkpoint", handler.ActiveModelKey);
    }
}
