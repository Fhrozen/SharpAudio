// wiki: music#domain-model-and-abstractions
using System.Text.Json.Serialization;

namespace SharpAudio.Core.Contracts;

/// <summary>Parsed JSON body from a POST /v1/audio/music request.</summary>
public sealed class MusicGenerationRequest
{
    public string Model { get; init; } = string.Empty;
    public string Prompt { get; init; } = string.Empty;

    [JsonPropertyName("negative_prompt")]
    public string NegativePrompt { get; init; } = string.Empty;

    /// <summary>Length of the generation in seconds; clamped by the task options when omitted.</summary>
    [JsonPropertyName("duration")]
    public int DurationSeconds { get; init; }

    /// <summary>Sampler steps; the pingpong sampler is used when this is left at the default.</summary>
    public int Steps { get; init; }

    public long Seed { get; init; }

    /// <summary>Container the response is served in. WAV is always available; MP3 needs ffmpeg, so the
    /// encoder decides whether a value here is acceptable rather than the endpoint guessing.</summary>
    [JsonPropertyName("response_format")]
    public string ResponseFormat { get; init; } = "wav";
}
