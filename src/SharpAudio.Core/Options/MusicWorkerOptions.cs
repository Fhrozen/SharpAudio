// wiki: music#worker-process-and-di-wiring
using SharpAudio.Core.Worker;

namespace SharpAudio.Core.Options;

/// <summary>Worker process settings for the music task. The response carries generated audio, so the
/// send limit is the large one and the request stays small.</summary>
public sealed class MusicWorkerOptions : WorkerTaskOptions
{
    public const string SectionName = "MusicWorkerOptions";

    public MusicWorkerOptions()
    {
        ExecutablePath = "./worker-music/SharpAudio.Worker.Music";
        PortRangeStart = 50251;
        StartupTimeoutSeconds = 60;
        MaxReceiveMessageBytes = 100 * 1024 * 1024;
        MaxSendMessageBytes = 10 * 1024 * 1024;
    }

    /// <summary>Default length of a generation when the request does not ask for one.</summary>
    public int DefaultDurationSeconds { get; set; } = 30;

    /// <summary>Hard cap on requestable length, independent of the model's own limit.</summary>
    public int MaxDurationSeconds { get; set; } = 384;

    /// <summary>Hard cap on sampler steps, so a request cannot make the DiT loop run arbitrarily long.</summary>
    public int MaxSteps { get; set; } = 64;

    /// <summary>Request policy, applied at the boundary a request enters (the generator, or the proxy in
    /// worker mode). Zero means "not asked for", so the default applies.</summary>
    public int ResolveDurationSeconds(int requested) =>
        requested <= 0 ? DefaultDurationSeconds : Math.Min(requested, MaxDurationSeconds);

    /// <summary>Zero leaves the bundle's own default; the caller resolves that because only an engine
    /// knows it.</summary>
    public int ResolveSteps(int requested) => requested <= 0 ? 0 : Math.Min(requested, MaxSteps);

    /// <summary>Zero means unspecified, so a random seed is chosen; a given seed is used as-is so a run can
    /// be reproduced. Engines narrow the seed to int.</summary>
    public long ResolveSeed(long requested) => requested == 0 ? Random.Shared.NextInt64(1, long.MaxValue) : requested;
}
