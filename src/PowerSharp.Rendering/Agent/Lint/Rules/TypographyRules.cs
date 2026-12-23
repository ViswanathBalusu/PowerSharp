// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes.Arrangement;
using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Lint;

/// <summary>
/// PSL3824: text that is shown smaller than the minimum size (spec 38 section 7). The footer, date and slide number placeholders are small by
/// design and left out; chart text is checked by the chart rules and the text of diagram nodes by PSL1804 (spec 18, FR-SMA-333).
/// </summary>
internal sealed class SmallTextRule(ILayoutMeasurement measurement) : LayoutRule(
    "PSL3824", measurement, new LintThreshold(Minimum, 12, 1, 400, "The smallest font size, in points, that is not reported."))
{
    private const string Minimum = "minFontSize";
    private const int MaxRanges = 64;

    protected override void Check(LintContext context, SlideMeasurement slide)
    {
        double minimum = context.GetThreshold(Minimum);
        Dictionary<ElementRef, Shape> shapes = ShapesOf(context);
        HashSet<ElementRef> charts = ChartsOf(context);
        foreach (ElementMeasurement element in slide.Elements)
        {
            if (element.Text is not { } text || charts.Contains(element.Ref) || element.Ref.Steps.Any(static step => step.Kind == RefStepKind.Node) || (shapes.TryGetValue(element.Ref, out Shape? shape) && IsFooter(shape)))
            {
                continue;
            }

            TextRunMeasurement[] small = [.. text.Runs.Where(run => run.FontSizePoints < minimum - 0.05)];
            if (small.Length == 0)
            {
                continue;
            }

            // Autofit shrinks the declared size again.
            double size = Math.Ceiling(minimum / text.FontScaleApplied * 2) / 2;
            context.Report(
                element.Ref,
                "The smallest text is {size} points high.",
                [new LintValue("size", small.Min(static run => run.FontSizePoints))],
                [new FormatTextOperation { Targets = [.. small.Take(MaxRanges).Select(static run => run.Ref.ToString())], Format = new RunFormatJson { Size = size } }]);
        }
    }

    private static bool IsFooter(Shape shape)
    {
        return shape.Placeholder is { Type: PlaceholderType.Footer or PlaceholderType.DateTime or PlaceholderType.SlideNumber };
    }
}

/// <summary>PSL3825: edges of two shapes that almost line up (spec 38 section 7).</summary>
internal sealed class NearAlignmentRule(ILayoutMeasurement measurement) : LayoutRule(
    "PSL3825", measurement, new LintThreshold(Offset, 2, 0.1, 100, "The largest distance, in points, between edges that are meant to line up."))
{
    private const string Offset = "maxOffset";
    private const int MaxShapes = 500;

    // A quarter of a point, so that rounding is no finding.
    private const long Same = Length.EmuPerPoint / 4;

    private static readonly string[] s_edges = ["left", "top", "right", "bottom"];

    protected override void Check(LintContext context, SlideMeasurement slide)
    {
        long offset = (long)(context.GetThreshold(Offset) * Length.EmuPerPoint);
        var shapes = new List<(ElementRef Ref, long[] Edges)>();
        foreach ((Shape shape, ElementMeasurement element) in TopLevel(context, slide))
        {
            Rect2D frame = shape.GetSlideBounds(BoundsKind.Frame);
            if (shape is not Connector && frame.Width.Emu > 0 && frame.Height.Emu > 0 && shape.GetEffectiveFrame().Value.Rotation.Units == 0 && shapes.Count < MaxShapes)
            {
                shapes.Add((element.Ref, [frame.X.Emu, frame.Y.Emu, frame.X.Emu + frame.Width.Emu, frame.Y.Emu + frame.Height.Emu]));
            }
        }

        // The edges of the shapes behind, in the index of the smart guides (spec 09 FR-SHP-238): lines of one kind of edge only.
        var index = new GuideIndex[] { new(), new(), new(), new() };
        var anchors = new Dictionary<GuideLine, int>(ReferenceEqualityComparer.Instance);
        for (int later = 1; later < shapes.Count; later++)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            for (int edge = 0; edge < 4; edge++)
            {
                var line = new GuideLine(edge % 2 == 0 ? GuideAxis.X : GuideAxis.Y, GuideKind.Edge, shapes[later - 1].Edges[edge], GuideLines.All, []);
                anchors.Add(line, later - 1);
                index[edge].Add(line);
            }

            (ElementRef reference, long[] edges) = shapes[later];
            (long Distance, int Edge, int Anchor) best = (long.MaxValue, -1, -1);
            for (int edge = 0; edge < 4; edge++)
            {
                bool aligned = index[edge].Within(edges[edge], Same).Any();
                if (!aligned && index[edge].Nearest(edges[edge], offset, Same) is { } nearest && nearest.Distance < best.Distance)
                {
                    best = (nearest.Distance, edge, anchors[nearest.Line]);
                }
            }

            if (best.Anchor < 0)
            {
                continue;
            }

            long target = shapes[best.Anchor].Edges[best.Edge];
            string name = reference.ToString();
            SetBoundsOperation snap = best.Edge switch
            {
                0 => new SetBoundsOperation { Target = name, X = LengthJson.FromEmu(target) },
                1 => new SetBoundsOperation { Target = name, Y = LengthJson.FromEmu(target) },
                2 => new SetBoundsOperation { Target = name, Width = LengthJson.FromEmu(target - edges[0]) },
                _ => new SetBoundsOperation { Target = name, Height = LengthJson.FromEmu(target - edges[1]) },
            };
            context.Report(
                reference,
                "Its {edge} edge is {points} points off that of {other}.",
                [new LintValue("edge", s_edges[best.Edge]), new LintValue("points", Round(best.Distance / (double)Length.EmuPerPoint)), new LintValue("other", shapes[best.Anchor].Ref.ToString())],
                [snap]);
        }
    }
}
