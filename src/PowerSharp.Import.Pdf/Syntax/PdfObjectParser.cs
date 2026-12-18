// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;

namespace PowerSharp.Import.Pdf.Syntax;

/// <summary>
/// An indirect object as <see cref="PdfObjectParser.TryReadIndirectObject"/> read it: <c>N G obj</c>, the value and <c>endobj</c> (ISO 32000-2 section 7.3.10).
/// </summary>
/// <param name="Reference">The object number and generation of the header.</param>
/// <param name="Value">The value; a stream when a dictionary was followed by <c>stream</c>, <see cref="PdfNull.Instance"/> when the object was empty.</param>
/// <param name="Offset">The offset in the file of the object number, the first byte of the header.</param>
/// <param name="EndOffset">The offset in the file of the first byte after the object: after <c>endobj</c>, or where the parser stopped when <c>endobj</c> was missing.</param>
internal readonly record struct PdfIndirectObject(PdfReference Reference, PdfObject Value, long Offset, long EndOffset);

/// <summary>
/// The parser of PDF objects (ISO 32000-2 sections 7.3 and 7.3.10, spec 31 FR-IMP-025, FR-IMP-030): it builds the values of the object model from the tokens
/// of a <see cref="PdfLexer"/>, reads indirect objects <c>N G obj ... endobj</c> and locates the data of streams, which stays in the file as a range.
/// </summary>
/// <remarks>
/// <para>
/// Arrays and dictionaries are parsed without recursion, with an explicit stack, so damaged input cannot exhaust the call stack. Nesting deeper than
/// <see cref="PdfImportLimits.MaxObjectNesting"/> (the outermost array or dictionary is level 1) is checked through the <see cref="LimitGuard"/>, which reports
/// PS3119: the container that would open the level above the limit is skipped up to its closing delimiter without being built and reads as the null object, so
/// in a dictionary its entry is absent. Strings are decoded within <see cref="PdfImportLimits.MaxStringBytes"/> by <see cref="PdfStringDecoder"/> and names are
/// interned by the <see cref="PdfNameTable"/> of the document.
/// </para>
/// <para>
/// Damaged syntax is tolerated and reported once per occurrence as PS3104 to the aggregator of the guard: a delimiter that closes nothing, a closing delimiter
/// of the wrong kind (the containers opened since the matching one are closed), an array or dictionary that is not closed before the end of the input or before
/// a keyword that only appears between objects (<c>obj</c>, <c>endobj</c>, <c>stream</c>, <c>endstream</c>, <c>xref</c>, <c>trailer</c>, <c>startxref</c>),
/// a dictionary key that is not a name (the value is dropped), a key without a value, an unknown keyword (skipped; at the top level it reads as null), an
/// <c>N G R</c> whose numbers are negative or do not fit an <see cref="int"/> (null), an empty indirect object (null) and a missing <c>endobj</c>.
/// </para>
/// <para>
/// Streams (FR-IMP-030): the data starts after the <c>stream</c> keyword and its CR LF or LF; a lone CR, and spaces or tabs before the end of line, are
/// tolerated with PS3104. <c>/Length</c> is read when it is an integer, or an indirect reference that the resolver given to the constructor turns into one. The
/// length is right when, after the data and any white space, the keyword <c>endstream</c> follows; otherwise (no usable length, a length beyond the input, or no
/// <c>endstream</c> there) the data is taken up to the next <c>endstream</c>, without the one end-of-line marker before it, and PS3102 is reported. Without an
/// <c>endstream</c> the data ends before a following <c>endobj</c>, or at the end of the input.
/// </para>
/// <para>
/// The parser reads a span that starts at <c>baseOffset</c> in the file, so the offsets it returns (<see cref="PdfStream.DataOffset"/>,
/// <see cref="PdfIndirectObject.Offset"/>) are file offsets whether the span is the whole file or a window of it. It never reads outside the span and every
/// call consumes input or returns, so a loop over a damaged file ends. The type is a <see langword="ref"/> struct that holds the span; one parser serves one
/// thread.
/// </para>
/// </remarks>
internal ref struct PdfObjectParser
{
    private readonly ReadOnlySpan<byte> _data;
    private readonly PdfNameTable _names;
    private readonly PdfImportLimits _limits;
    private readonly LimitGuard _guard;
    private readonly Func<PdfReference, PdfObject?>? _resolver;
    private readonly long _baseOffset;
    private PdfLexer _lexer;
    private List<Frame>? _frames;
    private int _depth;

    /// <summary>Initializes a parser at the start of a span.</summary>
    /// <param name="data">The bytes to read; they must stay valid while the parser is used.</param>
    /// <param name="names">The name table of the document, which interns the names and checks their length.</param>
    /// <param name="guard">
    /// The guard that checks <see cref="PdfImportLimits.MaxObjectNesting"/> and <see cref="PdfImportLimits.MaxStringBytes"/> and looks at cancellation; its
    /// <see cref="LimitGuard.Aggregator"/> at the time of the call receives PS3102 and PS3104 (without one they are not reported).
    /// </param>
    /// <param name="limits">The limits of the import, or <see langword="null"/> for the defaults.</param>
    /// <param name="baseOffset">The offset in the file of the first byte of <paramref name="data"/>; zero or more.</param>
    /// <param name="resolver">
    /// Resolves an indirect <c>/Length</c> of a stream to its value, or <see langword="null"/> when lengths given by reference cannot be resolved (the data is
    /// then found by searching for <c>endstream</c>). It returns <see langword="null"/> for a reference that leads nowhere; detecting cycles is its business.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="names"/> or <paramref name="guard"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="baseOffset"/> is negative or the span would end beyond <see cref="long.MaxValue"/>.</exception>
    public PdfObjectParser(
        ReadOnlySpan<byte> data,
        PdfNameTable names,
        LimitGuard guard,
        PdfImportLimits? limits = null,
        long baseOffset = 0,
        Func<PdfReference, PdfObject?>? resolver = null)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(guard);
        ArgumentOutOfRangeException.ThrowIfNegative(baseOffset);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(baseOffset, long.MaxValue - data.Length);
        _data = data;
        _names = names;
        _guard = guard;
        _limits = limits ?? PdfImportLimits.Default;
        _baseOffset = baseOffset;
        _resolver = resolver;
        _lexer = new PdfLexer(data, guard.Aggregator);
    }

    /// <summary>Gets the offset in the span of the next byte to read.</summary>
    public readonly int Position => _lexer.Position;

    /// <summary>Gets a value that tells whether only white space and comments remain.</summary>
    public readonly bool IsAtEnd => _lexer.Peek().Kind == PdfTokenKind.EndOfInput;

    /// <summary>Moves to an offset of the span, for example to an object that the cross-reference table points to.</summary>
    /// <param name="position">The offset, from 0 to the length of the span.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is negative or greater than the length of the span.</exception>
    public void Seek(int position)
    {
        _lexer.Seek(position);
    }

    /// <summary>Skips the next token, for a caller that resynchronizes after a keyword that it does not handle (<see cref="ReadObject"/> leaves those unread).</summary>
    public void SkipToken()
    {
        _ = _lexer.Next();
    }

    /// <summary>
    /// Reads one direct object: a boolean, number, string, name, array, dictionary, null or indirect reference. A stream is not a direct object; its
    /// dictionary is returned and the <c>stream</c> keyword is left unread.
    /// </summary>
    /// <returns>
    /// The object. At the end of the input, and at a keyword that only appears between objects (<c>endobj</c>, <c>stream</c>, <c>trailer</c> and the others,
    /// which is left unread so that the caller sees it), the null object with PS3104; an unknown keyword is consumed and reads as the null object with PS3104.
    /// </returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The time budget of the operation is spent.</exception>
    /// <exception cref="OperationCanceledException">The token of the guard is cancelled.</exception>
    public PdfObject ReadObject()
    {
        return ReadValue();
    }

    /// <summary>
    /// Reads an indirect object at the current position: the header <c>N G obj</c>, the value, the data range of a stream, and <c>endobj</c>.
    /// </summary>
    /// <param name="result">The object, when the header was found.</param>
    /// <returns>
    /// <see langword="true"/> when the position held a header with an object number and a generation from 0 to <see cref="int.MaxValue"/>; otherwise
    /// <see langword="false"/>, and the position is unchanged.
    /// </returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The time budget of the operation is spent.</exception>
    /// <exception cref="OperationCanceledException">The token of the guard is cancelled.</exception>
    public bool TryReadIndirectObject(out PdfIndirectObject result)
    {
        // The header is looked at on a copy of the lexer, so that nothing is consumed or reported unless it is one.
        PdfLexer probe = _lexer;
        PdfToken number = probe.Peek();
        probe.Seek(number.End);
        PdfToken generation = probe.Peek();
        probe.Seek(generation.End);
        PdfToken keyword = probe.Peek();
        if (number.Kind != PdfTokenKind.Integer || generation.Kind != PdfTokenKind.Integer || !IsKeyword(probe, keyword, "obj"u8)
            || number.IntegerValue is < 0 or > int.MaxValue || generation.IntegerValue is < 0 or > int.MaxValue)
        {
            result = default;
            return false;
        }

        _ = _lexer.Next();
        _ = _lexer.Next();
        _ = _lexer.Next();
        PdfObject value = ReadValue();
        if (value is PdfDictionary dictionary)
        {
            PdfToken next = _lexer.Peek();
            if (IsKeyword(_lexer, next, "stream"u8))
            {
                _ = _lexer.Next();
                value = ReadStream(dictionary, next.End);
            }
        }

        PdfToken end = _lexer.Peek();
        if (IsKeyword(_lexer, end, "endobj"u8))
        {
            _ = _lexer.Next();
        }
        else
        {
            // FR-IMP-052: the object ends where the next one starts; the caller decides what follows.
            Recover();
        }

        var reference = new PdfReference((int)number.IntegerValue, (int)generation.IntegerValue);
        result = new PdfIndirectObject(reference, value, _baseOffset + number.Start, _baseOffset + _lexer.Position);
        return true;
    }

    private static bool IsKeyword(in PdfLexer lexer, in PdfToken token, ReadOnlySpan<byte> keyword)
    {
        return token.Kind == PdfTokenKind.Keyword && lexer.GetContent(token).SequenceEqual(keyword);
    }

    // The keywords that separate objects in a file; an array or dictionary that reaches one of them was not closed.
    private static bool IsStructural(ReadOnlySpan<byte> word)
    {
        return word.SequenceEqual("endobj"u8) || word.SequenceEqual("stream"u8) || word.SequenceEqual("endstream"u8) || word.SequenceEqual("obj"u8)
            || word.SequenceEqual("xref"u8) || word.SequenceEqual("trailer"u8) || word.SequenceEqual("startxref"u8);
    }

    private readonly void Recover()
    {
        _guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
    }

    // The loop of the parser: tokens open and close containers on the stack, and every completed value goes into the innermost one or is the result.
    private PdfObject ReadValue()
    {
        // Not re-entered; a stack left over by an exception (a cancellation) is dropped.
        const int Bottom = 0;
        _depth = 0;
        while (true)
        {
            _guard.Tick();
            PdfToken token = _lexer.Next();
            PdfObject value;
            switch (token.Kind)
            {
                case PdfTokenKind.EndOfInput:
                    Recover();
                    return _depth == Bottom ? PdfNull.Instance : CloseDownTo(Bottom);

                case PdfTokenKind.ArrayStart:
                case PdfTokenKind.DictionaryStart:
                    int level = _depth - Bottom + 1;
                    if (level > _limits.MaxObjectNesting)
                    {
                        // Reports PS3119; the container is truncated to nothing.
                        _ = _guard.Check(_limits[PdfLimitKind.MaxObjectNesting], level);
                        SkipContainer();
                        value = PdfNull.Instance;
                        break;
                    }

                    Push(token.Kind == PdfTokenKind.DictionaryStart);
                    continue;

                case PdfTokenKind.ArrayEnd:
                case PdfTokenKind.DictionaryEnd:
                    bool dictionary = token.Kind == PdfTokenKind.DictionaryEnd;
                    int match = _depth - 1;
                    while (match >= Bottom && _frames![match].IsDictionary != dictionary)
                    {
                        match--;
                    }

                    if (match < Bottom)
                    {
                        // Closes nothing: skipped.
                        Recover();
                        continue;
                    }

                    if (match != _depth - 1)
                    {
                        // The containers opened inside the matching one were not closed.
                        Recover();
                    }

                    value = CloseDownTo(match);
                    break;

                case PdfTokenKind.Integer:
                    value = ReadIntegerOrReference(token);
                    break;

                case PdfTokenKind.Real:
                    value = new PdfReal(token.RealValue);
                    break;

                case PdfTokenKind.LiteralString:
                    value = PdfString.FromOwnedArray(PdfStringDecoder.DecodeLiteral(_lexer.GetContent(token), _limits, _guard), isHex: false);
                    break;

                case PdfTokenKind.HexString:
                    value = PdfString.FromOwnedArray(PdfStringDecoder.DecodeHex(_lexer.GetContent(token), _limits, _guard), isHex: true);
                    break;

                case PdfTokenKind.Name:
                    value = _names.Intern(_lexer.GetContent(token));
                    break;

                case PdfTokenKind.Keyword:
                    ReadOnlySpan<byte> word = _lexer.GetContent(token);
                    if (word.SequenceEqual("true"u8))
                    {
                        value = PdfBoolean.True;
                    }
                    else if (word.SequenceEqual("false"u8))
                    {
                        value = PdfBoolean.False;
                    }
                    else if (word.SequenceEqual("null"u8))
                    {
                        value = PdfNull.Instance;
                    }
                    else if (IsStructural(word))
                    {
                        // Left for the caller, which reads indirect objects, streams and the file structure.
                        _lexer.Seek(token.Start);
                        Recover();
                        return _depth == Bottom ? PdfNull.Instance : CloseDownTo(Bottom);
                    }
                    else
                    {
                        Recover();
                        if (_depth == Bottom)
                        {
                            return PdfNull.Instance;
                        }

                        continue;
                    }

                    break;

                case PdfTokenKind.Invalid:
                    // The lexer reported it.
                    continue;

                default:
                    // Braces belong to calculator functions, not to objects; comments are not returned by this lexer.
                    Recover();
                    continue;
            }

            if (_depth == Bottom)
            {
                return value;
            }

            Add(_frames![_depth - 1], value);
        }
    }

    // N G R when two integers and the keyword R follow each other; otherwise the integer. The lookahead does not report, so a malformed number is reported once.
    private PdfObject ReadIntegerOrReference(in PdfToken first)
    {
        PdfToken second = _lexer.Peek();
        if (second.Kind == PdfTokenKind.Integer)
        {
            PdfLexer probe = _lexer;
            probe.Seek(second.End);
            PdfToken third = probe.Peek();
            if (IsKeyword(probe, third, "R"u8))
            {
                _ = _lexer.Next();
                _ = _lexer.Next();
                if (first.IntegerValue is < 0 or > int.MaxValue || second.IntegerValue is < 0 or > int.MaxValue)
                {
                    Recover();
                    return PdfNull.Instance;
                }

                return new PdfReference((int)first.IntegerValue, (int)second.IntegerValue);
            }
        }

        return new PdfInteger(first.IntegerValue);
    }

    // Skips a container that is too deep, up to its closing delimiter, the end of the input or a keyword between objects, without building anything.
    private void SkipContainer()
    {
        int depth = 1;
        while (true)
        {
            _guard.Tick();
            PdfToken token = _lexer.Next();
            switch (token.Kind)
            {
                case PdfTokenKind.EndOfInput:
                    return;
                case PdfTokenKind.ArrayStart:
                case PdfTokenKind.DictionaryStart:
                    depth++;
                    break;
                case PdfTokenKind.ArrayEnd:
                case PdfTokenKind.DictionaryEnd:
                    if (--depth == 0)
                    {
                        return;
                    }

                    break;
                case PdfTokenKind.Keyword:
                    if (IsStructural(_lexer.GetContent(token)))
                    {
                        _lexer.Seek(token.Start);
                        return;
                    }

                    break;
            }
        }
    }

    private void Push(bool isDictionary)
    {
        _frames ??= [];
        Frame frame;
        if (_depth < _frames.Count)
        {
            frame = _frames[_depth];
        }
        else
        {
            frame = new Frame();
            _frames.Add(frame);
        }

        frame.Reset(isDictionary);
        _depth++;
    }

    private void Add(Frame frame, PdfObject value)
    {
        if (!frame.IsDictionary)
        {
            frame.Items.Add(value);
            return;
        }

        if (frame.PendingKey is { } key)
        {
            frame.Entries.Add(new KeyValuePair<PdfName, PdfObject>(key, value));
            frame.PendingKey = null;
        }
        else if (value is PdfName name)
        {
            frame.PendingKey = name;
        }
        else
        {
            // A key that is not a name: the value is dropped.
            Recover();
        }
    }

    // Closes the containers from the innermost down to the one at index, each going into the one around it, and returns the one at index.
    private PdfObject CloseDownTo(int index)
    {
        PdfObject value = Build(_frames![--_depth]);
        while (_depth > index)
        {
            Add(_frames[_depth - 1], value);
            value = Build(_frames[--_depth]);
        }

        return value;
    }


    private readonly PdfObject Build(Frame frame)
    {
        if (!frame.IsDictionary)
        {
            PdfArray array = frame.Items.Count == 0 ? PdfArray.Empty : PdfArray.FromOwnedArray([.. frame.Items]);
            frame.Items.Clear();
            return array;
        }

        if (frame.PendingKey is not null)
        {
            // A key without a value is an absent entry.
            Recover();
            frame.PendingKey = null;
        }

        var dictionary = new PdfDictionary(CollectionsMarshal.AsSpan(frame.Entries));
        frame.Entries.Clear();
        return dictionary;
    }

    // Section 7.3.8.1 and FR-IMP-030: the data range of a stream whose keyword ends at keywordEnd.
    private PdfStream ReadStream(PdfDictionary dictionary, int keywordEnd)
    {
        ReadOnlySpan<byte> data = _data;
        int start = keywordEnd;
        int position = keywordEnd;
        while (position < data.Length && data[position] is (byte)' ' or (byte)'\t')
        {
            position++;
        }

        bool conforming = position == keywordEnd;
        if (position < data.Length && data[position] == (byte)'\r')
        {
            if (position + 1 < data.Length && data[position + 1] == (byte)'\n')
            {
                start = position + 2;
            }
            else
            {
                // A lone CR is not an end of line here, but producers write it.
                start = position + 1;
                conforming = false;
            }
        }
        else if (position < data.Length && data[position] == (byte)'\n')
        {
            start = position + 1;
        }
        else
        {
            // No end of line at all: the data starts right after the keyword.
            conforming = false;
        }

        if (!conforming)
        {
            Recover();
        }

        int length;
        int resume;
        long? declared = DeclaredLength(dictionary);
        if (declared is { } value && value >= 0 && value <= data.Length - start && TryFindEndStream(start + (int)value, out resume))
        {
            length = (int)value;
        }
        else
        {
            length = FindData(start, out resume);
            _guard.Aggregator?.Report(DiagnosticDescriptors.PdfStreamLengthCorrected);
        }

        _lexer.Seek(resume);
        return new PdfStream(dictionary, _baseOffset + start, length);
    }

    // /Length as an integer, directly or through the resolver; null when there is none that can be used.
    private readonly long? DeclaredLength(PdfDictionary dictionary)
    {
        PdfObject? length = dictionary.Get("Length"u8);
        if (length is PdfReference reference)
        {
            length = _resolver?.Invoke(reference);
        }

        return length?.AsInteger();
    }

    // True when only white space separates the end of the data from the keyword endstream; resume is the offset after the keyword.
    private readonly bool TryFindEndStream(int end, out int resume)
    {
        ReadOnlySpan<byte> data = _data;
        int position = end;
        while (position < data.Length && PdfLexer.IsWhiteSpace(data[position]))
        {
            position++;
        }

        if (data.Slice(position).StartsWith("endstream"u8))
        {
            resume = position + "endstream"u8.Length;
            return true;
        }

        resume = end;
        return false;
    }

    // The data up to the next endstream, or up to an endobj before it, or to the end of the input, without the end-of-line marker before the keyword.
    private readonly int FindData(int start, out int resume)
    {
        ReadOnlySpan<byte> rest = _data.Slice(start);
        int endStream = rest.IndexOf("endstream"u8);
        ReadOnlySpan<byte> before = endStream < 0 ? rest : rest.Slice(0, endStream);
        int endObject = before.IndexOf("endobj"u8);
        int end;
        if (endObject >= 0)
        {
            // The keyword endstream is missing: the object ends here and the endobj is left for the caller.
            end = endObject;
            resume = start + endObject;
        }
        else if (endStream >= 0)
        {
            end = endStream;
            resume = start + endStream + "endstream"u8.Length;
        }
        else
        {
            end = rest.Length;
            resume = _data.Length;
        }

        if (end > 0 && rest[end - 1] == (byte)'\n')
        {
            end--;
        }

        if (end > 0 && rest[end - 1] == (byte)'\r')
        {
            end--;
        }

        return end;
    }

    // One open array or dictionary; frames are reused between containers, so a parser allocates them once per level of nesting.
    private sealed class Frame
    {
        public bool IsDictionary { get; private set; }



        public List<PdfObject> Items { get; } = [];

        public List<KeyValuePair<PdfName, PdfObject>> Entries { get; } = [];

        public PdfName? PendingKey { get; set; }

        public void Reset(bool isDictionary)
        {
            IsDictionary = isDictionary;
            Items.Clear();
            Entries.Clear();
            PendingKey = null;
        }
    }
}
