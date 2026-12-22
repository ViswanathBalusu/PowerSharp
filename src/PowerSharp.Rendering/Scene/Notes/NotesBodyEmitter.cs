// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>Cuts notes that are longer than their placeholder on a notes page (FR-SCN-283).</summary>
internal static class NotesBodyEmitter
{
    /// <summary>Tells whether a shape holds the notes of a notes page.</summary>
    internal static bool IsNotesBody(ElementContext element)
    {
        return element.Page.Request.Page.Kind == ScenePageKind.NotesPage && element.Shape.Placeholder is { Type: PlaceholderType.Body };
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
