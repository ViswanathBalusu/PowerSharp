// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;

namespace PowerSharp.Equations;

/// <summary>
/// The content of a <see cref="MathItem"/>: a <see cref="MathParagraph"/> (display math, <c>m:oMathPara</c>) or a
/// <see cref="MathZone"/> (inline math, <c>m:oMath</c>); spec 19 section 3.3, FR-MTH-001.
/// </summary>
/// <remarks>
/// The hierarchy is closed to these two sealed kinds. Content has a single owner, the item that holds it (FR-MTH-009); change it
/// with <see cref="MathItem.SetContent(MathContent)"/> or edit it in place. Every mutation increases
/// <see cref="PowerSharp.Presentation.Version"/> once per call and marks the text body layout-dirty (FR-MTH-010).
/// </remarks>
[ModelHierarchy]
public abstract class MathContent : ModelNode
{
    /// <summary>Initializes a detached content. Only <see cref="MathParagraph"/> and <see cref="MathZone"/> derive from this class.</summary>
    private protected MathContent()
    {
    }

    /// <summary>Gets the item that holds this content, or <see langword="null"/> while the content is detached.</summary>
    internal MathItem? Item => Parent as MathItem;

    /// <summary>Gets or sets an upper bound of the number of nodes, for <see cref="MathNodeCount"/>.</summary>
    internal int NodeBound { get; set; }

    /// <summary>
    /// Creates a detached deep copy: the declared values, the zones or nodes with all their content, and the preserved content
    /// (FR-MTH-009). The copy has no owner and shares no node with this content.
    /// </summary>
    /// <returns>The copy.</returns>
    public abstract MathContent Clone();

    /// <summary>Marks the text body that holds the content layout-dirty before a change is recorded (FR-MTH-010).</summary>
    internal override void BeforeChangeRecorded()
    {
        TextBody.MarkLayoutDirty(this);
    }
}
