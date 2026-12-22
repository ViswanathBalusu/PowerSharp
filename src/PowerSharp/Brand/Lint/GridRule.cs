// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.Operations.Brand;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>
/// PSL4004 (spec 40 FR-ENH-102, FR-ENH-910): an edge of a top-level shape is farther from the nearest line of the brand kit's spacing grid
/// than the threshold <c>maxOffsetPt</c>. The grid starts at the top left corner of the slide. Titles that a title rule places and glued
/// connectors are not judged. <c>applyBrandKit</c> is suggested when snapping within the kit's snap tolerance clears the finding.
/// </summary>
internal sealed class GridLintRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL4004",
        LintRuleTarget.Slide,
        [new LintThreshold("maxOffsetPt", GridSnapper.DefaultMaxOffsetPoints, 0, 720, "The largest distance in points of a shape edge from a grid line that is not reported.")]);

    public void Check(LintContext context)
    {
        if (context.Options.BrandKit is not { } kit || kit.GridSpacing.Emu <= 0 || !ElementRef.TryOf(context.Slide, out ElementRef? slide))
        {
            return;
        }

        double maxOffset = context.GetThreshold("maxOffsetPt") * Length.FromPoints(1).Emu;
        foreach (Shape shape in GridSnapper.Judged(context.Slide, kit))
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            (long offset, string edge) = GridSnapper.WorstOffset(shape.GetSlideBounds(BoundsKind.Frame), kit.GridSpacing.Emu);
            if (offset <= maxOffset)
            {
                continue;
            }

            ElementRef target = shape.Id == 0 ? slide : slide.Append(RefStep.Shape(shape.Id));
            bool fixable = GridSnapper.TrySnap(shape, kit, out Rect2D snapped) && GridSnapper.WorstOffset(snapped, kit.GridSpacing.Emu).Offset <= maxOffset;
            context.Report(
                target,
                "The {edge} edge is {offset} points off the grid.",
                [new LintValue("edge", edge), new LintValue("offset", Math.Round(offset / (double)Length.FromPoints(1).Emu, 2))],
                fixable && context.IsInScope(target) ? [BrandSuggestion.Apply(kit, target)] : null);
        }
    }
}
