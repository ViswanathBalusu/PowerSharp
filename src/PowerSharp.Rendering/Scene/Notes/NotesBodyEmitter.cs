// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws parts of notes, or cuts notes that are longer than their placeholder on a notes page (FR-SCN-283).</summary>
internal static class NotesBodyEmitter
{
    /// <summary>Tells whether a shape holds the notes of a notes page.</summary>
    internal static bool IsNotesBody(ElementContext element)
    {
        return element.Page.Request.Page.Kind == ScenePageKind.NotesPage && element.Shape.Placeholder is { Type: PlaceholderType.Body };
    }

    /// <summary>Finds the shape that holds the notes.</summary>
    internal static AutoShape? FindShape(NotesSlide notes)
    {
        return notes.NotesText is { } body ? notes.Shapes.Shapes.OfType<AutoShape>().FirstOrDefault(shape => ReferenceEquals(shape.TextBody, body)) : null;
    }

    /// <summary>Draws lines of notes in a box that takes the place of their placeholder.</summary>
    /// <param name="page">The page.</param>
    /// <param name="shape">The placeholder.</param>
    /// <param name="area">The box on the page.</param>
    /// <param name="layout">The text in the width of the box.</param>
    /// <param name="part">The lines that are drawn.</param>
    /// <param name="shift">How far they are moved down from their place in the layout.</param>
    /// <param name="fill">The color of the box, or <see langword="null"/> for none.</param>
    internal static void EmitPart(PageBuildState page, AutoShape shape, RectangleF area, TextLayout layout, NotesPart part, float shift, ColorF? fill)
    {
        string reference = ElementRef.TryOf(shape, out ElementRef? own) ? own.ToString() : page.PageElement;
        var element = new ElementContext(page, shape, reference, Matrix3x2.CreateTranslation(area.X, area.Y), new SizeF(area.Width, area.Height));
        int firstPart = page.SubElements.Count;
        int firstText = page.Texts.Count;
        using var scope = EmissionScope.OpenElement(page.Builder, reference);
        using ColorModeFilter.ColorModeScope colors = ColorModeFilter.OpenShape(element);
        page.Components.Structure?.Open(element);
        if (fill is { } color)
        {
            using var artifact = EmissionScope.Open(page.Builder);
            if (element.Structure == ElementStructure.Blocks)
            {
                page.Builder.BeginArtifact(ArtifactKind.Layout);
            }

            page.Builder.FillPath(page.Builder.AddPath(LinkRegionEmitter.GetPath([area])), page.Builder.AddPaint(new SolidPaint(color)), FillRule.NonZero);
        }

        Matrix3x2 transform = Matrix3x2.CreateTranslation(0, shift) * layout.FrameTransform * element.Transform;
        TextBody body = shape.TextBody!;
        var text = new SceneText(reference, body, layout, transform, new RectangleF(0, part.Top, area.Width, area.Height), TextBodyEmitter.GetLinks(body, layout))
        {
            Lines = new LineRange(part.FirstLine, part.LineCount),
        };
        TextBodyEmitter.Emit(element, text, isStacked: false, layout.Overflow.ClipRectangle);
        page.Elements.Add(element, firstPart, firstText);
    }

    /// <summary>Lets the layout leave out the lines below the placeholder.</summary>
    internal static TextLayoutInput CutOverflow(TextLayoutInput input)
    {
        return input.Box.VerticalOverflow == LayoutVerticalOverflow.Overflow
            ? input with { Box = input.Box with { VerticalOverflow = LayoutVerticalOverflow.Clip } }
            : input;
    }

    /// <summary>Gets what the notes are clipped to, which is nothing when they fit. Overflowing notes are reported (PS2411) and kept for the metrics.</summary>
    internal static RectangleF? GetClip(ElementContext element, TextLayout layout)
    {
        if (layout.Overflow.ExcessHeightPt <= 0)
        {
            return null;
        }

        element.Page.NotesOverflow = layout.Overflow;
        element.Page.ReportOnce(DiagnosticDescriptors.NotesTextClipped, "notes", element.Ref);
        return layout.Overflow.ClipRectangle;
    }
}
