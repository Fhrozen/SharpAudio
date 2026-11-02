// wiki: testing#unit-tests
using SharpAudio.Core.Contracts;
using SharpAudio.Core.Models;
using SharpAudio.Core.Options;
using SharpAudio.Core.Services;
using SharpAudio.Core.Services.Music;

/// <summary>
/// Request policy and pooling for the music path, exercised with a fake engine so no ONNX is loaded. The
/// fake records what the generator actually passed, which is the only way to see the clamping result; the
/// engine's own clamping to the number conditioner's range is covered by the golden tests.
/// </summary>
public sealed class MusicGeneratorTests
{
    private static MusicBundleConfig Config(int minSeconds = 1, int maxSeconds = 384) => new()
    {
        SampleRate = 44100,
        IoChannels = 256,
        DownsamplingRatio = 4096,
        CondDim = 768,
        TextMaxLength = 256,
        CrossAttnSeqLen = 257,
        AudioAlign = 8192,
        DefaultSeconds = 10,
        DefaultSteps = 8,
        AudioChannels = 2,
        MinSeconds = minSeconds,
        MaxSeconds = maxSeconds,
        GraphFiles = new Dictionary<string, string>(),
    };

    private sealed class FakeEngine(MusicBundleConfig config) : IMusicEngine
    {
        public MusicBundleConfig Config => config;

        public int LastSeconds { get; private set; }
        public int LastSteps { get; private set; }

        public float[] Generate(string prompt, int seconds, int steps, LatentNoiseSource noise)
        {
            LastSeconds = seconds;
            LastSteps = steps;

            // A deterministic ramp, so the encoded bytes can be asserted without a real graph.
            var samples = MusicSampler.Ramp(MusicSchedule.LatentLength(seconds) * Config.DownsamplingRatio * Config.AudioChannels);
            for (var i = 0; i < samples.Length; i++)
            {
                samples[i] = Math.Clamp(samples[i] * 2f, -1f, 1f);
            }

            return samples;
        }

        public void Dispose() { }
    }

    private sealed class FakePool : IMusicEnginePool
    {
        private readonly EnginePool<IMusicEngine> _pool = new();

        public int Creates { get; private set; }

        public IMusicEngine GetOrCreateEngine(MusicModelDefinition model, string modelDirectory)
        {
            return _pool.GetOrCreate($"{model.Engine}:{model.Name}", () =>
            {
                Creates++;
                return new FakeEngine(Config());
            });
        }

        public IReadOnlyDictionary<string, DateTime> GetLoadedEngines() => _pool.GetLoadedEngines();

        public bool TryReleaseEngine(string engineKey) => _pool.TryReleaseEngine(engineKey);

        public void Dispose() => _pool.Dispose();
    }

    private static MusicModelDefinition Model(string engine = "stable-audio") => new()
    {
        Name = "stable-audio-3-small-music",
        Engine = engine,
    };

    private static MusicGenerator Generator(FakePool pool, MusicWorkerOptions options) =>
        new(pool, options);

    private static async Task<MusicGenerationResult> Run(FakePool pool, MusicWorkerOptions options, MusicGenerationRequest request)
    {
        var result = await Generator(pool, options).GenerateAsync(Model(), "/tmp/does-not-exist", request, CancellationToken.None);
        return result;
    }

    [Fact]
    public async Task Duration_default_applies_when_the_request_does_not_ask_for_one()
    {
        var pool = new FakePool();
        var options = new MusicWorkerOptions();

        var result = await Run(pool, options, new MusicGenerationRequest { Prompt = "a piano" });

        Assert.Equal(30, ((FakeEngine)pool.GetOrCreateEngine(Model(), "/tmp/does-not-exist")).LastSeconds);
        Assert.Equal(30.0, result.AudioDurationSeconds, 3);
    }

    [Fact]
    public async Task Duration_is_clamped_to_the_hard_cap()
    {
        var pool = new FakePool();
        var options = new MusicWorkerOptions();

        await Run(pool, options, new MusicGenerationRequest { Prompt = "a piano", DurationSeconds = 500 });

        Assert.Equal(384, ((FakeEngine)pool.GetOrCreateEngine(Model(), "/tmp/does-not-exist")).LastSeconds);
    }

    [Fact]
    public async Task Given_duration_is_used_unchanged_when_it_is_within_both_ranges()
    {
        var pool = new FakePool();
        var options = new MusicWorkerOptions();

        await Run(pool, options, new MusicGenerationRequest { Prompt = "a piano", DurationSeconds = 1 });

        // The task cap only raises an omitted duration; a given one inside the engine's own range is
        // passed through, so the engine's clamp is not what this test proves.
        Assert.Equal(1, ((FakeEngine)pool.GetOrCreateEngine(Model(), "/tmp/does-not-exist")).LastSeconds);
    }

    [Fact]
    public async Task Steps_zero_leaves_the_bundle_default_to_the_engine_and_a_large_step_count_is_capped()
    {
        var pool = new FakePool();
        var options = new MusicWorkerOptions();

        await Run(pool, options, new MusicGenerationRequest { Prompt = "a piano", Steps = 0 });
        Assert.Equal(0, ((FakeEngine)pool.GetOrCreateEngine(Model(), "/tmp/does-not-exist")).LastSteps);

        await Run(pool, options, new MusicGenerationRequest { Prompt = "a piano", Steps = 100 });
        Assert.Equal(64, ((FakeEngine)pool.GetOrCreateEngine(Model(), "/tmp/does-not-exist")).LastSteps);
    }

    [Fact]
    public void Seed_zero_means_unspecified_and_a_given_seed_is_used_as_is()
    {
        var options = new MusicWorkerOptions();

        Assert.Equal(42, options.ResolveSeed(42));
        Assert.NotEqual(0, options.ResolveSeed(0));
    }

    [Fact]
    public async Task Output_is_trimmed_to_the_requested_duration_not_the_padded_latent()
    {
        var pool = new FakePool();
        var options = new MusicWorkerOptions();

        var result = await Run(pool, options, new MusicGenerationRequest { Prompt = "a piano", DurationSeconds = 10 });

        // 10 s at 44.1 kHz stereo is 882000 samples, i.e. 1764000 PCM bytes; the latent is longer
        // (174 positions), so a result that kept the whole latent would be longer.
        Assert.Equal(10.0, result.AudioDurationSeconds, 3);
        Assert.Equal(1764000, result.AudioBytes.Length - 44);
    }

    [Fact]
    public async Task Output_is_a_stereo_44_1_khz_PCM16_WAV()
    {
        var pool = new FakePool();
        var result = await Run(pool, new MusicWorkerOptions(), new MusicGenerationRequest { Prompt = "a piano", DurationSeconds = 10 });

        Assert.Equal("audio/wav", result.ContentType);
        Assert.Equal(44100, result.SampleRate);
        Assert.Equal(2, result.Channels);

        // fmt chunk: channels is a WORD at offset 22, sample rate at 24.
        Assert.Equal(2, BitConverter.ToUInt16(result.AudioBytes, 22));
        Assert.Equal(44100, BitConverter.ToInt32(result.AudioBytes, 24));
    }

    [Fact]
    public async Task One_engine_is_reused_for_the_same_model_and_a_different_model_gets_its_own()
    {
        var pool = new FakePool();
        var options = new MusicWorkerOptions();

        await Run(pool, options, new MusicGenerationRequest { Prompt = "a" });
        await Run(pool, options, new MusicGenerationRequest { Prompt = "b" });
        Assert.Equal(1, pool.Creates);

        var other = new MusicModelDefinition { Name = "stable-audio-large", Engine = "stable-audio" };
        await Generator(pool, options).GenerateAsync(other, "/tmp/does-not-exist", new MusicGenerationRequest { Prompt = "c" }, CancellationToken.None);
        Assert.Equal(2, pool.Creates);
    }

    [Fact]
    public async Task Router_dispatches_by_engine_and_falls_back_for_an_engine_it_does_not_claim()
    {
        var inProcess = new RecordingGenerator();
        var fallback = new RecordingGenerator();
        var router = new MusicGeneratorRouter(
            new Dictionary<string, IMusicGenerator> { [MusicGenerator.StableAudioEngine] = inProcess },
            fallback);

        await router.GenerateAsync(Model(), "/tmp", new MusicGenerationRequest { Prompt = "a" }, CancellationToken.None);
        Assert.Equal(1, inProcess.Calls);
        Assert.Equal(0, fallback.Calls);

        await router.GenerateAsync(Model("other-engine"), "/tmp", new MusicGenerationRequest { Prompt = "b" }, CancellationToken.None);
        Assert.Equal(1, fallback.Calls);

        // Warmup routes exactly like a request, so a model is warmed by the implementation that would
        // serve it.
        await router.WarmUpAsync(Model("other-engine"), "/tmp", CancellationToken.None);
        Assert.Equal(1, fallback.WarmUps);
    }

    [Fact]
    public async Task Router_without_a_fallback_rejects_an_engine_it_does_not_claim()
    {
        var router = new MusicGeneratorRouter(
            new Dictionary<string, IMusicGenerator> { [MusicGenerator.StableAudioEngine] = new RecordingGenerator() });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => router.GenerateAsync(
            Model("whisper"), "/tmp", new MusicGenerationRequest { Prompt = "a" }, CancellationToken.None));

        Assert.Contains("whisper", ex.Message);
    }

    [Fact]
    public async Task Generator_rejects_a_model_whose_engine_it_does_not_own()
    {
        var generator = Generator(new FakePool(), new MusicWorkerOptions());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => generator.GenerateAsync(
            Model("kokoro"), "/tmp", new MusicGenerationRequest { Prompt = "a" }, CancellationToken.None));

        Assert.Contains("kokoro", ex.Message);
    }

    private sealed class RecordingGenerator : IMusicGenerator, IEngineWarmer<MusicModelDefinition>
    {
        public int Calls { get; private set; }
        public int WarmUps { get; private set; }

        public Task<MusicGenerationResult> GenerateAsync(
            MusicModelDefinition model, string modelDirectory, MusicGenerationRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new MusicGenerationResult([], "audio/wav", model.Name, 44100, 2, 0, 0));
        }

        public Task<bool> WarmUpAsync(MusicModelDefinition model, string modelDirectory, CancellationToken cancellationToken)
        {
            WarmUps++;
            return Task.FromResult(true);
        }

        public void Dispose() { }
    }
}
