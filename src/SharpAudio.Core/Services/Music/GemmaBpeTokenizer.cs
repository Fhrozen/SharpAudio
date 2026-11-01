// wiki: music#tokenizer
using SharpAudio.Core.Services.Pnc;
using System.Text;
using System.Text.Json;

namespace SharpAudio.Core.Services.Music;

/// <summary>
/// Gemma BPE tokenizer for the Stable Audio text encoder, read from <c>tokenizer.json</c>. A custom BPE is
/// needed because <c>Microsoft.ML.Tokenizers.BpeTokenizer</c> has no byte fallback, and this vocab depends on
/// it. The rules, verified against the Python reference in <c>tools/music/spike_tokenizer.py</c>:
/// <list type="bullet">
/// <item>the <c>Replace</c> normalizer maps " " to <c>▁</c> before the <c>Split</c> pre-tokenizer runs, so
/// nothing is left to split on and the whole normalized text is one sequence. Word grouping is recovered
/// from the <c>▁</c> marker in the pieces, which is why <see cref="Encode"/> groups by it;</item>
/// <item>greedy BPE: repeatedly take the lowest-rank adjacent pair and apply it to every occurrence;</item>
/// <item>byte fallback resolves a byte to a <c>&lt;0xNN&gt;</c> piece, not to <c>chr(byte)</c>. Bytes below 33
/// and most above 127 have no character piece, so the hex table is the only lookup that can succeed;</item>
/// <item><c>fuse_unk</c> never fires in practice, because every byte 0-255 has a hex piece.</item>
/// </list>
/// </summary>
public sealed class GemmaBpeTokenizer : ITokenizer
{
    private const char Marker = '\u2581';

    public char WordStartMarker => Marker;

    public bool ByteFallback { get; } = true;

    public int UnkId { get; }

    public int BosId { get; }

    public int EosId { get; }

    public int MaxPieceLength { get; }

    private readonly Dictionary<string, int> _vocab;
    private readonly Dictionary<(string, string), int> _mergeRanks;
    private readonly int[] _bytePieceIds = new int[256];

    public GemmaBpeTokenizer(Dictionary<string, int> vocab, IEnumerable<(string, string)> merges, int unkId)
    {
        _vocab = vocab;
        UnkId = unkId;

        _mergeRanks = new Dictionary<(string, string), int>();
        var rank = 0;
        foreach (var merge in merges)
        {
            _mergeRanks[merge] = rank++;
        }

        Array.Fill(_bytePieceIds, -1);
        foreach (var (piece, id) in vocab)
        {
            if (piece.Length == 6 && piece.StartsWith("<0x") && piece.EndsWith(">"))
            {
                _bytePieceIds[Convert.ToInt32(piece[3..^1], 16)] = id;
            }
        }

        BosId = vocab["<bos>"];
        EosId = vocab["<eos>"];

        // Special pieces are vocabulary markers rather than text, so they are excluded from the longest
        // piece the per-character heads pad to.
        MaxPieceLength = vocab.Keys.Where(p => !p.StartsWith('<')).Max(p => p.Length);
    }

    public static GemmaBpeTokenizer FromFile(string tokenizerPath)
    {
        var document = JsonDocument.Parse(File.ReadAllText(tokenizerPath));
        var model = document.RootElement.GetProperty("model");
        var vocab = new Dictionary<string, int>();
        foreach (var entry in model.GetProperty("vocab").EnumerateObject())
        {
            vocab[entry.Name] = entry.Value.GetInt32();
        }

        var merges = new List<(string, string)>();
        foreach (var merge in model.GetProperty("merges").EnumerateArray())
        {
            merges.Add((merge[0].GetString()!, merge[1].GetString()!));
        }

        return new GemmaBpeTokenizer(vocab, merges, vocab[model.GetProperty("unk_token").GetString()!]);
    }

    public IReadOnlyList<TokenWord> Encode(string text)
    {
        var words = new List<List<TokenPiece>>();
        foreach (var piece in Bpe(text.Replace(' ', Marker).ToList()))
        {
            var tokens = Resolve(piece).Select((entry) => new TokenPiece(entry.Id, entry.Piece)).ToList();

            // A piece that starts with the marker begins a new word; the first piece does too, so text
            // with no leading marker still groups.
            if (piece.StartsWith(Marker) || words.Count == 0)
            {
                words.Add(tokens);
            }
            else
            {
                words[^1].AddRange(tokens);
            }
        }

        return words.Select(w => new TokenWord(w)).ToList();
    }

    private List<string> Bpe(List<char> characters)
    {
        var pieces = characters.Select(c => c.ToString()).ToList();
        while (true)
        {
            int? bestRank = null;
            (string, string)? bestPair = null;
            for (var i = 0; i < pieces.Count - 1; i++)
            {
                if (!_mergeRanks.TryGetValue((pieces[i], pieces[i + 1]), out var rank))
                {
                    continue;
                }

                if (bestRank is null || rank < bestRank)
                {
                    bestRank = rank;
                    bestPair = (pieces[i], pieces[i + 1]);
                }
            }

            if (bestPair is null)
            {
                return pieces;
            }

            var merged = bestPair.Value.Item1 + bestPair.Value.Item2;
            var next = new List<string>();
            for (var i = 0; i < pieces.Count; i++)
            {
                if (i + 1 < pieces.Count && (pieces[i], pieces[i + 1]) == bestPair)
                {
                    next.Add(merged);
                    i++;
                }
                else
                {
                    next.Add(pieces[i]);
                }
            }

            pieces = next;
        }
    }

    private List<(string Piece, int Id)> Resolve(string piece)
    {
        if (_vocab.TryGetValue(piece, out var id))
        {
            return [(piece, id)];
        }

        if (!ByteFallback)
        {
            return [(piece, UnkId)];
        }

        var resolved = new List<(string Piece, int Id)>();
        foreach (var b in Encoding.UTF8.GetBytes(piece))
        {
            if (_bytePieceIds[b] < 0)
            {
                return [(piece, UnkId)];
            }

            resolved.Add(($"<0x{b:X2}>", _bytePieceIds[b]));
        }

        return resolved;
    }
}
