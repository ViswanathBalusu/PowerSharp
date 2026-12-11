// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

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
/// The rest of the body arrives with the types it holds: <c>Owner</c> and the creation through a shape or table cell with
/// T11.01.08, <c>ListStyle</c> (<c>a:lstStyle</c>) with T11.01.07,
/// the <c>text</c> argument of <see cref="AddParagraph()"/> and <see cref="InsertParagraph(int, FormatSource)"/> with the
/// runs of T11.01.03, and <c>SetText</c> with T11.10.01.
/// </para>
/// </remarks>
public sealed partial class TextBody : ModelNode
{
    private readonly ParagraphList _paragraphs;
    private bool _isLayoutDirty;

    /// <summary>
    /// Initializes a detached body with one empty paragraph that is not layout-dirty. Bodies are created by the shapes and
    /// table cells that own them (T11.01.08) and by the format readers.
    /// </summary>
    internal TextBody()
    {
        Properties = Adopt(new TextBodyProperties());
        ListStyle = Adopt(new ListStyle());
        _paragraphs = new ParagraphList(this);

        // The body is detached, so building it records nothing.
        _paragraphs.AttachLast(new Paragraph());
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
    /// Gets a value indicating whether the text or its formatting changed since the body was loaded or last fitted, so that
    /// autofit has to be computed again (FR-TXT-014, FR-TXT-245).
    /// </summary>
    public bool IsLayoutDirty => _isLayoutDirty;

    /// <summary>
    /// Appends an empty paragraph formatted like the last paragraph, as <see cref="InsertParagraph(int, FormatSource)"/> at the
    /// end with <see cref="FormatSource.Neighbor"/> does.
    /// </summary>
    /// <returns>The new paragraph.</returns>
    public Paragraph AddParagraph()
    {
        return InsertParagraph(_paragraphs.Count, FormatSource.Neighbor);
    }

    /// <summary>Appends a detached paragraph, for example one built with the <see cref="Paragraph"/> constructor or cloned.</summary>
    /// <param name="paragraph">The paragraph. It keeps its own formatting.</param>
    /// <returns><paramref name="paragraph"/>, now owned by this body.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paragraph"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="paragraph"/> already has an owner; the message names it.</exception>
    public Paragraph AddParagraph(Paragraph paragraph)
    {
        return InsertParagraph(_paragraphs.Count, paragraph);
    }

    /// <summary>
    /// Inserts an empty paragraph at <paramref name="index"/> formatted like its neighbour, as
    /// <see cref="InsertParagraph(int, FormatSource)"/> with <see cref="FormatSource.Neighbor"/> does.
    /// </summary>
    /// <param name="index">The position of the new paragraph, from 0 to the number of paragraphs inclusive.</param>
    /// <returns>The new paragraph.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than the number of paragraphs.</exception>
    public Paragraph InsertParagraph(int index)
    {
        return InsertParagraph(index, FormatSource.Neighbor);
    }

    /// <summary>
    /// Inserts an empty paragraph at <paramref name="index"/> whose paragraph properties and end-of-paragraph run properties
    /// are copied from the neighbour that <paramref name="formatFrom"/> selects (FR-TXT-240).
    /// </summary>
    /// <param name="index">The position of the new paragraph, from 0 to the number of paragraphs inclusive.</param>
    /// <param name="formatFrom">
    /// <see cref="FormatSource.Neighbor"/> to copy the formatting of the previous paragraph, or of the next one at index 0;
    /// <see cref="FormatSource.None"/> to declare nothing.
    /// </param>
    /// <returns>The new paragraph.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="index"/> is negative or greater than the number of paragraphs, or <paramref name="formatFrom"/> is not
    /// a member of <see cref="FormatSource"/>.
    /// </exception>
    /// <remarks>
    /// The spec signature <c>InsertParagraph(int index, string? text = null, FormatSource formatFrom = FormatSource.Neighbor)</c>
    /// replaces this overload and <see cref="InsertParagraph(int)"/> once runs exist (T11.01.03).
    /// </remarks>
    public Paragraph InsertParagraph(int index, FormatSource formatFrom)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, _paragraphs.Count);
        ModelProperty.ThrowIfUndefined(formatFrom, nameof(formatFrom));
        Paragraph paragraph = formatFrom == FormatSource.Neighbor
            ? _paragraphs[index > 0 ? index - 1 : 0].CreateEmptyWithSameFormatting()
            : new Paragraph();
        _isLayoutDirty = true;
        _paragraphs.AttachAt(index, paragraph);
        return paragraph;
    }

    /// <summary>Inserts a detached paragraph at <paramref name="index"/>.</summary>
    /// <param name="index">The position, from 0 to the number of paragraphs inclusive.</param>
    /// <param name="paragraph">The paragraph. It keeps its own formatting.</param>
    /// <returns><paramref name="paragraph"/>, now owned by this body.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paragraph"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than the number of paragraphs.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="paragraph"/> already has an owner; the message names it.</exception>
    public Paragraph InsertParagraph(int index, Paragraph paragraph)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, _paragraphs.Count);
        paragraph.ThrowIfCannotAttachTo(this);
        _isLayoutDirty = true;
        _paragraphs.AttachAt(index, paragraph);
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
            _isLayoutDirty = true;
            _paragraphs.ReplaceAt(0, replacement);
            return;
        }

        _isLayoutDirty = true;
        _paragraphs.DetachAt(index);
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

        _isLayoutDirty = true;
        _paragraphs.MoveItem(fromIndex, toIndex);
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
                body._isLayoutDirty = true;
                return;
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

    // The paragraphs are the only collection of the body. When the readers of S11.02 keep unknown children of txBody, the
    // anchors count a:p only unless they decide that a:bodyPr and a:lstStyle take part, in which case this body overrides
    // PreservedChildBase to place the paragraphs after them.
    private sealed class ParagraphList : ModelCollection<Paragraph>
    {
        internal ParagraphList(TextBody owner)
            : base(owner)
        {
        }
    }
}
