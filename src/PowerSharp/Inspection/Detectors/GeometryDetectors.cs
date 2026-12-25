// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;

namespace PowerSharp.Inspection;

/// <summary>
/// The geometry detectors of a document inspection (spec 40 FR-ENH-080, T40.12.03): content outside the slide, shapes that opaque shapes above them
/// cover completely, and text too small or too transparent to be read. Slides only; hidden shapes are the matter of another detector.
/// </summary>
/// <remarks>
/// Bounds are the upright rectangle around the effective, rotated frame. A shape covers only when it is an unrotated rectangle with a solid, fully opaque
/// effective fill; a shape that is only partly covered is not reported.
/// </remarks>
internal static class GeometryDetectors
{
    // Covers beyond this number above one shape are not looked at, which can only miss a finding, never invent one.
    private const int MaxCovers = 512;

    /// <summary>Runs the detectors of the categories that <paramref name="options"/> selects.</summary>
    /// <param name="presentation">The presentation to inspect.</param>
    /// <param name="options">The categories, the minimum text size and the minimum text opacity.</param>
    /// <returns>One finding per category and slide.</returns>
    internal static IReadOnlyList<InspectionFinding> Detect(Presentation presentation, InspectionOptions options)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        var selected = new HashSet<InspectionCategory>(options.Categories);
        bool offSlide = selected.Contains(InspectionCategory.OffSlideContent);
        bool covered = selected.Contains(InspectionCategory.CoveredShapes);
        bool tiny = selected.Contains(InspectionCategory.TinyOrTransparentText);
        var findings = new List<InspectionFinding>();
        if (!offSlide && !covered && !tiny)
        {
            return findings;
        }

        SlideSize size = presentation.SlideSize;
        foreach (Slide slide in presentation.Slides)
        {
            (Shape Shape, Box Box)[] shapes = [.. slide.Shapes.Descendants().Where(static shape => shape is not GroupShape && !IsHidden(shape)).Select(static shape => (shape, BoundsOf(shape)))];
            if (offSlide)
            {
                Add(findings, InspectionCategory.OffSlideContent, shapes.Where(item => IsOutside(item.Box, size)).Select(static item => item.Shape), "shape outside the slide");
            }

            if (covered)
            {
                Add(findings, InspectionCategory.CoveredShapes, Covered(slide, shapes), "covered shape");
            }

            if (tiny)
            {
                Add(findings, InspectionCategory.TinyOrTransparentText, shapes.Select(static item => item.Shape).Where(shape => HasUnreadableText(slide, shape, options)), "shape with tiny or transparent text");
            }
        }

        return findings;
    }

    private static void Add(List<InspectionFinding> findings, InspectionCategory category, IEnumerable<Shape> shapes, string what)
    {
        ElementRef[] refs = [.. shapes.Select(static shape => ElementRef.Of(shape))];
        if (refs.Length > 0)
        {
            findings.Add(new InspectionFinding(category, refs.Length, refs, detail: string.Create(CultureInfo.InvariantCulture, $"{refs.Length} {what}{(refs.Length == 1 ? string.Empty : "s")}")));
        }
    }

    private static bool IsHidden(Shape shape)
    {
        for (Shape? current = shape; current is not null; current = current.ParentGroup)
        {
            if (current.IsHidden)
            {
                return true;
            }
        }

        return false;
    }

    private static Box BoundsOf(Shape shape)
    {
        ShapeFrame frame = shape.ParentGroup is null ? shape.GetEffectiveFrame().Value : ShapePose.Of(shape).ToFrameIn(null);
        double radians = frame.Rotation.Degrees * Math.PI / 180.0;
        double halfWidth = ((Math.Abs(DeterministicMath.Cos(radians)) * frame.Width.Emu) + (Math.Abs(DeterministicMath.Sin(radians)) * frame.Height.Emu)) / 2.0;
        double halfHeight = ((Math.Abs(DeterministicMath.Sin(radians)) * frame.Width.Emu) + (Math.Abs(DeterministicMath.Cos(radians)) * frame.Height.Emu)) / 2.0;
        double x = frame.X.Emu + (frame.Width.Emu / 2.0);
        double y = frame.Y.Emu + (frame.Height.Emu / 2.0);

        // Whole EMU: the trigonometry leaves noise that would otherwise open a gap between two shapes that touch.
        return new Box(Math.Round(x - halfWidth), Math.Round(y - halfHeight), Math.Round(x + halfWidth), Math.Round(y + halfHeight), frame.Rotation.Degrees % 360 != 0);
    }

    private static bool IsOutside(Box box, SlideSize slide)
    {
        // A shape without a size at the edge touches the slide, and its text or line can show there.
        return IsBeside(box.Left, box.Right, slide.Width.Emu) || IsBeside(box.Top, box.Bottom, slide.Height.Emu);

        static bool IsBeside(double start, double end, double size)
        {
            return start < end ? end <= 0 || start >= size : end < 0 || start > size;
        }
    }

    private static List<Shape> Covered(Slide slide, (Shape Shape, Box Box)[] shapes)
    {
        var result = new List<Shape>();
        var covers = new List<Box>();

        // From the front to the back: the covers of a shape are those already seen.
        for (int i = shapes.Length - 1; i >= 0; i--)
        {
            (Shape shape, Box box) = shapes[i];
            if (box.Right > box.Left && box.Bottom > box.Top && IsCovered(box, covers))
            {
                result.Add(shape);
            }

            if (!box.Rotated && covers.Count < MaxCovers && IsOpaqueRectangle(slide, shape))
            {
                covers.Add(box);
            }
        }

        result.Reverse();
        return result;
    }

    private static bool IsOpaqueRectangle(Slide slide, Shape shape)
    {
        return shape is AutoShape auto
            && (auto.Geometry is null || auto.Geometry is PresetGeometry { Preset: PresetShape.Rectangle })
            && auto.GetEffectiveFormat().Fill.Value is SolidFill solid
            && slide.GetEffectiveTheme().Resolve(solid.Color).A >= 1f;
    }

    // Whether the union of the covers contains the box: in every upright strip between two edges, the covers that span it must leave no gap.
    private static bool IsCovered(Box box, List<Box> covers)
    {
        Box[] near = [.. covers.Where(cover => cover.Left < box.Right && cover.Right > box.Left && cover.Top < box.Bottom && cover.Bottom > box.Top).OrderBy(static cover => cover.Top)];
        if (near.Length == 0)
        {
            return false;
        }

        double[] edges = [.. near.SelectMany(static cover => (double[])[cover.Left, cover.Right]).Append(box.Left).Append(box.Right).Where(edge => edge >= box.Left && edge <= box.Right).Distinct().Order()];
        for (int i = 0; i + 1 < edges.Length; i++)
        {
            double reached = box.Top;
            foreach (Box cover in near)
            {
                if (cover.Left <= edges[i] && cover.Right >= edges[i + 1] && cover.Top <= reached)
                {
                    reached = Math.Max(reached, cover.Bottom);
                }
            }

            if (reached < box.Bottom)
            {
                return false;
            }
        }

        return true;
    }

    private static bool HasUnreadableText(Slide slide, Shape shape, InspectionOptions options)
    {
        return UnreadableRuns(slide, shape, options).Any();
    }

    /// <summary>Finds the shapes of a slide that a category stands for, so that the sanitizer (T40.14.02) removes what the inspector reports.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="category">Content off the slide, covered shapes or unreadable text.</param>
    /// <param name="options">The limits of the text size and opacity.</param>
    /// <returns>The shapes, in document order.</returns>
    internal static IReadOnlyList<Shape> Find(Slide slide, InspectionCategory category, InspectionOptions options)
    {
        (Shape Shape, Box Box)[] shapes = [.. slide.Shapes.Descendants().Where(static shape => shape is not GroupShape && !IsHidden(shape)).Select(static shape => (shape, BoundsOf(shape)))];
        SlideSize size = slide.HomePresentation.SlideSize;
        return category switch
        {
            InspectionCategory.OffSlideContent => [.. shapes.Where(item => IsOutside(item.Box, size)).Select(static item => item.Shape)],
            InspectionCategory.CoveredShapes => Covered(slide, shapes),
            _ => [.. shapes.Select(static item => item.Shape).Where(shape => HasUnreadableText(slide, shape, options))],
        };
    }

    /// <summary>Finds the runs of a shape that nobody can read: too small, or almost transparent.</summary>
    /// <param name="slide">The slide of the shape.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="options">The limits.</param>
    /// <returns>The runs, in document order.</returns>
    internal static IEnumerable<Run> UnreadableRuns(Slide slide, Shape shape, InspectionOptions options)
    {
        IEnumerable<TextBody?> bodies = shape switch
        {
            AutoShape auto => [auto.TextBody],
            Table table => Enumerable.Range(0, table.Rows.Count).SelectMany(row => Enumerable.Range(0, table.Columns.Count).Select(column => table[row, column].TextBody)),
            _ => [],
        };
        foreach (Run run in bodies.OfType<TextBody>().SelectMany(static body => body.Paragraphs).SelectMany(static paragraph => paragraph.Runs))
        {
            if (string.IsNullOrWhiteSpace(run.Text))
            {
                continue;
            }

            EffectiveRunProperties effective = run.GetEffective();
            if (effective.Size < options.MinimumTextSize
                || (effective.Fill is SolidFill solid && slide.GetEffectiveTheme().Resolve(solid.Color).A < options.MinimumTextOpacity.Percent / 100.0))
            {
                yield return run;
            }
        }
    }

    private readonly record struct Box(double Left, double Top, double Right, double Bottom, bool Rotated);
}
