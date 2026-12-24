// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Animation;
using PowerSharp.Equations;
using PowerSharp.SmartArt;

namespace PowerSharp.RichText;

/// <summary>
/// The text of a shape or a table cell: body properties, a list style and an ordered list of one or more paragraphs
/// (<c>p:txBody</c> and <c>a:txBody</c>, <c>CT_TextBody</c> of ECMA-376-1; spec 11 section 3.3, FR-TXT-001).
/// </summary>
/// <remarks>
/// <para>
/// A text body always has at least one paragraph (spec 11 section 3.2 invariant 1): removing the last paragraph leaves an
/// empty paragraph with the removed paragraph's formatting. Paragraphs follow single ownership (FR-TXT-010).
/// </para>
/// <para>
/// Every public mutation of the body, of its paragraphs and of the nodes inside them increments
/// <see cref="PowerSharp.Presentation.Version"/> exactly once per call and sets <see cref="IsLayoutDirty"/> (FR-TXT-014). The body
/// does not lay itself out: measurement and autofit live in <c>PowerSharp.Rendering</c> (IR-TXT-003).
/// </para>
/// <para>
/// <see cref="Properties"/> (<c>a:bodyPr</c>) is owned by the body from its creation and is never replaced and never
/// <see langword="null"/>. A change inside it, inside a paragraph or inside the property sets of a paragraph marks the body
/// layout-dirty before the version increments.
/// </para>
/// <para>
/// A shape kind that can hold text (chapter 09) or a table cell (chapter 13) hosts a body through the internal owner contract
/// <c>ITextBodyOwner</c> (FR-TXT-009); <see cref="Owner"/> names it.
/// </para>
/// </remarks>
public sealed partial class TextBody : ModelNode
{
    private readonly ParagraphList _paragraphs;
    private bool _isLayoutDirty;

    // The mark that the ranges made since the last change hold, or null when there are none (IR-TXT-005). Any change drops it, undoing one included, so a stale range never matches
    // again. A counter would do the same, but it would stay changed after an undo, which must restore the exact state.
    private object? _rangeMark;

    /// <summary>
    /// Initializes a detached body with one empty paragraph that is not layout-dirty. Bodies are created by the shapes and
    /// table cells that own them (T11.01.08) and by the format readers.
    /// </summary>
    internal TextBody()
        : this(isRead: false)
    {
    }

    /// <summary>Initializes a detached body that is not layout-dirty.</summary>
    /// <param name="isRead">Whether a reader gives the body its paragraphs with <see cref="SetReadParagraphs"/>, so that it gets no empty one, which would go at once.</param>
    internal TextBody(bool isRead)
    {
        Properties = Adopt(new TextBodyProperties());
        ListStyle = Adopt(new ListStyle());
        _paragraphs = new ParagraphList(this);
        if (!isRead)
        {
            // The body is detached, so building it records nothing.
            _paragraphs.AttachLast(new Paragraph());
        }
    }

    /// <summary>Gives a body that a reader made the paragraphs that it read, or an empty one when there are none, because a body always has one (FR-TXT-001).</summary>
    /// <param name="paragraphs">The paragraphs, which are detached.</param>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">There are more than <c>Text.MaxParagraphsPerBody</c>.</exception>
    internal void SetReadParagraphs(List<Paragraph> paragraphs)
    {
        foreach (Paragraph paragraph in paragraphs)
        {
            TextLimits.RequireParagraphRoom(this);
            _paragraphs.AttachLastForRead(paragraph);
        }

        if (paragraphs.Count == 0)
        {
            _paragraphs.AttachLastForRead(new Paragraph());
        }
    }

    /// <summary>
    /// Gets the declared body properties (<c>a:bodyPr</c>): insets, anchor, wrapping, columns and autofit (FR-TXT-020 to
    /// FR-TXT-030). The set exists from the creation of the body and declares nothing until a value is set.
    /// </summary>
    public TextBodyProperties Properties { get; }

    /// <summary>
    /// Gets the list style of the body (<c>a:lstStyle</c>): the default level and the nine levels that the paragraphs of this
    /// body inherit from before the layout and master (FR-TXT-110). It exists from the creation of the body, is never replaced
    /// and declares nothing until a level is created.
    /// </summary>
    public ListStyle ListStyle { get; }

    /// <summary>Gets the paragraphs in document order. There is always at least one.</summary>
    public IReadOnlyList<Paragraph> Paragraphs => _paragraphs;

    /// <summary>
    /// Gets the node that holds the body: a shape, a table cell or another text container (FR-TXT-009), or
    /// <see langword="null"/> while the body is detached.
    /// </summary>
    public new ModelNode? Owner => Parent;

    /// <summary>
    /// Gets a value indicating whether the text or its formatting changed since the body was loaded or last fitted, so that
    /// autofit has to be computed again (FR-TXT-014, FR-TXT-245).
    /// </summary>
    public bool IsLayoutDirty => _isLayoutDirty;

    /// <summary>
    /// Gets the mark for a new range. Ranges made without a change of the body, its paragraphs or the nodes inside them in between share it (IR-TXT-005). Safe to call from several threads.
    /// </summary>
    internal object GetRangeMark()
    {
        if (Volatile.Read(ref _rangeMark) is { } existing)
        {
            return existing;
        }

        object created = new();
        return Interlocked.CompareExchange(ref _rangeMark, created, null) ?? created;
    }

    /// <summary>Tells whether nothing changed, and no change was undone, since a range got <paramref name="mark"/>.</summary>
    /// <param name="mark">The mark of the range.</param>
    internal bool IsCurrentRangeMark(object? mark)
    {
        return mark is not null && ReferenceEquals(mark, Volatile.Read(ref _rangeMark));
    }

    /// <summary>
    /// Appends an empty paragraph formatted like the last paragraph, as <see cref="InsertParagraph(int, string?, FormatSource)"/>
    /// at the end with <see cref="FormatSource.Neighbor"/> does.
    /// </summary>
    /// <returns>The new paragraph.</returns>
    public Paragraph AddParagraph()
    {
        return InsertParagraph(_paragraphs.Count, null, FormatSource.Neighbor);
    }

    /// <summary>
    /// Appends a paragraph formatted like the last paragraph with <paramref name="text"/> as its content, as
    /// <see cref="InsertParagraph(int, string?, FormatSource)"/> at the end with <see cref="FormatSource.Neighbor"/> does.
    /// </summary>
    /// <param name="text">
    /// The text of the paragraph, or <see langword="null"/> or empty for an empty paragraph. U+000B and U+2028 become line
    /// breaks.
    /// </param>
    /// <returns>The new paragraph.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="text"/> holds U+000A, U+000D or U+2029, a character that XML 1.0 does not allow or an unpaired surrogate;
    /// the message names the code point and its index, and nothing changes.
    /// </exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">
    /// The body has <c>Text.MaxParagraphsPerBody</c> paragraphs, or a run of <paramref name="text"/> is longer than <c>Text.MaxRunLength</c>, or it has more than <c>Text.MaxItemsPerParagraph</c> items;
    /// PS1111 is reported and nothing changes.
    /// </exception>
    /// <remarks>
    /// Spec 11 section 3.3 writes <c>AddParagraph(string? text = null)</c>; the optional parameter is split into this overload
    /// and <see cref="AddParagraph()"/> because an overload with an optional parameter must have the most parameters of its
    /// overloads (RS0027), and <see cref="AddParagraph(Paragraph)"/> has as many. Calls read the same.
    /// </remarks>
    public Paragraph AddParagraph(string? text)
    {
        return InsertParagraph(_paragraphs.Count, text, FormatSource.Neighbor);
    }

    /// <summary>Appends a detached paragraph, for example one built with the <see cref="Paragraph"/> constructor or cloned.</summary>
    /// <param name="paragraph">The paragraph. It keeps its own formatting.</param>
    /// <returns><paramref name="paragraph"/>, now owned by this body.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paragraph"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="paragraph"/> already has an owner; the message names it.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException"> The body has <c>Text.MaxParagraphsPerBody</c> paragraphs; PS1111 is reported and nothing changes.</exception>
    public Paragraph AddParagraph(Paragraph paragraph)
    {
        return InsertParagraph(_paragraphs.Count, paragraph);
    }

    /// <summary>
    /// Inserts a paragraph at <paramref name="index"/> whose paragraph properties and end-of-paragraph run properties are copied
    /// from the neighbour that <paramref name="formatFrom"/> selects (FR-TXT-240), with <paramref name="text"/> as its content.
    /// </summary>
    /// <param name="index">The position of the new paragraph, from 0 to the number of paragraphs inclusive.</param>
    /// <param name="text">
    /// The text of the paragraph, or <see langword="null"/> or empty for an empty paragraph. It becomes one run, split into runs
    /// and <see cref="LineBreak"/> items at U+000B and U+2028 (spec 11 section 6.6.1); every run and break declares a copy of the
    /// new paragraph's end-of-paragraph run properties, so the text looks like text typed into the empty paragraph.
    /// </param>
    /// <param name="formatFrom">
    /// <see cref="FormatSource.Neighbor"/> to copy the formatting of the previous paragraph, or of the next one at index 0;
    /// <see cref="FormatSource.None"/> to declare nothing.
    /// </param>
    /// <returns>The new paragraph.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="index"/> is negative or greater than the number of paragraphs, or <paramref name="formatFrom"/> is not
    /// a member of <see cref="FormatSource"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="text"/> holds U+000A, U+000D or U+2029 (one call inserts one paragraph), a character that XML 1.0 does not
    /// allow or an unpaired surrogate; the message names the code point and its index, and nothing changes.
    /// </exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">
    /// The body has <c>Text.MaxParagraphsPerBody</c> paragraphs, or a run of <paramref name="text"/> is longer than <c>Text.MaxRunLength</c>, or it has more than <c>Text.MaxItemsPerParagraph</c> items;
    /// PS1111 is reported and nothing changes.
    /// </exception>
    public Paragraph InsertParagraph(int index, string? text = null, FormatSource formatFrom = FormatSource.Neighbor)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, _paragraphs.Count);
        ModelProperty.ThrowIfUndefined(formatFrom, nameof(formatFrom));
        if (text is not null)
        {
            TextValidation.ThrowIfInvalidParagraphText(text, nameof(text));
        }

        // The limits come before the paragraph is built, so that a refused call changes nothing (FR-TXT-340).
        TextLimits.RequireParagraphRoom(this);
        if (text is not null)
        {
            TextLimits.RequireParagraphText(this, text);
        }

        Paragraph paragraph = formatFrom == FormatSource.Neighbor
            ? _paragraphs[index > 0 ? index - 1 : 0].CreateEmptyWithSameFormatting()
            : new Paragraph();
        if (!string.IsNullOrEmpty(text))
        {
            // The paragraph is detached, so filling it records nothing; inserting it is the one recorded change.
            paragraph.AppendParagraphText(text, paragraph.EndProperties);
        }

        AttachRange(index, [paragraph]);
        return paragraph;
    }

    /// <summary>Inserts a detached paragraph at <paramref name="index"/>.</summary>
    /// <param name="index">The position, from 0 to the number of paragraphs inclusive.</param>
    /// <param name="paragraph">The paragraph. It keeps its own formatting.</param>
    /// <returns><paramref name="paragraph"/>, now owned by this body.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paragraph"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than the number of paragraphs.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="paragraph"/> already has an owner; the message names it.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException"> The body has <c>Text.MaxParagraphsPerBody</c> paragraphs; PS1111 is reported and nothing changes.</exception>
    public Paragraph InsertParagraph(int index, Paragraph paragraph)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, _paragraphs.Count);
        paragraph.ThrowIfCannotAttachTo(this);
        TextLimits.RequireParagraphRoom(this);
        TextImport.Adopt(paragraph, Presentation);
        AttachRange(index, [paragraph]);
        return paragraph;
    }

    /// <summary>
    /// Removes the paragraph at <paramref name="index"/>; it is detached and keeps its items. When it is the only paragraph,
    /// it is replaced by an empty paragraph with copies of its paragraph properties and end-of-paragraph run properties, so
    /// the body keeps one paragraph (FR-TXT-001).
    /// </summary>
    /// <param name="index">The position of the paragraph.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than the number of paragraphs.</exception>
    public void RemoveParagraphAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _paragraphs.Count);
        if (_paragraphs.Count == 1)
        {
            Paragraph replacement = _paragraphs[0].CreateEmptyWithSameFormatting();
            MarkEdited();
            _paragraphs.ReplaceAt(0, replacement);
            return;
        }

        DetachRange(index, 1);
    }

    /// <summary>
    /// Moves the paragraph at <paramref name="fromIndex"/> so that it ends at <paramref name="toIndex"/>; the paragraphs
    /// between shift by one. Moving a paragraph to its own position changes nothing.
    /// </summary>
    /// <param name="fromIndex">The current position.</param>
    /// <param name="toIndex">The position after the move.</param>
    /// <exception cref="ArgumentOutOfRangeException">An index is negative or not less than the number of paragraphs.</exception>
    public void MoveParagraph(int fromIndex, int toIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(fromIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(fromIndex, _paragraphs.Count);
        ArgumentOutOfRangeException.ThrowIfNegative(toIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(toIndex, _paragraphs.Count);
        if (fromIndex == toIndex)
        {
            return;
        }

        if (TextTargets.Find(this) is not { } targets)
        {
            MarkEdited();
            _ = _paragraphs.MoveItem(fromIndex, toIndex);
            return;
        }

        int from = AgentText.GetParagraphStart(this, fromIndex);
        int length = AgentText.GetLength(_paragraphs[fromIndex]) + 1;
        using var batch = ChangeBatch.Begin(this);
        MarkEdited();
        _ = _paragraphs.MoveItem(fromIndex, toIndex);
        targets.Move(fromIndex, toIndex, from, AgentText.GetParagraphStart(this, toIndex), length);
    }

    /// <summary>
    /// Records a mutation of a text node: marks the text body that contains <paramref name="node"/> layout-dirty, then
    /// increments the presentation version once through <see cref="ModelNode.OnChanged"/> (FR-TXT-014). Paragraphs, inline
    /// items call this, instead of <see cref="ModelNode.OnChanged"/>, from every mutation that changed something. The property
    /// sets (<see cref="TextBodyProperties"/>, <see cref="ParagraphProperties"/>, <see cref="RunProperties"/>) record through
    /// <see cref="ModelNode.OnChanged"/>, whose <c>BeforeChangeRecorded</c> hook marks the body.
    /// </summary>
    /// <param name="node">The node that changed.</param>
    /// <param name="kind">The kind of the change.</param>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    internal static void RecordChange(ModelNode node, ChangeKind kind = ChangeKind.Property)
    {
        ArgumentNullException.ThrowIfNull(node);
        MarkLayoutDirty(node);
        node.OnChanged(kind);
    }

    /// <summary>
    /// Marks the text body that is <paramref name="node"/> or contains it layout-dirty. A node outside any text body changes
    /// nothing; a detached paragraph is marked when a body takes it, because inserting it is a change of that body.
    /// </summary>
    /// <param name="node">The node that changed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    internal static void MarkLayoutDirty(ModelNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        for (ModelNode? current = node; current is not null; current = current.Parent)
        {
            if (current is TextBody body)
            {
                body.MarkEdited();
                (body.Parent as Charts.ChartElement)?.MarkChanged();
                return;
            }

            // The text format of a chart holds property sets without a body.
            if (current is Charts.ChartElement element)
            {
                element.MarkChanged();
                return;
            }

            // A change inside an equation: the element that it was read from no longer says what the model holds.
            if (current is MathItem math && !ReferenceEquals(current, node))
            {
                math.MarkContentEdited();
            }
        }
    }

    /// <summary>
    /// Clears <see cref="IsLayoutDirty"/>: for the format readers once the body is built, and for the text fit service once it
    /// has written new autofit values (spec 12 FR-LYT-265). Not a mutation of the model, so it records nothing.
    /// </summary>
    internal void MarkLayoutClean()
    {
        _isLayoutDirty = false;
    }

    private void MarkEdited()
    {
        _isLayoutDirty = true;
        _rangeMark = null;
        (Parent as SmartArtPoint)?.OnTextChanged();
    }

    // The paragraphs are the only collection of the body. When the readers of S11.02 keep unknown children of txBody, the
    // anchors count a:p only unless they decide that a:bodyPr and a:lstStyle take part, in which case this body overrides
    // PreservedChildBase to place the paragraphs after them.
    private sealed class ParagraphList : ModelCollection<Paragraph>
    {
        private readonly TextBody _body;

        internal ParagraphList(TextBody owner)
            : base(owner)
        {
            _body = owner;
        }

        // A mutator marks the body itself; undoing its change reaches the list directly.
        private protected override void OnAttached(Paragraph item)
        {
            MarkUndone();
        }

        private protected override void OnRemoving(int index, Paragraph item)
        {
            MarkUndone();
        }

        private protected override void OnMoved(int fromIndex, int toIndex, Paragraph item)
        {
            MarkUndone();
        }

        private void MarkUndone()
        {
            if (IsUndoing)
            {
                _body.MarkEdited();
            }
        }
    }
}
