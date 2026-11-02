// wiki: testing#unit-tests
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using SharpAudio.Core.Contracts;
using SharpAudio.Core.Models;
using SharpAudio.Core.Options;
using SharpAudio.Core.Services;
using SharpAudio.Core.Services.Music;

/// <summary>
/// The music endpoint's boundary rules, exercised with stubs so no ONNX is loaded. What is asserted is what
/// only the endpoint can decide: the prompt is required and sanitized at the boundary, the model must exist
/// in the music catalog, and the response format is accepted only when the encoder can actually produce it —
/// so a request for MP3 on an image without ffmpeg is rejected before generation rather than failing after.
/// </summary>
public sealed class MusicEndpointTests
{
    [Fact]
    public async Task Returns_bad_request_for_an_empty_prompt()
    {
        await using var app = new ApiFactory();
        using var client = app.CreateClient();

        var response = await client.PostAsJsonAsync("/v1/audio/music", new MusicGenerationRequest
        {
            Model = "stable-audio-3-small-music",
            Prompt = "   "
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Returns_not_found_for_an_unknown_model()
    {
        await using var app = new ApiFactory();
        using var client = app.CreateClient();

        var response = await client.PostAsJsonAsync("/v1/audio/music", new MusicGenerationRequest
        {
            Model = "unknown",
            Prompt = "a piano"
        });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Returns_bad_request_for_a_format_the_encoder_cannot_produce()
    {
        await using var app = new ApiFactory();
        using var client = app.CreateClient();

        var response = await client.PostAsJsonAsync("/v1/audio/music", new MusicGenerationRequest
        {
            Model = "stable-audio-3-small-music",
            Prompt = "a piano",
            ResponseFormat = "mp3"
        });

        // The factory's encoder reports no ffmpeg, so MP3 is not an accepted format here. The request must
        // fail without reaching the generator, which is why the stub records no call.
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, ((StubMusicGenerator)app.Services.GetRequiredService<IMusicGenerator>()).Calls);
    }

    [Fact]
    public async Task Returns_audio_and_the_attribution_header_for_a_supported_model()
    {
        await using var app = new ApiFactory();
        using var client = app.CreateClient();

        var response = await client.PostAsJsonAsync("/v1/audio/music", new MusicGenerationRequest
        {
            Model = "stable-audio-3-small-music",
            Prompt = "a piano",
            DurationSeconds = 10
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("audio/wav", response.Content.Headers.ContentType?.MediaType);

        // The license requires attribution wherever music output is served, so it is on the response itself.
        Assert.Equal("Powered by Stability AI", response.Headers.GetValues("X-Attribution").First());
        Assert.True(response.Headers.Contains("X-RTF"));
        Assert.True(response.Headers.Contains("X-Audio-Duration"));
    }

    [Fact]
    public async Task Prompt_is_sanitized_at_the_boundary_before_the_generator_sees_it()
    {
        await using var app = new ApiFactory();
        using var client = app.CreateClient();

        var response = await client.PostAsJsonAsync("/v1/audio/music", new MusicGenerationRequest
        {
            Model = "stable-audio-3-small-music",
            Prompt = "# a piano\n\nover   a slow beat"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var generator = (StubMusicGenerator)app.Services.GetRequiredService<IMusicGenerator>();
        Assert.Equal("a piano over a slow beat", generator.LastPrompt);
    }

    [Fact]
    public async Task Server_info_and_model_listing_reflect_the_music_task()
    {
        await using var app = new ApiFactory();
        using var client = app.CreateClient();

        var info = await client.GetFromJsonAsync<ServerInfoResponse>("/api/server-info");
        Assert.NotNull(info);
        Assert.True(info.MusicEnabled);

        await using var stream = await (await client.GetAsync("/v1/models")).Content.ReadAsStreamAsync();
        using var document = await JsonDocument.ParseAsync(stream);
        var ids = document.RootElement.GetProperty("data").EnumerateArray().Select(e => e.GetProperty("id").GetString()).ToArray();

        Assert.Contains("stable-audio-3-small-music", ids);
    }

    [Fact]
    public async Task Music_model_listing_is_served_in_music_mode_with_the_formats_the_encoder_can_produce()
    {
        await using var app = new ApiFactory();
        using var client = app.CreateClient();

        // The route has to be registered by the music block itself: a music route nested inside another
        // task's block is invisible in a music-only deployment, and the SPA fallback answers it with HTML.
        var response = await client.GetAsync("/api/music-models");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        await using var stream = await response.Content.ReadAsStreamAsync();
        using var document = await JsonDocument.ParseAsync(stream);
        var model = document.RootElement.EnumerateArray().Single();

        Assert.Equal("stable-audio-3-small-music", model.GetProperty("name").GetString());
        var formats = model.GetProperty("supportedResponseFormats").EnumerateArray().Select(e => e.GetString()).ToArray();
        Assert.Equal(["wav"], formats);
    }

    private sealed class ApiFactory : WebApplicationFactory<Program>
    {
        // Injected through configuration rather than the environment, so this factory's mode does not race
        // with other tests that read SERVER_MODE concurrently.
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("SERVER_MODE", "music");

            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IHostedService>();
                services.RemoveAll<IModelCache>();
                services.RemoveAll<IMusicGenerator>();
                services.RemoveAll<MusicResponseEncoder>();

                services.AddSingleton<IModelCache, StubModelCache>();
                services.AddSingleton<IMusicGenerator, StubMusicGenerator>();
                services.AddSingleton(sp => new MusicResponseEncoder(sp.GetRequiredService<AudioDecoderOptions>(), () => false));
            });
        }
    }

    private sealed class StubModelCache : IModelCache
    {
        public Task<string> EnsureModelAsync(IModelDefinition model, CancellationToken cancellationToken) => Task.FromResult("/tmp/models");

        public bool IsModelEnsured(IModelDefinition model) => true;
    }

    private sealed class StubMusicGenerator : IMusicGenerator
    {
        public int Calls { get; private set; }
        public string? LastPrompt { get; private set; }

        public Task<MusicGenerationResult> GenerateAsync(
            MusicModelDefinition model,
            string modelDirectory,
            MusicGenerationRequest request,
            CancellationToken cancellationToken)
        {
            Calls++;
            LastPrompt = request.Prompt;

            return Task.FromResult(new MusicGenerationResult(
                [82, 73, 70, 70], "audio/wav", $"{model.Name}.wav", 44100, 2, 0.01, 10.0));
        }
    }
}
