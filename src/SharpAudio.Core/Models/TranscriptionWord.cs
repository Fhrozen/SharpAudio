// wiki: asr-engines#vad-and-timestamp-segments
namespace SharpAudio.Core.Models;

/// <summary>One word with its own timestamp (seconds from the start of the clip). Word timings are
/// only produced by engines that expose per-token alignment; otherwise they are proportional and
/// approximate.</summary>
public sealed record TranscriptionWord(int Id, double Start, double End, string Text, int SegmentId);
