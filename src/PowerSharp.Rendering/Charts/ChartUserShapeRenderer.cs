// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Effective;
using DiagnosticDescriptors = PowerSharp.Rendering.Diagnostics.DiagnosticDescriptors;

namespace PowerSharp.Rendering.Charts;

/// <summary>Draws the shapes on a chart above everything that the chart draws itself (T17.34.01, FR-CHR-216).</summary>
/// <remarks>
/// The anchor of a top-level shape gives its box; its own transform only turns and mirrors it. The shapes are a part of the chart, so they get no structure element and no metrics of their own, and what
/// lies outside of the chart is cut off. Colors are those of the theme that the page uses at the time of the call, which is that of the chart.
/// </remarks>
internal static class ChartUserShapeRenderer
{
    /// <summary>Gets the user shapes of a chart that has some, or <see langword="null"/>.</summary>
    internal static ChartUserShapes? Find(Chart chart)
    {
        ArgumentNullException.ThrowIfNull(chart);
        return chart.UserShapes is { Shapes.Count: > 0 } drawing ? drawing : null;
    }

    /// <summary>Draws the shapes.</summary>
    /// <param name="element">The frame of the chart.</param>
    /// <param name="drawing">The shapes.</param>
    /// <param name="corner">The corner of the chart on the page.</param>
    internal static void Draw(ElementContext element, ChartUserShapes drawing, Vector2 corner)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(drawing);
        var size = new Size2D(Length.FromPoints(element.Size.Width), Length.FromPoints(element.Size.Height));
        var run = new Run(element.Page, new AnchoredFrames(drawing, size), Matrix3x2.CreateTranslation(corner));
        using var scope = EmissionScope.Open(element.Builder);
        element.Builder.PushClip(element.Builder.AddPath(ChartAreaLayout.GetOutline(new ChartRect(corner.X, corner.Y, element.Size.Width, element.Size.Height))));
        _ = run.DrawLevel(drawing.Shapes, depth: 0);
    }

    /// <summary>Gets a value indicating whether a shape has a picture, which <see cref="ChartVectorGuard"/> then allows in the chart.</summary>
    internal static bool HasPictures(ChartUserShapes? drawing)
    {
        // A frame, for example of an OLE object, can be drawn as its picture.
        return drawing?.Tree.Descendants().Any(static shape => shape switch
        {
            GroupShape group => group.FormatOrNull?.Fill is PictureFill,
            AutoShape or Connector => FormatOf(shape) is { } format && (format.Fill is PictureFill || format.Line?.Fill is PictureFill),
            _ => true,
        }) == true;
    }

    /// <summary>Gets a value indicating whether a shape has formatting that can bring effects: its own or those of a style.</summary>
    internal static bool HasEffects(ChartUserShapes? drawing)
    {
        return drawing?.Tree.Descendants().Any(static shape => FormatOf(shape)?.Effects is not null || shape is GroupShape { FormatOrNull.Effects: not null } || shape is AutoShape { Style: not null } or Connector { Style: not null } or PictureFrame { Style: not null }) == true;
    }

    private static ShapeFormat? FormatOf(Shape shape)
    {
        return shape switch
        {
            AutoShape one => one.FormatOrNull,
            Connector one => one.FormatOrNull,
            PictureFrame one => one.FormatOrNull,
            _ => null,
        };
    }

    private sealed class Run(PageBuildState page, AnchoredFrames frames, Matrix3x2 toPage)
    {
        private readonly ElementEmitter _emitter = new(page.Components);

        // False means that the page is full.
        internal bool DrawLevel(IEnumerable<Shape> shapes, int depth)
        {
            foreach (Shape shape in shapes)
            {
                page.CancellationToken.ThrowIfCancellationRequested();
                if (page.Components.Filter?.IsDrawn(shape, page) == false)
                {
                    continue;
                }

                if (!page.Budget.TryTakeShape())
                {
                    return false;
                }

                var element = new ElementContext(page, shape, Place(shape, out SizeF size), size);
                if (shape is not GroupShape group)
                {
                    _emitter.EmitPart(element);
                }
                else if (page.Budget.AllowsGroupDepth(depth + 1) && !DrawGroup(element, group, depth + 1))
                {
                    return false;
                }
            }

            return true;
        }

        private bool DrawGroup(ElementContext element, GroupShape group, int depth)
        {
            try
            {
                using var scope = EmissionScope.OpenElement(page.Builder, element.Ref);
                ShapeTreeWalker.OpenLayer(page.Components, element, group);
                return DrawLevel(group.Shapes, depth);
            }
            catch (Exception exception) when (page.IsDrawingFailure(exception))
            {
                page.ReportOnce(DiagnosticDescriptors.ElementEmissionFailed, element.Ref, element.Ref);
                return true;
            }
        }

        private Matrix3x2 Place(Shape shape, out SizeF size)
        {
            return SlideSpaceTransforms.ToPoints(TransformComposer.GetLocalToSlideTransform(shape, frames), out size) * toPage;
        }
    }

    // The frames of the shapes in the space of the chart.
    private sealed class AnchoredFrames(ChartUserShapes drawing, Size2D chart) : IShapeFrameSource
    {
        public ShapeFrame GetFrame(Shape shape)
        {
            ShapeFrame own = shape.GetEffectiveFrame().Value;
            if (shape.ParentGroup is not null)
            {
                return own;
            }

            Rect2D box = drawing.GetAnchor(shape).GetBounds(chart);
            return new ShapeFrame(box.X, box.Y, box.Width, box.Height, own.Rotation, own.FlipHorizontal, own.FlipVertical);
        }

        public Rect2D GetChildSpace(GroupShape group)
        {
            return EffectiveFrameResolver.Default.GetChildSpace(group);
        }
    }
}
