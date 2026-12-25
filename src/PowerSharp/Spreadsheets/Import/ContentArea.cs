// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>Finds the top left of the area of a slide in which imported content goes (spec 31 FR-IMP-440, FR-IMP-453).</summary>
internal static class ContentArea
{
    // The part of a slide without a content placeholder that stays free at each side.
    private const int MarginDivisor = 20;

    /// <summary>
    /// Gets the place: that of the content placeholder of the slide, else of its layout or master, else a margin of a twentieth of the slide. In a group, which has coordinates of
    /// its own, it is the origin.
    /// </summary>
    internal static Point2D GetTopLeft(ShapeCollection shapes, Presentation presentation)
    {
        SlideBase? page = shapes.Owner is ShapeTree { Parent: SlideBase own } ? own : null;
        if (page is null)
        {
            return Point2D.Zero;
        }

        SlideBase? layout = (page as Slide)?.Layout;
        SlideBase? master = (layout as SlideLayout)?.Master;
        foreach (SlideBase? candidate in new[] { page, layout, master })
        {
            Shape? placeholder = candidate?.Shapes.Shapes.FirstOrDefault(static shape => shape.Placeholder?.Type is PlaceholderType.Object or PlaceholderType.Body);
            if (placeholder?.GetEffectiveFrame().Value is { } frame && frame.Extent.Width > Length.Zero)
            {
                return frame.Offset;
            }
        }

        return new Point2D(new Length(presentation.SlideSize.Width.Emu / MarginDivisor), new Length(presentation.SlideSize.Height.Emu / MarginDivisor));
    }
}
