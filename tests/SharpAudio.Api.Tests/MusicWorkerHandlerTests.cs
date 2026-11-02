// wiki: testing#unit-tests
using SharpAudio.Core.Contracts;
using SharpAudio.Core.Models;
using SharpAudio.Core.Options;
using SharpAudio.Core.Services;
using SharpAudio.Core.Services.Music;
using SharpAudio.Worker.Music.Grpc;

/// <summary>
/// The music worker pipeline, exercised with a fake catalog and generator so no ONNX is loaded. What is
/// asserted is the part that cannot be seen from the proxy: the worker applies the same request policy
/// as the in-process generator (re-resolving an already-resolved value is idempotent), resolves the model
/// name against its own catalog, and maps the result back onto the proto response.
/// </summary>
public sealed class MusicWorkerHandlerTests
{
    private static MusicModelDefinition Model(string name = "stable-audio-3-small-music") => new()
    {
        Name = name,
        Engine = "stable-audio",
    };

    private sealed class FakeCatalog : IMusicModelCatalog
    {
        public IReadOnlyCollection<MusicModelDefinition> GetSupportedModels() => [Model()];

        public bool TryGetModel(string modelName, out MusicModelDefinition? model)
        {
            model = modelName == "stable-audio-3-small-music" ? Model() : null;
            return model is not null;
        }
    }

    private sealed class FakeGenerator : IMusicGenerator
    {
        public MusicGenerationRequest? LastRequest { get; private set; }
        public string? LastModelDirectory { get; private set; }

        public Task<MusicGenerationResult> GenerateAsync(
            MusicModelDefinition model,
            string modelDirectory,
            MusicGenerationRequest request,
            CancellationToken cancellationToken)
        {
            LastRequest = request;
            LastModelDirectory = modelDirectory;

            return Task.FromResult(new MusicGenerationResult(
                [1, 2, 3], "audio/wav", $"{model.Name}.wav", 44100, 2, 1.5, 10.0));
        }
    }

    private static (MusicWorkerHandler handler, FakeGenerator generator) NewHandler()
    {
        var generator = new FakeGenerator();
        return (new MusicWorkerHandler(new FakeCatalog(), generator, new MusicWorkerOptions()), generator);
    }

    [Fact]
    public async Task Request_policy_is_applied_on_the_worker_route_too()
    {
        var (handler, generator) = NewHandler();

        await handler.GenerateAsync(new GenerateRequest
        {
            ModelName = "stable-audio-3-small-music",
            Prompt = "a piano",
            Steps = 100
        }, CancellationToken.None);

        // The proxy already resolves, so this is idempotent; the point is that a worker receiving raw
        // values applies the same policy, so the two routes cannot disagree. Steps 100 is capped, and
        // steps 0 stays 0 because only an engine knows the bundle's own default.
        Assert.NotNull(generator.LastRequest);
        Assert.Equal(30, generator.LastRequest.DurationSeconds);
        Assert.Equal(64, generator.LastRequest.Steps);
        Assert.NotEqual(0, generator.LastRequest.Seed);
    }

    [Fact]
    public async Task Model_name_is_resolved_against_the_worker_catalog_and_the_model_path_is_passed_through()
    {
        var (handler, generator) = NewHandler();

        var response = await handler.GenerateAsync(
            new GenerateRequest { ModelName = "stable-audio-3-small-music", Prompt = "a piano", ModelPath = "/bundle" },
            CancellationToken.None);

        Assert.Equal("/bundle", generator.LastModelDirectory);
        Assert.Equal("stable-audio-3-small-music.wav", response.FileName);
    }

    [Fact]
    public async Task Unknown_model_name_is_an_error_rather_than_a_silent_default()
    {
        var (handler, _) = NewHandler();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.GenerateAsync(new GenerateRequest { ModelName = "nope", Prompt = "a piano" }, CancellationToken.None));
    }

    [Fact]
    public async Task Response_carries_the_audio_and_the_metrics_the_proxy_rebuilds()
    {
        var (handler, _) = NewHandler();

        var response = await handler.GenerateAsync(new GenerateRequest { ModelName = "stable-audio-3-small-music", Prompt = "a piano" }, CancellationToken.None);

        Assert.Equal("audio/wav", response.ContentType);
        Assert.Equal(44100, response.SampleRate);
        Assert.Equal(2, response.Channels);
        Assert.Equal(3, response.AudioBytes.ToByteArray().Length);
        Assert.Equal(1.5, response.ProcessingTimeSeconds);
        Assert.Equal(10.0, response.AudioDurationSeconds);
    }

    [Fact]
    public async Task Active_model_key_is_reported_for_the_health_check_after_a_request()
    {
        var (handler, _) = NewHandler();

        Assert.Null(handler.ActiveModelKey);

        await handler.GenerateAsync(new GenerateRequest { ModelName = "stable-audio-3-small-music", Prompt = "a piano" }, CancellationToken.None);

        Assert.Equal("stable-audio:stable-audio-3-small-music", handler.ActiveModelKey);
    }
}
