// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Pictures;

internal static class ReplaceImageOperations
{
    private const string ImageScope = "image:";

    public static void Validate(ReplaceImageOperation operation, ValidationContext context)
    {
        _ = PictureChecks.FocalPointOf(context, operation.FocalPoint);
        if (operation.Target.StartsWith(ImageScope, StringComparison.Ordinal))
        {
            if (context.Presentation.Images.Find(operation.Target) is null)
            {
                PictureErrors.Report(context, PictureErrors.UnknownImage, "/target", "The presentation has no image, or more than one, with these digits.", found: operation.Target);
            }
        }
        else if (context.TryResolveTarget(operation.Target, "/target", out object? node))
        {
            if (node is PictureFrame frame)
            {
                _ = PictureLockGuard.Allows(context, frame, frame.Locks.NoChangeAspect && operation.Fit == ReplaceImageFit.Stretch, "noChangeAspect", operation.OverrideLocks);
            }
            else if (FillOf(node) is null)
            {
                context.Report(PsaCodes.WrongTargetKind, "/target", "Only pictures, picture fills and picture backgrounds hold an image.", operation.Target, ["a picture, a picture-filled shape or a picture background"], node.GetType().Name, "Give the ref of one that has an image.");
            }
        }

        _ = ImageSourceResolver.Resolve(context, operation.Source, "/source");
    }

    public static void Apply(ReplaceImageOperation operation, ApplyContext context)
    {
        PresentationImage image = ImageSourceResolver.Add(context, ImageSourceResolver.Take(operation.Source));
        ImageCollection images = context.Presentation.Images;
        if (operation.Target.StartsWith(ImageScope, StringComparison.Ordinal))
        {
            PresentationImage old = images.Find(operation.Target)!;
            if (!ReferenceEquals(old, image))
            {
                foreach (ImageUsage use in images.GetUsages(old))
                {
                    if (ElementRef.TryOf(use.Node, out ElementRef? reference))
                    {
                        context.ReportChanging(reference);
                        context.ReportChanged(reference);
                    }
                }

                images.ReplaceEverywhere(old, image);
            }

            return;
        }

        object target = context.ResolveTarget<object>(operation.Target);
        if (target is PictureFrame frame)
        {
            frame.ReplaceImage(image.Reference, new ReplaceImageOptions { Fit = operation.Fit ?? ReplaceImageFit.Cover, Focus = PictureChecks.Focus(operation.FocalPoint) });
        }
        else
        {
            PictureFill fill = FillOf(target)! with { Blip = images.CreateBlip(image), SourceRect = null };
            if (target is SlideBase page)
            {
                context.ReportChanging(ElementRef.Of(page));
                SlideBackground background = page.Background;
                background.Properties = background.Properties! with { Fill = fill };
            }
            else
            {
                ImageCollection.SetFormatFill((Shape)target, fill);
            }
        }

        context.ReportChanged(ElementRef.Of(target));
    }

    private static PictureFill? FillOf(object node)
    {
        return node switch
        {
            SlideBase page => page.BackgroundOrNull?.Properties?.Fill as PictureFill,
            Shape shape => ImageUsageTracker.GetFormatFill(shape) as PictureFill,
            _ => null,
        };
    }
}
