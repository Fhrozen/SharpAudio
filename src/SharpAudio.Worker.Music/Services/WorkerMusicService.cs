// wiki: music#worker-scaffold
using Grpc.Core;
using SharpAudio.Core.Health;
using SharpAudio.Core.Options;
using SharpAudio.Core.Services;
using SharpAudio.Core.Services.Music;
using SharpAudio.Core.Worker;
using SharpAudio.Worker.Music.Grpc;

namespace SharpAudio.Worker.Music.Services;

/// <summary>
/// gRPC service that performs music generation in the music worker process. The pipeline lives in
/// <see cref="MusicWorkerHandler"/> (Core), so this is RPC dispatch plus the idle record: model
/// resolution, request policy and the proto mapping are all testable there without ONNX.
/// </summary>
public sealed class WorkerMusicService : WorkerMusic.WorkerMusicBase, IDisposable
{
    private readonly WorkerServiceBase _base;
    private readonly MusicWorkerHandler _handler;

    public WorkerMusicService(IdleMonitor idleMonitor, MusicWorkerHandler handler)
    {
        // The handler runs through the shared engine pool rather than this base's single-active pool, so
        // the health check names the model in use through the provider.
        _base = new WorkerServiceBase(idleMonitor, () => handler.ActiveModelKey);
        _handler = handler;
    }

    public override async Task<GenerateResponse> Generate(GenerateRequest request, ServerCallContext context)
    {
        _base.RecordActivity();
        Console.WriteLine($"[Worker.Music] Generate request: engine={request.Engine}, model={request.ModelName}, prompt_len={request.Prompt.Length}");

        try
        {
            var response = await _handler.GenerateAsync(request, context.CancellationToken);
            Console.WriteLine($"[Worker.Music] Generation complete: {response.AudioDurationSeconds:F2}s audio, {response.ProcessingTimeSeconds:F2}s processing");
            return response;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[Worker.Music] Generation failed: {ex.GetType().Name}: {ex.Message}");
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
