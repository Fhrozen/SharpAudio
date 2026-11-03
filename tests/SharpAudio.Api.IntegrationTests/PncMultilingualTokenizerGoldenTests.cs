// wiki: testing#pnc-multilingual-tokenizer-golden-test
using SharpAudio.Api.IntegrationTests.Support;
using SharpAudio.Core.Services.Pnc;
using Xunit;

namespace SharpAudio.Api.IntegrationTests;

/// <summary>
/// Golden parity test for the multilingual model's normalization plus segmentation, against the Python
/// <c>sentencepiece</c> reference. Expectations come from <c>tools/pnc/word_groups.py</c>, which asserts
/// the same cases on every run. The asset is a unigram SentencePiece model, not a BPE model, so the
/// golden value here is the rule table in <c>sp.model</c>: the reference normalizes with it before
/// splitting words, and the C# normalizer reproduces it exactly.
/// </summary>
public sealed class PncMultilingualTokenizerGoldenTests
{
    // Text | normalized words | pieces per word, joined with spaces.
    private static readonly (string Text, string Words, string Pieces)[] Golden =
    [
        ("hello, world.", "hello, world.", "\u2581hell o , \u2581world ."),
        ("the quick brown fox jumps over the lazy dog.", "the quick brown fox jumps over the lazy dog.", "\u2581the \u2581quick \u2581brown \u2581 fox \u2581jump s \u2581over \u2581the \u2581la zy \u2581dog ."),
        ("guten tag, wie geht es dir?", "guten tag, wie geht es dir?", "\u2581guten \u2581tag , \u2581wie \u2581geht \u2581es \u2581dir ?"),
        ("bonjour comment allez vous aujourd hui", "bonjour comment allez vous aujourd hui", "\u2581bon jour \u2581comment \u2581allez \u2581vous \u2581aujourd \u2581hui"),
        ("caf\u00e9 na\u00efve, despite being mid March, it snowed.", "caf\u00e9 na\u00efve, despite being mid March, it snowed.", "\u2581caf\u00e9 \u2581na \u00ef ve , \u2581de spite \u2581being \u2581mid \u2581March , \u2581it \u2581snow ed ."),
        ("mixed CASE Words here", "mixed CASE Words here", "\u2581mix ed \u2581C ASE \u2581Word s \u2581here"),
        ("emoji \ud83d\ude00 test", "emoji \ud83d\ude00 test", "\u2581e moji \u2581\ud83d\ude00 \u2581test"),
        ("U.S.A. funding, and itma was a radio comedy programme.", "U.S.A. funding, and itma was a radio comedy programme.", "\u2581U . S . A . \u2581funding , \u2581and \u2581it ma \u2581was \u2581a \u2581radio \u2581comedy \u2581programme ."),
        ("they're here, they're there, they're everywhere.", "they're here, they're there, they're everywhere.", "\u2581they ' re \u2581here , \u2581they ' re \u2581there , \u2581they ' re \u2581everywhere ."),
        ("hello\tworld", "hello world", "\u2581hell o \u2581world"),
        ("a\u2014b", "a\u2014b", "\u2581a \u2014 b"),
        ("<s>", "<s>", "\u2581< s >"),
        ("die katze schl\u00e4ft und der hund bellt laut", "die katze schl\u00e4ft und der hund bellt laut", "\u2581die \u2581ka tze \u2581sch l\u00e4 ft \u2581und \u2581der \u2581hund \u2581bell t \u2581laut"),
        ("l'\u00e9cole est ferm\u00e9e mais les enfants jouent dehors", "l'\u00e9cole est ferm\u00e9e mais les enfants jouent dehors", "\u2581l ' \u00e9cole \u2581est \u2581ferm\u00e9 e \u2581mais \u2581les \u2581enfants \u2581jou ent \u2581dehors"),
        ("\uff21\uff22\uff23 \u3231 \u30b0\u30fc\u30b0\u30eb", "ABC (\u682a) \u30b0\u30fc\u30b0\u30eb", "\u2581ABC \u2581( \u682a ) \u2581 \u30b0 \u30fc \u30b0\u30eb"),
        ("\ufb01ne \ufb02ow, the \u00bd cup, the \u00a35 note", "fine flow, the 1\u20442 cup, the \u00a35 note", "\u2581fine \u2581flow , \u2581the \u25811\u20442 \u2581cup , \u2581the \u2581\u00a3 5 \u2581note"),
        ("a\u202eb", "a\u202eb", "\u2581a \u202e b"),
        ("\u0130stanbul", "\u0130stanbul", "\u2581\u0130stanbul"),
        ("\u01c5", "D\u017e", "\u2581D \u017e"),
        ("  a  b ", "a b", "\u2581a \u2581b"),
        ("a\u0001b", "ab", "\u2581ab"),
        // The reference prints an unmatched byte as the raw byte in string mode and as unk_id in id mode,
        // so the expectation is spelled as <unk>.
        ("a\u0000b", "a\u0000b", "\u2581a <unk> b"),
        ("a|b", "a|b", "\u2581a | b"),
        ("a\uff5eb", "a\uff5eb", "\u2581a \uff5e b"),
        ("a\u00a8b", "a \u0308b", "\u2581a \u2581\u0308 b"),
    ];

    [SkippableFact]
    public void Normalize_matches_the_rule_table_before_the_word_split()
    {
        Skip.IfNot(PncModelTestGate.IsMultilingualEnabled, PncModelTestGate.MultilingualSkipReason);

        var model = SentencePieceModelReader.Read(PncModelTestGate.MultilingualModelPath!);

        Assert.Equal("nmt_nfkc", model.Normalizer.RuleName);
        Assert.True(model.Normalizer.HasRuleTable);

        foreach (var (text, expected, _) in Golden)
        {
            Assert.Equal(expected, model.Normalizer.Normalize(text));
        }
    }

    [SkippableFact]
    public void Encode_matches_the_python_reference_through_the_rule_table()
    {
        Skip.IfNot(PncModelTestGate.IsMultilingualEnabled, PncModelTestGate.MultilingualSkipReason);

        var tokenizer = UnigramSentencePieceTokenizer.FromFile(PncModelTestGate.MultilingualModelPath!);

        foreach (var (text, _, expected) in Golden)
        {
            var pieces = string.Join(" ", tokenizer.Encode(text).SelectMany(word => word.Pieces).Select(p => p.Piece));
            Assert.Equal(expected, pieces);
        }
    }

    [SkippableFact]
    public void Model_facts_match_the_reference()
    {
        Skip.IfNot(PncModelTestGate.IsMultilingualEnabled, PncModelTestGate.MultilingualSkipReason);

        var model = SentencePieceModelReader.Read(PncModelTestGate.MultilingualModelPath!);
        var tokenizer = UnigramSentencePieceTokenizer.FromFile(PncModelTestGate.MultilingualModelPath!);

        Assert.Equal(250_002, model.Pieces.Count);
        Assert.Equal(3, tokenizer.UnkId);
        Assert.Equal(0, tokenizer.BosId);
        Assert.Equal(2, tokenizer.EosId);
        Assert.Equal(16, tokenizer.MaxPieceLength);
        Assert.False(tokenizer.ByteFallback);

        // The type field is sparse in this file, so byte pieces are identified by the <0xNN> naming
        // convention: this model has none, so byte fallback has nothing to fall back to.
        Assert.DoesNotContain(model.Pieces, p => p.Piece.StartsWith("<0x"));
    }
}
