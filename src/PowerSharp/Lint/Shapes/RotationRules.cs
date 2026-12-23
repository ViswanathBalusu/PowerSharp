// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Shapes;

/// <summary>PSL0905: a rotation that is almost, but not quite, a right angle.</summary>
internal sealed class NearRightAngleRule : ILintRule
{
    private const string Deviation = "maxDeviation";

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL0905",
        LintRuleTarget.Slide,
        [new LintThreshold(Deviation, 1, 0.01, 44, "The largest distance, in degrees, from a multiple of 90 that is meant to be that multiple.")]);

    public void Check(LintContext context)
    {
        double limit = context.GetThreshold(Deviation);
        foreach (Shape shape in ShapeRules.AllOf(context))
        {
            if (!RotationSupport.Supports(shape.Kind))
            {
                continue;
            }

            double degrees = shape.GetEffectiveFrame().Value.Rotation.Normalize().Degrees;
            double nearest = Math.Round(degrees / 90) * 90;
            double off = Math.Abs(degrees - nearest);
            if (off <= 0 || off > limit)
            {
                continue;
            }

            var reference = ElementRef.Of(shape);
            context.Report(
                reference,
                "The rotation is {degrees} degrees.",
                [new LintValue("degrees", degrees)],
                ShapeRules.IsLocked(shape, ShapeLockFlags.Rotate) ? null : [new SetRotationOperation { Target = reference.ToString(), Degrees = nearest % 360 }]);
        }
    }
}

/// <summary>PSL0908: horizontal text that is shown upside down.</summary>
internal sealed class UpsideDownTextRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL0908", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        foreach (Shape shape in ShapeRules.AllOf(context))
        {
            if (!RotationSupport.Supports(shape.Kind) || shape is not ITextBodyOwner { TextBody: { } body }
                || string.IsNullOrWhiteSpace(ShapeRules.Text(shape)) || body.Properties.VerticalType is not (null or VerticalTextKind.Horizontal))
            {
                continue;
            }

            ShapeFrame frame = shape.GetEffectiveFrame().Value;
            double rotation = frame.Rotation.Normalize().Degrees;

            // A vertical flip turns the text by half a turn, so the two cancel.
            double shown = (rotation + (frame.FlipVertical ? 180 : 0)) % 360;
            if (shown is < 91 or > 269)
            {
                continue;
            }

            var reference = ElementRef.Of(shape);
            DeckOperation operation = frame.FlipVertical
                ? new SetFlipOperation { Target = reference.ToString(), Vertical = false }
                : new SetRotationOperation { Target = reference.ToString(), Degrees = (rotation + 180) % 360 };
            context.Report(
                reference,
                "The text is turned by {degrees} degrees.",
                [new LintValue("degrees", shown)],
                ShapeRules.IsLocked(shape, ShapeLockFlags.Rotate) ? null : [operation]);
        }
    }
}
