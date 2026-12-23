// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using PowerSharp.AgentInterface;
using PowerSharp.Animation;

namespace PowerSharp.RichText;

/// <summary>
/// A stretch of the agent text of a text body (spec 11 section 3.4), from <see cref="TextBody.GetRange(int, int)"/> or
/// <see cref="Paragraph.GetRange(int, int)"/>, and the edits on it.
/// </summary>
/// <remarks>
/// <para>
/// A range is bound to the text it was made from (IR-TXT-005): after any change of the body, one made through this range included, every
/// member that reads or edits the text throws <see cref="InvalidOperationException"/>. Get a new range to go on.
/// </para>
/// <para>
/// Each edit is one change of the presentation and one step of the undo history. It keeps the unknown content of the runs it does not
/// touch, marks the body layout-dirty and leaves the declared autofit values alone (FR-TXT-244, FR-TXT-245).
/// </para>
/// <para>
/// <c>PowerSharp.AgentInterface.TextRange</c> is another type: the resolved form of the range of an <see cref="ElementRef"/>.
/// </para>
/// </remarks>
public readonly partial struct TextRange : IEquatable<TextRange>
{
    private readonly TextBody? _body;
    private readonly object? _mark;

    private TextRange(TextBody body, int start, int length)
    {
        _body = body;
        _mark = body.GetRangeMark();
        Start = start;
        Length = length;
    }

    /// <summary>Gets the text body.</summary>
    /// <exception cref="InvalidOperationException">The range is the default value, which belongs to no body.</exception>
    public TextBody Body => _body ?? throw new InvalidOperationException("The default TextRange belongs to no text body. Get a range with TextBody.GetRange or Paragraph.GetRange.");

    /// <summary>Gets the offset of the start in the agent text of the body, in UTF-16 code units.</summary>
    public int Start { get; }

    /// <summary>Gets the length in UTF-16 code units; the <c>\n</c> that joins two paragraphs counts as one.</summary>
    public int Length { get; }

    /// <summary>Gets the agent text of the range (spec 11 section 6.5).</summary>
    /// <exception cref="InvalidOperationException">The body changed after the range was made, or the range is the default value.</exception>
    public string Text => AgentText.GetText(Current()).Substring(Start, Length);

    private int End => Start + Length;

    /// <summary>Tells whether two ranges are equal.</summary>
    /// <param name="left">The first range.</param>
    /// <param name="right">The second range.</param>
    /// <returns><see langword="true"/> when they are equal; see <see cref="Equals(TextRange)"/>.</returns>
    public static bool operator ==(TextRange left, TextRange right)
    {
        return left.Equals(right);
    }

    /// <summary>Tells whether two ranges differ.</summary>
    /// <param name="left">The first range.</param>
    /// <param name="right">The second range.</param>
    /// <returns><see langword="true"/> when they are not equal.</returns>
    public static bool operator !=(TextRange left, TextRange right)
    {
        return !left.Equals(right);
    }

    /// <summary>
    /// Gets the ref of the range: a paragraph ref such as <c>slide:257/shape:4/para:1@3..8</c> when it lies in one paragraph, else a ref of
    /// the whole text.
    /// </summary>
    /// <returns>The ref.</returns>
    /// <exception cref="InvalidOperationException">
    /// The body changed after the range was made, the range is the default value, or the body is not in a presentation.
    /// </exception>
    public ElementRef ToRef()
    {
        return AgentInterface.TextRange.Create(Current(), new RefRange(Start, End)).ToRef();
    }

    /// <summary>Tells whether the other range covers the same offsets of the same state of the same body.</summary>
    /// <param name="other">The other range.</param>
    /// <returns><see langword="true"/> when the ranges are equal.</returns>
    public bool Equals(TextRange other)
    {
        return ReferenceEquals(_body, other._body) && ReferenceEquals(_mark, other._mark) && Start == other.Start && Length == other.Length;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is TextRange other && Equals(other);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(_body is null ? 0 : RuntimeHelpers.GetHashCode(_body), _mark is null ? 0 : RuntimeHelpers.GetHashCode(_mark), Start, Length);
    }

    /// <summary>Returns the offsets as <c>start..end</c>, never text of the document.</summary>
    /// <returns>The text, independent of the current culture.</returns>
    public override string ToString()
    {
        return Start.ToString(CultureInfo.InvariantCulture) + ".." + End.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Makes a range after checking its two ends.</summary>
    /// <param name="body">The body.</param>
    /// <param name="paragraph">The paragraph whose offsets <paramref name="start"/> counts, or <see langword="null"/> for offsets of the body.</param>
    /// <param name="start">The start.</param>
    /// <param name="length">The length.</param>
    /// <returns>The range.</returns>
    internal static TextRange Create(TextBody body, Paragraph? paragraph, int start, int length)
    {
        int total = paragraph is null ? AgentText.GetLength(body) : AgentText.GetLength(paragraph);
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start, total);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, total - start);
        if (paragraph is not null)
        {
            CheckBoundary(paragraph, start, nameof(start));
            CheckBoundary(paragraph, start + length, nameof(length));
            return new TextRange(body, AgentText.GetParagraphStart(body, body.IndexOf(paragraph)) + start, length);
        }

        foreach ((int offset, string name) in new[] { (start, nameof(start)), (start + length, nameof(length)) })
        {
            _ = AgentText.TryGetParagraphOffset(body, offset, out int index, out int inParagraph);
            CheckBoundary(body.Paragraphs[index], inParagraph, name);
        }

        return new TextRange(body, start, length);
    }

    /// <summary>Checks that an offset is in the agent text of a paragraph and does not split a surrogate pair or an item other than a run (FR-TXT-237).</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="offset">The offset.</param>
    /// <param name="parameterName">The parameter that the exception names.</param>
    internal static void CheckBoundary(Paragraph paragraph, int offset, string parameterName)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset, parameterName);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, AgentText.GetLength(paragraph), parameterName);
        if (AgentText.IsBoundary(paragraph, offset))
        {
            return;
        }

        _ = AgentText.TryGetItemOffset(paragraph, offset, out int index, out int inside);
        InlineItem item = paragraph.Items[index];
        (string what, int before, int after) = item is Run ? ("a surrogate pair", 1, 1) : (item.DiagnosticName, inside, item.AgentLength - inside);
        throw new ArgumentException(
            "Offset " + offset.ToString(CultureInfo.InvariantCulture) + " of the paragraph falls inside " + what + ", which is never split. The nearest valid offsets are "
            + (offset - before).ToString(CultureInfo.InvariantCulture) + " and " + (offset + after).ToString(CultureInfo.InvariantCulture) + ".",
            parameterName);
    }

    // The body, when it is still as it was when the range was made.
    private TextBody Current()
    {
        TextBody body = Body;
        if (!body.IsCurrentRangeMark(_mark))
        {
            throw new InvalidOperationException("The text body changed after this range was made, so its offsets may be wrong. Get a new range with GetRange.");
        }

        return body;
    }

    // The paragraph that holds an offset of the range and the offset in it.
    private static (int Index, int Offset) Locate(TextBody body, int offset)
    {
        _ = AgentText.TryGetParagraphOffset(body, offset, out int index, out int inParagraph);
        return (index, inParagraph);
    }
}

/// <content>Ranges and the lists of the body for the editing APIs.</content>
public sealed partial class TextBody
{
    /// <summary>Gets a range of the agent text of the body (spec 11 section 6.5).</summary>
    /// <param name="start">The offset of the start, in UTF-16 code units.</param>
    /// <param name="length">The length; 0 gives a place to insert text at.</param>
    /// <returns>The range.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is not in the text.</exception>
    /// <exception cref="ArgumentException">An end of the range falls inside a field, a math item, a preserved item or a surrogate pair (FR-TXT-237).</exception>
    public TextRange GetRange(int start, int length)
    {
        return TextRange.Create(this, null, start, length);
    }

    /// <summary>Gets the index of a paragraph of this body.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <returns>The index, or -1.</returns>
    internal int IndexOf(Paragraph paragraph)
    {
        return _paragraphs.IndexOf(paragraph);
    }

    /// <summary>Attaches detached paragraphs as one step. The caller has checked the limits.</summary>
    /// <param name="index">The position of the first one.</param>
    /// <param name="paragraphs">The paragraphs.</param>
    /// <param name="textAt">The offset where their text comes in, when that is not the start of the paragraph at <paramref name="index"/>: a split puts the break into a paragraph.</param>
    internal void AttachRange(int index, IReadOnlyList<Paragraph> paragraphs, int? textAt = null)
    {
        if (paragraphs.Count == 0)
        {
            return;
        }

        if (TextTargets.Find(this) is not { } targets)
        {
            AttachCore(index, paragraphs);
            return;
        }

        int offset = textAt ?? (index < _paragraphs.Count ? AgentText.GetParagraphStart(this, index) : AgentText.GetLength(this));
        int length = 0;
        foreach (Paragraph paragraph in paragraphs)
        {
            length += AgentText.GetLength(paragraph) + 1;
        }

        using var batch = ChangeBatch.Begin(this);
        AttachCore(index, paragraphs);
        targets.Insert(index, paragraphs.Count, offset, length);
    }

    /// <summary>Replaces all paragraphs. The ranges of targets keep their places as far as the new text reaches.</summary>
    /// <param name="paragraphs">The new paragraphs, at least one.</param>
    internal void ReplaceParagraphs(IReadOnlyList<Paragraph> paragraphs)
    {
        var targets = TextTargets.Find(this);
        int count = _paragraphs.Count;
        int length = targets is null ? 0 : AgentText.GetLength(this);
        using var batch = ChangeBatch.Begin(this);
        DetachCore(0, count);
        AttachCore(0, paragraphs);
        if (targets is not null)
        {
            int newLength = AgentText.GetLength(this);
            targets.Remove(paragraphs.Count, Math.Max(0, count - paragraphs.Count), newLength, Math.Max(0, length - newLength));
            if (paragraphs.Count > count)
            {
                targets.Insert(count, paragraphs.Count - count, newLength + 1, 0);
            }
        }
    }

    /// <summary>Detaches a range of paragraphs. The caller leaves or adds at least one.</summary>
    /// <param name="index">The index of the first one.</param>
    /// <param name="count">Their number.</param>
    /// <param name="textAt">The offset of the break that goes, when the text of the paragraphs went to another one before.</param>
    internal void DetachRange(int index, int count, int? textAt = null)
    {
        if (count <= 0)
        {
            return;
        }

        if (TextTargets.Find(this) is not { } targets)
        {
            DetachCore(index, count);
            return;
        }

        int length = 0;
        for (int i = index; i < index + count; i++)
        {
            length += AgentText.GetLength(_paragraphs[i]) + 1;
        }

        // The last paragraphs go with the break before them.
        int offset = textAt ?? Math.Max(0, AgentText.GetParagraphStart(this, index) - (index + count == _paragraphs.Count ? 1 : 0));
        using var batch = ChangeBatch.Begin(this);
        DetachCore(index, count);
        targets.Remove(index, count, offset, length);
    }

    private void AttachCore(int index, IReadOnlyList<Paragraph> paragraphs)
    {
        MarkEdited();
        if (paragraphs.Count == 1)
        {
            _paragraphs.AttachAt(index, paragraphs[0]);
        }
        else
        {
            _paragraphs.AttachRangeAt(index, paragraphs);
        }
    }

    private void DetachCore(int index, int count)
    {
        MarkEdited();
        for (int i = index + count - 1; i >= index; i--)
        {
            _ = _paragraphs.DetachAt(i);
        }
    }
}

/// <content>Ranges of one paragraph.</content>
public sealed partial class Paragraph
{
    /// <summary>Gets a range of the agent text of the paragraph (spec 11 section 6.5); <see cref="TextRange.Start"/> counts from the start of the body.</summary>
    /// <param name="start">The offset of the start in the paragraph, in UTF-16 code units.</param>
    /// <param name="length">The length; 0 gives a place to insert text at.</param>
    /// <returns>The range.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The range is not in the text of the paragraph.</exception>
    /// <exception cref="ArgumentException">An end of the range falls inside a field, a math item, a preserved item or a surrogate pair (FR-TXT-237).</exception>
    /// <exception cref="InvalidOperationException">The paragraph is not in a text body.</exception>
    public TextRange GetRange(int start, int length)
    {
        return TextRange.Create(RequireBody("get a range of"), this, start, length);
    }
}
