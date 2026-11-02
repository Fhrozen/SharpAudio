// wiki: testing#music-endpoint-integration-test
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using SharpAudio.Core.Contracts;
using SharpAudio.Core.Models;
using SharpAudio.Core.Options;
using SharpAudio.Core.Services;
using SharpAudio.Core.Services.Music;
using SharpAudio.Api.IntegrationTests.Support;
using Xunit;

namespace SharpAudio.Api.IntegrationTests;

/// <summary>
/// End-to-end run of <c>POST /v1/audio/music</c> against the real bundle: the request goes through the
/// endpoint, the cache, the pool and the engine, so the shape of the answer is asserted rather than a
/// checksum. A checksum is impossible here — the decoder graph contains a live <c>RandomNormalLike</c>
/// node, so two runs of the same prompt differ — and a full pipeline run is ~32 s at the real latent
/// length, which is why this is gated on <see cref="MusicModelGate"/> rather than part of the default run.
/// <para>
/// The model cache is stubbed to return the bundle directory, so nothing is downloaded and the run stays
/// local; the gate already proves the catalog's declared asset list is the set a session needs, because it
/// checks each one exists. Warmup is removed so the engine is reached only through the request path.
/// </para>
/// </summary>
public sealed class MusicEndpointIntegrationTests
{
    private const string Model = "stable-audio-3-small-music";
    private const int Seconds = 10;
    private const string Prompt = "a piano and strings over a slow beat";

    private static readonly MusicModelDefinition CatalogModel = ResolveCatalogModel();

    private static MusicModelDefinition ResolveCatalogModel()
    {
        var catalog = new MusicModelCatalog();
        return catalog.TryGetModel(Model, out var model) ? model! : throw new InvalidOperationException($"Catalog is missing '{Model}'.");
    }

    private static ApiFactory OpenFactory() => new();

    private static HttpClient OpenClient(ApiFactory factory) => factory.CreateClient();

    private static async Task<(HttpResponseMessage Response, byte[] Audio)> PostAsync(
        HttpClient client, MusicGenerationRequest request)
    {
        var response = await client.PostAsJsonAsync("/v1/audio/music", request);
        return (response, await response.Content.ReadAsByteArrayAsync());
    }

    [SkippableFact]
    public async Task A_real_generation_returns_stereo_44_1kHz_WAV_of_the_requested_length()
    {
        Skip.IfNot(MusicModelGate.IsBundleEnabled(CatalogModel), MusicModelGate.BundleSkipReason);

        using var factory = OpenFactory();
        var client = OpenClient(factory);

        var (response, audio) = await PostAsync(client, new MusicGenerationRequest
        {
            Model = Model,
            Prompt = Prompt,
            DurationSeconds = Seconds,
            Steps = 8,
            Seed = 1234
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("audio/wav", response.Content.Headers.ContentType?.MediaType);

        var (sampleRate, channels, bits) = ReadWavFormat(audio);
        Assert.Equal(44100, sampleRate);
        Assert.Equal(2, channels);
        Assert.Equal(16, bits);

        // The generator trims to the requested duration, so the data chunk is exactly what was asked for
        // rather than the padded latent length.
        Assert.Equal(Seconds * sampleRate * channels * bits / 8, ReadWavData(audio).Length);
    }

    [SkippableFact]
    public async Task The_response_carries_the_metrics_and_the_license_attribution()
    {
        Skip.IfNot(MusicModelGate.IsBundleEnabled(CatalogModel), MusicModelGate.BundleSkipReason);

        using var factory = OpenFactory();
        var client = OpenClient(factory);

        var (response, audio) = await PostAsync(client, new MusicGenerationRequest
        {
            Model = Model,
            Prompt = Prompt,
            DurationSeconds = Seconds,
            Steps = 8,
            Seed = 1234
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Powered by Stability AI", response.Headers.GetValues("X-Attribution").Single());

        var audioDuration = double.Parse(response.Headers.GetValues("X-Audio-Duration").Single(), CultureInfo.InvariantCulture);
        Assert.Equal(Seconds, audioDuration, 2);

        var processingTime = double.Parse(response.Headers.GetValues("X-Processing-Time").Single(), CultureInfo.InvariantCulture);
        Assert.True(processingTime > 0);
        var rtf = double.Parse(response.Headers.GetValues("X-RTF").Single(), CultureInfo.InvariantCulture);
        Assert.True(rtf > 0);

        // Stochastic output cannot be checksummed, but it can be shown not to be the silence the padded
        // tail is: the trim leaves real decoder samples, so the peak must be audible.
        Assert.True(PeakAmplitude(ReadWavData(audio)) > 0.01f);
    }

    [SkippableFact]
    public async Task MP3_is_served_when_the_image_has_ffmpeg()
    {
        Skip.IfNot(MusicModelGate.IsBundleEnabled(CatalogModel), MusicModelGate.BundleSkipReason);
        Skip.IfNot(FfmpegTestGate.IsAvailable, FfmpegTestGate.SkipReason);

        using var factory = OpenFactory();
        var client = OpenClient(factory);

        var (response, audio) = await PostAsync(client, new MusicGenerationRequest
        {
            Model = Model,
            Prompt = Prompt,
            DurationSeconds = Seconds,
            Steps = 8,
            Seed = 1234,
            ResponseFormat = "mp3"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("audio/mpeg", response.Content.Headers.ContentType?.MediaType);

        // ffmpeg writes a raw MP3 stream, so the answer starts with an ID3 tag or a frame sync rather
        // than a container header; either proves the encoder produced MP3 rather than falling back to WAV.
        var isId3 = audio.Length >= 3 && audio[0] == 'I' && audio[1] == 'D' && audio[2] == '3';
        var isFrameSync = audio.Length >= 2 && audio[0] == 0xFF && (audio[1] & 0xE0) == 0xE0;
        Assert.True(isId3 || isFrameSync);
    }

    private static (int SampleRate, int Channels, int BitsPerSample) ReadWavFormat(byte[] wav)
    {
        Assert.Equal("RIFF"u8.ToArray(), wav[..4]);

        var pos = 12;
        while (pos + 8 <= wav.Length)
        {
            var chunkId = System.Text.Encoding.ASCII.GetString(wav, pos, 4);
            var size = BitConverter.ToInt32(wav, pos + 4);
            var dataStart = pos + 8;

            if (chunkId == "fmt ")
            {
                return (
                    BitConverter.ToInt32(wav, dataStart + 4),
                    BitConverter.ToInt16(wav, dataStart + 2),
                    BitConverter.ToInt16(wav, dataStart + 14));
            }

            pos = dataStart + size + (size % 2);
        }

        throw new InvalidDataException("WAV fmt chunk not found.");
    }

    private static byte[] ReadWavData(byte[] wav)
    {
        var pos = 12;
        while (pos + 8 <= wav.Length)
        {
            var chunkId = System.Text.Encoding.ASCII.GetString(wav, pos, 4);
            var size = BitConverter.ToInt32(wav, pos + 4);
            var dataStart = pos + 8;

            if (chunkId == "data")
            {
                return wav[dataStart..(dataStart + size)];
            }

            pos = dataStart + size + (size % 2);
        }

        throw new InvalidDataException("WAV data chunk not found.");
    }

    private static float PeakAmplitude(byte[] pcm)
    {
        var peak = 0f;
        for (var i = 0; i + 2 <= pcm.Length; i += 2)
        {
            var sample = BitConverter.ToInt16(pcm, i) / 32768f;
            peak = Math.Max(peak, Math.Abs(sample));
        }

        return peak;
    }

    private sealed class ApiFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            // Settings land in the host configuration before Program.cs reads it, which is what makes the
            // music mode work without touching the environment. Worker mode is turned off so the request
            // reaches the in-process engine in this container rather than a separate executable.
            builder.UseSetting("SERVER_MODE", "music");
            builder.UseSetting("MusicWorkerOptions:Enabled", "false");

            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IHostedService>();
                services.RemoveAll<IModelCache>();
                services.AddSingleton<IModelCache>(new BundleCache());
            });
        }
    }

    private sealed class BundleCache : IModelCache
    {
        public bool IsModelEnsured(IModelDefinition model) => true;

        public Task<string> EnsureModelAsync(IModelDefinition model, CancellationToken cancellationToken)
        {
            return Task.FromResult(MusicModelGate.ModelDirectory!);
        }
    }
}
