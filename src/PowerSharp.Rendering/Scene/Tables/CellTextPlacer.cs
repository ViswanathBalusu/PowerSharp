// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tables;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Draws the texts of cells above everything else of a table (RR-TBL-008 to RR-TBL-011). The layout has the place that the anchor gives the lines in the
/// height of the row as it is shown.
/// </summary>
internal static class CellTextPlacer
{
    // A clip has to end somewhere on the sides that do not cut.
    private const float FarAway = 100_000;

    internal static void Paint(TableScene scene)
    {
        ElementContext element = scene.Element;
        using var tags = new TableStructureTagger(element, scene.Table);
        for (int i = 0; i < scene.Content.Texts.Count; i++)
        {
            element.Page.CancellationToken.ThrowIfCancellationRequested();
            tags.Enter(scene.Content.Layout.Cells[i]);
            CellText text = scene.Content.Texts[i];
            if (!PlaceholderFilter.HasContent(text.Body))
            {
                continue;
            }

            CellLayout place = scene.Content.Layout.Cells[i];
            TableCell cell = scene.Table[place.Row, place.Column];
            Matrix3x2 transform = text.Layout.FrameTransform * scene.GetCellTransform(place);
            string reference = ElementRef.TryOf(cell, out ElementRef? found) ? found.ToString() : element.Ref;
            bool isStacked = TextBodyEmitter.IsStacked(text.Box.VerticalType);
            bool cuts = isStacked && scene.Table.GetEffectiveCellFormat(place.Row, place.Column).HorizontalOverflow.Value != TextHorizontalOverflow.Overflow;
            TextBodyEmitter.Emit(
                element,
                new SceneText(reference, text.Body, text.Layout, transform, GetAvailable(text.Box, TableScene.ToSize(place.Bounds.Width, place.Bounds.Height)), TextBodyEmitter.GetLinks(text.Body, text.Layout)),
                isStacked,
                cuts ? GetClip(text, TableScene.ToSize(place.Bounds.Width, place.Bounds.Height)) : null);
        }
    }

    private static RectangleF GetAvailable(CellBox box, SizeF cell)
    {
        return TextMetricsBuilder.GetAvailable(cell, box.ApplyTo(new TextBoxSettings()));
    }

    /// <summary>
    /// Gets what is shown of stacked text whose cell cuts what is too wide. PowerPoint 16.0 build 20625 leaves out the lines that start beyond the text area
    /// and draws the others whole. Text of the other directions, horizontal text included, is never cut, whatever <c>horzOverflow</c> says.
    /// </summary>
    internal static RectangleF? GetClip(CellText text, SizeF cell)
    {
        if (!Matrix3x2.Invert(text.Layout.FrameTransform, out Matrix3x2 toFrame))
        {
            return null;
        }

        CellBox box = text.Box;
        var a = Vector2.Transform(new Vector2(box.LeftPt, box.TopPt), toFrame);
        var b = Vector2.Transform(new Vector2(cell.Width - box.RightPt, cell.Height - box.BottomPt), toFrame);

        // The frame is turned so that lines go to the left; those of wordArtVert go to the right, which is up in the frame.
        float direction = box.VerticalType == LayoutVerticalType.WordArtVertical ? -1 : 1;
        float end = Math.Max(direction * a.Y, direction * b.Y);
        float shown = end;
        bool hidesLines = false;
        foreach (LayoutLine line in text.Layout.Lines)
        {
            float first = Math.Min(direction * line.Bounds.Top, direction * line.Bounds.Bottom);
            if (first < end - 0.01f)
            {
                shown = Math.Max(shown, first + line.Bounds.Height);
            }
            else
            {
                hidesLines = true;
            }
        }

        return !hidesLines ? null
            : direction < 0 ? RectangleF.FromEdges(-FarAway, -shown, FarAway, FarAway)
            : RectangleF.FromEdges(-FarAway, -FarAway, FarAway, shown);
    }
}
