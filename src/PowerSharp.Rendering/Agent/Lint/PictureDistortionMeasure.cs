// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Lint.Pictures;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Lint;

/// <summary>PSL3826: a picture whose image is shown with another aspect ratio than it has, by the measure of spec 14 section 6.1 (FR-IMG-682).</summary>
/// <param name="measurement">The service that tells how large a picture is drawn, or <see langword="null"/> to use the size of its frame.</param>
internal sealed class PictureDistortionMeasure(ILayoutMeasurement? measurement) : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL3826",
        LintRuleTarget.Slide,
        [new("maxDistortion", 0.02, 0, 10, "The change of the aspect ratio, as a fraction, above which a picture is distorted.")]);

    public void Check(LintContext context)
    {
        double maximum = context.GetThreshold("maxDistortion");
        foreach ((ElementRef target, _, PictureFrame? frame) in PictureUses.OfSlide(context.Slide))
        {
            if (frame is null || DrawnPicture.Measure(context, measurement, target, frame).Distortion is not { } distortion || !(Math.Abs(distortion) > maximum))
            {
                continue;
            }

            // A crop makes up for the shape of the frame, not for a group that is scaled more one way than the other.
            bool isOfFrame = EffectiveResolution.Of(frame).Distortion is { } own && Math.Abs(own) > maximum;
            context.Report(
                target,
                "The aspect ratio is off by {percent} percent.",
                [new LintValue("percent", Math.Round(distortion * 100, 1))],
                isOfFrame ? [new CropImageOperation { Target = target.ToString(), Mode = CropMode.Fill }] : []);
        }
    }
}

/// <summary>The measures of a picture at the size it is drawn at, which the scene of its slide tells (FR-SCN-524).</summary>
internal static class DrawnPicture
{
    /// <summary>Measures a picture; without a service, and for a tiled image, from its frame.</summary>
    internal static EffectiveResolution Measure(LintContext context, ILayoutMeasurement? measurement, ElementRef target, PictureFrame frame)
    {
        return measurement?.MeasureSlide(context.Slide, context.CancellationToken).TryFind(target, out ElementMeasurement? element) == true && element.Picture is { } picture
            ? EffectiveResolution.Of(frame, new Size2D(Length.FromPoints(picture.Destination.Width), Length.FromPoints(picture.Destination.Height)))
            : EffectiveResolution.Of(frame);
    }
}
