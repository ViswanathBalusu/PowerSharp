// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Rendering.Equations;

/// <summary>
/// The structure of an equation on a tagged page (chapter 19, FR-MTH-211, RR-MTH-010, T19.17.02): a <c>Formula</c> element around its
/// commands, with the accessible text of FR-MTH-163 as alternate text and its MathML as associated content for the PDF writer (chapter
/// 27). An equation in a shape that a layout or master provides belongs to the artifact of that shape and has no element.
/// </summary>
internal static class MathStructureTags
{
    /// <summary>Opens the element of an equation when the page is tagged.</summary>
    /// <param name="element">The shape that holds the equation.</param>
    /// <param name="item">The equation.</param>
    /// <param name="bounds">The box around it on the page, in points.</param>
    /// <returns>Whether an element was opened; the caller then ends it with <c>EndTag</c>.</returns>
    public static bool Begin(ElementContext element, MathItem item, RectangleF bounds)
    {
        if (element.Page.Options.Structure != StructureMode.Tagged || StructureContext.IsInherited(element.Shape, element.Page))
        {
            return false;
        }

        element.Builder.BeginTag(element.Builder.AddTag(Create(item.Content, bounds.IsFinite ? bounds : null)));
        return true;
    }

    /// <summary>Makes the tag of an equation. Content without a LaTeX or MathML form gives a tag without that part.</summary>
    public static StructureTag Create(MathContent content, RectangleF? bounds = null)
    {
        string text = MathPlainText.GetAccessibleText(content);
        string mathml = MathConverter.ToMathML(content);
        return new StructureTag(
            StructureRole.Formula,
            boundingBox: bounds,
            alternateText: text.Length == 0 ? null : text,
            associatedContent: [AssociatedContent.CreateText(AssociatedContent.MathMlMediaType, mathml)]);
    }
}
