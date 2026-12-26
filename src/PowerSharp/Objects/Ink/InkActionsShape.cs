// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Shapes;

namespace PowerSharp.Objects;

/// <summary>
/// Ink actions: a content part whose target is an InkML part that holds no traces (spec 15 section 3.6, FR-MED-180,
/// IR-MED-002). Its InkML is preserved and the shape is rendered from its fallback; the non-visual properties, locks and frame
/// of a content part stay editable.
/// </summary>
/// <remarks>The reader chooses between this class and <see cref="InkShape"/> by whether the InkML part holds traces.</remarks>
public sealed class InkActionsShape : ContentPart
{
    /// <summary>Initializes a detached ink-actions shape that keeps <paramref name="content"/>.</summary>
    /// <param name="target">The InkML part referenced by the element's <c>r:id</c>.</param>
    /// <param name="content">The content of the ink-actions part exactly as read, written back unchanged (AP2).</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal InkActionsShape(PartReference target, PreservedPayload content)
        : base(target)
    {
        ArgumentNullException.ThrowIfNull(content);
        Content = content;
    }

    /// <summary>Gets <see cref="ShapeKind.InkActions"/>.</summary>
    /// <remarks>Maps to <c>p:contentPart</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public override ShapeKind Kind => ShapeKind.InkActions;

    /// <summary>Gets the content of the ink-actions part exactly as read, so that the shape is written back unchanged.</summary>
    /// <remarks>The content is W3C InkML.</remarks>
    public PreservedPayload Content { get; }
}
