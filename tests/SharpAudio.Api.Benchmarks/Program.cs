// wiki: testing#benchmarks
using System.Diagnostics;
using System.Text;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Filters;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Running;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NAudio.SoundFile;
using SharpAudio.Core.Models;
using SharpAudio.Core.Options;
using SharpAudio.Core.Services;
using SharpAudio.Core.Services.AudioDecoders;
using SharpAudio.Core.Services.Pnc;

// Baseline hot-path benchmarks for the refactor plan (docs plan Phase 0.2).
// Deliberately excludes anything that touches ONNX, Whisper or espeak so the whole
// suite runs in CI without model weights.
var config = ManualConfig.Create(DefaultConfig.Instance)
    .AddJob(Job.Default.WithWarmupCount(3).WithIterationCount(5));

// AudioDecodeBenchmarks (the Phase 0 managed-decoder gate) synthesizes its fixtures with
// ffmpeg, so it can only run where ffmpeg exists - the test image has it, the plain SDK image
// used by ./dotnet.sh does not.
if (!FfmpegGate.IsAvailable)
{
    config = config.AddFilter(new SimpleFilter(b => b.Descriptor.Type != typeof(AudioDecodeBenchmarks)));
    Console.WriteLine("AudioDecodeBenchmarks skipped: " + FfmpegGate.SkipReason);
}

// Speed alone is not enough for the gate: a managed decoder that is fast but produces different
// samples than ffmpeg would change ASR output. DECODE_VERIFY=1 compares every managed decoder
// against ffmpeg's PCM for the same fixture before the benchmark run.
if (Environment.GetEnvironmentVariable("DECODE_VERIFY") == "1")
{
    await DecodeVerifier.RunAsync();
    return;
}

BenchmarkSwitcher.FromAssembly(typeof(WavWriterBenchmarks).Assembly).Run(args, config);

[MemoryDiagnoser]
public class WavWriterBenchmarks
{
    private float[] _samples = null!;
    private byte[] _pcm = null!;

    [GlobalSetup]
    public void Setup()
    {
        _samples = new float[3000]; // ~3 s VAD span at 16 kHz
        for (var i = 0; i < _samples.Length; i++)
        {
            _samples[i] = (float)(Math.Sin(i * 0.01) * 0.5);
        }

        _pcm = new byte[_samples.Length * 2];
        for (var i = 0; i < _samples.Length; i++)
        {
            var value = (short)(Math.Clamp(_samples[i], -1f, 1f) * short.MaxValue);
            _pcm[i * 2] = (byte)(value & 0xFF);
            _pcm[i * 2 + 1] = (byte)((value >> 8) & 0xFF);
        }
    }

    [Benchmark]
    public byte[] EncodeMono16kWav() => WavAudioUtils.EncodeMono16kWav(_samples);

    [Benchmark]
    public byte[] WrapPcm16MonoAsWav() => WavAudioUtils.WrapPcm16MonoAsWav(_pcm, sampleRate: 16000);

    [Benchmark]
    public double GetDurationSeconds()
    {
        var wav = WavAudioUtils.WrapPcm16MonoAsWav(_pcm, sampleRate: 16000);
        return WavAudioUtils.GetDurationSeconds(wav);
    }
}

[MemoryDiagnoser]
public class VadPipelineBenchmarks
{
    private float[] _probabilities = null!;
    private float[] _window = null!;
    private VadOptions _options = null!;

    [GlobalSetup]
    public void Setup()
    {
        _options = new VadOptions();
        _probabilities = new float[5000]; // ~50 s of 10 ms frames
        var rng = new Random(1);
        for (var i = 0; i < _probabilities.Length; i++)
        {
            _probabilities[i] = (i / 500) % 3 == 0 ? 0.05f : 0.85f + (float)rng.NextDouble() * 0.1f;
        }

        _window = new float[160];
        for (var i = 0; i < _window.Length; i++)
        {
            _window[i] = 0.7f;
        }
    }

    [Benchmark]
    public IReadOnlyList<SpeechSpan> Segment() => VadSegmenter.Segment(_probabilities, frameMs: 10, _options);

    [Benchmark]
    public int CompleteWindows()
    {
        var stream = new VadWindowStream(160, 16000);
        var count = 0;
        for (var chunk = 0; chunk < 30; chunk++)
        {
            foreach (var _ in stream.CompleteWindows(_window))
            {
                count++;
            }
        }

        return count;
    }

    [Benchmark]
    public int TryNextWindowSpan()
    {
        var stream = new VadWindowStream(160, 16000);
        var samples = 0;
        for (var chunk = 0; chunk < 30; chunk++)
        {
            for (var offset = 0; offset < _window.Length;)
            {
                if (!stream.TryNextWindow(_window.AsSpan(offset), out var window, out var consumed))
                {
                    break;
                }

                offset += consumed;
                samples += window.Length;
            }
        }

        return samples;
    }
}

[MemoryDiagnoser]
public class TextSanitizerBenchmarks
{
    private string _markdown = null!;

    [GlobalSetup]
    public void Setup()
    {
        var sb = new StringBuilder();
        for (var i = 0; i < 40; i++)
        {
            sb.Append("## Heading ").Append(i).Append('\n');
            sb.Append("- bullet *emphasis* and `code` (parenthesis) \n");
            sb.Append("[link](https://example.com/path) then more text with  extra   spaces.\n");
            sb.Append("Sentence with — em dash and ， CJK comma.\n\n\n\n");
        }

        _markdown = sb.ToString();
    }

    [Benchmark]
    public string Sanitize() => TextSanitizer.Sanitize(_markdown);
}

[MemoryDiagnoser]
public class TokenizerBenchmarks
{
    private UnigramSentencePieceTokenizer _tokenizer = null!;
    private string _text = null!;

    [GlobalSetup]
    public void Setup()
    {
        var pieces = new List<SentencePiecePiece>();
        pieces.Add(new SentencePiecePiece("<unk>", 0f, SentencePiecePieceType.Unknown));
        pieces.Add(new SentencePiecePiece("<s>", 0f, SentencePiecePieceType.Control));
        pieces.Add(new SentencePiecePiece("</s>", 0f, SentencePiecePieceType.Control));
        pieces.Add(new SentencePiecePiece("<pad>", 0f, SentencePiecePieceType.Control));

        for (var c = 0; c < 128; c++)
        {
            pieces.Add(new SentencePiecePiece(((char)c).ToString(), 1f, SentencePiecePieceType.Normal));
        }

        for (var word = 0; word < 900; word++)
        {
            pieces.Add(new SentencePiecePiece("▁" + Word(word), 3f, SentencePiecePieceType.Normal));
        }

        for (var word = 0; word < 900; word++)
        {
            pieces.Add(new SentencePiecePiece(Word(word), 2.5f, SentencePiecePieceType.Normal));
        }

        _tokenizer = new UnigramSentencePieceTokenizer(pieces, byteFallback: true);

        var sb = new StringBuilder();
        for (var i = 0; i < 60; i++)
        {
            sb.Append("the quick brown fox jumps over the lazy dog while nobody watches closely ");
        }

        _text = sb.ToString();
    }

    private static string Word(int index)
    {
        var letters = "abcdefghijklmnopqrstuvwxyz";
        var length = 3 + index % 6;
        var sb = new StringBuilder(length);
        for (var i = 0; i < length; i++)
        {
            sb.Append(letters[(index * 7 + i * 11) % letters.Length]);
        }

        return sb.ToString();
    }

    [Benchmark]
    public IReadOnlyList<TokenWord> Encode() => _tokenizer.Encode(_text);
}

[MemoryDiagnoser]
public class PncWindowPlannerBenchmarks
{
    private int[] _ids = null!;
    private PncModelConfig _config = null!;

    [GlobalSetup]
    public void Setup()
    {
        _ids = new int[4000];
        for (var i = 0; i < _ids.Length; i++)
        {
            _ids[i] = i % 512;
        }

        _config = new PncModelConfig
        {
            PreLabels = ["<NULL>", "<COMMA>"],
            PostLabels = ["<NULL>", "<PERIOD>"],
            MaxLength = 256,
            Overlap = 32,
            PadId = 0,
            UnkId = 1,
        };
    }

    [Benchmark]
    public IReadOnlyList<PncWindow> Plan() => PncWindowPlanner.Plan(_ids, _config);
}

/// <summary>Shape baseline for the pending-buffer pattern used by
/// <c>NemotronAsrEngine</c> (<c>GetRange(...).ToArray()</c> then <c>RemoveRange</c> on a
/// <c>List&lt;byte&gt;</c>). Work per chunk grows with the buffer, so the cost is quadratic in
/// stream length. Measured at three sizes so the quadratic term is visible; the ring-buffer
/// rewrite in Phase 4 should make the three rows grow linearly instead.</summary>
[MemoryDiagnoser]
public class PendingBufferShapeBenchmarks
{
    private byte[] _buffer = null!;

    [Params(1000, 5000, 20000)]
    public int ChunkCount;

    [GlobalSetup]
    public void Setup()
    {
        _buffer = new byte[ChunkCount * 320];
        for (var i = 0; i < ChunkCount * 320; i++)
        {
            _buffer[i] = (byte)(i % 256);
        }
    }

    [Benchmark]
    public int DrainCurrentPattern()
    {
        var buffer = new List<byte>(_buffer);
        var total = 0;
        for (var chunk = 0; chunk < ChunkCount; chunk++)
        {
            var slice = buffer.GetRange(0, 320).ToArray();
            buffer.RemoveRange(0, 320);
            total += slice.Length;
        }

        return total;
    }

    [Benchmark]
    public int DrainRingBuffer()
    {
        var ring = new ByteRingBuffer(_buffer.Length);
        ring.Add(_buffer);
        var scratch = new byte[320];
        var total = 0;
        for (var chunk = 0; chunk < ChunkCount; chunk++)
        {
            ring.CopyTo(scratch);
            ring.Advance(320);
            total += scratch.Length;
        }

        return total;
    }
}

[MemoryDiagnoser]
public class ModelCacheEnsureBenchmarks
{
    private ModelCache _cache = null!;
    private AsrModelDefinition _model = null!;

    [GlobalSetup]
    public async Task Setup()
    {
        var directory = Path.Combine(Path.GetTempPath(), "sharp-audio-baseline-cache");
        _cache = new ModelCache(new NoopHttpClientFactory(), Options.Create(new ModelCacheOptions { CacheDirectory = directory }), NullLogger<ModelCache>.Instance);

        _model = new AsrModelDefinition
        {
            Name = "baseline-model",
            Engine = "whisper",
            Assets = Enumerable.Range(0, 12).Select(i => new ModelAsset { RelativePath = $"part{i}.onnx", Url = "https://example.invalid/part" }).ToList(),
        };

        for (var i = 0; i < 12; i++)
        {
            var path = Path.Combine(directory, _model.Name, $"part{i}.onnx");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "cached");
        }

        await _cache.EnsureModelAsync(_model, CancellationToken.None);
    }

    [Benchmark]
    public async Task<string> EnsureModelAlreadyCached() => await _cache.EnsureModelAsync(_model, CancellationToken.None);
}

/// <summary>Keeps the benchmark free of network: every asset already exists on disk, so the
/// fast path is the one being measured.</summary>
internal sealed class NoopHttpClientFactory : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(new NoopHandler());

    private sealed class NoopHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK));
    }
}

/// <summary>Checks whether the `ffmpeg` binary is available on PATH. Mirrors
/// <c>SharpAudio.Api.IntegrationTests.Support.FfmpegTestGate</c>; the benchmark project cannot
/// reference the integration test project, so this is a local copy.</summary>
internal static class FfmpegGate
{
    private static readonly Lazy<bool> Available = new(CheckAvailable);

    public static bool IsAvailable => Available.Value;

    public const string SkipReason = "Skipped: ffmpeg binary not found on PATH.";

    private static bool CheckAvailable()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "ffmpeg",
                Arguments = "-version",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            });

            process?.WaitForExit(5000);
            return process is { ExitCode: 0 };
        }
        catch
        {
            return false;
        }
    }
}

/// <summary>Phase 0 gate for the managed-decoder plan (docs/plans/FEATURES_PLAN.md): compares the
/// external ffmpeg process against the pure-managed candidates (EggEncoder, NAudio/libsndfile) on
/// the decode + mono/16-bit normalization + WAV wrap path an in-process decoder would replace.
/// Fixtures are synthesized with ffmpeg, so the whole class is filtered out when ffmpeg is absent.
/// AAC/MP4 is deliberately left out of the matrix: libsndfile has no AAC decoder, so that format
/// is EggEncoder-only and cannot be compared on a level footing.</summary>
[MemoryDiagnoser]
public class AudioDecodeBenchmarks
{
    private const int SourceSampleRate = 44100;

    private static readonly Dictionary<(string Format, int Seconds), byte[]> Fixtures = new();
    private static readonly HashSet<string> ReportedFormats = new();

    [Params("wav", "mp3", "flac", "ogg", "opus")]
    public string Format { get; set; } = "wav";

    [Params(5, 30, 60)]
    public int Seconds { get; set; } = 30;

    private byte[] _input = null!;
    private bool _naudioSupported;

    [GlobalSetup]
    public async Task Setup()
    {
        _input = await GetFixtureAsync(Format, Seconds);
        _naudioSupported = IsLibsndfileAvailable() && TryOpenWithLibsndfile(_input);

        if (ReportedFormats.Add(Format))
        {
            Console.WriteLine(_naudioSupported
                ? $"libsndfile can decode '{Format}' ({SoundFileCapabilities.LibraryVersion})"
                : $"libsndfile cannot decode '{Format}': the NAudio column reports ~0 ms for it.");
        }
    }

    // The baseline is the ffmpeg-first path, so the mode is pinned here rather than taken from the default.
    internal static readonly AudioDecoderOptions Options = new() { FallbackMode = AudioDecoderFallbackMode.Ffmpeg };
    internal static readonly AudioFormatConverter FfmpegConverter = new(new AudioDecoderRegistry([], new FfmpegDecoder(Options), Options));
    internal static readonly EggEncoderDecoder Egg = new();
    internal static readonly NaudioDecoder Naudio = new();

    [Benchmark(Baseline = true)]
    public Task<byte[]> Ffmpeg() => FfmpegConverter.ToPcm16WavAsync(_input, CancellationToken.None);

    [Benchmark]
    public Task<byte[]> EggEncoder() => Egg.DecodeAsync(_input, CancellationToken.None);

    [Benchmark]
    public Task<byte[]> NaAudio() => _naudioSupported ? Naudio.DecodeAsync(_input, CancellationToken.None) : Task.FromResult(Array.Empty<byte>());

    private static bool IsLibsndfileAvailable()
    {
        try
        {
            return SoundFileCapabilities.LibraryVersion.Contains("libsndfile", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static bool TryOpenWithLibsndfile(byte[] input)
    {
        try
        {
            using var reader = new SoundFileReader(new MemoryStream(input));
            return true;
        }
        catch
        {
            return false;
        }
    }

    internal static async Task<byte[]> GetFixtureAsync(string format, int seconds)
    {
        if (Fixtures.TryGetValue((format, seconds), out var cached))
        {
            return cached;
        }

        // Deliberately 44.1 kHz rather than 16 kHz so the IsPcm16Mono16kWav fast path never
        // short-circuits the wav fixture, and a two-tone signal rather than a pure sine so every
        // codec has real content to work with.
        var sourceWav = BuildSourceWav(seconds);
        var fixture = format == "wav" ? sourceWav : await EncodeFixtureAsync(sourceWav, format);

        Fixtures[(format, seconds)] = fixture;
        return fixture;
    }

    private static byte[] BuildSourceWav(int seconds)
    {
        var samples = SourceSampleRate * seconds;
        var pcm = new byte[samples * 2];

        for (var i = 0; i < samples; i++)
        {
            var value = Math.Sin(2 * Math.PI * 220 * i / SourceSampleRate) * 0.4
                      + Math.Sin(2 * Math.PI * 1100 * i / SourceSampleRate) * 0.2;
            var sample = (short)(Math.Clamp(value, -1.0, 1.0) * short.MaxValue);
            pcm[i * 2] = (byte)(sample & 0xFF);
            pcm[i * 2 + 1] = (byte)((sample >> 8) & 0xFF);
        }

        return WavAudioUtils.WrapPcmAsWav(pcm, SourceSampleRate);
    }

    private static async Task<byte[]> EncodeFixtureAsync(byte[] wavBytes, string format)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            ArgumentList = { "-hide_banner", "-loglevel", "error", "-i", "pipe:0", "-f", format, "pipe:1" },
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using var process = new Process { StartInfo = startInfo };

        if (!process.Start())
        {
            throw new InvalidOperationException("Failed to start ffmpeg for fixture generation.");
        }

        // Drain stdout/stderr before writing stdin, so a multi-megabyte input can't deadlock
        // against ffmpeg blocking on a full, unread output pipe.
        var stdoutTask = ReadAllBytesAsync(process.StandardOutput.BaseStream);
        var stderrTask = process.StandardError.ReadToEndAsync();

        await process.StandardInput.BaseStream.WriteAsync(wavBytes);
        await process.StandardInput.BaseStream.FlushAsync();
        process.StandardInput.Close();

        var output = await stdoutTask;
        var error = await stderrTask;
        await process.WaitForExitAsync();

        if (process.ExitCode != 0 || output.Length == 0)
        {
            throw new InvalidOperationException($"ffmpeg could not generate the '{format}' fixture: {error}");
        }

        return output;
    }

    private static async Task<byte[]> ReadAllBytesAsync(Stream stream)
    {
        var buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(64 * 1024);

        try
        {
            using var ms = new MemoryStream();

            int read;
            while ((read = await stream.ReadAsync(buffer, 0, buffer.Length)) > 0)
            {
                ms.Write(buffer, 0, read);
            }

            return ms.ToArray();
        }
        finally
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}

/// <summary>Correctness half of the Phase 0 gate. Decodes the same fixture with ffmpeg and each
/// managed library and compares mono PCM sample by sample. Codecs round differently, so a few
/// LSBs of disagreement is expected; a format that diverges materially stays on ffmpeg.</summary>
internal static class DecodeVerifier
{
    private const int Seconds = 30;

    // A decoder that does not trim the final partial Opus frame can differ from ffmpeg by up to
    // one frame (20 ms at 48 kHz). That is inherent to the format, so it is reported rather than
    // treated as a failure. Every other format must match exactly.
    private const int OpusFrameTolerance = 960;

    public static async Task RunAsync()
    {
        foreach (var format in new[] { "wav", "mp3", "flac", "ogg", "opus" })
        {
            var tolerance = format == "opus" ? OpusFrameTolerance : 0;
            var input = await AudioDecodeBenchmarks.GetFixtureAsync(format, Seconds);
            var reference = WavAudioUtils.ReadMonoFloat(await AudioDecodeBenchmarks.FfmpegConverter.ToPcm16WavAsync(input, CancellationToken.None), 44100);

            Report(format, "EggEncoder", WavAudioUtils.ReadMonoFloat(await AudioDecodeBenchmarks.Egg.DecodeAsync(input, CancellationToken.None), 44100), reference, tolerance);

            try
            {
                Report(format, "NAudio", WavAudioUtils.ReadMonoFloat(await AudioDecodeBenchmarks.Naudio.DecodeAsync(input, CancellationToken.None), 44100), reference, tolerance);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  {format,-5} NAudio    unavailable: {ex.Message}");
            }
        }
    }

    private static void Report(string format, string library, float[] actual, float[] expected, int toleranceFrames)
    {
        var lengthDiff = actual.Length - expected.Length;
        if (Math.Abs(lengthDiff) > toleranceFrames)
        {
            Console.WriteLine($"  {format,-5} {library,-10} LENGTH MISMATCH: {actual.Length} vs {expected.Length} frames");
            return;
        }

        var compared = Math.Min(actual.Length, expected.Length);
        var maxLsb = 0.0;
        var meanLsb = 0.0;
        for (var i = 0; i < compared; i++)
        {
            var diff = Math.Abs(actual[i] - expected[i]) * 32768.0;
            maxLsb = Math.Max(maxLsb, diff);
            meanLsb += diff;
        }

        meanLsb /= compared;
        var length = lengthDiff == 0 ? $"frames={actual.Length}" : $"frames={actual.Length} ({lengthDiff:+0;-0} vs ffmpeg)";
        Console.WriteLine($"  {format,-5} {library,-10} {length} max_diff={maxLsb:F1} LSB mean_diff={meanLsb:F3} LSB");
    }
}
