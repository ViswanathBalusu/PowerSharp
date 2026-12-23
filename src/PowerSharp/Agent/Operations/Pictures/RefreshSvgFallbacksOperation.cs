// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Pictures;

/// <summary><c>refreshSvgFallbacks</c> (spec 14 section 12.3, FR-IMG-666): renders the raster images of SVG pictures again (FR-IMG-092).</summary>
internal static class RefreshSvgFallbacksOperations
{
    private const double DefaultScale = 2;

    // The pictures that the validator found.
    private static readonly ConditionalWeakTable<RefreshSvgFallbacksOperation, List<PictureFrame>> s_frames = [];

    public static void Validate(RefreshSvgFallbacksOperation operation, ValidationContext context)
    {
        if (operation.Scale is { } scale && scale is not (>= 0.5 and <= 4))
        {
            context.Report(PsaCodes.ValueOutOfRange, "/scale", "A scale is from 0.5 to 4.", null, ["0.5 to 4"], scale.ToString(CultureInfo.InvariantCulture), "Give a scale from 0.5 to 4.");
        }

        if (context.Layout.Images is null)
        {
            PictureErrors.Report(context, PictureErrors.NoService, "");
        }

        var frames = new List<PictureFrame>();
        if (operation.Scope is { } scope)
        {
            for (int i = 0; i < scope.Count; i++)
            {
                string pointer = "/scope/" + i.ToString(CultureInfo.InvariantCulture);
                if (!context.TryResolveTarget(scope[i], pointer, out object? node))
                {
                    continue;
                }

                int before = frames.Count;
                Collect(node, frames);
                if (frames.Count == before)
                {
                    PictureErrors.Report(context, PictureErrors.NoSvg, pointer, target: scope[i]);
                }
            }
        }
        else
        {
            foreach (Slide slide in context.Presentation.Slides)
            {
                Collect(slide, frames);
            }

            foreach (SlideMaster master in context.Presentation.Masters)
            {
                Collect(master, frames);
                foreach (SlideLayout layout in master.Layouts)
                {
                    Collect(layout, frames);
                }
            }
        }

        s_frames.AddOrUpdate(operation, frames);
    }

    public static void Apply(RefreshSvgFallbacksOperation operation, ApplyContext context)
    {
        if (!s_frames.TryGetValue(operation, out List<PictureFrame>? frames))
        {
            return;
        }

        ImageCollection images = context.Presentation.Images;
        var rendered = new Dictionary<PresentationImage, PresentationImage?>();
        foreach (PictureFrame frame in frames)
        {
            context.Scope.Cancellation.ThrowIfCancellationRequested();
            if (frame.Fill.Blip.SvgImage is not { } reference || images.FindForUse(reference) is not { } svg)
            {
                continue;
            }

            // A dry run stores no image.
            if (context.IsDryRun)
            {
                context.ReportChanged(ElementRef.Of(frame));
                continue;
            }

            if (!rendered.TryGetValue(svg, out PresentationImage? fallback))
            {
                fallback = images.RefreshSvgFallback(svg, operation.Scale ?? DefaultScale, context.Layout.Images!, context.Scope.Cancellation);
                rendered.Add(svg, fallback);
            }

            if (fallback is null)
            {
                context.ReportWarning(PictureErrors.NoSvg, "/scope", PsaCodes.Format(PictureErrors.NoSvg, "The SVG image could not be rendered; the fallback stays."), ElementRef.Of(frame).ToString());
                continue;
            }

            var owner = ElementRef.Of(frame);
            context.ReportChanging(owner);
            frame.Fill = frame.Fill with { Blip = frame.Fill.Blip with { Image = fallback.Reference } };
            context.ReportChanged(owner);
        }
    }

    // The pictures with an SVG image at or under a node.
    private static void Collect(object node, List<PictureFrame> frames)
    {
        switch (node)
        {
            case PictureFrame { Fill.Blip.SvgImage: not null } frame:
                frames.Add(frame);
                break;
            case SlideBase page:
                foreach (Shape shape in page.Shapes.Shapes)
                {
                    Collect(shape, frames);
                }

                break;
            case GroupShape group:
                foreach (Shape shape in group.Shapes)
                {
                    Collect(shape, frames);
                }

                break;
            default:
                break;
        }
    }
}
