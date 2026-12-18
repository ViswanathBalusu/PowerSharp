// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface;

/// <summary>What a text ref addresses (<see cref="TextRefTarget.Kind"/>).</summary>
/// <remarks>The values are stable: new kinds are only ever appended.</remarks>
public enum TextRefKind
{
    /// <summary>A text body: a <c>text</c> ref, with or without a range of body offsets. The default value.</summary>
    Body = 0,

    /// <summary>A paragraph: a <c>para:i</c> ref, with or without a range of paragraph offsets.</summary>
    Paragraph = 1,

    /// <summary>An inline item: a <c>run:j</c> or <c>math:k</c> ref (a run, line break, field, math or preserved item).</summary>
    Item = 2,
}

/// <summary>
/// The text a <c>text</c>, <c>para:</c>, <c>run:</c> or <c>math:</c> ref addresses, with the text range it stands for
/// (spec 11 section 12.2, FR-TXT-410), as <see cref="TextRefResolver"/> returns it.
/// </summary>
/// <remarks>
/// A target is a snapshot, like <see cref="TextRange"/>: it describes the text as it was when the ref was resolved and does not follow
/// later edits. It is immutable and safe to share.
/// </remarks>
public sealed class TextRefTarget
{
    internal TextRefTarget(TextRefKind kind, TextBody? body, Paragraph? paragraph, int paragraphIndex, InlineItem? item, int itemIndex, TextRange range)
    {
        Kind = kind;
        Body = body;
        Paragraph = paragraph;
        ParagraphIndex = paragraphIndex;
        Item = item;
        ItemIndex = itemIndex;
        Range = range;
    }

    /// <summary>Gets what the ref addresses.</summary>
    public TextRefKind Kind { get; }

    /// <summary>
    /// Gets the text body that holds the addressed text: the body of a <c>text</c> ref, and the body of the paragraph or item for the
    /// other kinds; <see langword="null"/> only for a paragraph that is not in a body.
    /// </summary>
    public TextBody? Body { get; }

    /// <summary>Gets the paragraph of a <see cref="TextRefKind.Paragraph"/> or <see cref="TextRefKind.Item"/> target, otherwise <see langword="null"/>.</summary>
    public Paragraph? Paragraph { get; }

    /// <summary>
    /// Gets the zero-based index of <see cref="Paragraph"/> in <see cref="Body"/>, or -1 for a <see cref="TextRefKind.Body"/> target. A
    /// paragraph that is not in a body has index 0.
    /// </summary>
    public int ParagraphIndex { get; }

    /// <summary>Gets the inline item of a <see cref="TextRefKind.Item"/> target, otherwise <see langword="null"/>.</summary>
    public InlineItem? Item { get; }

    /// <summary>Gets the zero-based index of <see cref="Item"/> in <see cref="RichText.Paragraph.Items"/>, or -1 when the target is not an item.</summary>
    public int ItemIndex { get; }

    /// <summary>
    /// Gets the checked text range of the target. For a body or paragraph ref it is the range the ref writes, or the whole text when the
    /// ref has none; for an item ref it is the range of the item in the agent text of its paragraph (empty for an item without text,
    /// such as an empty run), so <see cref="TextRange.ToRef()"/> gives the paragraph-level form of the item.
    /// </summary>
    public TextRange Range { get; }

    /// <summary>Returns a short description, for example <c>Paragraph 1</c> or <c>Item 2 of paragraph 0</c>.</summary>
    /// <returns>The text, independent of the current culture; it never contains document text.</returns>
    public override string ToString()
    {
        return Kind switch
        {
            TextRefKind.Body => "Body " + Range.ToString(),
            TextRefKind.Paragraph => "Paragraph " + ParagraphIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + Range.ToString(),
            _ => "Item " + ItemIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) + " of paragraph "
                + ParagraphIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + Range.ToString(),
        };
    }
}

/// <summary>
/// Resolves the text refs of spec 11 section 12.2 to typed targets: <c>…/text</c> to a text body, <c>…/para:i</c> to a paragraph,
/// <c>…/run:j</c> and <c>…/math:k</c> to an inline item, and a range <c>@a..b</c> on <c>text</c> or <c>para:</c> to a checked
/// <see cref="TextRange"/> (FR-TXT-410, FR-TXT-411, FR-AIX-103).
/// </summary>
/// <remarks>
/// <para>
/// The steps resolve through the step resolvers of a <see cref="RefResolver"/>, so a <c>text</c> step also reaches the body of whatever
/// owner an area registers (a table cell, a SmartArt node, notes text); this class adds the typed result, the offsets of an item and the
/// check of the range. Offsets come from <see cref="AgentText"/>, the one definition of agent text (spec 11 section 6.5).
/// </para>
/// <para>
/// The ref of a text range is <see cref="TextRange.ToRef()"/> and the ref of a body, paragraph or item is
/// <see cref="ElementRef.Of(object)"/>; both give the canonical form, so a ref that resolves here round-trips through them.
/// Failures are <see cref="RefError"/> values and never document text: a ref that resolves to something that is not text, or an item
/// ref with a range, is <see cref="RefErrorReason.StepNotApplicable"/>; a range that does not fit is
/// <see cref="RefErrorReason.IndexOutOfRange"/> or <see cref="RefErrorReason.InvalidRange"/> with <see cref="RefError.ValidLength"/>;
/// a missing index is <see cref="RefErrorReason.IndexOutOfRange"/> at its step.
/// </para>
/// </remarks>
public static class TextRefResolver
{
    /// <summary>Resolves a text ref with the core step resolvers.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="reference">A ref to a <c>text</c>, <c>para:</c>, <c>run:</c> or <c>math:</c> step, with or without a range.</param>
    /// <param name="target">The target, or <see langword="null"/> when the ref does not resolve to text.</param>
    /// <param name="error">The error, or <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> when the ref addresses text and its range, if any, fits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="reference"/> is <see langword="null"/>.</exception>
    public static bool TryResolve(Presentation presentation, ElementRef reference, [NotNullWhen(true)] out TextRefTarget? target, [NotNullWhen(false)] out RefError? error)
    {
        return TryResolve(RefResolver.Default, presentation, reference, out target, out error);
    }

    /// <summary>Resolves a text ref with the step resolvers of <paramref name="resolver"/>.</summary>
    /// <param name="resolver">The resolver, which may register area steps whose text bodies the ref reaches.</param>
    /// <param name="presentation">The presentation.</param>
    /// <param name="reference">A ref to a <c>text</c>, <c>para:</c>, <c>run:</c> or <c>math:</c> step, with or without a range.</param>
    /// <param name="target">The target, or <see langword="null"/> when the ref does not resolve to text.</param>
    /// <param name="error">The error, or <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> when the ref addresses text and its range, if any, fits.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static bool TryResolve(
        RefResolver resolver,
        Presentation presentation,
        ElementRef reference,
        [NotNullWhen(true)] out TextRefTarget? target,
        [NotNullWhen(false)] out RefError? error)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(reference);
        target = null;
        if (!resolver.TryResolve(presentation, reference, out object? node, out error))
        {
            return false;
        }

        if (node is InlineItem item)
        {
            return TryResolveItem(reference, item, out target, out error);
        }

        if (!TextRange.TryResolveNode(reference, node, out TextRange? range, out error))
        {
            return false;
        }

        target = range.Paragraph is { } paragraph
            ? new TextRefTarget(TextRefKind.Paragraph, paragraph.Body, paragraph, range.StartParagraphIndex, null, -1, range)
            : new TextRefTarget(TextRefKind.Body, range.Body, null, -1, null, -1, range);
        error = null;
        return true;
    }

    /// <summary>Resolves a ref that must address one text body, <c>…/text</c>, with the core step resolvers.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="reference">The ref; a range is allowed and is checked.</param>
    /// <param name="body">The body, or <see langword="null"/> when the ref does not resolve to a text body.</param>
    /// <param name="error">The error, or <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> when the ref addresses a text body.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="reference"/> is <see langword="null"/>.</exception>
    public static bool TryResolveBody(Presentation presentation, ElementRef reference, [NotNullWhen(true)] out TextBody? body, [NotNullWhen(false)] out RefError? error)
    {
        body = null;
        if (!TryResolve(presentation, reference, out TextRefTarget? target, out error))
        {
            return false;
        }

        if (target.Kind != TextRefKind.Body)
        {
            error = WrongKind(reference, "a text body", target.Kind);
            return false;
        }

        body = target.Body!;
        return true;
    }

    /// <summary>Resolves a ref that must address one paragraph, <c>…/para:i</c>, with the core step resolvers.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="reference">The ref; a range is allowed and is checked.</param>
    /// <param name="paragraph">The paragraph, or <see langword="null"/> when the ref does not resolve to a paragraph.</param>
    /// <param name="error">The error, or <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> when the ref addresses a paragraph.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="reference"/> is <see langword="null"/>.</exception>
    public static bool TryResolveParagraph(Presentation presentation, ElementRef reference, [NotNullWhen(true)] out Paragraph? paragraph, [NotNullWhen(false)] out RefError? error)
    {
        paragraph = null;
        if (!TryResolve(presentation, reference, out TextRefTarget? target, out error))
        {
            return false;
        }

        if (target.Kind != TextRefKind.Paragraph)
        {
            error = WrongKind(reference, "a paragraph", target.Kind);
            return false;
        }

        paragraph = target.Paragraph!;
        return true;
    }

    /// <summary>Resolves a ref that must address one inline item, <c>…/run:j</c> or <c>…/math:k</c>, with the core step resolvers.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="reference">The ref, without a range.</param>
    /// <param name="item">The item, or <see langword="null"/> when the ref does not resolve to an inline item.</param>
    /// <param name="error">The error, or <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> when the ref addresses an inline item.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="reference"/> is <see langword="null"/>.</exception>
    public static bool TryResolveItem(Presentation presentation, ElementRef reference, [NotNullWhen(true)] out InlineItem? item, [NotNullWhen(false)] out RefError? error)
    {
        item = null;
        if (!TryResolve(presentation, reference, out TextRefTarget? target, out error))
        {
            return false;
        }

        if (target.Kind != TextRefKind.Item)
        {
            error = WrongKind(reference, "an inline item", target.Kind);
            return false;
        }

        item = target.Item!;
        return true;
    }

    private static bool TryResolveItem(ElementRef reference, InlineItem item, [NotNullWhen(true)] out TextRefTarget? target, [NotNullWhen(false)] out RefError? error)
    {
        target = null;
        if (reference.Range is not null)
        {
            error = RefError.ForText(
                reference,
                RefErrorReason.StepNotApplicable,
                "A text range belongs to a 'text' or 'para' ref, and this ref addresses an inline item; address the range through its paragraph.",
                null);
            return false;
        }

        if (item.Parent is not Paragraph paragraph)
        {
            error = RefError.ForText(reference, RefErrorReason.NotFound, "The inline item is not in a paragraph.", null);
            return false;
        }

        IReadOnlyList<InlineItem> items = paragraph.Items;
        int index = 0;
        while (index < items.Count && !ReferenceEquals(items[index], item))
        {
            index++;
        }

        if (index == items.Count)
        {
            error = RefError.ForText(reference, RefErrorReason.NotFound, "The inline item is not in the items of its paragraph.", null);
            return false;
        }

        int start = AgentText.GetItemStart(paragraph, index);
        var range = TextRange.Create(paragraph, new RefRange(start, start + item.AgentLength));
        target = new TextRefTarget(TextRefKind.Item, paragraph.Body, paragraph, TextRange.IndexInBody(paragraph), item, index, range);
        error = null;
        return true;
    }

    private static RefError WrongKind(ElementRef reference, string wanted, TextRefKind found)
    {
        string what = found switch
        {
            TextRefKind.Body => "a text body",
            TextRefKind.Paragraph => "a paragraph",
            _ => "an inline item",
        };
        ElementRef ancestor = reference.WithRange(null);
        string message = "The ref '" + reference.ToString() + "' must address " + wanted + ", and it addresses " + what
            + ". The nearest existing ancestor is '" + ancestor.ToString() + "'.";
        return new RefError(reference, reference.StepSpan.Length - 1, RefErrorReason.StepNotApplicable, ancestor, message);
    }
}
