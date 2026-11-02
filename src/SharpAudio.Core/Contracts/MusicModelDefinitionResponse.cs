// wiki: music#domain-model-and-abstractions
namespace SharpAudio.Core.Contracts;

/// <summary>
/// Detailed information about a music model, including the containers this instance can actually serve —
/// that depends on the image's ffmpeg build, so the frontend is told rather than guessing.
/// </summary>
/// <param name="Name">Model identifier (e.g., stable-audio-3-small-music)</param>
/// <param name="DisplayName">Human-readable model name</param>
/// <param name="Description">Model description and license terms</param>
/// <param name="SupportedResponseFormats">Containers the response encoder can produce right now</param>
public sealed record MusicModelDefinitionResponse(
    string Name,
    string DisplayName,
    string Description,
    IReadOnlyList<string> SupportedResponseFormats);
