// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Pictures;

/// <summary>PSL1401: a picture or picture fill without image data (spec 14 section 12.4).</summary>
internal sealed class MissingImageRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL1401", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        foreach ((ElementRef target, PictureFill fill, _) in PictureUses.OfSlide(context.Slide))
        {
            Blip blip = fill.Blip;

            // A link without an embedded copy is PSL1402; whether it resolves is not asked here.
            if (blip.Link is not null)
            {
                continue;
            }

            ImageReference? reference = blip.Image ?? blip.SvgImage;
            if (reference is not { } image || context.Presentation.Images.FindForUse(image) is not { ByteLength: > 0 })
            {
                context.Report(target);
            }
        }
    }
}

/// <summary>The places of a slide that show an image: pictures, picture fills of shapes, also in groups, and the background.</summary>
internal static class PictureUses
{
    internal static IEnumerable<(ElementRef Target, PictureFill Fill, PictureFrame? Frame)> OfSlide(Slide slide)
    {
        if (slide.BackgroundOrNull?.Properties?.Fill is PictureFill background)
        {
            yield return (ElementRef.Of(slide), background, null);
        }

        var shapes = new Stack<Shape>();
        for (int i = slide.Shapes.Shapes.Count - 1; i >= 0; i--)
        {
            shapes.Push(slide.Shapes.Shapes[i]);
        }

        while (shapes.TryPop(out Shape? shape))
        {
            if (shape is GroupShape group)
            {
                for (int i = group.Shapes.Count - 1; i >= 0; i--)
                {
                    shapes.Push(group.Shapes[i]);
                }
            }

            if (shape is PictureFrame frame)
            {
                yield return (ElementRef.Of(frame), frame.Fill, frame);
            }
            else if (ImageUsageTracker.GetFormatFill(shape) is PictureFill fill)
            {
                yield return (ElementRef.Of(shape), fill, null);
            }
        }
    }

    internal static TargetPpiJson Ppi(int ppi)
    {
        return new TargetPpiJson(System.Text.Json.JsonElement.Parse(ppi.ToString(CultureInfo.InvariantCulture)));
    }

    // The size of a frame in pixels of 96 DPI, or null without an extent.
    internal static (double Width, double Height)? DisplayedPixels(PictureFrame frame)
    {
        const double EmuPerPixel = Length.EmuPerInch / 96.0;
        return frame.FrameExtent is { } extent ? (extent.Width.Emu / EmuPerPixel, extent.Height.Emu / EmuPerPixel) : null;
    }
}
