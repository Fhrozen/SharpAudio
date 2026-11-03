// wiki: testing#unit-tests
using SharpAudio.Core.Models;
using SharpAudio.Core.Services;

namespace SharpAudio.Api.Tests;

public sealed class WordTimingBuilderTests
{
    [Fact]
    public void FromTokens_groups_tokens_on_whitespace_and_keeps_token_timings()
    {
        var tokens = new[]
        {
            new TokenTiming(1, 0.0, 0.4, "<|0.00|>"),
            new TokenTiming(2, 0.4, 0.8, " hello"),
            new TokenTiming(3, 0.8, 1.2, "there"),
            new TokenTiming(4, 1.2, 1.6, " world")
        };

        var words = WordTimingBuilder.FromTokens(1, 1, tokens);

        Assert.Equal(2, words.Count);
        Assert.Equal("hellothere", words[0].Text); // token 3 has no leading whitespace, so it continues the word
        Assert.Equal(0.4, words[0].Start); // the special timestamp token is skipped, not a word
        Assert.Equal(1.2, words[0].End);
        Assert.Equal("world", words[1].Text);
        Assert.Equal(1.2, words[1].Start);
        Assert.Equal(1.6, words[1].End);
        Assert.Equal(1, words[0].Id);
        Assert.Equal(2, words[1].Id);
        Assert.All(words, word => Assert.Equal(1, word.SegmentId));
    }

    [Fact]
    public void FromTokens_returns_empty_when_no_token_carries_alignment()
    {
        var tokens = new[] { new TokenTiming(1, 0, 0, "▁hello"), new TokenTiming(2, 0, 0, " there") };

        Assert.Empty(WordTimingBuilder.FromTokens(1, 1, tokens));
    }

    [Fact]
    public void Proportional_splits_the_segment_span_by_character_length_deterministically()
    {
        var first = WordTimingBuilder.Proportional(1, 1, "hello there", 0.0, 2.0);
        var second = WordTimingBuilder.Proportional(1, 10, "hello there", 0.0, 2.0);

        Assert.Equal(2, first.Count);
        Assert.Equal("hello", first[0].Text);
        Assert.Equal(1.0, first[0].End); // equal character lengths split the span evenly
        Assert.Equal(first[0].End, first[1].Start);
        Assert.Equal(2.0, first[^1].End);
        Assert.Equal(10, second[0].Id);
        Assert.Equal(first.Select(w => (w.Start, w.End, w.Text)), second.Select(w => (w.Start, w.End, w.Text)));
    }

    [Fact]
    public void Proportional_returns_empty_for_text_without_words()
    {
        Assert.Empty(WordTimingBuilder.Proportional(1, 1, "   ", 0.0, 1.0));
    }

    [Fact]
    public void SplitWords_splits_on_whitespace_ignoring_empty_entries()
    {
        Assert.Equal(["a", "bb"], WordTimingBuilder.SplitWords(" a  bb "));
    }
}
