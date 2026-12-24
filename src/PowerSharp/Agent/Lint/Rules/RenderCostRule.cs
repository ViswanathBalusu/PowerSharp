// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>
/// PSL3501: a slide that is expensive to render (spec 35 FR-NFR-300, T35.18.01), measured from the model without rendering: how many shapes it has, the members of
/// groups included, how many points their outlines have and how many effects have a large radius. Hidden shapes are not drawn and do not count.
/// </summary>
internal sealed class RenderCostRule : ILintRule
{
    private const string MaxShapes = "maxShapes";
    private const string MaxPathPoints = "maxPathPoints";
    private const string MaxEffects = "maxLargeEffects";
    private const string LargeRadius = "largeRadiusPt";

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL3501",
        LintRuleTarget.Slide,
        [
            new LintThreshold(MaxShapes, 2_000, 0, 1e9, "The most shapes that a slide has without a finding."),
            new LintThreshold(MaxPathPoints, 200_000, 0, 1e12, "The most points of outlines that a slide has without a finding."),
            new LintThreshold(MaxEffects, 20, 0, 1e9, "The most effects with a large radius that a slide has without a finding."),
            new LintThreshold(LargeRadius, 20, 0, 10_000, "The radius above which an effect is large, in points."),
        ]);

    public void Check(LintContext context)
    {
        double radius = context.GetThreshold(LargeRadius);
        long shapes = 0;
        long points = 0;
        long effects = 0;
        var presets = new Dictionary<PresetGeometry, long>();
        var pending = new Stack<ShapeCollection>([context.Slide.Shapes.Shapes]);
        while (pending.TryPop(out ShapeCollection? collection))
        {
            foreach (Shape shape in collection)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                if (shape.IsHidden)
                {
                    continue;
                }

                shapes++;
                if (shape is GroupShape group)
                {
                    pending.Push(group.Shapes);
                }
                else if (shape is AutoShape or Connector or PictureFrame)
                {
                    points += Points(shape.CurrentGeometry, presets, context);
                    if (shape.GetEffectiveFormat().Effects.Value is EffectList list)
                    {
                        effects += Radii(list).Count(length => length.Emu > radius * Length.EmuPerPoint);
                    }
                }
            }
        }

        if (shapes > context.GetThreshold(MaxShapes) || points > context.GetThreshold(MaxPathPoints) || effects > context.GetThreshold(MaxEffects))
        {
            context.Report(
                ElementRef.Of(context.Slide),
                "It has {shapes} shapes with {pathPoints} path points and {largeEffects} effects with a radius above {largeRadiusPt} points.",
                [new LintValue("shapes", shapes), new LintValue("pathPoints", points), new LintValue("largeEffects", effects)]);
        }
    }

    private static IEnumerable<Length> Radii(EffectList list)
    {
        Length?[] radii = [list.Blur?.Radius, list.Glow?.Radius, list.SoftEdge?.Radius, list.OuterShadow?.BlurRadius, list.InnerShadow?.BlurRadius, list.Reflection?.BlurRadius];
        return radii.OfType<Length>();
    }

    private static long Points(ShapeGeometry geometry, Dictionary<PresetGeometry, long> presets, LintContext context)
    {
        switch (geometry)
        {
            case CustomGeometry custom:
                return custom.Paths.Sum(static path => path.Commands.Sum(static command => command switch
                {
                    MoveToCommand or LineToCommand => 1L,
                    QuadraticBezierToCommand => 2,
                    CubicBezierToCommand or ArcToCommand => 3,
                    _ => 0,
                }));
            case PresetGeometry preset:
                // The number of points of a preset hardly depends on the size, so one evaluation serves all shapes with it.
                if (!presets.TryGetValue(preset, out long points))
                {
                    var side = new Length(Length.EmuPerInch);
                    points = GeometryEvaluator.Evaluate(preset, side, side, limits: context.Options.Limits, cancellationToken: context.CancellationToken)
                        .Paths.Sum(static path => path.Segments.Sum(static segment => segment.Kind switch
                        {
                            SegmentKind.MoveTo or SegmentKind.LineTo => 1L,
                            SegmentKind.QuadTo => 2,
                            SegmentKind.CubicTo => 3,
                            _ => 0,
                        }));
                    presets.Add(preset, points);
                }

                return points;
            default:
                return 0;
        }
    }
}
