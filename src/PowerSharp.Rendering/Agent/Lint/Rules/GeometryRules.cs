// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Lint;

/// <summary>PSL3821: a shape that lies fully or partly outside the slide (spec 38 section 7).</summary>
internal sealed class OffSlideRule(ILayoutMeasurement measurement) : LayoutRule(
    "PSL3821", measurement, new LintThreshold(Tolerance, 1, 0, 1000, "How far, in points, a shape may reach beyond the slide."))
{
    private const string Tolerance = "tolerance";

    // A shape that covers this much of the slide and bleeds over its edges is a background.
    private const double Background = 0.9;

    protected override void Check(LintContext context, SlideMeasurement slide)
    {
        double tolerance = context.GetThreshold(Tolerance);
        double width = slide.PageSize.Width;
        double height = slide.PageSize.Height;
        foreach ((Shape shape, ElementMeasurement element) in TopLevel(context, slide))
        {
            RectangleF bounds = element.GeometryBounds;
            double outside = Math.Max(Math.Max(-bounds.Left, bounds.Right - width), Math.Max(-bounds.Top, bounds.Bottom - height));
            double covered = Math.Max(0, Math.Min(bounds.Right, width) - Math.Max(bounds.Left, 0))
                * Math.Max(0, Math.Min(bounds.Bottom, height) - Math.Max(bounds.Top, 0));
            if (!(outside > tolerance) || covered >= width * height * Background)
            {
                continue;
            }

            context.Report(
                element.Ref,
                "The shape reaches {points} points beyond the slide.",
                [new LintValue("points", Round(outside))],
                Fix(context, shape, element));
        }
    }

    // Moves the shape onto the slide, and makes it smaller only when the slide cannot hold it.
    private static IReadOnlyList<DeckOperation> Fix(LintContext context, Shape shape, ElementMeasurement element)
    {
        Rect2D frame = shape.GetSlideBounds(BoundsKind.Frame);
        double pageWidth = context.Presentation.SlideSize.Width.Emu;
        double pageHeight = context.Presentation.SlideSize.Height.Emu;
        RectangleF bounds = element.GeometryBounds;
        double x = bounds.X * (double)Length.EmuPerPoint;
        double y = bounds.Y * (double)Length.EmuPerPoint;
        double width = bounds.Width * (double)Length.EmuPerPoint;
        double height = bounds.Height * (double)Length.EmuPerPoint;
        double scale = Math.Min(1, Math.Min(width > 0 ? pageWidth / width : 1, height > 0 ? pageHeight / height : 1));
        double centerX = x + (width / 2);
        double centerY = y + (height / 2);
        double movedX = Math.Clamp(centerX, width * scale / 2, Math.Max(width * scale / 2, pageWidth - (width * scale / 2)));
        double movedY = Math.Clamp(centerY, height * scale / 2, Math.Max(height * scale / 2, pageHeight - (height * scale / 2)));
        double newWidth = frame.Width.Emu * scale;
        double newHeight = frame.Height.Emu * scale;
        double newX = movedX + ((frame.X.Emu + (frame.Width.Emu / 2.0) - centerX) * scale) - (newWidth / 2);
        double newY = movedY + ((frame.Y.Emu + (frame.Height.Emu / 2.0) - centerY) * scale) - (newHeight / 2);
        var operation = new SetBoundsOperation { Target = element.Ref.ToString(), X = Emu(newX), Y = Emu(newY) };
        return [scale < 1 ? operation with { Width = Emu(Math.Floor(newWidth)), Height = Emu(Math.Floor(newHeight)) } : operation];

        static LengthJson Emu(double value)
        {
            return LengthJson.FromEmu((long)Math.Round(value, MidpointRounding.ToEven));
        }
    }
}

/// <summary>PSL3822: the text of one shape lies on the text of another (spec 38 section 7).</summary>
internal sealed class TextOverlapRule(ILayoutMeasurement measurement) : LayoutRule(
    "PSL3822", measurement, new LintThreshold(Tolerance, 3, 0, 1000, "How far, in points, two texts may reach into each other."))
{
    private const string Tolerance = "tolerance";
    private const int MaxTexts = 500;

    protected override void Check(LintContext context, SlideMeasurement slide)
    {
        double tolerance = context.GetThreshold(Tolerance);
        var texts = new List<(Shape? Top, ElementMeasurement Element)>();
        var top = new Dictionary<ElementRef, Shape>();
        foreach ((Shape shape, ElementMeasurement element) in TopLevel(context, slide))
        {
            top.TryAdd(element.Ref, shape);
        }

        Dictionary<ElementRef, Shape> shapes = ShapesOf(context);
        foreach (ElementMeasurement element in slide.Elements)
        {
            // The parts of tables, charts and diagrams are laid out by their own engines.
            if (HasText(element) && shapes.ContainsKey(element.Ref) && texts.Count < MaxTexts)
            {
                texts.Add((top.GetValueOrDefault(element.Ref), element));
            }
        }

        for (int upper = 1; upper < texts.Count; upper++)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            (Shape? shape, ElementMeasurement element) = texts[upper];
            RectangleF own = element.Text!.ContentBounds;
            for (int lower = 0; lower < upper; lower++)
            {
                RectangleF other = texts[lower].Element.Text!.ContentBounds;
                double across = Math.Min(own.Right, other.Right) - Math.Max(own.Left, other.Left);
                double down = Math.Min(own.Bottom, other.Bottom) - Math.Max(own.Top, other.Top);
                if (!(across > tolerance && down > tolerance))
                {
                    continue;
                }

                context.Report(
                    element.Ref,
                    "Its text lies on the text of {other}.",
                    [new LintValue("other", texts[lower].Element.Ref.ToString())],
                    Fix(context, shape, element, other));
                break;
            }
        }
    }

    // Below the other text, or above it, or beside it, where the slide has room.
    private static IReadOnlyList<DeckOperation> Fix(LintContext context, Shape? shape, ElementMeasurement element, RectangleF other)
    {
        if (shape is null)
        {
            return [];
        }

        RectangleF own = element.Text!.ContentBounds;
        RectangleF bounds = element.GeometryBounds;
        double pageWidth = context.Presentation.SlideSize.Width.ToPoints();
        double pageHeight = context.Presentation.SlideSize.Height.ToPoints();
        Rect2D frame = shape.GetSlideBounds(BoundsKind.Frame);
        foreach ((double dx, double dy) in new (double, double)[]
        {
            (0, other.Bottom - own.Top + 2), (0, other.Top - own.Bottom - 2), (other.Right - own.Left + 2, 0), (other.Left - own.Right - 2, 0),
        })
        {
            if (bounds.Left + dx >= -0.5 && bounds.Right + dx <= pageWidth + 0.5 && bounds.Top + dy >= -0.5 && bounds.Bottom + dy <= pageHeight + 0.5)
            {
                return
                [
                    new SetBoundsOperation
                    {
                        Target = element.Ref.ToString(),
                        X = dx == 0 ? null : LengthJson.FromEmu(frame.X.Emu + (long)Math.Round(dx * Length.EmuPerPoint, MidpointRounding.ToEven)),
                        Y = dy == 0 ? null : LengthJson.FromEmu(frame.Y.Emu + (long)Math.Round(dy * Length.EmuPerPoint, MidpointRounding.ToEven)),
                    },
                ];
            }
        }

        return [];
    }
}
