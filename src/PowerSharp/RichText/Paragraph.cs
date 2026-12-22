// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.RichText;

/// <summary>
/// A paragraph of a <see cref="TextBody"/>: paragraph properties, an ordered list of inline items and end-of-paragraph
/// run properties (<c>a:p</c>, <c>CT_TextParagraph</c> of ECMA-376-1; spec 11 section 3.3, FR-TXT-002).
/// </summary>
/// <remarks>
/// <para>
/// A paragraph is a model node with a single owner (FR-TXT-010): create it with the constructor and give it to
/// <see cref="TextBody.AddParagraph(Paragraph)"/> or <see cref="TextBody.InsertParagraph(int, Paragraph)"/>, or let the
/// body create one with <see cref="TextBody.AddParagraph()"/>. Inserting a paragraph that already has an owner throws
/// <see cref="InvalidOperationException"/>. Every change to a paragraph that lies in a text body, and to the property sets
/// inside it, marks that body layout-dirty (<see cref="TextBody.IsLayoutDirty"/>, FR-TXT-014).
/// </para>
/// <para>
/// <see cref="Properties"/> and <see cref="EndProperties"/> are owned by the paragraph from its creation and are never
/// <see langword="null"/>; they declare nothing until a value is set. <see cref="Properties"/> is never replaced;
/// <see cref="EndProperties"/> is replaced only when the paragraph is merged with the next one (<see cref="MergeWithNext"/>, or
/// deleting text across paragraphs), whose end-of-paragraph run properties it then takes.
/// </para>
/// <para>
/// <see cref="Items"/> holds the content in document order: runs, line breaks, fields, math and preserved inline content
/// (FR-TXT-002). Items follow single ownership too; every call that adds, inserts or removes one records one change.
/// </para>
/// </remarks>
public sealed partial class Paragraph : ModelNode
{
    private readonly InlineItemList _items;
    private RunProperties? _endProperties;

    /// <summary>Initializes a detached, empty paragraph that declares no properties.</summary>
    public Paragraph()
    {
        Properties = Adopt(new ParagraphProperties());
        _endProperties = Adopt(new RunProperties());
        _items = new InlineItemList(this);
    }

    /// <summary>
    /// Gets the declared properties of the paragraph (<c>a:pPr</c>): alignment, margins, spacing, bullet and tab stops
    /// (FR-TXT-040 to FR-TXT-049). The set exists from the creation of the paragraph and declares nothing until a value is set.
    /// </summary>
    public ParagraphProperties Properties { get; private set; }

    /// <summary>
    /// Gets the declared run properties of the end of the paragraph (<c>a:endParaRPr</c>): the formatting that the paragraph
    /// mark and a run typed into an empty paragraph take (FR-TXT-002). The set exists from the creation of the paragraph and
    /// declares nothing until a value is set.
    /// </summary>
    public RunProperties EndProperties => _endProperties!;

    /// <summary>
    /// Gets or sets the outline level of the paragraph, from 0 to 8: the level declared by <see cref="Properties"/>, or 0 when
    /// none is declared (FR-TXT-041). Setting it declares the level, also when it is 0.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside 0 to 8; nothing changes.</exception>
    public int Level
    {
        get => Properties.Level ?? 0;
        set => Properties.Level = value;
    }

    /// <summary>Gets the inline items of the paragraph in document order (FR-TXT-002, SR-TXT-131).</summary>
    public IReadOnlyList<InlineItem> Items => _items;

    /// <summary>Gets the runs among <see cref="Items"/>, in document order; the other items are skipped.</summary>
    public IEnumerable<Run> Runs
    {
        get
        {
            foreach (InlineItem item in _items)
            {
                if (item is Run run)
                {
                    yield return run;
                }
            }
        }
    }

    /// <summary>Gets the text body that holds this paragraph, or <see langword="null"/> while the paragraph is detached.</summary>
    internal TextBody? Body => Parent as TextBody;

    /// <summary>Appends a run.</summary>
    /// <param name="text">The text; it may be empty.</param>
    /// <param name="properties">The run properties to copy, or <see langword="null"/> to declare none; the run owns a copy.</param>
    /// <returns>The new run.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="text"/> holds a line or paragraph separator, a character that XML 1.0 does not allow or an unpaired
    /// surrogate (FR-TXT-003, FR-TXT-004); the message names the code point and its index, and nothing changes.
    /// </exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException"> The paragraph has <c>Text.MaxItemsPerParagraph</c> items, or <paramref name="text"/> is longer than <c>Text.MaxRunLength</c>; PS1111 is reported and nothing changes.</exception>
    public Run AppendRun(string text, RunProperties? properties = null)
    {
        var run = new Run(text, properties);
        Attach(_items.Count, run);
        return run;
    }

    /// <summary>Appends a line break (<c>a:br</c>).</summary>
    /// <param name="properties">The run properties to copy, or <see langword="null"/> to declare none; the break owns a copy.</param>
    /// <returns>The new line break.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException"> The paragraph has <c>Text.MaxItemsPerParagraph</c> items; PS1111 is reported and nothing changes.</exception>
    public LineBreak AppendLineBreak(RunProperties? properties = null)
    {
        var lineBreak = new LineBreak(properties);
        Attach(_items.Count, lineBreak);
        return lineBreak;
    }

    /// <summary>
    /// Appends a field with an empty cached text. When the paragraph belongs to a presentation the field gets the next GUID of
    /// its deterministic generator at once (FR-TXT-011).
    /// </summary>
    /// <param name="type">The field type, for example <see cref="FieldType.SlideNumber"/>.</param>
    /// <param name="properties">The run properties to copy, or <see langword="null"/> to declare none; the field owns a copy.</param>
    /// <returns>The new field.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException"> The paragraph has <c>Text.MaxItemsPerParagraph</c> items; PS1111 is reported and nothing changes.</exception>
    public TextField AppendField(FieldType type, RunProperties? properties = null)
    {
        var field = new TextField(type, properties);
        Attach(_items.Count, field);
        return field;
    }

    /// <summary>
    /// Inserts a detached item at <paramref name="index"/>. A field without a GUID that comes into a presentation this way gets
    /// the next GUID of its deterministic generator (FR-TXT-011).
    /// </summary>
    /// <param name="index">The position, from 0 to the number of items inclusive.</param>
    /// <param name="item">The item.</param>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than the number of items.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="item"/> already has an owner; the message names it.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException"> The paragraph has <c>Text.MaxItemsPerParagraph</c> items; PS1111 is reported and nothing changes.</exception>
    public void InsertItem(int index, InlineItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, _items.Count);
        item.ThrowIfCannotAttachTo(this);
        Attach(index, item);
    }

    /// <summary>Removes the item at <paramref name="index"/>; it is detached and keeps its properties and text.</summary>
    /// <param name="index">The position of the item.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than the number of items.</exception>
    public void RemoveItemAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _items.Count);
        TextBody.MarkLayoutDirty(this);
        _items.DetachAt(index);
    }

    /// <summary>
    /// Appends the content of a paragraph-level text (spec 11 section 6.6.1): the text between U+000B and U+2028 becomes runs and
    /// each of those characters a <see cref="LineBreak"/>, all with copies of <paramref name="properties"/>; empty segments add no
    /// run. Meant for a paragraph that is not yet handed out, so that the caller's single insertion is the only recorded change.
    /// </summary>
    /// <param name="text">
    /// The text, already checked with <see cref="TextValidation.ThrowIfInvalidParagraphText"/>.
    /// </param>
    /// <param name="properties">The run properties every new item copies.</param>
    internal void AppendParagraphText(string text, RunProperties properties)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(properties);
        int start = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            bool end = i == text.Length;
            if (!end && !TextValidation.IsLineBreak(text[i]))
            {
                continue;
            }

            if (i > start)
            {
                Attach(_items.Count, new Run(text[start..i], properties));
            }

            if (!end)
            {
                Attach(_items.Count, new LineBreak(properties));
            }

            start = i + 1;
        }
    }

    /// <summary>
    /// Creates a detached, empty paragraph that carries copies of this paragraph's paragraph properties and
    /// end-of-paragraph run properties: the paragraph that replaces the last one when it is removed (FR-TXT-001), and the
    /// paragraph <see cref="TextBody.InsertParagraph(int, string?, FormatSource)"/> creates from a neighbour (FR-TXT-240).
    /// </summary>
    /// <returns>The new paragraph. It has no inline items and no preserved content.</returns>
    internal Paragraph CreateEmptyWithSameFormatting()
    {
        var paragraph = new Paragraph();
        CopyFormatting(this, paragraph);
        return paragraph;
    }

    /// <summary>
    /// Copies the paragraph properties and the end-of-paragraph run properties of <paramref name="source"/> onto
    /// <paramref name="target"/> as independent clones of the declared values and the preserved content, never shared nodes
    /// (spec 11 section 3.2 invariant 7). The property sets of <paramref name="target"/> are replaced, which is why it must be
    /// detached and not yet handed out; inline items and preserved content of the paragraph itself are not copied.
    /// </summary>
    /// <param name="source">The paragraph whose formatting is copied.</param>
    /// <param name="target">A detached paragraph that receives the copies.</param>
    /// <param name="map">
    /// What the copies translate when they go to another part or presentation (hyperlink targets and relationship IDs of preserved
    /// payloads), or <see langword="null"/> to copy as it is.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="target"/> has an owner.</exception>
    internal static void CopyFormatting(Paragraph source, Paragraph target, TextCloneMap? map = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        if (target.IsAttached)
        {
            throw new InvalidOperationException("Cannot copy formatting onto a paragraph that already has an owner. Copy onto a detached paragraph.");
        }

        ParagraphProperties properties = TextCloning.CloneParagraphProperties(source.Properties, map);
        RunProperties endProperties = source.EndProperties.Clone(map);
        target.Properties.Detach();
        target.EndProperties.Detach();
        target.Properties = target.Adopt(properties);
        target._endProperties = target.Adopt(endProperties);
    }

    // Marks the body before the collection records the insertion, so that observers of the change see the body layout-dirty,
    // then gives a field that comes into a presentation its GUID.
    private void Attach(int index, InlineItem item)
    {
        TextLimits.RequireItemRoom(this);
        TextBody.MarkLayoutDirty(this);
        _items.AttachAt(index, item);
        if (item is TextField field)
        {
            field.EnsureId();
        }
    }

    // The inline items are the known children that the anchors of the paragraph's preserved content count. When the readers of
    // S11.02 keep unknown children of a:p around a:pPr or a:endParaRPr, they decide whether those take part, in which case this
    // paragraph overrides PreservedChildBase to place the items after a:pPr.
    private sealed class InlineItemList : ModelCollection<InlineItem>
    {
        private readonly Paragraph _paragraph;

        internal InlineItemList(Paragraph owner)
            : base(owner)
        {
            _paragraph = owner;
        }

        // A mutator marks the body itself; undoing its change reaches the list directly.
        private protected override void OnAttached(InlineItem item)
        {
            MarkUndone();
        }

        private protected override void OnRemoving(int index, InlineItem item)
        {
            MarkUndone();
        }

        private protected override void OnMoved(int fromIndex, int toIndex, InlineItem item)
        {
            MarkUndone();
        }

        private void MarkUndone()
        {
            if (IsUndoing)
            {
                TextBody.MarkLayoutDirty(_paragraph);
            }
        }
    }
}
