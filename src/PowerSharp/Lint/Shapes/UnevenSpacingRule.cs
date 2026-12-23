// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Arrangement;

namespace PowerSharp.AgentInterface.Lint.Shapes;

/// <summary>PSL0909: a row or column of shapes whose gaps almost match.</summary>
internal sealed class UnevenSpacingRule : ILintRule
{
    private const string Minimum = "minGapDifference";
    private const string Maximum = "maxGapDifference";

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL0909",
        LintRuleTarget.Slide,
        [
            new LintThreshold(Minimum, 0.5, 0, 100, "The smallest difference between gaps, in points, that is reported."),
            new LintThreshold(Maximum, 4, 0, 100, "The largest difference between gaps, in points, that is taken for a mistake."),
        ]);

    public void Check(LintContext context)
    {
        double minimum = context.GetThreshold(Minimum) * Length.EmuPerPoint;
        double maximum = context.GetThreshold(Maximum) * Length.EmuPerPoint;
        var boxes = new List<(Shape Shape, Rect2D Box)>();
        foreach (Shape shape in context.Slide.Shapes.Shapes)
        {
            if (shape is not Connector && !shape.IsHidden && shape.GetEffectiveFrame().Value.Rotation.Units == 0)
            {
                Rect2D box = shape.GetSlideBounds(BoundsKind.Frame);
                if (box.Width.Emu > 0 && box.Height.Emu > 0)
                {
                    boxes.Add((shape, box));
                }
            }
        }

        Check(context, boxes, DistributeDirection.Horizontal, minimum, maximum);
        Check(context, boxes, DistributeDirection.Vertical, minimum, maximum);
    }

    private static void Check(LintContext context, List<(Shape Shape, Rect2D Box)> boxes, DistributeDirection direction, double minimum, double maximum)
    {
        bool across = direction == DistributeDirection.Horizontal;

        // A row holds shapes of one height at one height; a column, shapes of one width at one place.
        foreach (IGrouping<(long, long), (Shape Shape, Rect2D Box)> line in boxes.GroupBy(item => across
            ? (item.Box.Y.Emu / Length.EmuPerPoint, item.Box.Height.Emu / Length.EmuPerPoint)
            : (item.Box.X.Emu / Length.EmuPerPoint, item.Box.Width.Emu / Length.EmuPerPoint)))
        {
            (Shape Shape, Rect2D Box)[] row = [.. line.OrderBy(item => across ? item.Box.X.Emu : item.Box.Y.Emu)];
            if (row.Length < 3)
            {
                continue;
            }

            long least = long.MaxValue;
            long most = long.MinValue;
            for (int i = 1; i < row.Length; i++)
            {
                Rect2D before = row[i - 1].Box;
                Rect2D after = row[i].Box;
                long gap = across ? after.X.Emu - before.X.Emu - before.Width.Emu : after.Y.Emu - before.Y.Emu - before.Height.Emu;
                least = Math.Min(least, gap);
                most = Math.Max(most, gap);
            }

            if (least < 0 || most - least < minimum || most - least > maximum)
            {
                continue;
            }

            context.Report(
                ElementRef.Of(row[0].Shape),
                across ? "The gaps of its row differ by {difference} points." : "The gaps of its column differ by {difference} points.",
                [new LintValue("difference", Math.Round((double)(most - least) / Length.EmuPerPoint, 1))],
                row.Any(static item => ShapeRules.IsLocked(item.Shape, ShapeLockFlags.Move))
                    ? null
                    : [new DistributeShapesOperation { Targets = [.. row.Select(static item => ElementRef.Of(item.Shape).ToString())], Direction = direction }]);
        }
    }
}
