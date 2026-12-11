// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;

namespace PowerSharp.RichText;

/// <summary>
/// One element of the content of a <see cref="Paragraph"/>: a <see cref="Run"/> (<c>a:r</c>), a <see cref="LineBreak"/>
/// (<c>a:br</c>), a <see cref="TextField"/> (<c>a:fld</c>), a <see cref="PowerSharp.Equations.MathItem"/> (<c>a14:m</c>) or a
/// <see cref="PreservedInline"/> (inline content the model does not understand), spec 11 section 3.3, FR-TXT-002.
/// </summary>
/// <remarks>
/// <para>
/// The hierarchy is closed: these five sealed kinds are the only ones, so a <c>switch</c> over them is exhaustive. An item is a
/// model node with a single owner (FR-TXT-010); a paragraph takes detached items through
/// <see cref="Paragraph.InsertItem(int, InlineItem)"/> and creates them through <see cref="Paragraph.AppendRun(string, RunProperties?)"/>,
/// <see cref="Paragraph.AppendLineBreak(RunProperties?)"/> and <see cref="Paragraph.AppendField(FieldType, RunProperties?)"/>.
/// </para>
/// <para>
/// Every item has a length in agent text (<see cref="AgentLength"/>, spec 11 section 6.5), the string projection that DeckView
/// shows and that text ranges count in UTF-16 code units: a run contributes its text, a line break <c>\n</c>, a field its cached
/// text, and math and preserved content U+FFFC each.
/// </para>
/// </remarks>
[ModelHierarchy]
public abstract class InlineItem : ModelNode
{
    /// <summary>Initializes a detached item. Only the five kinds of the text model derive from this class.</summary>
    private protected InlineItem()
    {
    }

    /// <summary>Gets the number of UTF-16 code units the item contributes to the agent text of its paragraph (spec 11 section 6.5).</summary>
    public abstract int AgentLength { get; }

    /// <summary>Gets the paragraph that holds the item, or <see langword="null"/> while the item is detached.</summary>
    internal Paragraph? Paragraph => Parent as Paragraph;

    /// <summary>Marks the text body that holds the item layout-dirty before a change of the item is recorded (FR-TXT-014).</summary>
    internal override void BeforeChangeRecorded()
    {
        TextBody.MarkLayoutDirty(this);
    }

    /// <summary>Appends the agent text of the item (spec 11 section 6.5); exactly <see cref="AgentLength"/> code units.</summary>
    /// <param name="builder">The builder.</param>
    internal abstract void AppendAgentText(StringBuilder builder);

    /// <summary>
    /// Returns the run properties a new item owns: an independent copy of <paramref name="properties"/> (declared values and
    /// preserved content, never the node itself, spec 11 section 3.2 invariant 7), or a set that declares nothing.
    /// </summary>
    /// <param name="properties">The properties to copy, or <see langword="null"/>.</param>
    /// <returns>A detached property set.</returns>
    private protected static RunProperties CopyOrCreate(RunProperties? properties)
    {
        return properties is null ? new RunProperties() : properties.Clone();
    }
}
