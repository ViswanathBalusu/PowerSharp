// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// A region of a page that follows a hyperlink when it is clicked: a parallelogram in page points, y down, with its corners clockwise from the
/// top left one of the unrotated region.
/// </summary>
/// <remarks>
/// The display lists carry no link commands yet (T24.15.02), so the scene keeps the regions beside the display list for the exporters that
/// write links.
/// </remarks>
internal sealed record SceneLinkArea(Hyperlink Hyperlink, Vector2 TopLeft, Vector2 TopRight, Vector2 BottomRight, Vector2 BottomLeft);

/// <summary>Records the click regions of shapes and text.</summary>
internal static class SceneLinkRecorder
{
    internal static bool Records(PageBuildState page)
    {
        return page.Options.EmitLinks;
    }

    /// <summary>Records the regions of content that was built in a list of its own and is drawn with the current transform of a page.</summary>
    internal static void Replay(PageBuildState page, IReadOnlyList<SceneLinkArea> areas)
    {
        Matrix3x2 matrix = page.Builder.CurrentTransform;
        foreach (SceneLinkArea area in areas)
        {
            page.LinkAreas.Add(new SceneLinkArea(
                area.Hyperlink,
                Vector2.Transform(area.TopLeft, matrix),
                Vector2.Transform(area.TopRight, matrix),
                Vector2.Transform(area.BottomRight, matrix),
                Vector2.Transform(area.BottomLeft, matrix)));
        }
    }

    /// <summary>Records the box of a shape that has a click action.</summary>
    internal static void AddShape(ElementContext element)
    {
        if (Records(element.Page) && element.Shape.ClickAction is { } link)
        {
            Add(element.Page, link, new RectangleF(0f, 0f, element.Size.Width, element.Size.Height), element.Transform);
        }
    }

    /// <summary>Records the lines of the linked text of a shape or cell.</summary>
    internal static void AddText(PageBuildState page, SceneText text)
    {
        if (!Records(page))
        {
            return;
        }

        foreach (TextLinkArea link in text.Links)
        {
            foreach (RectangleF rectangle in link.Rectangles)
            {
                Add(page, link.Hyperlink, rectangle, text.Transform);
            }
        }
    }

    // The builder holds the transforms of the groups around the element, or of the cell around its text.
    private static void Add(PageBuildState page, Hyperlink link, RectangleF box, Matrix3x2 transform)
    {
        Matrix3x2 matrix = transform * page.Builder.CurrentTransform;
        page.LinkAreas.Add(new SceneLinkArea(
            link,
            Vector2.Transform(new Vector2(box.Left, box.Top), matrix),
            Vector2.Transform(new Vector2(box.Right, box.Top), matrix),
            Vector2.Transform(new Vector2(box.Right, box.Bottom), matrix),
            Vector2.Transform(new Vector2(box.Left, box.Bottom), matrix)));
    }
}
