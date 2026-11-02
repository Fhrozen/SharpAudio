// wiki: music#engine
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SharpAudio.Core.Services.Pnc;

namespace SharpAudio.Core.Services.Music;

/// <summary>
/// The four-graph pipeline: tokenizer -> text encoder -> number conditioner -> DiT loop -> decoder.
/// Returns interleaved stereo float at the bundle's sample rate; WAV encoding is a later step.
/// </summary>
public interface IMusicEngine : IDisposable
{
    MusicBundleConfig Config { get; }

    /// <summary>Generate <paramref name="seconds"/> of audio for <paramref name="prompt"/>. The noise
    /// source is a parameter so the golden tests can feed a deterministic one.</summary>
    float[] Generate(string prompt, int seconds, int steps, LatentNoiseSource noise);
}

/// <summary>
/// Engine wiring. Three things the graph contract forces:
/// <list type="bullet">
/// <item>the text encoder implements learned padding inside the graph, so pad positions get a learned
/// embedding rather than zeros — a real attention mask is required, and an all-ones mask produces a
/// different conditioning tensor;</item>
/// <item>the decoder has no Clip node, so the engine clamps to [-1, 1] itself;</item>
/// <item>the padded latent tail decodes to garbage, so the engine zeroes it after decoding.</item>
/// </list>
/// The stages are public because the decoder graph contains a live RandomNormalLike node, so its output is
/// stochastic and cannot be asserted by checksum; the golden tests assert the three reproducible graphs
/// stage by stage and then assert only properties the decoder's randomness cannot affect.
/// <see cref="Microsoft.ML.OnnxRuntime.SessionOptions.IntraOpNumThreads"/> is pinned to 1 because the
/// committed checksums depend on reduction order; a multi-threaded session can produce different bits.
/// Sessions are owned by one caller at a time, like the other engines.
/// </summary>
public sealed class StableAudioEngine : IMusicEngine
{
    private readonly InferenceSession _textEncoder;
    private readonly InferenceSession _numberConditioner;
    private readonly InferenceSession _dit;
    private readonly InferenceSession _decoder;
    private readonly ITokenizer _tokenizer;
    private readonly object _gate = new();
    private bool _disposed;

    public MusicBundleConfig Config { get; }

    public StableAudioEngine(string bundleDirectory, ITokenizer tokenizer)
    {
        Config = MusicBundleConfig.LoadFile(Path.Combine(bundleDirectory, "config.json"));
        _tokenizer = tokenizer;

        var options = new Microsoft.ML.OnnxRuntime.SessionOptions
        {
            LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR,
            IntraOpNumThreads = 1,
        };

        _textEncoder = Open(bundleDirectory, "text_encoder", options);
        _numberConditioner = Open(bundleDirectory, "number_conditioner", options);
        _dit = Open(bundleDirectory, "dit", options);
        _decoder = Open(bundleDirectory, "decoder", options);
    }

    private InferenceSession Open(string bundleDirectory, string graph, Microsoft.ML.OnnxRuntime.SessionOptions options) =>
        new(Path.Combine(bundleDirectory, Config.GraphFiles[graph]), options);

    public float[] Generate(string prompt, int seconds, int steps, LatentNoiseSource noise)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        seconds = Math.Clamp(seconds, Config.MinSeconds, Config.MaxSeconds);
        steps = steps <= 0 ? Config.DefaultSteps : steps;

        var latentLength = MusicSchedule.LatentLength(seconds, Config.SampleRate, Config.AudioAlign);
        var valid = MusicSchedule.ValidPositions(seconds, Config.SampleRate, Config.DownsamplingRatio, Config.AudioAlign);
        var mask = MusicSampler.PaddingMask(latentLength, valid);

        var embedding = ConditionEmbedding(seconds);
        var crossAttnCond = BuildCrossAttnCond(EncodeText(prompt), embedding);

        var x = new float[Config.IoChannels * latentLength];
        noise.Next(x);
        x = RunDiTLoop(x, crossAttnCond, embedding, mask, steps, noise);

        var audio = DecodeLatents(x, latentLength);
        return BuildSamples(audio, mask);
    }

    /// <summary>Clamp, zero the padded tail, then interleave per latent position, which is the order a
    /// stereo stream uses. A masked position is zeroed to exactly 0, already inside [-1, 1], so the order
    /// of the two does not matter.</summary>
    public float[] BuildSamples(float[] audio, bool[] mask)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var latentLength = mask.Length;
        var ratio = Config.DownsamplingRatio;
        var channels = Config.AudioChannels;
        var samples = new float[channels * latentLength * ratio];
        for (var position = 0; position < latentLength; position++)
        {
            if (!mask[position])
            {
                continue;
            }

            for (var channel = 0; channel < channels; channel++)
            {
                for (var offset = 0; offset < ratio; offset++)
                {
                    var sample = audio[channel * latentLength * ratio + position * ratio + offset];
                    samples[(position * ratio + offset) * channels + channel] = Math.Clamp(sample, -1f, 1f);
                }
            }
        }

        return samples;
    }

    /// <summary>Encode and pad to the window, then run the text encoder. The attention mask marks which
    /// positions are real: the graph applies learned padding, so an all-ones mask gives a different
    /// tensor than the real one.</summary>
    public float[] EncodeText(string prompt)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        List<NamedOnnxValue> inputs;
        lock (_gate)
        {
            var ids = new List<int>();
            foreach (var word in _tokenizer.Encode(prompt))
            {
                foreach (var piece in word.Pieces)
                {
                    ids.Add(piece.Id);
                }
            }

            var idsTensor = new long[Config.TextMaxLength];
            var attentionMask = new long[Config.TextMaxLength];
            for (var i = 0; i < Config.TextMaxLength; i++)
            {
                idsTensor[i] = i < ids.Count ? ids[i] : 0;
                attentionMask[i] = i < ids.Count ? 1 : 0;
            }

            inputs =
            [
                NamedOnnxValue.CreateFromTensor("input_ids", new DenseTensor<long>(idsTensor, [1, Config.TextMaxLength])),
                NamedOnnxValue.CreateFromTensor("attention_mask", new DenseTensor<long>(attentionMask, [1, Config.TextMaxLength])),
            ];
        }

        return Run(_textEncoder, inputs);
    }

    /// <summary>Run the number conditioner; the output is (1, 1, cond_dim), which the DiT takes squeezed
    /// as global_embed.</summary>
    public float[] ConditionEmbedding(int seconds)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var secondsTensor = new DenseTensor<float>(new float[] { seconds }, [1]);
        return Run(_numberConditioner, [NamedOnnxValue.CreateFromTensor("seconds", secondsTensor)]);
    }

    /// <summary>Append the conditioning embedding as the extra token that makes cross_attn_cond
    /// (1, cross_attn_seq_len, cond_dim).</summary>
    public float[] BuildCrossAttnCond(float[] features, float[] embedding)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var cond = new float[Config.CrossAttnSeqLen * Config.CondDim];
        features.CopyTo(cond, 0);
        embedding.CopyTo(cond, Config.TextMaxLength * Config.CondDim);
        return cond;
    }

    /// <summary>One DiT call at noise fraction <paramref name="t"/>.</summary>
    public float[] RunDiT(float[] x, float[] crossAttnCond, float[] globalEmbed, bool[] mask, float t)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var latentLength = mask.Length;

        // local_add_cond is the inpaint path; for plain text-to-audio it is zeros, and its second
        // dimension is the conditioning sequence length, not the latent length.
        var inputs = new List<NamedOnnxValue>
        {
            NamedOnnxValue.CreateFromTensor("x", new DenseTensor<float>(x, [1, Config.IoChannels, latentLength])),
            NamedOnnxValue.CreateFromTensor("t", new DenseTensor<float>(new float[] { t }, [1])),
            NamedOnnxValue.CreateFromTensor("cross_attn_cond", new DenseTensor<float>(crossAttnCond, [1, Config.CrossAttnSeqLen, Config.CondDim])),
            NamedOnnxValue.CreateFromTensor("global_embed", new DenseTensor<float>(globalEmbed, [1, Config.CondDim])),
            NamedOnnxValue.CreateFromTensor("local_add_cond", new DenseTensor<float>(
                new float[Config.CrossAttnSeqLen * latentLength], [1, Config.CrossAttnSeqLen, latentLength])),
            NamedOnnxValue.CreateFromTensor("padding_mask", new DenseTensor<bool>(mask, [1, latentLength])),
        };

        return Run(_dit, inputs);
    }

    /// <summary>The pingpong loop over the DiT graph, starting from <paramref name="x"/>. The noise
    /// source is called once per step, after the step, matching upstream's randn_like after denoise.</summary>
    public float[] RunDiTLoop(float[] x, float[] crossAttnCond, float[] globalEmbed, bool[] mask, int steps,
                              LatentNoiseSource noise)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var count = Config.IoChannels * mask.Length;
        var schedule = MusicSchedule.BuildSchedule(steps);

        for (var step = 0; step < steps; step++)
        {
            var ditOutput = RunDiT(x, crossAttnCond, globalEmbed, mask, (float)schedule[step]);

            var noiseValues = new float[count];
            noise.Next(noiseValues);
            x = MusicSampler.Step(x, ditOutput, (float)schedule[step], (float)schedule[step + 1], noiseValues);
        }

        return x;
    }

    /// <summary>Decode without clamping, so the golden test can see what the graph actually produced.</summary>
    public float[] DecodeLatents(float[] latents, int latentLength)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        return Run(_decoder, [NamedOnnxValue.CreateFromTensor("latents",
            new DenseTensor<float>(latents, [1, Config.IoChannels, latentLength]))]);
    }

    private static float[] Run(InferenceSession session, List<NamedOnnxValue> inputs) =>
        session.Run(inputs).First().AsTensor<float>().ToArray();

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _textEncoder.Dispose();
        _numberConditioner.Dispose();
        _dit.Dispose();
        _decoder.Dispose();
    }
}
