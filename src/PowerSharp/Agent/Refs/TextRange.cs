// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Equations;
using PowerSharp.RichText;

namespace PowerSharp.Agent.Refs;

/// <summary>
/// A text range of an element ref that has been checked against the text it addresses, mapped onto the paragraphs and inline items it
/// covers (spec 38 section 4.1 production <c>range</c>, FR-AIX-103; spec 11 section 6.5).
/// </summary>
/// <remarks>
/// <para>
/// Offsets count UTF-16 code units of the agent text (spec 11 section 6.5): a run contributes its text, a line break <c>\n</c>, a field its
/// cached text, and math and preserved content U+FFFC each; the agent text of a body joins its paragraphs with <c>\n</c>, so the body
/// offset of paragraph <i>k</i> is the sum of the lengths of the paragraphs before it plus <i>k</i>. A range on a <c>text</c> ref counts
/// body offsets, a range on a <c>para:i</c> ref counts offsets in that paragraph. The start is inclusive, the end exclusive, and an
/// empty range is a caret.
/// </para>
/// <para>
/// A range is valid when both offsets are at most the length of the text and neither falls strictly inside something that cannot be
/// divided: a surrogate pair, a field or a math item. Offsets at the edge of an item are always valid, a paragraph's end offset is valid
/// and the offset after the <c>\n</c> that joins two paragraphs is the start of the next one. A range that is not valid is a
/// <see cref="RefError"/> value with <see cref="RefErrorReason.IndexOutOfRange"/> (beyond the end) or
/// <see cref="RefErrorReason.InvalidRange"/> (inside a unit), carrying <see cref="RefError.ValidLength"/>; the message gives numbers
/// and the nearest valid offsets and never quotes the text. The offsets are not moved to grapheme cluster boundaries: the spec divides
/// only at the units above.
/// </para>
/// <para>
/// A <see cref="TextRange"/> is a snapshot: it describes the text as it was when the range was checked, and does not follow later
/// edits (use <see cref="Presentation.Version"/> to notice them). It is immutable and safe to share.
/// </para>
/// </remarks>
public sealed class TextRange
{
    private readonly ReadOnlyCollection<TextRangeSegment> _segments;

    private TextRange(
        TextBody? body,
        Paragraph? paragraph,
        RefRange range,
        int textLength,
        Position start,
        Position end,
        TextRangeSegment[] segments)
    {
        Body = body;
        Paragraph = paragraph;
        Range = range;
        TextLength = textLength;
        StartParagraphIndex = start.Index;
        StartParagraphOffset = start.Offset;
        EndParagraphIndex = end.Index;
        EndParagraphOffset = end.Offset;
        _segments = new ReadOnlyCollection<TextRangeSegment>(segments);
    }

    /// <summary>
    /// Gets the text body whose offsets the range counts, or <see langword="null"/> when the range counts the offsets of one paragraph
    /// (<see cref="Paragraph"/>). Exactly one of <see cref="Body"/> and <see cref="Paragraph"/> is not <see langword="null"/>.
    /// </summary>
    public TextBody? Body { get; }

    /// <summary>
    /// Gets the paragraph whose offsets the range counts, or <see langword="null"/> when the range counts the offsets of a text body
    /// (<see cref="Body"/>).
    /// </summary>
    public Paragraph? Paragraph { get; }

    /// <summary>Gets the range as the ref writes it: offsets into <see cref="Body"/> or <see cref="Paragraph"/>.</summary>
    public RefRange Range { get; }

    /// <summary>Gets the first offset, inclusive.</summary>
    public int Start => Range.Start;

    /// <summary>Gets the offset after the last code unit, exclusive.</summary>
    public int End => Range.End;

    /// <summary>Gets the number of UTF-16 code units in the range.</summary>
    public int Length => Range.Length;

    /// <summary>Gets a value indicating whether the range is empty, a caret position.</summary>
    public bool IsEmpty => Range.Length == 0;

    /// <summary>Gets the length in UTF-16 code units of the text the range counts in: the largest valid end.</summary>
    public int TextLength { get; }

    /// <summary>
    /// Gets the zero-based index of the paragraph that holds the start. For a range on a paragraph it is the index of the paragraph in
    /// its text body, or 0 when the paragraph has no body.
    /// </summary>
    public int StartParagraphIndex { get; }

    /// <summary>Gets the offset of the start in the agent text of the paragraph <see cref="StartParagraphIndex"/>.</summary>
    public int StartParagraphOffset { get; }

    /// <summary>
    /// Gets the zero-based index of the paragraph that holds the end. An end right after the <c>\n</c> that joins two paragraphs is
    /// offset 0 of the later one.
    /// </summary>
    public int EndParagraphIndex { get; }

    /// <summary>Gets the offset of the end in the agent text of the paragraph <see cref="EndParagraphIndex"/>.</summary>
    public int EndParagraphOffset { get; }

    /// <summary>
    /// Gets the parts of the range in document order: the slice of each inline item that the range covers, and the paragraph break
    /// between two paragraphs it spans. Items that contribute no text are skipped, and an empty range has no segments; use
    /// <see cref="StartParagraphIndex"/> and <see cref="StartParagraphOffset"/> to place a caret.
    /// </summary>
    public IReadOnlyList<TextRangeSegment> Segments => _segments;

    /// <summary>
    /// Resolves a ref to the text it addresses and checks its range (FR-AIX-103), using the core step resolvers. A ref without a range
    /// addresses the whole text.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="reference">A ref to a <c>text</c> or <c>para:</c> step, with or without a range.</param>
    /// <param name="range">The range, or <see langword="null"/> when the ref does not address text or the range is not valid.</param>
    /// <param name="error">
    /// The resolution error of the ref; a <see cref="RefErrorReason.StepNotApplicable"/> error when the ref addresses something else
    /// than a text body or paragraph; or the range error with <see cref="RefError.ValidLength"/>; <see langword="null"/> on success.
    /// </param>
    /// <returns><see langword="true"/> when <paramref name="range"/> is the checked range.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="reference"/> is <see langword="null"/>.</exception>
    public static bool TryResolve(Presentation presentation, ElementRef reference, [NotNullWhen(true)] out TextRange? range, [NotNullWhen(false)] out RefError? error)
    {
        return TryResolve(RefResolver.Default, presentation, reference, out range, out error);
    }

    /// <summary>
    /// Resolves a ref to the text it addresses and checks its range (FR-AIX-103), using the step resolvers of <paramref name="resolver"/>,
    /// which may address text bodies of areas such as table cells or SmartArt nodes.
    /// </summary>
    /// <param name="resolver">The resolver.</param>
    /// <param name="presentation">The presentation.</param>
    /// <param name="reference">A ref to a <c>text</c> or <c>para:</c> step, with or without a range.</param>
    /// <param name="range">The range, or <see langword="null"/> when the ref does not address text or the range is not valid.</param>
    /// <param name="error">The error, or <see langword="null"/> on success; see <see cref="TryResolve(Presentation, ElementRef, out TextRange?, out RefError?)"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="range"/> is the checked range.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static bool TryResolve(
        RefResolver resolver,
        Presentation presentation,
        ElementRef reference,
        [NotNullWhen(true)] out TextRange? range,
        [NotNullWhen(false)] out RefError? error)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(reference);
        range = null;

        // The resolver leaves the range alone, so every resolution error already names the ref as it was given.
        if (!resolver.TryResolve(presentation, reference, out object? node, out error))
        {
            return false;
        }

        var body = node as TextBody;
        var paragraph = node as Paragraph;
        if (body is null && paragraph is null)
        {
            error = RefError.ForText(
                reference,
                RefErrorReason.StepNotApplicable,
                "A text range belongs to a 'text' or 'para' ref, and this ref addresses " + Describe(node) + ".",
                null);
            return false;
        }

        RefRange wanted = reference.Range ?? new RefRange(0, body is not null ? BodyLength(body) : ParagraphLength(paragraph!));
        if (TryBuild(body, paragraph, wanted, out range, out Fault fault))
        {
            error = null;
            return true;
        }

        error = RefError.ForText(
            reference,
            fault.Reason,
            fault.Detail(),
            fault.TextLength);
        return false;
    }

    /// <summary>Maps the whole agent text of a text body onto the paragraphs and items it covers.</summary>
    /// <param name="body">The text body; the range counts body offsets.</param>
    /// <returns>The range from 0 to the length of the text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is <see langword="null"/>.</exception>
    public static TextRange Create(TextBody body)
    {
        ArgumentNullException.ThrowIfNull(body);
        return Create(body, null, new RefRange(0, BodyLength(body)));
    }

    /// <summary>Checks a range of the agent text of a text body and maps it onto the paragraphs and items it covers.</summary>
    /// <param name="body">The text body; the range counts body offsets.</param>
    /// <param name="range">The range.</param>
    /// <returns>The checked range.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The range ends beyond the text; the message gives the length.</exception>
    /// <exception cref="ArgumentException">A boundary of the range falls inside a surrogate pair, a field or a math item.</exception>
    public static TextRange Create(TextBody body, RefRange range)
    {
        ArgumentNullException.ThrowIfNull(body);
        return Create(body, null, range);
    }

    /// <summary>Maps the whole agent text of a paragraph onto the items it covers.</summary>
    /// <param name="paragraph">The paragraph; the range counts offsets in its agent text.</param>
    /// <returns>The range from 0 to the length of the paragraph's text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paragraph"/> is <see langword="null"/>.</exception>
    public static TextRange Create(Paragraph paragraph)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        return Create(null, paragraph, new RefRange(0, ParagraphLength(paragraph)));
    }

    /// <summary>Checks a range of the agent text of a paragraph and maps it onto the items it covers.</summary>
    /// <param name="paragraph">The paragraph; the range counts offsets in its agent text.</param>
    /// <param name="range">The range.</param>
    /// <returns>The checked range.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paragraph"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The range ends beyond the text; the message gives the length.</exception>
    /// <exception cref="ArgumentException">A boundary of the range falls inside a surrogate pair, a field or a math item.</exception>
    public static TextRange Create(Paragraph paragraph, RefRange range)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        return Create(null, paragraph, range);
    }

    /// <summary>
    /// Returns the canonical ref of the range: the ref of the paragraph with the paragraph offsets when the range lies in one paragraph,
    /// otherwise the ref of the text body with the body offsets (spec 11 section 12.2). Uses the core step resolvers.
    /// </summary>
    /// <returns>The ref, which <see cref="TryResolve(Presentation, ElementRef, out TextRange?, out RefError?)"/> turns back into an equal range.</returns>
    /// <exception cref="InvalidOperationException">The text is not addressable: it is detached or its owner has no registered step resolver.</exception>
    public ElementRef ToRef()
    {
        return ToRef(RefResolver.Default);
    }

    /// <summary>Returns the canonical ref of the range using the step resolvers of <paramref name="resolver"/>.</summary>
    /// <param name="resolver">The resolver.</param>
    /// <returns>The ref.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="resolver"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The text is not addressable: it is detached or its owner has no registered step resolver.</exception>
    public ElementRef ToRef(RefResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ModelNode node;
        RefRange written;
        if (Paragraph is { } paragraph)
        {
            node = paragraph;
            written = Range;
        }
        else if (StartParagraphIndex == EndParagraphIndex && Body!.Paragraphs.Count > 0)
        {
            node = Body.Paragraphs[StartParagraphIndex];
            written = new RefRange(StartParagraphOffset, EndParagraphOffset);
        }
        else
        {
            node = Body!;
            written = Range;
        }

        if (!ElementRefFactory.TryCreate(resolver, node, out ElementRef? reference, out string? problem))
        {
            throw new InvalidOperationException(problem);
        }

        return reference.WithRange(written);
    }

    /// <summary>Returns the canonical text of the range as it ends a ref, for example <c>@10..25</c>.</summary>
    /// <returns>The text, independent of the current culture.</returns>
    public override string ToString()
    {
        return Range.ToString();
    }

    private static TextRange Create(TextBody? body, Paragraph? paragraph, RefRange range)
    {
        if (TryBuild(body, paragraph, range, out TextRange? result, out Fault fault))
        {
            return result;
        }

        string detail = fault.Detail();
        throw fault.Reason == RefErrorReason.IndexOutOfRange
            ? new ArgumentOutOfRangeException(nameof(range), detail)
            : new ArgumentException(detail, nameof(range));
    }

    // ---- Checking and mapping ----

    private static bool TryBuild(TextBody? body, Paragraph? single, RefRange range, [NotNullWhen(true)] out TextRange? result, out Fault fault)
    {
        result = null;
        fault = default;
        int total = body is not null ? BodyLength(body) : ParagraphLength(single!);
        if (range.Start > total)
        {
            fault = Fault.Beyond("start", range.Start, total);
            return false;
        }

        if (range.End > total)
        {
            fault = Fault.Beyond("end", range.End, total);
            return false;
        }

        Position start;
        Position end;
        if (body is not null)
        {
            start = Locate(body, range.Start);
            end = range.End == range.Start ? start : Locate(body, range.End);
        }
        else
        {
            int index = IndexInBody(single!);
            start = new Position(index, single, range.Start, 0);
            end = new Position(index, single, range.End, 0);
        }

        if (!CheckBoundary(start, "start", range.Start, total, out fault) || !CheckBoundary(end, "end", range.End, total, out fault))
        {
            return false;
        }

        result = new TextRange(body, single, range, total, start, end, MapSegments(body, start, end, range));
        return true;
    }

    private static TextRangeSegment[] MapSegments(TextBody? body, Position start, Position end, RefRange range)
    {
        if (range.Length == 0 || start.Paragraph is null)
        {
            return [];
        }

        var segments = new List<TextRangeSegment>();
        for (int k = start.Index; k <= end.Index; k++)
        {
            Paragraph paragraph = body is null ? start.Paragraph : body.Paragraphs[k];
            int length = ParagraphLength(paragraph);
            int from = k == start.Index ? start.Offset : 0;
            int to = k == end.Index ? end.Offset : length;
            IReadOnlyList<InlineItem> items = paragraph.Items;
            int itemStart = 0;
            for (int i = 0; i < items.Count && itemStart < to; i++)
            {
                InlineItem item = items[i];
                int itemLength = item.AgentLength;
                int low = Math.Max(from, itemStart);
                int high = Math.Min(to, itemStart + itemLength);
                if (itemLength > 0 && low < high)
                {
                    segments.Add(new TextRangeSegment(paragraph, k, i, item, low - itemStart, high - itemStart, low));
                }

                itemStart += itemLength;
            }

            if (k < end.Index)
            {
                segments.Add(new TextRangeSegment(paragraph, k, -1, null, 0, 1, length));
            }
        }

        return [.. segments];
    }

    // Checks that an offset of a paragraph does not fall strictly inside a surrogate pair, a field or a math item.
    private static bool CheckBoundary(Position position, string which, int offset, int total, out Fault fault)
    {
        fault = default;
        if (position.Paragraph is null)
        {
            return true;
        }

        int itemStart = 0;
        foreach (InlineItem item in position.Paragraph.Items)
        {
            int length = item.AgentLength;
            if (position.Offset <= itemStart)
            {
                break;
            }

            if (position.Offset < itemStart + length)
            {
                if (item is Run run)
                {
                    int inside = position.Offset - itemStart;
                    string text = run.Text;
                    if (inside < text.Length && char.IsHighSurrogate(text[inside - 1]) && char.IsLowSurrogate(text[inside]))
                    {
                        fault = Fault.Split(which, offset, total, "a surrogate pair", offset - 1, offset + 1);
                        return false;
                    }
                }
                else
                {
                    int lower = position.Base + itemStart;
                    fault = Fault.Split(which, offset, total, item is TextField ? "a field" : item is MathItem ? "a math item" : "an inline item", lower, lower + length);
                    return false;
                }
            }

            itemStart += length;
        }

        return true;
    }

    private static Position Locate(TextBody body, int offset)
    {
        IReadOnlyList<Paragraph> paragraphs = body.Paragraphs;
        int baseOffset = 0;
        for (int k = 0; k < paragraphs.Count; k++)
        {
            int length = ParagraphLength(paragraphs[k]);
            if (offset <= baseOffset + length)
            {
                return new Position(k, paragraphs[k], offset - baseOffset, baseOffset);
            }

            baseOffset += length + 1;
        }

        return new Position(0, null, 0, 0);
    }

    private static int IndexInBody(Paragraph paragraph)
    {
        if (paragraph.Body is { } body)
        {
            IReadOnlyList<Paragraph> paragraphs = body.Paragraphs;
            for (int k = 0; k < paragraphs.Count; k++)
            {
                if (ReferenceEquals(paragraphs[k], paragraph))
                {
                    return k;
                }
            }
        }

        return 0;
    }

    private static int ParagraphLength(Paragraph paragraph)
    {
        int length = 0;
        IReadOnlyList<InlineItem> items = paragraph.Items;
        for (int i = 0; i < items.Count; i++)
        {
            length += items[i].AgentLength;
        }

        return length;
    }

    private static int BodyLength(TextBody body)
    {
        IReadOnlyList<Paragraph> paragraphs = body.Paragraphs;
        int length = 0;
        for (int k = 0; k < paragraphs.Count; k++)
        {
            length += ParagraphLength(paragraphs[k]);
        }

        return paragraphs.Count > 1 ? length + paragraphs.Count - 1 : length;
    }

    private static string Describe(object node)
    {
        return node is Presentation ? "the deck" : "a node of type " + node.GetType().Name;
    }

    // A boundary: the paragraph that holds it, its offset in that paragraph and the body offset where the paragraph starts.
    private readonly record struct Position(int Index, Paragraph? Paragraph, int Offset, int Base);

    // Why a range does not fit: what was found, in numbers only.
    private readonly struct Fault
    {
        private readonly string? _which;
        private readonly int _offset;
        private readonly string? _unit;
        private readonly int _lower;
        private readonly int _upper;

        private Fault(RefErrorReason reason, string which, int offset, int textLength, string? unit, int lower, int upper)
        {
            Reason = reason;
            _which = which;
            _offset = offset;
            TextLength = textLength;
            _unit = unit;
            _lower = lower;
            _upper = upper;
        }

        public RefErrorReason Reason { get; }

        public int TextLength { get; }

        public static Fault Beyond(string which, int offset, int textLength)
        {
            return new Fault(RefErrorReason.IndexOutOfRange, which, offset, textLength, null, 0, 0);
        }

        public static Fault Split(string which, int offset, int textLength, string unit, int lower, int upper)
        {
            return new Fault(RefErrorReason.InvalidRange, which, offset, textLength, unit, lower, upper);
        }

        public string Detail()
        {
            string start = _offset.ToString(CultureInfo.InvariantCulture);
            string length = TextLength.ToString(CultureInfo.InvariantCulture);
            if (_unit is null)
            {
                return "The range " + _which + " " + start + " is beyond the end of the text, which is " + length
                    + " UTF-16 code units long; offsets are 0 to " + length + ".";
            }

            return "The range " + _which + " " + start + " falls inside " + _unit + "; the nearest valid offsets are "
                + _lower.ToString(CultureInfo.InvariantCulture) + " and " + _upper.ToString(CultureInfo.InvariantCulture)
                + ". The text is " + length + " UTF-16 code units long.";
        }
    }
}

/// <summary>
/// One part of a <see cref="TextRange"/>: the slice of an inline item that the range covers, or the paragraph break between two
/// paragraphs that the range spans (spec 11 section 6.5).
/// </summary>
/// <remarks>
/// Offsets are UTF-16 code units of the agent text. For a slice of an item, <see cref="ItemStart"/> and <see cref="ItemEnd"/> count in
/// the agent text of the item (a run's text, a field's cached text, 1 for a line break, math or preserved item) and
/// <see cref="ParagraphStart"/> is where the slice starts in the agent text of its paragraph. A paragraph break has no item, covers
/// one code unit (the <c>\n</c>) and starts at the end of its paragraph.
/// </remarks>
public readonly struct TextRangeSegment : IEquatable<TextRangeSegment>
{
    internal TextRangeSegment(Paragraph paragraph, int paragraphIndex, int itemIndex, InlineItem? item, int itemStart, int itemEnd, int paragraphStart)
    {
        Paragraph = paragraph;
        ParagraphIndex = paragraphIndex;
        ItemIndex = itemIndex;
        Item = item;
        ItemStart = itemStart;
        ItemEnd = itemEnd;
        ParagraphStart = paragraphStart;
    }

    /// <summary>Gets the paragraph of the part; for a paragraph break the paragraph that the break ends.</summary>
    public Paragraph Paragraph { get; }

    /// <summary>Gets the zero-based index of <see cref="Paragraph"/> in its text body (0 when the range counts offsets of a body-less paragraph).</summary>
    public int ParagraphIndex { get; }

    /// <summary>Gets the zero-based index of <see cref="Item"/> in <see cref="RichText.Paragraph.Items"/>, or -1 for a paragraph break.</summary>
    public int ItemIndex { get; }

    /// <summary>Gets the inline item, or <see langword="null"/> for a paragraph break.</summary>
    public InlineItem? Item { get; }

    /// <summary>Gets the first covered offset in the agent text of the item, inclusive; 0 for a paragraph break.</summary>
    public int ItemStart { get; }

    /// <summary>Gets the offset after the last covered code unit in the agent text of the item, exclusive; 1 for a paragraph break.</summary>
    public int ItemEnd { get; }

    /// <summary>Gets the offset in the agent text of <see cref="Paragraph"/> where the part starts.</summary>
    public int ParagraphStart { get; }

    /// <summary>Gets the number of UTF-16 code units of the part.</summary>
    public int Length => ItemEnd - ItemStart;

    /// <summary>Gets a value indicating whether the part is the <c>\n</c> between two paragraphs.</summary>
    public bool IsParagraphBreak => Item is null;

    /// <summary>Gets a value indicating whether the part covers the whole text of its item.</summary>
    public bool IsWholeItem => Item is not null && ItemStart == 0 && ItemEnd == Item.AgentLength;

    /// <summary>Tells whether two parts are equal.</summary>
    /// <param name="left">The left part.</param>
    /// <param name="right">The right part.</param>
    /// <returns><see langword="true"/> when they have the same paragraph and item (by reference) and the same offsets.</returns>
    public static bool operator ==(TextRangeSegment left, TextRangeSegment right)
    {
        return left.Equals(right);
    }

    /// <summary>Tells whether two parts differ.</summary>
    /// <param name="left">The left part.</param>
    /// <param name="right">The right part.</param>
    /// <returns><see langword="true"/> when they differ in paragraph, item or offsets.</returns>
    public static bool operator !=(TextRangeSegment left, TextRangeSegment right)
    {
        return !left.Equals(right);
    }

    /// <summary>Tells whether this part equals another: the same paragraph and item (by reference) and the same offsets.</summary>
    /// <param name="other">The other part.</param>
    /// <returns><see langword="true"/> when they are equal.</returns>
    public bool Equals(TextRangeSegment other)
    {
        return ReferenceEquals(Paragraph, other.Paragraph) && ReferenceEquals(Item, other.Item) && ItemIndex == other.ItemIndex
            && ItemStart == other.ItemStart && ItemEnd == other.ItemEnd && ParagraphStart == other.ParagraphStart;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is TextRangeSegment other && Equals(other);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(
            Paragraph is null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Paragraph),
            ItemIndex,
            ItemStart,
            ItemEnd,
            ParagraphStart);
    }

    /// <summary>Returns a short description, for example <c>run 2 [3..9)</c> or <c>paragraph break</c>.</summary>
    /// <returns>The text, independent of the current culture; it never contains document text.</returns>
    public override string ToString()
    {
        return Item is null
            ? "paragraph break"
            : Item.GetType().Name + " " + ItemIndex.ToString(CultureInfo.InvariantCulture) + " ["
                + ItemStart.ToString(CultureInfo.InvariantCulture) + ".." + ItemEnd.ToString(CultureInfo.InvariantCulture) + ")";
    }
}
