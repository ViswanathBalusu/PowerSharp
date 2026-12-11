// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace PowerSharp.Export.Pdf.Writer;

/// <summary>The result of <see cref="ReachabilityCheck.Analyze"/>.</summary>
/// <param name="ObjectCount">The number of objects in the cross-reference table, not counting entry 0.</param>
/// <param name="Unreachable">The numbers of the objects that no chain of references from the trailer reaches, ascending.</param>
/// <param name="Missing">The numbers that are referred to but are not objects of the file, ascending.</param>
internal sealed record ReachabilityReport(int ObjectCount, IReadOnlyList<int> Unreachable, IReadOnlyList<int> Missing)
{
    /// <summary>Gets a value that tells whether every object is reachable and every reference resolves.</summary>
    public bool IsClean => Unreachable.Count == 0 && Missing.Count == 0;
}

/// <summary>
/// The internal check of spec 27 FR-PDF-045: every object that was written must be reachable from the trailer. It reads a finished file
/// back the way a consumer does, from <c>startxref</c> to the classic cross-reference table, collects the <c>n g R</c> references of every
/// object (skipping the data of streams, which holds none) and of the trailer, and walks them from the trailer's entries.
/// </summary>
/// <remarks>
/// <para>
/// It exists for tests and Debug builds (<see cref="AssertAllReachable"/> is compiled only into Debug builds); the writer never calls it in
/// a Release export, because it needs the whole file in memory. An object that nothing refers to is dead weight in the file and, for
/// PDF/A and PDF/UA, usually a bug: a structure element or a font that was written but never attached.
/// </para>
/// <para>
/// It reads files with a classic cross-reference table and no object streams, which is what the writer produces below PDF 1.5 and for
/// PDF/A-1. A file with a cross-reference stream or an object stream is refused with <see cref="InvalidOperationException"/>; reading those
/// is left to the story that adds them to the check. Every read is bounds-checked, so a damaged file throws instead of reading past the buffer.
/// </para>
/// </remarks>
internal static class ReachabilityCheck
{
    /// <summary>Reads a finished file and reports its unreachable objects and its dangling references.</summary>
    /// <param name="file">The bytes of the whole file.</param>
    /// <returns>The report.</returns>
    /// <exception cref="InvalidOperationException">The file is not one the check can read: no classic cross-reference table, a malformed object or an object stream.</exception>
    public static ReachabilityReport Analyze(ReadOnlySpan<byte> file)
    {
        int startXref = file.LastIndexOf("startxref"u8);
        if (startXref < 0)
        {
            throw Malformed("there is no startxref");
        }

        long tableOffset = ReadStartXrefOffset(file, startXref + 9);
        if (tableOffset >= file.Length || !file[(int)tableOffset..].StartsWith("xref"u8))
        {
            throw Malformed("startxref does not point at a classic cross-reference table (cross-reference streams are not supported)");
        }

        Dictionary<int, long> offsets = [];
        int trailerKeyword = ReadTable(file, (int)tableOffset + 4, offsets);

        if (trailerKeyword + 7 > startXref)
        {
            throw Malformed("the trailer is not in front of startxref");
        }

        // The trailer: references in it are the roots (Root, Info, Encrypt).
        List<int> roots = [];
        CollectReferences(file[(trailerKeyword + 7)..startXref], roots, expectObjectEnd: false);

        Dictionary<int, IReadOnlyList<int>> references = new(offsets.Count);
        foreach ((int number, long offset) in offsets)
        {
            references[number] = ReadObjectReferences(file, number, offset);
        }

        List<int> missing = [];
        foreach (int target in roots)
        {
            NoteMissing(target, offsets, missing);
        }

        foreach (IReadOnlyList<int> targets in references.Values)
        {
            foreach (int target in targets)
            {
                NoteMissing(target, offsets, missing);
            }
        }

        missing.Sort();
        return new ReachabilityReport(offsets.Count, FindUnreachable(references, roots), Distinct(missing));
    }

    /// <summary>
    /// Walks a reference graph from its roots and lists the nodes that were not visited.
    /// </summary>
    /// <param name="references">For every object number, the numbers it refers to; numbers that are not keys are ignored as targets.</param>
    /// <param name="roots">The numbers that count as reachable, normally those named in the trailer.</param>
    /// <returns>The keys of <paramref name="references"/> that no chain from the roots reaches, ascending.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static IReadOnlyList<int> FindUnreachable(IReadOnlyDictionary<int, IReadOnlyList<int>> references, IReadOnlyList<int> roots)
    {
        ArgumentNullException.ThrowIfNull(references);
        ArgumentNullException.ThrowIfNull(roots);
        HashSet<int> seen = [];
        Stack<int> pending = new(roots);
        while (pending.Count > 0)
        {
            int number = pending.Pop();
            if (!references.TryGetValue(number, out IReadOnlyList<int>? targets) || !seen.Add(number))
            {
                continue;
            }

            foreach (int target in targets)
            {
                pending.Push(target);
            }
        }

        List<int> unreachable = [];
        foreach (int number in references.Keys)
        {
            if (!seen.Contains(number))
            {
                unreachable.Add(number);
            }
        }

        unreachable.Sort();
        return unreachable;
    }

    /// <summary>
    /// In Debug builds, throws when <see cref="Analyze"/> finds an unreachable object or a dangling reference; in Release builds the call is
    /// removed by the compiler. Use <see cref="Analyze"/> where the check must run in every configuration, as tests do.
    /// </summary>
    /// <param name="file">The bytes of the whole file.</param>
    /// <exception cref="InvalidOperationException">The file has an unreachable object or a dangling reference, or cannot be read.</exception>
    [Conditional("DEBUG")]
    public static void AssertAllReachable(ReadOnlySpan<byte> file)
    {
        ReachabilityReport report = Analyze(file);
        if (!report.IsClean)
        {
            StringBuilder text = new("The PDF file is not clean.");
            Describe(text, "Unreachable objects", report.Unreachable);
            Describe(text, "Dangling references", report.Missing);
            throw new InvalidOperationException(text.ToString());
        }
    }

    private static void Describe(StringBuilder text, string what, IReadOnlyList<int> numbers)
    {
        if (numbers.Count == 0)
        {
            return;
        }

        _ = text.Append(' ').Append(what).Append(": ");
        for (int index = 0; index < numbers.Count && index < 8; index++)
        {
            _ = text.Append(index == 0 ? string.Empty : ", ").Append(numbers[index].ToString(CultureInfo.InvariantCulture));
        }

        _ = text.Append(numbers.Count > 8 ? ", ...;" : ";");
    }

    private static void NoteMissing(int target, Dictionary<int, long> offsets, List<int> missing)
    {
        if (!offsets.ContainsKey(target))
        {
            missing.Add(target);
        }
    }

    private static List<int> Distinct(List<int> sorted)
    {
        List<int> result = new(sorted.Count);
        foreach (int number in sorted)
        {
            if (result.Count == 0 || result[^1] != number)
            {
                result.Add(number);
            }
        }

        return result;
    }

    private static InvalidOperationException Malformed(string reason)
    {
        return new InvalidOperationException("The PDF file cannot be checked: " + reason + ".");
    }

    private static long ReadStartXrefOffset(ReadOnlySpan<byte> file, int position)
    {
        Lexer lexer = new(file, position);
        if (!lexer.Next() || lexer.Kind != TokenKind.Integer || lexer.Integer < 0)
        {
            throw Malformed("startxref is not followed by an offset");
        }

        return lexer.Integer;
    }

    // Reads the subsections that follow the keyword "xref" (position just behind it); stores every in-use entry; returns the offset of
    // the keyword "trailer".
    private static int ReadTable(ReadOnlySpan<byte> file, int position, Dictionary<int, long> offsets)
    {
        Lexer lexer = new(file, position);
        while (true)
        {
            if (!lexer.Next())
            {
                throw Malformed("the cross-reference table is not followed by a trailer");
            }

            if (lexer.Kind == TokenKind.Keyword && lexer.Is("trailer"u8))
            {
                return lexer.Start;
            }

            if (lexer.Kind != TokenKind.Integer || lexer.Integer < 0)
            {
                throw Malformed("a cross-reference subsection header is not 'first count'");
            }

            long first = lexer.Integer;
            if (!lexer.Next() || lexer.Kind != TokenKind.Integer || lexer.Integer < 0)
            {
                throw Malformed("a cross-reference subsection header is not 'first count'");
            }

            long count = lexer.Integer;

            // Entries are 20 bytes, so the subsection cannot be longer than what is left of the file.
            int entryStart = lexer.Position;
            while (entryStart < file.Length && IsWhite(file[entryStart]))
            {
                entryStart++;
            }

            if (count > (file.Length - entryStart) / 20 || first + count > int.MaxValue)
            {
                throw Malformed("a cross-reference subsection is longer than the file");
            }

            for (int index = 0; index < (int)count; index++)
            {
                ReadOnlySpan<byte> entry = file.Slice(entryStart + (index * 20), 20);
                bool valid = IsDigits(entry[..10]) && entry[10] == (byte)' ' && IsDigits(entry.Slice(11, 5)) && entry[16] == (byte)' ' && entry[17] is (byte)'n' or (byte)'f';
                if (!valid)
                {
                    throw Malformed("a cross-reference entry is malformed");
                }

                if (entry[17] == (byte)'n')
                {
                    long offset = 0;
                    foreach (byte digit in entry[..10])
                    {
                        offset = (offset * 10) + (digit - '0');
                    }

                    if (offset >= file.Length || !offsets.TryAdd((int)(first + index), offset))
                    {
                        throw Malformed("a cross-reference entry points outside the file or repeats an object");
                    }
                }
            }

            lexer = new Lexer(file, entryStart + ((int)count * 20));
        }
    }

    private static bool IsDigits(ReadOnlySpan<byte> bytes)
    {
        foreach (byte value in bytes)
        {
            if (value is < (byte)'0' or > (byte)'9')
            {
                return false;
            }
        }

        return true;
    }

    // Reads "n g obj" at the offset and collects the references up to "endobj".
    private static List<int> ReadObjectReferences(ReadOnlySpan<byte> file, int number, long offset)
    {
        Lexer lexer = new(file, (int)offset);
        bool header = lexer.Next() && lexer.Kind == TokenKind.Integer && lexer.Integer == number
            && lexer.Next() && lexer.Kind == TokenKind.Integer
            && lexer.Next() && lexer.Kind == TokenKind.Keyword && lexer.Is("obj"u8);
        if (!header)
        {
            throw Malformed("object " + number.ToString(CultureInfo.InvariantCulture) + " does not start with 'n g obj' at its offset");
        }

        List<int> targets = [];
        CollectReferences(file[lexer.Position..], targets, expectObjectEnd: true);
        return targets;
    }

    // Scans tokens of an object body (or of the trailer) and adds the number of every "n g R". For an object the scan ends at "endobj",
    // which must be there; the data of a stream is skipped by its direct /Length, or up to "endstream" when the length is not usable.
    private static void CollectReferences(ReadOnlySpan<byte> body, List<int> targets, bool expectObjectEnd)
    {
        Lexer lexer = new(body, 0);
        int dictionaryDepth = 0;
        int integers = 0;
        long previous = 0;
        long beforePrevious = 0;
        bool expectLength = false;
        long length = -1;
        bool lengthIsInteger = false;
        while (lexer.Next())
        {
            TokenKind kind = lexer.Kind;
            if (kind == TokenKind.Integer)
            {
                if (expectLength)
                {
                    length = lexer.Integer;
                    lengthIsInteger = true;
                    expectLength = false;
                }
                else if (lengthIsInteger)
                {
                    // "/Length 12 0 R": the first integer was an object number, not a length.
                    length = -1;
                    lengthIsInteger = false;
                }

                beforePrevious = previous;
                previous = lexer.Integer;
                integers++;
                continue;
            }

            lengthIsInteger = false;
            expectLength = false;
            if (kind == TokenKind.Keyword)
            {
                if (lexer.Is("R"u8))
                {
                    if (integers >= 2)
                    {
                        // An object number of 0, or one beyond int, is not an object of this file; it is kept so it shows up as dangling.
                        targets.Add(beforePrevious is >= 0 and <= int.MaxValue ? (int)beforePrevious : int.MaxValue);
                    }
                }
                else if (lexer.Is("stream"u8))
                {
                    SkipStreamData(body, ref lexer, length);
                }
                else if (lexer.Is("endobj"u8))
                {
                    return;
                }
            }
            else if (kind == TokenKind.DictionaryOpen)
            {
                dictionaryDepth++;
            }
            else if (kind == TokenKind.DictionaryClose)
            {
                dictionaryDepth--;
            }
            else if (kind == TokenKind.Name && dictionaryDepth == 1 && lexer.Is("Length"u8))
            {
                expectLength = true;
                length = -1;
            }
            else if (kind == TokenKind.Name && lexer.Is("ObjStm"u8))
            {
                throw Malformed("an object stream was found (object streams are not supported by the check)");
            }

            integers = 0;
        }

        if (expectObjectEnd)
        {
            throw Malformed("an object has no endobj");
        }
    }

    // The lexer is just behind the keyword "stream": the data starts after one CRLF or LF and ends where "endstream" begins.
    private static void SkipStreamData(ReadOnlySpan<byte> body, ref Lexer lexer, long length)
    {
        int start = lexer.Position;
        if (start < body.Length && body[start] == (byte)'\r')
        {
            start++;
        }

        if (start < body.Length && body[start] == (byte)'\n')
        {
            start++;
        }

        int end = -1;
        if (length >= 0 && length <= body.Length - start)
        {
            int candidate = start + (int)length;
            int probe = candidate;
            while (probe < body.Length && IsWhite(body[probe]))
            {
                probe++;
            }

            if (body[probe..].StartsWith("endstream"u8))
            {
                end = candidate;
            }
        }

        if (end < 0)
        {
            int found = body[start..].IndexOf("endstream"u8);
            if (found < 0)
            {
                throw Malformed("a stream has no endstream");
            }

            end = start + found;
        }

        lexer = new Lexer(body, end);
    }

    private static bool IsWhite(byte value)
    {
        return value is 0 or 9 or 10 or 12 or 13 or 32;
    }

    private static bool IsDelimiter(byte value)
    {
        return value is (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'/' or (byte)'%';
    }

    private enum TokenKind
    {
        Integer,
        Real,
        Name,
        Keyword,
        String,
        ArrayOpen,
        ArrayClose,
        DictionaryOpen,
        DictionaryClose,
    }

    // A tokenizer over the syntax of ISO 32000-2 section 7.2 that is just enough to find references: it understands white space, comments,
    // numbers, names, literal and hex strings, delimiters and keywords, and stays inside the span it was given.
    private ref struct Lexer
    {
        private readonly ReadOnlySpan<byte> _data;
        private int _position;
        private int _start;
        private int _length;

        public Lexer(ReadOnlySpan<byte> data, int position)
        {
            _data = data;
            _position = position;
        }

        public TokenKind Kind { get; private set; }

        public long Integer { get; private set; }

        public readonly int Start => _start;

        public readonly int Position => _position;

        public readonly bool Is(ReadOnlySpan<byte> text)
        {
            int skip = Kind == TokenKind.Name ? 1 : 0;
            return _data.Slice(_start + skip, _length - skip).SequenceEqual(text);
        }

        public bool Next()
        {
            ReadOnlySpan<byte> data = _data;
            int position = _position;
            while (position < data.Length)
            {
                byte value = data[position];
                if (IsWhite(value))
                {
                    position++;
                }
                else if (value == (byte)'%')
                {
                    while (position < data.Length && data[position] is not (byte)'\n' and not (byte)'\r')
                    {
                        position++;
                    }
                }
                else
                {
                    break;
                }
            }

            if (position >= data.Length)
            {
                _position = position;
                return false;
            }

            _start = position;
            byte first = data[position];
            switch (first)
            {
                case (byte)'(':
                    position = SkipLiteralString(data, position);
                    Kind = TokenKind.String;
                    break;
                case (byte)'<':
                    if (position + 1 < data.Length && data[position + 1] == (byte)'<')
                    {
                        position += 2;
                        Kind = TokenKind.DictionaryOpen;
                    }
                    else
                    {
                        int close = data[position..].IndexOf((byte)'>');
                        if (close < 0)
                        {
                            throw Malformed("a hexadecimal string is not closed");
                        }

                        position += close + 1;
                        Kind = TokenKind.String;
                    }

                    break;
                case (byte)'>':
                    position += position + 1 < data.Length && data[position + 1] == (byte)'>' ? 2 : 1;
                    Kind = TokenKind.DictionaryClose;
                    break;
                case (byte)'[':
                    position++;
                    Kind = TokenKind.ArrayOpen;
                    break;
                case (byte)']':
                    position++;
                    Kind = TokenKind.ArrayClose;
                    break;
                case (byte)'/':
                    position++;
                    while (position < data.Length && !IsWhite(data[position]) && !IsDelimiter(data[position]))
                    {
                        position++;
                    }

                    Kind = TokenKind.Name;
                    break;
                case (byte)')' or (byte)'{' or (byte)'}':
                    position++;
                    Kind = TokenKind.Keyword;
                    break;
                default:
                    while (position < data.Length && !IsWhite(data[position]) && !IsDelimiter(data[position]))
                    {
                        position++;
                    }

                    ClassifyRegular(data.Slice(_start, position - _start));
                    break;
            }

            _length = position - _start;
            _position = position;
            return true;
        }

        private static int SkipLiteralString(ReadOnlySpan<byte> data, int position)
        {
            int depth = 0;
            while (position < data.Length)
            {
                byte value = data[position++];
                if (value == (byte)'\\')
                {
                    position++;
                }
                else if (value == (byte)'(')
                {
                    depth++;
                }
                else if (value == (byte)')' && --depth == 0)
                {
                    return position;
                }
            }

            throw Malformed("a literal string is not closed");
        }

        // A run of regular characters is a number (digits, sign, one point) or a keyword.
        private void ClassifyRegular(ReadOnlySpan<byte> text)
        {
            int index = 0;
            bool negative = false;
            if (text[0] is (byte)'+' or (byte)'-')
            {
                negative = text[0] == (byte)'-';
                index = 1;
            }

            bool digits = false;
            bool point = false;
            bool number = index < text.Length;
            long value = 0;
            for (; index < text.Length; index++)
            {
                byte current = text[index];
                if (current is >= (byte)'0' and <= (byte)'9')
                {
                    digits = true;
                    if (!point && value < long.MaxValue / 20)
                    {
                        value = (value * 10) + (current - '0');
                    }
                }
                else if (current == (byte)'.' && !point)
                {
                    point = true;
                }
                else
                {
                    number = false;
                    break;
                }
            }

            if (number && digits)
            {
                Kind = point ? TokenKind.Real : TokenKind.Integer;
                Integer = negative ? -value : value;
            }
            else
            {
                Kind = TokenKind.Keyword;
            }
        }
    }
}
