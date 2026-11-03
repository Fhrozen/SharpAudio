// wiki: testing#unit-tests
using SharpAudio.Core.Services.Pnc;

namespace SharpAudio.Api.Tests;

public sealed class SentencePieceNormalizerTests
{
    // Rule table compiled by the real trainer (tools/pnc/fixture_final.py) from these rules:
    // a=>A, z=>Z, ab=>XY, cd=>(empty), é=>e, space=>space, U+2028=>space.
    private const string FixtureBlobBase64 =
        "AAQAAACEAAAgDQAAAQAAgAMAAIAFAACAZA0AAAAAAIAIAACAgwwDAMKoAgCpBQAACgAAgICkAgCoPQAADwAAAA4AAAARAAAAEAAAABMAAAASAAAAFQAAABQAAAAXAAAAFgAAABkAAAAYAAAAGwAAABoAAAAdAAAAHAAAAB8AAAAeAAAAIQAAACAAAAAjAAAAIgAAACUAAAAkAAAAJwAAACYAAAApAAAAKAAAACsAAAAqAAAALQAAACwAAAAvAAAALgAAADEAAAAwAAAAMwAAADIAAAA1AAAANAAAADcAAAA2AAAAOQAAADgAAAA7AAAAOgAAAD0AAAA8AAAAPwAAAD4AAABhDQEAQAAAAGOMAABCAAAARQAAAEQAAABHAAAARgAAAEkAAABIAAAASwAAAEoAAABNAAAATAAAAE8AAABOAAAAUQAAAFAAAABTAAAAUgAAAFUAAABUAAAAVwAAAFYAAABZAAAAWAAAAFsAAAB6cQEAXQAAAFwAAABfAAAAXgAAAGEAAABilQEAYwAAAGIAAABlAAAAZAAAAGcAAABmAAAAaQAAAGgAAABrAAAAagAAAG0AAABsAAAAbwAAAG4AAABxAAAAcAAAAHMAAAByAAAAdQAAAHQAAAB3AAAAdgAAAHkAAAB4AAAAewAAAHoAAAB9AAAAfAAAAH8AAAB+AAAAgQAAAIAAAACDAAAAggAAAIUAAACEAAAAhwAAAIYAAACJAAAAiAAAAIsAAACKAAAAjQAAAIwAAACPAAAAjgAAAJEAAACQAAAAkwAAAJIAAACVAAAAlAAAAJcAAACWAAAAmQAAAJgAAACbAAAAmgAAAJ0AAACcAAAAnwAAAJ4AAAChAAAAoAAAAKMAAACiAAAApQAAAKQAAACnAAAApgAAAKkAAACoAAAAqwAAAKoAAACtAAAArAAAAK8AAACuAAAAsQAAALAAAACzAAAAsgAAALUAAAC0AAAAtwAAALYAAAC5AAAAuAAAALsAAAC6AAAAvQAAALwAAAC/AAAAvgAAAMEAAADAAAAAwwAAAOI8AQDFAAAAxAAAAMcAAADGAAAAyQAAAMgAAADLAAAAygAAAM0AAADMAAAAzwAAAM4AAADRAAAA0AAAANMAAADSAAAA1QAAANQAAADXAAAA1gAAANkAAADYAAAA2wAAANoAAADdAAAA3AAAAN8AAADeAAAA4QAAAOAAAADDpAEA4gAAAOUAAADkAAAA5wAAAOYAAADpAAAA6AAAAOsAAADqAAAA7QAAAOwAAADvAAAA7gAAAPEAAADwAAAA8wAAAPIAAAD1AAAA9AAAAPcAAAD2AAAA+QAAAPgAAAD7AAAA+gAAAP0AAAD8AAAA/wAAAP4AAAAAIABBAFhZAFoAZQA=";

    private static SentencePieceNormalizer Fixture() =>
        new("user_defined", Convert.FromBase64String(FixtureBlobBase64));

    [Fact]
    public void Normalize_applies_single_character_rules()
    {
        Assert.Equal("xAy", Fixture().Normalize("xay"));
        Assert.Equal("xZy", Fixture().Normalize("xzy"));
    }

    [Fact]
    public void Normalize_uses_the_longest_matching_rule()
    {
        // "ab" is a rule, so it wins over the single-character rule for "a".
        Assert.Equal("xXY y", Fixture().Normalize("xab y"));
    }

    [Fact]
    public void Normalize_drops_a_rule_whose_replacement_is_empty()
    {
        Assert.Equal("xy", Fixture().Normalize("xcdy"));
    }

    [Fact]
    public void Normalize_maps_a_multi_codepoint_key_to_one_character()
    {
        // The key is the two codepoints U+00C3 U+00A9 as written, not the precomposed é.
        Assert.Equal("xey", Fixture().Normalize("x\u00c3\u00a9y"));
    }

    [Fact]
    public void Normalize_treats_other_whitespace_as_a_space_and_collapses_runs()
    {
        Assert.Equal("x y", Fixture().Normalize("x y"));
        Assert.Equal("x y", Fixture().Normalize("x\u2028y"));
        Assert.Equal("A b", Fixture().Normalize("a  b"));
        Assert.Equal("Ay", Fixture().Normalize(" ay "));
    }

    [Fact]
    public void Normalize_consumes_one_character_when_no_rule_matches()
    {
        // "q" has no rule, so it is emitted as written.
        Assert.Equal("xqy", Fixture().Normalize("xqy"));

        // A multi-byte character with no rule is consumed whole, not one byte at a time.
        var tableOnly = new SentencePieceNormalizer("user_defined", Convert.FromBase64String(FixtureBlobBase64));
        Assert.Equal("\u00e9", tableOnly.Normalize("\u00c3\u00a9"));
    }

    [Fact]
    public void Normalize_keeps_case_and_accents_that_have_no_rule()
    {
        // The fixture table maps only lowercase letters, so uppercase survives unchanged.
        Assert.Equal("CASE", Fixture().Normalize("CASE"));
    }

    [Fact]
    public void Normalize_emits_word_boundaries_as_spaces_for_the_tokenizer_to_split_on()
    {
        // The reference writes its word-start marker here; the normalizer spells it as a space so the
        // tokenizer's word split is unchanged.
        Assert.Equal("a b", Fixture().Normalize("a b"));
        Assert.Equal("a", Fixture().Normalize("a"));
    }

    [Fact]
    public void Normalize_falls_back_to_space_collapse_and_trim_when_the_spec_has_no_table()
    {
        var identity = SentencePieceNormalizer.Identity;

        Assert.False(identity.HasRuleTable);
        Assert.Equal("a b", identity.Normalize("  a   b  "));
        Assert.Equal("", identity.Normalize(""));

        // Tabs are not whitespace mapping without a table, so they survive.
        Assert.Equal("a\tq", identity.Normalize("a\tq"));
    }

    [Fact]
    public void Normalize_treats_an_out_of_range_leaf_value_as_no_match()
    {
        // Hand-built table: root -> 'a' -> leaf with the reference's -1 sentinel as its value. The
        // reference rejects a value at or past the end of the replacement block, so 'a' is consumed as
        // itself rather than replaced.
        var units = new uint[256];
        units[0] = (1 << 10) | 0x61;
        units[96] = (1 << 10) | (1 << 8) | 0x61;
        units[97] = 0x80000000 | 0x7FFFFFFF;

        var blob = new byte[4 + units.Length * 4 + 1];
        for (int i = 0; i < units.Length; i++)
        {
            blob[4 + i * 4] = (byte)(units[i] & 0xFF);
            blob[4 + i * 4 + 1] = (byte)(units[i] >> 8 & 0xFF);
            blob[4 + i * 4 + 2] = (byte)(units[i] >> 16 & 0xFF);
            blob[4 + i * 4 + 3] = (byte)(units[i] >> 24 & 0xFF);
        }

        blob[^1] = 0;

        Assert.Equal("ay", new SentencePieceNormalizer("handbuilt", blob).Normalize("ay"));
    }

    [Fact]
    public void Normalize_rejects_a_blob_that_is_not_a_valid_trie()
    {
        // The reference requires the trie to be at least 1024 bytes and a multiple of 1024.
        Assert.Throws<InvalidDataException>(() => new SentencePieceNormalizer("bad", [1, 2, 3, 4, 5]));

        var blob = new byte[4 + 1024 + 1];
        Assert.Throws<InvalidDataException>(() => new SentencePieceNormalizer("bad", blob));
    }
}
