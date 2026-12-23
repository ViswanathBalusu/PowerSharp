// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;

namespace PowerSharp.Import.Pdf.Fonts.Type1;

/// <summary>
/// Parses Type 1 font programs (Adobe Type 1 Font Format, chapters 2 and 7, and the supplement, Technical Note #5015; T31.11.05, FR-IMP-187): PFA, PFB and the
/// bare form of <c>/FontFile</c>. It looks for the known keys instead of running the PostScript.
/// </summary>
internal static class Type1Parser
{
    private const int MaxGlyphs = 65535;
    private const int MaxNameLength = 1024;
    private const int MaxMasters = 16;
    private const int DefaultRandomBytes = 4;

    private static readonly double[] s_defaultMatrix = [0.001, 0, 0, 0.001, 0, 0];

    /// <summary>Parses a font program.</summary>
    /// <param name="data">The bytes; the result keeps slices of them.</param>
    /// <param name="guard">Cancellation and reports of the import; damage is reported as PS3104.</param>
    /// <returns>The program, or <see langword="null"/> when no charstring can be found.</returns>
    public static Type1Program? Parse(ReadOnlyMemory<byte> data, LimitGuard guard)
    {
        ArgumentNullException.ThrowIfNull(guard);
        (ReadOnlyMemory<byte> clear, ReadOnlyMemory<byte> hidden) = Eexec.Open(data);
        var state = new State(guard);
        state.Read(clear);
        if (!clear.Equals(hidden))
        {
            state.Read(hidden);
        }

        if (state.IsDamaged || state.GlyphNames.Count == 0)
        {
            guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
        }

        return state.GlyphNames.Count == 0 ? null : new Type1Program
        {
            FontName = state.FontName,
            FontMatrix = state.Matrix ?? s_defaultMatrix,
            Encoding = state.Encoding ?? Encodings.Standard,
            RandomBytes = state.RandomBytes,
            WeightVector = state.WeightVector,
            GlyphNames = state.GlyphNames,
            Charstrings = state.Charstrings,
            Subroutines = state.Subroutines,
            IsDamaged = state.IsDamaged,
        };
    }

    private sealed class State(LimitGuard guard)
    {
        public string? FontName { get; private set; }

        public double[]? Matrix { get; private set; }

        public SimpleEncoding? Encoding { get; private set; }

        public int RandomBytes { get; private set; } = DefaultRandomBytes;

        public double[] WeightVector { get; private set; } = [];

        public List<string> GlyphNames { get; } = [];

        public Dictionary<string, ReadOnlyMemory<byte>> Charstrings { get; } = new(StringComparer.Ordinal);

        public Dictionary<int, ReadOnlyMemory<byte>> Subroutines { get; } = [];

        public bool IsDamaged { get; private set; }

        public void Read(ReadOnlyMemory<byte> portion)
        {
            var scanner = new Scanner(portion, guard);
            while (scanner.Next() is { Kind: not TokenKind.End } token)
            {
                if (token.Kind != TokenKind.Name)
                {
                    continue;
                }

                switch (scanner.GetText(token))
                {
                    case "FontName" when FontName is null && scanner.Peek().Kind == TokenKind.Name:
                        FontName = scanner.GetText(scanner.Next());
                        break;
                    case "FontMatrix" when Matrix is null:
                        double[] matrix = ReadNumbers(ref scanner, 6);
                        Matrix = matrix.Length == 6 && Math.Abs((matrix[0] * matrix[3]) - (matrix[1] * matrix[2])) > 1e-12 ? matrix : null;
                        break;
                    case "WeightVector" when WeightVector.Length == 0:
                        WeightVector = ReadNumbers(ref scanner, MaxMasters);
                        break;
                    case "Encoding" when Encoding is null:
                        Encoding = ReadEncoding(ref scanner);
                        break;
                    case "lenIV" when scanner.Peek().Kind == TokenKind.Number:
                        RandomBytes = (int)Math.Clamp(scanner.Next().Number, -1, 1024);
                        break;

                    // A synthetic font holds the names a second time without the entries; the first part with entries counts.
                    case "Subrs" when Subroutines.Count == 0:
                        ReadSubroutines(ref scanner);
                        break;
                    case "CharStrings" when GlyphNames.Count == 0:
                        ReadCharstrings(ref scanner);
                        break;
                    default:
                        break;
                }
            }
        }

        private static double[] ReadNumbers(ref Scanner scanner, int maximum)
        {
            List<double> numbers = [];
            if (scanner.Peek().Kind != TokenKind.Open)
            {
                return [];
            }

            _ = scanner.Next();
            while (numbers.Count < maximum && scanner.Peek() is { Kind: TokenKind.Number } number)
            {
                numbers.Add(number.Number);
                _ = scanner.Next();
            }

            return [.. numbers];
        }

        // "/Encoding StandardEncoding def", or an array filled by "dup code /name put", or an array of names.
        private static SimpleEncoding? ReadEncoding(ref Scanner scanner)
        {
            Token first = scanner.Peek();
            if (first.Kind == TokenKind.Word)
            {
                return scanner.GetText(first) == "StandardEncoding" ? Encodings.Standard : null;
            }

            if (first.Kind is not (TokenKind.Number or TokenKind.Open))
            {
                return null;
            }

            string?[] names = new string?[256];
            int next = first.Kind == TokenKind.Open ? 0 : -1;
            double code = -1;
            while (scanner.Next() is { Kind: not TokenKind.End } token)
            {
                if (token.Kind == TokenKind.Word)
                {
                    string word = scanner.GetText(token);
                    if (word is "def" or "readonly")
                    {
                        break;
                    }

                    code = -1;
                }
                else if (token.Kind == TokenKind.Number)
                {
                    code = token.Number;
                }
                else if (token.Kind == TokenKind.Name)
                {
                    double target = next >= 0 ? next++ : code;
                    if (target is >= 0 and < 256)
                    {
                        string name = scanner.GetText(token);
                        names[(int)target] = name == ".notdef" ? null : name;
                    }

                    code = -1;
                }
            }

            return new SimpleEncoding(names);
        }

        // "/Subrs n array" and then "dup number length RD bytes NP" for each.
        private void ReadSubroutines(ref Scanner scanner)
        {
            if (scanner.Peek().Kind != TokenKind.Number)
            {
                return;
            }

            _ = scanner.Next();
            while (scanner.Peek() is { Kind: TokenKind.Word } word)
            {
                string text = scanner.GetText(word);
                if (text is "ND" or "|-" or "def")
                {
                    return;
                }

                _ = scanner.Next();
                if (text != "dup" || scanner.Peek().Kind != TokenKind.Number)
                {
                    continue;
                }

                double number = scanner.Next().Number;
                if (!TryReadBinary(ref scanner, out ReadOnlyMemory<byte> bytes))
                {
                    IsDamaged = true;
                    return;
                }

                if (number is >= 0 and <= ushort.MaxValue)
                {
                    Subroutines.TryAdd((int)number, bytes);
                }
            }
        }

        // "/CharStrings n dict dup begin", "/name length RD bytes ND" for each glyph, and "end".
        private void ReadCharstrings(ref Scanner scanner)
        {
            if (scanner.Peek().Kind != TokenKind.Number)
            {
                return;
            }

            _ = scanner.Next();
            while (scanner.Next() is var token)
            {
                if (token.Kind == TokenKind.End)
                {
                    IsDamaged = true;
                    return;
                }

                if (token.Kind == TokenKind.Word && scanner.GetText(token) == "end")
                {
                    return;
                }

                if (token.Kind != TokenKind.Name || scanner.Peek().Kind != TokenKind.Number)
                {
                    continue;
                }

                string name = scanner.GetText(token);
                if (!TryReadBinary(ref scanner, out ReadOnlyMemory<byte> bytes) || GlyphNames.Count == MaxGlyphs)
                {
                    IsDamaged = true;
                    return;
                }

                if (Charstrings.TryAdd(name, bytes))
                {
                    GlyphNames.Add(name);
                }
            }
        }

        // The name of the operator that reads the bytes is up to the font: RD or -| as a rule. One space follows it.
        private static bool TryReadBinary(ref Scanner scanner, out ReadOnlyMemory<byte> bytes)
        {
            bytes = default;
            return scanner.Next() is { Kind: TokenKind.Number } length
                && scanner.Next().Kind == TokenKind.Word
                && length.Number is >= 0 and <= int.MaxValue
                && scanner.TryTake((int)length.Number, out bytes);
        }
    }

    private enum TokenKind
    {
        End,
        Name,
        Number,
        Word,
        Open,
        Close,
        Text,
    }

    private readonly record struct Token(TokenKind Kind, int Start, int Length, double Number);

    /// <summary>The PostScript tokens that a font program uses.</summary>
    private ref struct Scanner(ReadOnlyMemory<byte> data, LimitGuard guard)
    {
        private readonly ReadOnlyMemory<byte> _data = data;
        private readonly ReadOnlySpan<byte> _bytes = data.Span;
        private readonly LimitGuard _guard = guard;
        private int _position;

        public readonly string GetText(in Token token)
        {
            return Encoding.Latin1.GetString(_bytes.Slice(token.Start, Math.Min(token.Length, MaxNameLength)));
        }

        public Token Peek()
        {
            int position = _position;
            Token token = Next();
            _position = position;
            return token;
        }

        // Takes the bytes after the single white-space character that ends the word before them.
        public bool TryTake(int count, out ReadOnlyMemory<byte> bytes)
        {
            bytes = default;
            if (count > _bytes.Length - _position - 1)
            {
                return false;
            }

            bytes = _data.Slice(_position + 1, count);
            _position += count + 1;
            return true;
        }

        public Token Next()
        {
            _guard.Tick();
            SkipSpace();
            if (_position >= _bytes.Length)
            {
                return new Token(TokenKind.End, _bytes.Length, 0, 0);
            }

            int start = _position;
            switch (_bytes[_position])
            {
                case (byte)'/':
                    _position++;
                    SkipRegular();
                    return new Token(TokenKind.Name, start + 1, _position - start - 1, 0);
                case (byte)'[' or (byte)'{':
                    _position++;
                    return new Token(TokenKind.Open, start, 1, 0);
                case (byte)']' or (byte)'}' or (byte)')' or (byte)'>':
                    _position++;
                    return new Token(TokenKind.Close, start, 1, 0);
                case (byte)'(':
                    SkipString();
                    return new Token(TokenKind.Text, start, _position - start, 0);
                case (byte)'<':
                    _position++;
                    return new Token(TokenKind.Text, start, 1, 0);
                default:
                    SkipRegular();
                    ReadOnlySpan<byte> word = _bytes[start.._position];
                    return TryReadNumber(word, out double number)
                        ? new Token(TokenKind.Number, start, word.Length, number)
                        : new Token(TokenKind.Word, start, word.Length, 0);
            }
        }

        private static bool TryReadNumber(ReadOnlySpan<byte> word, out double number)
        {
            number = 0;
            if (word.Length > 64 || !(char.IsAsciiDigit((char)word[0]) || word[0] is (byte)'-' or (byte)'+' or (byte)'.'))
            {
                return false;
            }

            int radixMark = word.IndexOf((byte)'#');
            if (radixMark < 0)
            {
                return double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && double.IsFinite(number);
            }

            // Radix numbers such as 8#101, which encodings use.
            if (!int.TryParse(word[..radixMark], NumberStyles.None, CultureInfo.InvariantCulture, out int radix) || radix is < 2 or > 36 || radixMark == word.Length - 1)
            {
                return false;
            }

            foreach (byte digit in word[(radixMark + 1)..])
            {
                int value = char.IsAsciiDigit((char)digit) ? digit - '0' : char.IsAsciiLetter((char)digit) ? (digit | 0x20) - 'a' + 10 : 36;
                if (value >= radix)
                {
                    return false;
                }

                number = (number * radix) + value;
            }

            return true;
        }

        private static bool IsSpace(byte value)
        {
            return value is 0 or (byte)'\t' or (byte)'\n' or 12 or (byte)'\r' or (byte)' ';
        }

        private void SkipSpace()
        {
            while (_position < _bytes.Length)
            {
                byte value = _bytes[_position];
                if (value == (byte)'%')
                {
                    int end = _bytes[_position..].IndexOfAny((byte)'\r', (byte)'\n');
                    _position = end < 0 ? _bytes.Length : _position + end;
                }
                else if (IsSpace(value))
                {
                    _position++;
                }
                else
                {
                    return;
                }
            }
        }

        private void SkipRegular()
        {
            while (_position < _bytes.Length && !IsSpace(_bytes[_position]) && "()<>[]{}/%"u8.IndexOf(_bytes[_position]) < 0)
            {
                _position++;
            }
        }

        private void SkipString()
        {
            int depth = 0;
            while (_position < _bytes.Length)
            {
                byte value = _bytes[_position++];
                if (value == (byte)'\\')
                {
                    _position = Math.Min(_position + 1, _bytes.Length);
                }
                else if (value == (byte)'(')
                {
                    depth++;
                }
                else if (value == (byte)')' && --depth == 0)
                {
                    return;
                }
            }
        }
    }
}
