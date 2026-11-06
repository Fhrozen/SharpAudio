// wiki: diarization#request-wiring
using SharpAudio.Core.Contracts;
using SharpAudio.Core.Models;
using SharpAudio.Core.Services.Diar;

namespace SharpAudio.Core.Services;

/// <summary>Decorator that assigns a speaker to ASR segments when the request asks for diarization.
/// Diarization is worker-only, so this runs on the API side and calls <see cref="IDiarizer"/>, which is
/// the worker proxy in every mode. Segments are attributed by the diar turn they overlap most, so the
/// ASR text keeps its own spans. Streaming sessions are left undiarized because updates are
/// incremental.</summary>
public sealed class DiarizingTranscriber : IAsrTranscriber, IIdleTracking, IDisposable
{
    private readonly IAsrTranscriber _inner;
    private readonly IDiarModelCatalog _catalog;
    private readonly IModelCache _modelCache;
    private readonly IDiarizer _diarizer;
    private readonly IdleTrackingAggregate _tracking;

    public DiarizingTranscriber(
        IAsrTranscriber inner,
        IDiarModelCatalog catalog,
        IModelCache modelCache,
        IDiarizer diarizer)
    {
        _inner = inner;
        _catalog = catalog;
        _modelCache = modelCache;
        _diarizer = diarizer;
        // The inner transcriber is the only tracked source: the Sortformer engine lives in the worker
        // process, so the API has no pool of its own to release.
        _tracking = inner is IIdleTracking innerTracking
            ? new IdleTrackingAggregate(innerTracking)
            : new IdleTrackingAggregate();
    }

    public async Task<TranscriptionResult> TranscribeAsync(
        AsrModelDefinition model,
        string modelDirectory,
        AudioTranscriptionRequest request,
        byte[] audioBytes,
        CancellationToken cancellationToken)
    {
        var result = await _inner.TranscribeAsync(model, modelDirectory, request, audioBytes, cancellationToken);
        if (!request.Diarize)
        {
            return result;
        }

        if (!_catalog.TryGetModel(request.DiarModel ?? string.Empty, out var diarModel))
        {
            return result;
        }

        var diarDirectory = await _modelCache.EnsureModelAsync(diarModel!, cancellationToken);
        var diarization = await _diarizer.DiarizeAsync(diarModel!, diarDirectory, audioBytes, 0, cancellationToken);
        return SpeakerMapper.Apply(result, diarization.Segments);
    }

    public Task<IStreamingTranscriptionSession> CreateStreamingSessionAsync(
        AsrModelDefinition model,
        string modelDirectory,
        string? language,
        bool enableVad,
        bool enableEndpointing,
        double segmentSeconds,
        CancellationToken cancellationToken)
    {
        return _inner.CreateStreamingSessionAsync(model, modelDirectory, language, enableVad,
            enableEndpointing, segmentSeconds, cancellationToken);
    }

    public IReadOnlyDictionary<string, DateTime> GetLoadedEngines() => _tracking.GetLoadedEngines();

    public bool TryReleaseEngine(string engineKey) => _tracking.TryReleaseEngine(engineKey);

    public void Dispose() => _tracking.Dispose();
}
