// wiki: testing#gemma-bpe-tokenizer-golden-test
using SharpAudio.Api.IntegrationTests.Support;
using SharpAudio.Core.Models;
using SharpAudio.Core.Services.Music;
using Xunit;

namespace SharpAudio.Api.IntegrationTests;

/// <summary>
/// Golden parity for <see cref="GemmaBpeTokenizer"/> against the Python reference in
/// <c>tools/music/spike_tokenizer.py</c>, which asserts the same cases against
/// <c>tokenizers.Tokenizer.from_file</c> on every run. Pieces are joined with spaces so failures read as
/// the reference segmentation.
/// <para>
/// The cases are chosen to pin the rules a stock BPE cannot reproduce: byte fallback resolving to a
/// <c>&lt;0xNN&gt;</c> piece rather than to <c>chr(byte)</c> (the <c>&lt;0x17&gt;</c> cases), word grouping
/// recovered from the ▁ marker because the normalizer runs before the pre-tokenizer (the multi-piece
/// words), and the lowest-rank merge applying to every occurrence (<c>aa aa</c>, <c>th th</c>).
/// </para>
/// <para>
/// Only samples where the reference and plain greedy BPE agree are asserted. They disagree on input that
/// is already made of vocab pieces — <c>▁ </c> followed by 25 markers — which cannot occur in a prompt.
/// </para>
/// </summary>
public sealed class GemmaBpeTokenizerGoldenTests
{
    private static readonly MusicModelDefinition Bundle = new()
    {
        Name = "stable-audio-3-small-music",
        Engine = "stable-audio",
        Assets = [new ModelAsset { RelativePath = "tokenizer/tokenizer.json" }],
    };

    private static readonly (string Text, string[] Words)[] Golden =
    [
        ("a piano and strings over a slow beat",
            ["a", "\u2581piano", "\u2581and", "\u2581strings", "\u2581over", "\u2581a", "\u2581slow", "\u2581beat"]),
        ("lo-fi hip hop with vinyl crackle",
            ["lo - fi", "\u2581hip", "\u2581hop", "\u2581with", "\u2581vinyl", "\u2581crack le"]),
        ("  leading double space", ["\u2581\u2581 leading", "\u2581double", "\u2581space"]),
        ("café naïve — em dash, émoji",
            ["café", "\u2581naïve", "\u2581—", "\u2581em", "\u2581dash ,", "\u2581é moji"]),
        ("Hello, World! 123", ["Hello ,", "\u2581World !", "\u2581 1 2 3"]),
        ("tab\tnewline\n carriage", ["tab \t newline \n", "\u2581carriage"]),
        ("no spaces at all", ["no", "\u2581spaces", "\u2581at", "\u2581all"]),
        ("mixed CASE Words with 42 numbers",
            ["mixed", "\u2581CASE", "\u2581Words", "\u2581with", "\u2581 4 2", "\u2581numbers"]),
        // Byte fallback: byte 23 has no character piece, so only the hex lookup resolves it. Written as
        // \u0017 rather than \x17 because a C# hex escape consumes following hex digits, and 'b' is one.
        ("a\u0017b", ["a <0x17> b"]),
        ("\u0017\u0017", ["<0x17> <0x17>"]),
        ("a\u0017\u0017b", ["a <0x17> <0x17> b"]),
        // A repeated pair settles whether the best merge applies to every occurrence or only the leftmost.
        ("aa aa", ["aa", "\u2581aa"]),
        ("th th", ["th", "\u2581th"]),
    ];

    private static readonly (string Text, int[] Ids)[] GoldenIds =
    [
        ("a piano and strings over a slow beat", [235250, 16748, 578, 18935, 1163, 476, 6080, 10270]),
        ("lo-fi hip hop with vinyl crackle", [545, 235290, 2485, 16355, 7451, 675, 28220, 19403, 494]),
        ("  leading double space", [139, 26650, 4199, 3641]),
        ("café naïve — em dash, émoji", [81453, 155245, 2062, 2190, 27942, 235269, 1428, 227862]),
        ("Hello, World! 123", [4521, 235269, 3855, 235341, 235248, 235274, 235284, 235304]),
        ("tab\tnewline\n carriage", [1189, 226, 64739, 108, 39187]),
        ("no spaces at all", [956, 14130, 696, 832]),
        ("mixed CASE Words with 42 numbers", [43631, 39335, 22220, 675, 235248, 235310, 235284, 5968]),
        ("a\u0017b", [235250, 240, 235268]),
        ("\u0017\u0017", [240, 240]),
        ("a\u0017\u0017b", [235250, 240, 240, 235268]),
        ("aa aa", [6499, 28811]),
        ("th th", [489, 580]),
        // A character absent from the vocab, so byte fallback is the only path that can resolve it.
        ("ƹ", [415, 402]),
        ("aƹb", [235250, 415, 402, 235268]),
    ];

    [SkippableFact]
    public void Encode_matches_the_python_reference()
    {
        Skip.IfNot(MusicModelGate.IsBundleEnabled(Bundle), MusicModelGate.BundleSkipReason);

        var tokenizer = GemmaBpeTokenizer.FromFile(TokenizerPath);

        foreach (var (text, expected) in Golden)
        {
            var words = tokenizer.Encode(text).Select(word => string.Join(" ", word.Pieces.Select(p => p.Piece)));
            Assert.Equal(expected, words);
        }
    }

    [SkippableFact]
    public void Encode_matches_the_reference_ids()
    {
        Skip.IfNot(MusicModelGate.IsBundleEnabled(Bundle), MusicModelGate.BundleSkipReason);

        var tokenizer = GemmaBpeTokenizer.FromFile(TokenizerPath);

        foreach (var (text, expected) in GoldenIds)
        {
            var ids = tokenizer.Encode(text).SelectMany(word => word.Pieces).Select(p => p.Id);
            Assert.Equal(expected, ids);
        }
    }

    [SkippableFact]
    public void Constants_match_the_reference()
    {
        Skip.IfNot(MusicModelGate.IsBundleEnabled(Bundle), MusicModelGate.BundleSkipReason);

        var tokenizer = GemmaBpeTokenizer.FromFile(TokenizerPath);

        Assert.Equal(3, tokenizer.UnkId);
        Assert.Equal(2, tokenizer.BosId);
        Assert.Equal(1, tokenizer.EosId);
        Assert.Equal(31, tokenizer.MaxPieceLength);
        Assert.True(tokenizer.ByteFallback);
        Assert.Equal('\u2581', tokenizer.WordStartMarker);
    }

    private static string TokenizerPath => Path.Combine(MusicModelGate.ModelDirectory!, "tokenizer", "tokenizer.json");
}
