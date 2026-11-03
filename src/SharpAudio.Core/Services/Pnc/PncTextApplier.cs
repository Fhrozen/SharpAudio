// wiki: pnc#wiring
using SharpAudio.Core.Models;

namespace SharpAudio.Core.Services.Pnc;

/// <summary>Applies a PnC engine to ASR output. The engine returns sentences (SBD flushes), so text is
/// rebuilt by joining them; segments are punctuated individually to keep their timestamps intact.</summary>
public static class PncTextApplier
{
    public static string Apply(IPncEngine engine, string text)
    {
        var sentences = engine.Apply(text);
        if (sentences.Count == 0)
        {
            return text;
        }

        return string.Join(" ", sentences);
    }

    public static TranscriptionResult Apply(IPncEngine engine, TranscriptionResult result)
    {
        var text = Apply(engine, result.Text);
        // Word text stays the raw ASR token text, so punctuation only changes the segment text.
        var segments = result.Segments?.Select(segment => segment with { Text = Apply(engine, segment.Text) }).ToList();

        return result with { Text = text, CharacterCount = text.Length, Segments = segments };
    }
}
