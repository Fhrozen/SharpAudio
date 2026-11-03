// wiki: asr-engines#word-level-timestamps
namespace SharpAudio.Core.Models;

/// <summary>One engine token with its timing in seconds, normalised from whatever unit the engine
/// reports (whisper.cpp centisecond ticks, Nemotron frame cadence). A timing of 0 means the engine
/// produced no alignment for the token.</summary>
public sealed record TokenTiming(int Id, double Start, double End, string Text);
