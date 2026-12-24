// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Equations;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.RichText;

namespace PowerSharp.Rendering.Equations;

/// <summary>
/// The structure of an equation on a tagged page (chapter 19, FR-MTH-211, RR-MTH-010, T19.17.02): a <c>Formula</c> element around its
/// commands, with the accessible text of FR-MTH-163 as alternate text and the MathML of its renderer as associated content for the PDF writer (chapter
/// 27, FR-SCN-411). A picture that stands for a text with equations has the alternate text only. An equation in a shape that a layout or master provides belongs to the artifact of that shape and has no element.
/// </summary>
internal static class MathStructureTags
{
    /// <summary>Opens the element of an equation when the page is tagged.</summary>
    /// <param name="element">The shape that holds the equation.</param>
    /// <param name="item">The equation.</param>
    /// <param name="renderer">What draws the equation.</param>
    /// <param name="bounds">The box around it on the page, in points.</param>
    /// <returns>Whether an element was opened; the caller then ends it with <c>EndTag</c>.</returns>
    public static bool Begin(ElementContext element, MathItem item, IInlineMathRenderer renderer, RectangleF bounds)
    {
        if (!IsTagged(element))
        {
            return false;
        }

        string? mathml = null;
        try
        {
            mathml = renderer.GetMathML(item.Content);
        }
        catch (Exception exception) when (element.Page.IsDrawingFailure(exception))
        {
            // The equation can be drawn all the same; a renderer that fails there too is reported then.
        }

        element.Builder.BeginTag(element.Builder.AddTag(Create(MathPlainText.GetAccessibleText(item.Content), mathml, bounds.IsFinite ? bounds : null)));
        return true;
    }

    /// <summary>Opens the element of a picture that stands for a text with equations.</summary>
    /// <param name="element">The shape.</param>
    /// <param name="body">The text.</param>
    /// <returns>Whether an element was opened.</returns>
    public static bool BeginPicture(ElementContext element, TextBody body)
    {
        if (!IsTagged(element))
        {
            return false;
        }

        IEnumerable<string> lines = body.Paragraphs.Select(static paragraph => string.Concat(paragraph.Items.Select(static item => item switch
        {
            MathItem equation => MathPlainText.GetAccessibleText(equation.Content),
            Run run => run.Text,
            _ => " ",
        })).Trim());
        RectangleF bounds = VisualBounds.GetBox(element);
        element.Builder.BeginTag(element.Builder.AddTag(Create(string.Join('\n', lines.Where(static line => line.Length > 0)), null, bounds.IsFinite ? bounds : null)));
        return true;
    }

    private static bool IsTagged(ElementContext element)
    {
        return element.Page.Options.Structure == StructureMode.Tagged && !StructureContext.IsInherited(element.Shape, element.Page);
    }

    private static StructureTag Create(string text, string? mathml, RectangleF? bounds)
    {
        return new StructureTag(
            StructureRole.Formula,
            boundingBox: bounds,
            alternateText: text.Length == 0 ? null : text,
            associatedContent: string.IsNullOrEmpty(mathml) ? [] : [AssociatedContent.CreateText(AssociatedContent.MathMlMediaType, mathml)]);
    }
}
