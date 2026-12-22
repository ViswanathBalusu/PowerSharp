// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Equations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Omml;

/// <summary>
/// The read side of the shape-level <c>mc:AlternateContent</c> that PowerPoint writes around a shape or graphic frame with math (spec 19 section 5.1, SR-MTH-004, SR-MTH-005, T19.04.01).
/// </summary>
/// <remarks>
/// <para>
/// <b>Where the block is read.</b> The markup-compatibility layer selects the <c>mc:Choice Requires="a14"</c>, so the shape and its equations reach the model as those of any other shape, and the block
/// reader ties the block, with its <c>mc:Fallback</c> and the relationships in it, to the shape as <see cref="Shape.AlternateContent"/>. The change marker of the fallback is the state of the
/// equations: <see cref="MathItem.Xml"/> is the element as read until something inside the equation changes.
/// </para>
/// <para>
/// <b>Math without a block.</b> Other producers write <c>a14:m</c> in a bare shape. It is read, reported once per shape with PS1902, and gets the block on save, a documented normalization.
/// </para>
/// </remarks>
internal static class MathShapeWrapperReader
{
    /// <summary>Tells whether a shape, a table or a group holds an equation in a text body of its own.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when there is one; the text of SmartArt does not count, because it lives in another part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    internal static bool HasMath(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return GetMath(shape).Any();
    }

    /// <summary>Gets the equations in the text bodies of a shape, in document order.</summary>
    /// <param name="shape">The shape, table or group.</param>
    /// <returns>The equations.</returns>
    internal static IEnumerable<MathItem> GetMath(Shape shape)
    {
        return TextScopeWalker.Bodies([shape], includeSmartArt: false).SelectMany(static body => body.Paragraphs).SelectMany(static paragraph => paragraph.Items).OfType<MathItem>();
    }

    /// <summary>Gets the <c>a14:m</c> elements that the equations of a shape were read from, those that are kept because they could not be read included.</summary>
    /// <param name="shape">The shape, table or group.</param>
    /// <returns>The elements in document order; <see langword="null"/> for an equation that is new or was edited.</returns>
    internal static IEnumerable<PreservedPayload?> GetElements(Shape shape)
    {
        foreach (InlineItem item in TextScopeWalker.Bodies([shape], includeSmartArt: false).SelectMany(static body => body.Paragraphs).SelectMany(static paragraph => paragraph.Items))
        {
            if (item is MathItem math)
            {
                yield return math.Xml;
            }
            else if (item is PreservedInline kept && IsMathElement(kept.Payload))
            {
                yield return kept.Payload;
            }
        }
    }

    /// <summary>Tells whether a payload is an <c>a14:m</c> element.</summary>
    /// <param name="payload">The payload.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    internal static bool IsMathElement(PreservedPayload payload)
    {
        return string.Equals(payload.LocalName, MathItem.ElementName, StringComparison.Ordinal) && string.Equals(payload.NamespaceUri, MathItem.ElementNamespace, StringComparison.Ordinal);
    }

    /// <summary>Tells whether a shape is inside a block that needs the namespace of <c>a14:m</c>: its own, or the one of a group around it.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when the math of the shape is behind a requirement that readers without math do not meet.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    internal static bool IsWrapped(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        for (Shape? current = shape; current is not null; current = current.Parent as Shape)
        {
            if (current.AlternateContent is { } block && RequiresMath(block))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Tells whether the selected choice of a block requires the namespace of <c>a14:m</c>.</summary>
    /// <param name="block">The block.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="block"/> is <see langword="null"/>.</exception>
    internal static bool RequiresMath(AlternateContentInfo block)
    {
        ArgumentNullException.ThrowIfNull(block);
        foreach (PreservedNamespace required in block.RequiredNamespaces)
        {
            if (string.Equals(required.NamespaceUri, MathItem.ElementNamespace, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reports PS1902 for every shape of a page that was read with math and without the block.</summary>
    /// <param name="tree">The shapes, after the blocks of the part were tied to them.</param>
    /// <param name="scope">The operation, which receives the diagnostics.</param>
    /// <param name="partName">The part, or <see langword="null"/>.</param>
    /// <returns>The number of shapes reported.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tree"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    internal static int ReportUnwrapped(ShapeTree tree, OperationScope scope, string? partName)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(scope);
        int count = 0;
        foreach (Shape shape in tree.Descendants())
        {
            if (shape is GroupShape || !HasMath(shape) || IsWrapped(shape))
            {
                continue;
            }

            count++;
            scope.Diagnostics.Report(
                DiagnosticDescriptors.A14MReadWithoutShapeLevel,
                new DiagnosticLocation(PartName: partName),
                default,
                shape.Id.ToString(CultureInfo.InvariantCulture));
        }

        return count;
    }
}
