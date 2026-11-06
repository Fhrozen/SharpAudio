// wiki: diarization#worker-scaffold
using Grpc.Core;
using SharpAudio.Core.Health;
using SharpAudio.Core.Services;
using SharpAudio.Core.Services.Diar;
using SharpAudio.Core.Worker;
using SharpAudio.Worker.Diar.Grpc;

namespace SharpAudio.Worker.Diar.Services;

/// <summary>
/// gRPC service that performs speaker diarization in the diarization worker process. The pipeline lives
/// in <see cref="DiarWorkerHandler"/> (Core), so this is RPC dispatch plus the idle record: model
/// resolution, the duration cap and the proto mapping are all testable there without ONNX.
/// </summary>
public sealed class WorkerDiarService : WorkerDiarization.WorkerDiarizationBase, IDisposable
{
    private readonly WorkerServiceBase _base;
    private readonly DiarWorkerHandler _handler;

    public WorkerDiarService(IdleMonitor idleMonitor, DiarWorkerHandler handler)
    {
        // The handler runs through the shared engine pool rather than this base's single-active pool, so
        // the health check names the model in use through the provider.
        _base = new WorkerServiceBase(idleMonitor, () => handler.ActiveModelKey);
        _handler = handler;
    }

    public override Task<DiarizeResponse> Diarize(DiarizeRequest request, ServerCallContext context)
    {
        _base.RecordActivity();
        Console.WriteLine($"[Worker.Diar] Diarize request: engine={request.Engine}, model={request.ModelName}, bytes={request.AudioBytes.Length}");

        try
        {
            var response = _handler.Diarize(request, context.CancellationToken);
            Console.WriteLine($"[Worker.Diar] Diarization complete: {response.Segments.Count} segments, {response.AudioDurationSeconds:F2}s audio, {response.ProcessingTimeSeconds:F2}s processing");
            return Task.FromResult(response);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[Worker.Diar] Diarization failed: {ex.GetType().Name}: {ex.Message}");
            throw;
        }
    }

    public override Task<HealthCheckResponse> HealthCheck(HealthCheckRequest request, ServerCallContext context)
    {
        return Task.FromResult(_base.BuildHealthCheck());
    }

    public void Dispose()
    {
        _base.Dispose();
    }
}
