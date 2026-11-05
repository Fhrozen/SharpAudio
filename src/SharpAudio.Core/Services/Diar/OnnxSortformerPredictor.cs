// wiki: diarization#sortformer-engine
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace SharpAudio.Core.Services.Diar;

/// <summary>Runs the exported offline graph for one utterance's mel frames. Kept separate from the
/// engine so the golden tests can feed a fake graph.</summary>
public interface ISortformerPredictor
{
    /// <summary>Runs the graph for <paramref name="mel"/> shaped [frames][nMels], returning probs as
    /// [output frames][speakers].</summary>
    float[][] Predict(float[][] mel);
}

/// <summary>Runs the exported Sortformer v2 offline graph. The IO contract is the export's own:
/// <c>features</c> is (1, n_mels, frames) so the engine's [frames][n_mels] rows are transposed, and
/// <c>features_length</c> is the mel frame count, not the mel band count. The 80 ms aggregation
/// happens inside the graph, so the caller sees one row per output frame.
/// <see cref="Microsoft.ML.OnnxRuntime.SessionOptions.IntraOpNumThreads"/> is pinned to 1 because the
/// committed checksums depend on reduction order.</summary>
public sealed class OnnxSortformerPredictor : ISortformerPredictor, IDisposable
{
    private readonly InferenceSession _session;
    private readonly SortformerModelConfig _config;
    private readonly int _outputIndex;
    private bool _disposed;

    public OnnxSortformerPredictor(InferenceSession session, SortformerModelConfig config)
    {
        _session = session;
        _config = config;

        var names = new List<string>();
        foreach (var output in session.OutputMetadata)
        {
            names.Add(output.Key);
        }

        _outputIndex = names.IndexOf("probs");
    }

    public float[][] Predict(float[][] mel)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var frames = mel.Length;
        var nMels = _config.NMels;

        var flat = new float[nMels * frames];
        for (var f = 0; f < frames; f++)
        {
            for (var m = 0; m < nMels; m++)
            {
                flat[m * frames + f] = mel[f][m];
            }
        }

        var features = new DenseTensor<float>(flat, new[] { 1, nMels, frames });
        var length = new DenseTensor<long>(new long[] { frames }, new[] { 1 });

        using var results = _session.Run([
            NamedOnnxValue.CreateFromTensor("features", features),
            NamedOnnxValue.CreateFromTensor("features_length", length),
        ]);

        var probs = results[_outputIndex].AsTensor<float>();
        var outFrames = probs.Dimensions[1];
        var speakers = probs.Dimensions[2];

        var rows = new float[outFrames][];
        for (var f = 0; f < outFrames; f++)
        {
            var row = new float[speakers];
            for (var s = 0; s < speakers; s++)
            {
                row[s] = probs[0, f, s];
            }

            rows[f] = row;
        }

        return rows;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _session.Dispose();
    }
}
