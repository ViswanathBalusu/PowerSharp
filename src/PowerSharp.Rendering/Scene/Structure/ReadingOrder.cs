// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The order in which the structure elements of a page are read when it is not the order in which they are drawn (FR-SCN-408, spec 24 section 6.17). The content
/// stays in its z-order; the tags carry the index of <see cref="Graphics.Tags.StructureTag.ReadingOrder"/>.
/// </summary>
internal sealed class ReadingOrder
{
    // How much of the lower one of two shapes must stand beside the other in one row, in percent: as for the rule PSL3811 and the fix of spec 40.
    private const double RowOverlapPercent = 50;

    private static readonly ReadingOrder s_drawing = new([]);

    private readonly Dictionary<Shape, int> _indexes;

    private ReadingOrder(Dictionary<Shape, int> indexes)
    {
        _indexes = indexes;
    }

    internal static ReadingOrder Of(PageBuildState page)
    {
        return page.Options.Structure != StructureMode.Tagged ? s_drawing
            : page.Options.ReadingOrder switch
            {
                // Elements without an index come after those with one, in drawing order.
                ReadingOrderMode.TitleFirst => new ReadingOrder(Number(page, GetShapes(page).Where(static shape => shape.Placeholder is { Type: PlaceholderType.Title or PlaceholderType.CenteredTitle }))),
                ReadingOrderMode.Visual => new ReadingOrder(Number(page, Arrange(page, [.. GetShapes(page)]))),
                _ => s_drawing,
            };
    }

    /// <summary>Gets the index of the first element of a shape.</summary>
    internal int? Find(Shape shape)
    {
        return _indexes.TryGetValue(shape, out int index) ? index : null;
    }

    // Every paragraph can be an element, the table of the data of a chart follows its figure, and no two elements may have one index.
    private static Dictionary<Shape, int> Number(PageBuildState page, IEnumerable<Shape> shapes)
    {
        var indexes = new Dictionary<Shape, int>(ReferenceEqualityComparer.Instance);
        int next = 0;
        foreach (Shape shape in shapes)
        {
            indexes.Add(shape, next);
            next += shape is ChartFrame ? 2 : Math.Max(1, PlaceholderFilter.GetShownText(shape, page)?.Paragraphs.Count ?? 0);
        }

        return indexes;
    }

    /// <summary>Gets the shapes with elements of their own: those in groups too, unless the group is one figure.</summary>
    private static IEnumerable<Shape> GetShapes(PageBuildState page)
    {
        return Expand(page.Request.Source.Shapes.Shapes);

        IEnumerable<Shape> Expand(IEnumerable<Shape> shapes)
        {
            return shapes.Where(shape => page.Components.Filter?.IsDrawn(shape, page) != false)
                .SelectMany(shape => shape is GroupShape group && !FigureTagger.HasDescription(group) ? Expand(group.Shapes) : [shape]);
        }
    }

    private static IEnumerable<Shape> Arrange(PageBuildState page, Shape[] shapes)
    {
        ReadingBox[] boxes = Array.ConvertAll(shapes, shape => GetBox(page, shape));
        return VisualReadingOrder.Arrange(boxes, page.Snapshot.Presentation.Settings.EffectiveRightToLeft, RowOverlapPercent, page.CancellationToken).Sequence.Select(index => shapes[index]);
    }

    private static ReadingBox GetBox(PageBuildState page, Shape shape)
    {
        RectangleF bounds = default;
        try
        {
            bounds = new ElementContext(page, shape).Bounds.Geometry;
        }
        catch (Exception exception) when (page.IsDrawingFailure(exception))
        {
            // It is reported when it is drawn.
        }

        if (!bounds.IsFinite)
        {
            bounds = default;
        }

        // Lines without a height or width need a box too.
        long left = Length.FromPoints(bounds.Left).Emu;
        long top = Length.FromPoints(bounds.Top).Emu;
        return new ReadingBox(left, top, Math.Max(left + 1, Length.FromPoints(bounds.Right).Emu), Math.Max(top + 1, Length.FromPoints(bounds.Bottom).Emu));
    }
}
