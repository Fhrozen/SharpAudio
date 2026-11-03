// wiki: pnc#tokenizer
using System.Buffers.Binary;
using System.Text;

/// <summary>
/// SentencePiece normalization driven by the rule table embedded in the model file itself. The rules are
/// a double-array trie over UTF-8 bytes plus a null-delimited replacement block, so normalization is
/// leftmost-longest replacement rather than a fixed Unicode algorithm: the multilingual model's table is
/// the <c>nmt_nfkc</c> rule, which folds full-width and compatibility forms but keeps case. A model whose
/// spec carries no table (the English Phase C model) keeps the behaviour the tokenizer had before:
/// collapse runs of ASCII spaces and trim.
/// </summary>
public sealed class SentencePieceNormalizer
{
    private const uint LeafFlag = 0x80000000;
    private const uint HasLeafFlag = 1 << 8;
    private const uint ScaleFlag = 1 << 9;
    private const uint ValueMask = 0x7FFFFFFF;

    private readonly uint[] _units;
    private readonly byte[] _block;
    private readonly Dictionary<int, string> _replacements = new();

    public string RuleName { get; }

    public bool HasRuleTable => _units.Length > 0;

    public static SentencePieceNormalizer Identity { get; } = new("identity", []);

    public SentencePieceNormalizer(string ruleName, byte[] precompiledCharsMap)
    {
        RuleName = ruleName;

        if (precompiledCharsMap.Length == 0)
        {
            _units = [];
            _block = [];
            return;
        }

        // Blob layout: <uint32 trie size in bytes><trie units><null-delimited replacement block>.
        if (precompiledCharsMap.Length < 4)
        {
            throw new InvalidDataException("SentencePiece normalizer blob is truncated.");
        }

        int trieSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(precompiledCharsMap.AsSpan(0, 4));

        if (trieSize < 1024 || trieSize % 1024 != 0)
        {
            throw new InvalidDataException("SentencePiece normalizer trie must be at least 1024 bytes and a multiple of 1024.");
        }

        if (4 + trieSize >= precompiledCharsMap.Length)
        {
            throw new InvalidDataException("SentencePiece normalizer blob has no replacement block.");
        }

        _units = new uint[trieSize / 4];
        for (int i = 0; i < _units.Length; i++)
        {
            _units[i] = BinaryPrimitives.ReadUInt32LittleEndian(precompiledCharsMap.AsSpan(4 + i * 4, 4));
        }

        _block = precompiledCharsMap[(4 + trieSize)..];

        if (_block[^1] != 0)
        {
            throw new InvalidDataException("SentencePiece normalizer replacement block must be null terminated.");
        }

        Validate();
    }

    /// <summary>Same checks the reference makes before using a table, so a table from an untrusted model
    /// cannot read past the array or the block: the root must be a transition node with a non-zero offset,
    /// every transition node's byte transitions must stay inside the array, a has-leaf node's target must
    /// be a leaf, and every leaf value must point inside the block.</summary>
    private void Validate()
    {
        uint root = _units[0];

        if ((root & LeafFlag) != 0 || (root & 0xFF) != 0 || (root & HasLeafFlag) != 0 || Offset(root) == 0)
        {
            throw new InvalidDataException("SentencePiece normalizer trie has an invalid root unit.");
        }

        if ((Offset(root) | 0xFF) >= (uint)_units.Length)
        {
            throw new InvalidDataException("SentencePiece normalizer trie contains an out-of-bounds node reference.");
        }

        for (int i = 1; i < _units.Length; i++)
        {
            uint unit = _units[i];

            if ((unit & LeafFlag) != 0)
            {
                if ((unit & ValueMask) >= (uint)_block.Length)
                {
                    throw new InvalidDataException("SentencePiece normalizer rule value points past the replacement block.");
                }

                continue;
            }

            if (((i ^ Offset(unit)) | 0xFF) >= (uint)_units.Length)
            {
                throw new InvalidDataException("SentencePiece normalizer trie contains an out-of-bounds node reference.");
            }

            if ((unit & HasLeafFlag) != 0 && (_units[i ^ Offset(unit)] & LeafFlag) == 0)
            {
                throw new InvalidDataException("SentencePiece normalizer trie has a has-leaf node that does not point at a leaf.");
            }
        }
    }

    /// <summary>
    /// Normalized text with word boundaries as spaces, which is the reference output with its U+2581 word
    /// start marker written as a space so the tokenizer's word split is unchanged.
    /// </summary>
    public string Normalize(string text)
    {
        if (!HasRuleTable)
        {
            return CollapseSpacesAndTrim(text);
        }

        var bytes = Encoding.UTF8.GetBytes(text);
        var builder = new StringBuilder(bytes.Length + 1);

        // add_dummy_prefix: the reference emits a word-start marker before the first match, which is where
        // the first word boundary comes from.
        builder.Append(' ');

        int position = 0;

        while (position < bytes.Length)
        {
            int length = LongestMatch(bytes, position, out int value);

            if (length == 0)
            {
                // No rule covers this position, so one Unicode character is consumed as written.
                length = Utf8CharacterLength(bytes[position]);
                builder.Append(Encoding.UTF8.GetString(bytes, position, length));
            }
            else
            {
                builder.Append(Replacement(value));
            }

            position += length;
        }

        return CollapseSpacesAndTrim(builder.ToString());
    }

    /// <summary>Unit bits: 31 = leaf flag, 8 = has-leaf flag, 0-7 = label, 10-30 = offset with bit 9 as the
    /// scale flag.</summary>
    private int Offset(uint unit)
    {
        int baseOffset = (int)(unit >> 10);
        return (unit & ScaleFlag) != 0 ? baseOffset << 8 : baseOffset;
    }

    private int LongestMatch(ReadOnlySpan<byte> bytes, int start, out int value)
    {
        int node = 0;
        int bestLength = 0;
        int bestValue = -1;

        for (int i = start; i < bytes.Length; i++)
        {
            if (node < 0 || node >= _units.Length)
            {
                break;
            }

            uint unit = _units[node];
            node ^= Offset(unit) ^ bytes[i];

            if (node < 0 || node >= _units.Length)
            {
                break;
            }

            unit = _units[node];

            if ((unit & 0xFF) != bytes[i])
            {
                break;
            }

            if ((unit & HasLeafFlag) != 0)
            {
                int leaf = node ^ Offset(unit);

                if (leaf < 0 || leaf >= _units.Length)
                {
                    break;
                }

                uint leafUnit = _units[leaf];

                // A leaf value is an offset into the block, validated at construction.
                if ((leafUnit & LeafFlag) != 0)
                {
                    bestLength = i - start + 1;
                    bestValue = (int)(leafUnit & ValueMask);
                }
            }
        }

        value = bestValue;
        return bestLength;
    }

    private string Replacement(int value)
    {
        if (_replacements.TryGetValue(value, out string? cached))
        {
            return cached;
        }

        int end = value;
        while (end < _block.Length && _block[end] != 0)
        {
            end++;
        }

        var replacement = Encoding.UTF8.GetString(_block, value, end - value);
        _replacements[value] = replacement;
        return replacement;
    }

    private static int Utf8CharacterLength(byte firstByte) => firstByte switch
    {
        < 0xC0 => 1,
        < 0xE0 => 2,
        < 0xF0 => 3,
        _ => 4,
    };

    private static string CollapseSpacesAndTrim(string text)
    {
        var builder = new StringBuilder(text.Length);
        bool inSpaceRun = false;

        foreach (char c in text)
        {
            if (c == ' ')
            {
                if (!inSpaceRun)
                {
                    builder.Append(c);
                    inSpaceRun = true;
                }

                continue;
            }

            builder.Append(c);
            inSpaceRun = false;
        }

        return builder.ToString().Trim(' ');
    }
}
