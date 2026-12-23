// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.Lint.Pictures;
using PowerSharp.AgentInterface.Operations.Formatting;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Style;

/// <summary>PSL1005: a picture fill that is stretched out of shape. Picture frames are the matter of PSL3826.</summary>
internal sealed class DistortedPictureFillRule : ILintRule
{
    private const string Maximum = "maxDeviation";

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL1005",
        LintRuleTarget.Slide,
        [new LintThreshold(Maximum, 2, 0, 100, "The largest change of the aspect ratio, in percent, that is not reported.")]);

    public void Check(LintContext context)
    {
        double maximum = context.GetThreshold(Maximum);
        foreach (Shape shape in StyleRules.Formatted(context))
        {
            if (shape is not AutoShape || shape.GetEffectiveFormat().Fill.Value is not PictureFill { Mode: null or StretchMode } fill
                || fill.Blip.Image is not { } shown
                || context.Presentation.Images.FindForUse(shown) is not { NaturalSize: { } natural } image)
            {
                continue;
            }

            Size2D box = shape.GetSlideBounds(BoundsKind.Frame).Size;
            if (box.Width.Emu <= 0 || box.Height.Emu <= 0 || natural.Width.Emu <= 0 || natural.Height.Emu <= 0)
            {
                continue;
            }

            RelativeRect source = fill.SourceRect ?? RelativeRect.None;
            RelativeRect target = (fill.Mode as StretchMode)?.FillRect ?? RelativeRect.None;
            double picture = natural.Width.Emu * (1 - source.Left.ToFraction() - source.Right.ToFraction()) / (natural.Height.Emu * (1 - source.Top.ToFraction() - source.Bottom.ToFraction()));
            double frame = box.Width.Emu * (1 - target.Left.ToFraction() - target.Right.ToFraction()) / (box.Height.Emu * (1 - target.Top.ToFraction() - target.Bottom.ToFraction()));
            double off = Math.Abs((frame / picture) - 1) * 100;
            if (!(off > maximum) || double.IsInfinity(off))
            {
                continue;
            }

            var reference = ElementRef.Of(shape);
            context.Report(
                reference,
                "The aspect ratio is off by {percent} percent.",
                [new LintValue("percent", Math.Round(off, 1))],
                [new SetFillOperation { Targets = [reference.ToString()], Fill = StyleRules.Fill("{\"type\":\"picture\",\"image\":\"image:" + image.Id.ToShortString() + "\",\"mode\":\"cover\"}") }]);
        }
    }
}
