// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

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
/// replaced and never <see langword="null"/>; they declare nothing until a value is set.
/// </para>
/// <para>
/// The remaining members arrive with the types they hold: the inline items (<c>Items</c>, <c>Runs</c>, <c>AppendRun</c>,
/// <c>AppendLineBreak</c>, <c>AppendField</c>, <c>InsertItem</c>, <c>RemoveItemAt</c>) with T11.01.03, <c>Text</c> with
/// T11.10.01, <c>SplitAt</c> and <c>MergeWithNext</c> with T11.10.05.
/// </para>
/// </remarks>
public sealed partial class Paragraph : ModelNode
{
    /// <summary>Initializes a detached, empty paragraph that declares no properties.</summary>
    public Paragraph()
    {
        Properties = Adopt(new ParagraphProperties());
        EndProperties = Adopt(new RunProperties());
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
    public RunProperties EndProperties { get; private set; }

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

    /// <summary>Gets the text body that holds this paragraph, or <see langword="null"/> while the paragraph is detached.</summary>
    internal TextBody? Body => Parent as TextBody;

    /// <summary>
    /// Creates a detached, empty paragraph that carries copies of this paragraph's paragraph properties and
    /// end-of-paragraph run properties: the paragraph that replaces the last one when it is removed (FR-TXT-001), and the
    /// paragraph <see cref="TextBody.InsertParagraph(int, FormatSource)"/> creates from a neighbour (FR-TXT-240).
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
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="target"/> has an owner.</exception>
    internal static void CopyFormatting(Paragraph source, Paragraph target)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        if (target.IsAttached)
        {
            throw new InvalidOperationException("Cannot copy formatting onto a paragraph that already has an owner. Copy onto a detached paragraph.");
        }

        ParagraphProperties properties = source.Properties.Clone();
        RunProperties endProperties = source.EndProperties.Clone();
        target.Properties.Detach();
        target.EndProperties.Detach();
        target.Properties = target.Adopt(properties);
        target.EndProperties = target.Adopt(endProperties);
    }
}
