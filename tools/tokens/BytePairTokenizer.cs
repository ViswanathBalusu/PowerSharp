// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
// The reference tokenizers of the token corpus (T36.08.02). This file is compiled into tools/tokens/CountTokens.cs with #:include and into tests/PowerSharp.Tests.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PowerSharp.Tools.Tokens;

/// <summary>
/// A byte pair encoding with a published vocabulary, for counting tokens. The text is cut into pieces by the pattern of the vocabulary; in each piece, a sequence of
/// UTF-8 bytes, the adjacent pair that makes the token of the lowest rank is joined until no pair makes one.
/// </summary>
internal sealed class BytePairTokenizer
{
    // The patterns that are published with the vocabularies (openai/tiktoken, tiktoken_ext/openai_public.py, MIT license).
    private const string R50kPattern = @"'(?:[sdmt]|ll|ve|re)| ?\p{L}+| ?\p{N}+| ?[^\s\p{L}\p{N}]+|\s+(?!\S)|\s+";
    private const string Cl100kPattern = @"'(?i:[sdmt]|ll|ve|re)|[^\r\n\p{L}\p{N}]?\p{L}+|\p{N}{1,3}| ?[^\s\p{L}\p{N}]+[\r\n]*|\s*[\r\n]+|\s+(?!\S)|\s+";
    private const string O200kPattern =
        @"[^\r\n\p{L}\p{N}]?[\p{Lu}\p{Lt}\p{Lm}\p{Lo}\p{M}]*[\p{Ll}\p{Lm}\p{Lo}\p{M}]+(?i:'s|'t|'re|'ve|'m|'ll|'d)?"
        + @"|[^\r\n\p{L}\p{N}]?[\p{Lu}\p{Lt}\p{Lm}\p{Lo}\p{M}]+[\p{Ll}\p{Lm}\p{Lo}\p{M}]*(?i:'s|'t|'re|'ve|'m|'ll|'d)?"
        + @"|\p{N}{1,3}| ?[^\s\p{L}\p{N}]+[\r\n/]*|\s*[\r\n]+|\s+(?!\S)|\s+";

    private readonly Dictionary<ByteKey, int> _ranks;
    private readonly Regex _pattern;
    private readonly Dictionary<string, int> _pieces = new(StringComparer.Ordinal);

    private BytePairTokenizer(string name, Dictionary<ByteKey, int> ranks, string pattern)
    {
        Name = name;
        _ranks = ranks;
        _pattern = new Regex(pattern, RegexOptions.CultureInvariant);
    }

    /// <summary>Gets the name of the vocabulary.</summary>
    internal string Name { get; }

    /// <summary>Gets the number of tokens of the vocabulary, without the special ones.</summary>
    internal int VocabularySize => _ranks.Count;

    /// <summary>Reads a vocabulary: lines of a token in base64 and its rank.</summary>
    /// <param name="name">The name, which tells the pattern: <c>r50k_base</c>, <c>cl100k_base</c> or <c>o200k_base</c>.</param>
    /// <param name="vocabulary">The text of the file.</param>
    /// <exception cref="ArgumentException">The name has no pattern.</exception>
    /// <exception cref="FormatException">A line does not have the format, a rank or a token comes twice, or a single byte is missing.</exception>
    internal static BytePairTokenizer Read(string name, TextReader vocabulary)
    {
        string pattern = name switch
        {
            "r50k_base" => R50kPattern,
            "cl100k_base" => Cl100kPattern,
            "o200k_base" => O200kPattern,
            _ => throw new ArgumentException($"There is no pattern for the vocabulary '{name}'.", nameof(name)),
        };
        Dictionary<ByteKey, int> ranks = [];
        HashSet<int> seen = [];
        int number = 0;
        while (vocabulary.ReadLine() is { } line)
        {
            number++;
            if (line.Length == 0)
            {
                continue;
            }

            int space = line.IndexOf(' ', StringComparison.Ordinal);
            if (space <= 0 || !int.TryParse(line.AsSpan(space + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int rank)
                || !seen.Add(rank) || !ranks.TryAdd(new ByteKey(Convert.FromBase64String(line[..space])), rank))
            {
                throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"Line {number} of {name} is not a new token and its rank."));
            }
        }

        for (int value = 0; value < 256; value++)
        {
            if (!ranks.ContainsKey(new ByteKey([(byte)value])))
            {
                throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"{name} has no token for the byte {value:X2}."));
            }
        }

        return new BytePairTokenizer(name, ranks, pattern);
    }

    /// <summary>Counts the tokens of a text. Names of special tokens in it count as the text they are.</summary>
    internal int Count(string text)
    {
        int count = 0;
        foreach (string piece in Pieces(text))
        {
            if (!_pieces.TryGetValue(piece, out int tokens))
            {
                tokens = Encode(Encoding.UTF8.GetBytes(piece)).Count;
                _pieces.Add(piece, tokens);
            }

            count += tokens;
        }

        return count;
    }

    /// <summary>Gets the ranks of the tokens of a text.</summary>
    internal IReadOnlyList<int> Encode(string text)
    {
        return [.. Pieces(text).SelectMany(piece => Encode(Encoding.UTF8.GetBytes(piece)))];
    }

    /// <summary>Cuts a text into pieces.</summary>
    /// <remarks>
    /// The patterns are written for engines that match code points, and .NET matches UTF-16 units: a letter outside the Basic Multilingual Plane would not be one. So the
    /// pattern runs over a text that has, for such a character, one of the same category from the plane, and the pieces are cut out of the text itself.
    /// </remarks>
    private IEnumerable<string> Pieces(string text)
    {
        if (!text.AsSpan().ContainsAnyInRange('\uD800', '\uDFFF'))
        {
            foreach (Match match in _pattern.Matches(text))
            {
                yield return text.Substring(match.Index, match.Length);
            }

            yield break;
        }

        var mapped = new StringBuilder(text.Length);
        List<int> offsets = [];
        int offset = 0;
        foreach (Rune rune in text.EnumerateRunes())
        {
            offsets.Add(offset);
            _ = mapped.Append(rune.IsBmp ? (char)rune.Value : StandIn(Rune.GetUnicodeCategory(rune)));
            offset += rune.Utf16SequenceLength;
        }

        offsets.Add(offset);
        foreach (Match match in _pattern.Matches(mapped.ToString()))
        {
            yield return text[offsets[match.Index]..offsets[match.Index + match.Length]];
        }
    }

    private static char StandIn(UnicodeCategory category)
    {
        return category switch
        {
            UnicodeCategory.UppercaseLetter => 'A',
            UnicodeCategory.LowercaseLetter => 'a',
            UnicodeCategory.TitlecaseLetter => '\u01C5',
            UnicodeCategory.ModifierLetter => '\u02B0',
            UnicodeCategory.OtherLetter => '\u4E00',
            UnicodeCategory.DecimalDigitNumber => '0',
            UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber => '\u00B2',
            UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark => '\u0301',
            _ => '#',
        };
    }

    private List<int> Encode(byte[] piece)
    {
        if (_ranks.TryGetValue(new ByteKey(piece), out int whole))
        {
            return [whole];
        }

        // The starts of the parts, and the end.
        List<int> parts = [.. Enumerable.Range(0, piece.Length + 1)];
        while (parts.Count > 2)
        {
            int best = int.MaxValue;
            int at = -1;
            for (int i = 0; i + 2 < parts.Count; i++)
            {
                if (_ranks.TryGetValue(new ByteKey(piece[parts[i]..parts[i + 2]]), out int rank) && rank < best)
                {
                    (best, at) = (rank, i);
                }
            }

            if (at < 0)
            {
                break;
            }

            parts.RemoveAt(at + 1);
        }

        return [.. Enumerable.Range(0, parts.Count - 1).Select(i => _ranks[new ByteKey(piece[parts[i]..parts[i + 1]])])];
    }

    /// <summary>A token as a key: its bytes.</summary>
    private readonly struct ByteKey(byte[] bytes) : IEquatable<ByteKey>
    {
        private readonly byte[] _bytes = bytes;

        public bool Equals(ByteKey other)
        {
            return _bytes.AsSpan().SequenceEqual(other._bytes);
        }

        public override bool Equals(object? obj)
        {
            return obj is ByteKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            var hash = default(HashCode);
            hash.AddBytes(_bytes);
            return hash.ToHashCode();
        }
    }
}
