// wiki: asr-engines#word-level-timestamps
using System.Text;
using System.Text.RegularExpressions;
using SharpAudio.Core.Models;

namespace SharpAudio.Core.Services;

/// <summary>Builds word timings for one segment. Tokens that carry real alignment are grouped into
/// words by whitespace; an engine without per-token alignment gets a proportional-by-character
/// fallback, which is approximate.</summary>
public static partial class WordTimingBuilder
{
    public static IReadOnlyList<TranscriptionWord> FromTokens(int segmentId, int firstId, IReadOnlyList<TokenTiming> tokens)
    {
        if (!tokens.Any(t => t.Start != 0 || t.End != 0))
        {
            return [];
        }

        var words = new List<TranscriptionWord>();
        var current = new StringBuilder();
        double wordStart = 0, wordEnd = 0;

        foreach (var token in tokens)
        {
            var text = token.Text;
            if (string.IsNullOrWhiteSpace(text) || IsSpecialToken(text))
            {
                continue; // special token carries no word text
            }

            var trimmed = text.Trim();
            if (current.Length == 0)
            {
                wordStart = token.Start;
                wordEnd = token.End;
                current.Append(trimmed);
            }
            else if (char.IsWhiteSpace(text[0]))
            {
                words.Add(new TranscriptionWord(firstId + words.Count, wordStart, wordEnd, current.ToString(), segmentId));
                current.Clear();
                wordStart = token.Start;
                wordEnd = token.End;
                current.Append(trimmed);
            }
            else
            {
                wordEnd = token.End;
                current.Append(trimmed);
            }
        }

        if (current.Length > 0)
        {
            words.Add(new TranscriptionWord(firstId + words.Count, wordStart, wordEnd, current.ToString(), segmentId));
        }

        return words;
    }

    public static IReadOnlyList<TranscriptionWord> Proportional(int segmentId, int firstId, string text, double start, double end)
    {
        var words = SplitWords(text);
        var totalChars = words.Sum(w => w.Length);
        if (totalChars == 0)
        {
            return [];
        }

        var result = new List<TranscriptionWord>(words.Count);
        var cursor = start;
        foreach (var word in words)
        {
            var wordEnd = cursor + (end - start) * word.Length / totalChars;
            result.Add(new TranscriptionWord(firstId + result.Count, cursor, wordEnd, word, segmentId));
            cursor = wordEnd;
        }

        return result;
    }

    private static bool IsSpecialToken(string text) => SpecialTokenRegex().IsMatch(text);

    [GeneratedRegex("^<\\|[^|]*\\|>\\s*$")]
    private static partial Regex SpecialTokenRegex();

    public static IReadOnlyList<string> SplitWords(string text) =>
        text.Split(null as char[], StringSplitOptions.RemoveEmptyEntries);
}
