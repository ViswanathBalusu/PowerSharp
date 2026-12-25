// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Lint.Pictures;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Style;

/// <summary>PSL1009: a picture fill or background with too few pixels for its size. Picture frames are the matter of PSL3827.</summary>
internal sealed class LowResolutionFillRule : ILintRule
{
    private const string Minimum = "minPpi";

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL1009",
        LintRuleTarget.Slide,
        [new LintThreshold(Minimum, 150, 1, 1200, "The smallest resolution, in pixels per inch, that is not reported.")]);

    public void Check(LintContext context)
    {
        double minimum = context.GetThreshold(Minimum);
        Dictionary<ElementRef, Shape>? shapes = null;
        foreach ((ElementRef target, Formatting.PictureFill fill, PictureFrame? frame) in PictureUses.OfSlide(context.Slide))
        {
            // A tiled picture keeps its own resolution, and a picture frame is another rule's.
            if (frame is not null || fill.Mode is Formatting.TileMode || fill.Blip.Image is not { } shown
                || context.Presentation.Images.FindForUse(shown) is not { } image || image.Info.Format is ImageFormat.Svg or ImageFormat.Emf or ImageFormat.Wmf || image.Info.PixelWidth <= 0)
            {
                continue;
            }

            var box = new Size2D(context.Presentation.SlideSize.Width, context.Presentation.SlideSize.Height);
            shapes ??= ShapeCollection.ListSubtrees([.. context.Slide.Shapes.Shapes]).ToDictionary(static shape => ElementRef.Of(shape));
            if (shapes.TryGetValue(target, out Shape? shape))
            {
                box = shape.GetSlideBounds(BoundsKind.Frame).Size;
            }

            if (box.Width.Emu <= 0 || box.Height.Emu <= 0)
            {
                continue;
            }

            RelativeRect source = fill.SourceRect ?? RelativeRect.None;
            double ppi = Math.Min(
                image.Info.PixelWidth * (1 - source.Left.ToFraction() - source.Right.ToFraction()) / (box.Width.Emu / (double)Length.EmuPerInch),
                image.Info.PixelHeight * (1 - source.Top.ToFraction() - source.Bottom.ToFraction()) / (box.Height.Emu / (double)Length.EmuPerInch));
            if (ppi < minimum)
            {
                context.Report(target, "It has {ppi} pixels per inch.", [new LintValue("ppi", Math.Round(ppi))]);
            }
        }
    }
}
