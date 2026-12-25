// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formatting;
using PowerSharp.Inspection;
using PowerSharp.Inspection.Detectors;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Security;
using PowerSharp.Security.Risk;
using PowerSharp.SecurityScanning.Checks;
using PowerSharp.Shapes;

namespace PowerSharp.Sanitization.Removers;

/// <summary>
/// Removes what a file carries beside its slides (T40.14.04): embedded files, links to the outside, macros, recordings and timings, embedded fonts, and masters, layouts and
/// media that nothing uses. An object becomes its preview picture, in its place and with its ID.
/// </summary>
internal static class PackageRemovers
{
    private const string NoPreview = "The object had no preview picture and was removed from its page.";

    /// <summary>Runs the selected removals of active content and links.</summary>
    /// <param name="context">The run.</param>
    internal static void RunContent(SanitizeContext context)
    {
        if (context.Selects(SanitizeCategory.EmbeddedObjects))
        {
            RemoveEmbedded(context);
        }
        else if (context.Selects(SanitizeCategory.OleExecutables))
        {
            RemovePrograms(context);
        }

        if (context.Selects(SanitizeCategory.ExternalLinks))
        {
            RemoveExternalLinks(context);
        }
        else if (context.Selects(SanitizeCategory.UnsafeLinks))
        {
            RemoveUnsafeLinks(context);
        }

        if (context.Selects(SanitizeCategory.Macros))
        {
            RemoveMacros(context);
        }

        if (context.Selects(SanitizeCategory.RecordingsAndTimings))
        {
            RemoveRecordings(context);
        }

        if (context.Selects(SanitizeCategory.EmbeddedFonts))
        {
            RemoveFonts(context);
        }
    }

    /// <summary>Runs the selected removals of unused pages, after the slides that go are gone.</summary>
    /// <param name="context">The run.</param>
    internal static void RunUnusedPages(SanitizeContext context)
    {
        if (context.Selects(SanitizeCategory.UnusedMasters))
        {
            RemoveUnusedMasters(context);
        }

        if (context.Selects(SanitizeCategory.UnusedLayouts))
        {
            RemoveUnusedLayouts(context);
        }
    }

    /// <summary>
    /// Removes images and media that nothing uses. They are not in the journal of a transaction, so this runs after the commit and never in a dry run, which only counts nothing: a save
    /// does not write them in any case.
    /// </summary>
    /// <param name="context">The run.</param>
    internal static void RunUnusedMedia(SanitizeContext context)
    {
        if (!context.IsDryRun && context.Selects(SanitizeCategory.UnusedMedia) && context.Presentation.Images.RemoveUnused() + context.Presentation.Media.RemoveUnused() > 0)
        {
            context.Removed(SanitizeCategory.UnusedMedia);
        }
    }

    // ---- embedded objects ------------------------------------------------------------------------------------------------------------------

    private static void RemoveEmbedded(SanitizeContext context)
    {
        foreach (SlideBase page in context.AllPages())
        {
            foreach (Shape shape in page.Shapes.Descendants().ToArray())
            {
                if (shape is OleObjectFrame { Source: EmbeddedOle } frame)
                {
                    ReplaceByPicture(context, SanitizeCategory.EmbeddedObjects, frame, frame.Preview);
                }
            }
        }

        RemoveWorkbooks(context, SanitizeCategory.EmbeddedObjects, ChartDataSourceKind.EmbeddedWorkbook);

        RemoveControls(context);
        MetadataRemovers.RemoveInspectedParts(context, SanitizeCategory.EmbeddedObjects, InspectionCategory.EmbeddedObjects);
    }

    // The charts keep their caches, so they look as before.
    private static void RemoveWorkbooks(SanitizeContext context, SanitizeCategory category, ChartDataSourceKind kind)
    {
        var changed = new List<ElementRef>();
        foreach (ChartFrame frame in context.AllPages().SelectMany(static page => page.Shapes.Descendants()).OfType<ChartFrame>().ToArray())
        {
            if (frame.Chart.Data.SourceKind != kind)
            {
                continue;
            }

            if (frame.Chart.Data.RemoveWorkbook())
            {
                changed.Add(SanitizeContext.RefOf(frame));
            }
            else
            {
                context.Stays(category, "The chart could not be read, so its part and its workbook are kept as they are.", [SanitizeContext.RefOf(frame)]);
            }
        }

        if (changed.Count > 0)
        {
            context.Removed(category, changed, note: "The charts keep the values that they show. Their data can no longer be edited or updated through a workbook.");
        }
    }

    private static void RemoveControls(SanitizeContext context)
    {
        foreach (Slide slide in context.Presentation.Slides)
        {
            if (slide.ControlsOrNull is not { Count: > 0 } controls)
            {
                continue;
            }

            foreach (ActiveXControl control in controls.ToArray())
            {
                PictureFill? picture = control.Fallback;
                ShapeFrame place = control.Frame;
                _ = controls.Remove(control);
                if (HasImage(picture))
                {
                    slide.Shapes.Shapes.Add(new PictureFrame { Fill = picture!, Name = control.Name, DeclaredTransform = TransformOf(place) });
                }
            }

            context.Removed(SanitizeCategory.EmbeddedObjects, [SanitizeContext.RefOf(slide)]);
        }
    }

    // The objects that start something: programs, scripts and shortcuts, also when only a link leads to them.
    private static void RemovePrograms(SanitizeContext context)
    {
        const OleRiskFlags Runs = OleRiskFlags.Executable | OleRiskFlags.Script | OleRiskFlags.Shortcut;
        foreach (OleObjectRisk risk in SecurityRiskSummary.Create(context.Presentation).Objects)
        {
            if (((risk.Flags | ((risk.Flags & OleRiskFlags.NotFullyChecked) != 0 ? risk.Frame.FindRiskFlagsOfWholeData() : OleRiskFlags.None)) & Runs) != 0)
            {
                ReplaceByPicture(context, SanitizeCategory.OleExecutables, risk.Frame, risk.Frame.Preview);
            }
        }

        // A program that no object of the model shows is one of the parts that were kept.
        string[] hidden = [.. OlePackageChecks.FindProgramParts(context.Presentation, context.CancellationToken)];
        context.RemoveParts(SanitizeCategory.OleExecutables, hidden);
    }

    private static bool HasImage(PictureFill? fill)
    {
        return fill?.Blip.Image is not null;
    }

    private static DeclaredTransform TransformOf(ShapeFrame frame)
    {
        return new DeclaredTransform(
            new Primitives.Geometry.Point2D(frame.X, frame.Y),
            new Primitives.Geometry.Size2D(frame.Width, frame.Height),
            frame.Rotation == default ? null : frame.Rotation,
            frame.FlipHorizontal ? true : null,
            frame.FlipVertical ? true : null);
    }

    private static void ReplaceByPicture(SanitizeContext context, SanitizeCategory category, Shape shape, PictureFill? picture)
    {
        ElementRef reference = SanitizeContext.RefOf(shape);
        if (shape.ParentCollection is not { } shapes)
        {
            return;
        }

        if (HasImage(picture))
        {
            var frame = new PictureFrame
            {
                Name = shape.Name,
                AltText = shape.AltText,
                AltTextTitle = shape.AltTextTitle,
                IsHidden = shape.IsHidden,
                Fill = picture! with { Blip = picture.Blip with { Link = null } },
                DeclaredTransform = shape.Transform ?? TransformOf(shape.GetEffectiveFrame().Value),
            };
            shapes.ReplaceKeepingId(shape, frame);
            frame.CopyHyperlinksFrom(shape);
        }
        else
        {
            _ = shapes.Remove(shape);
            context.Stays(category, NoPreview, [reference]);
        }

        context.Removed(category, [reference]);
    }

    // ---- links -----------------------------------------------------------------------------------------------------------------------------

    private static void RemoveExternalLinks(SanitizeContext context)
    {
        var changed = new List<ElementRef>();
        foreach (HyperlinkUse use in HyperlinkChecks.UsesOf(context.Presentation).ToArray())
        {
            if (use.Value.Classify() is not (HyperlinkRisk.Internal or HyperlinkRisk.Macro))
            {
                changed.Add(SanitizeContext.RefOf(use.Container));
                HyperlinkQuery.SetSlot(use.Container, use.Trigger, null);
            }
        }

        List<LinkedImageEmbedder.Slot> slots = LinkedImageEmbedder.ListSlots(context.Presentation);
        changed.AddRange(slots.Select(static slot => SanitizeContext.RefOf(slot.Owner)));
        if (context.Options.LinkResolver is { } resolver)
        {
            _ = LinkedImageEmbedder.EmbedAsync(context.Presentation, slots, resolver, keepLink: false, null, context.CancellationToken).AsTask().GetAwaiter().GetResult();
        }

        foreach (LinkedImageEmbedder.Slot slot in slots)
        {
            // A picture that has only its link stays as an empty frame, so that the layout of the slide does not change.
            if (slot.Read() is PictureFill { Blip.Link: not null } fill)
            {
                slot.Write(fill with { Blip = fill.Blip with { Link = null } });
            }
        }

        foreach (Shape shape in context.AllPages().SelectMany(static page => page.Shapes.Descendants()).ToArray())
        {
            switch (shape)
            {
                case OleObjectFrame { Source: LinkedOle } linked:
                    ReplaceByPicture(context, SanitizeCategory.ExternalLinks, linked, linked.Preview);
                    break;
                case MediaFrame { Source: LinkedMedia } media:
                    ReplaceByPicture(context, SanitizeCategory.ExternalLinks, media, media.Fill);
                    break;
            }
        }

        if (changed.Count > 0)
        {
            context.Removed(SanitizeCategory.ExternalLinks, changed);
        }

        RemoveWorkbooks(context, SanitizeCategory.ExternalLinks, ChartDataSourceKind.ExternalWorkbook);

        // What is left belongs to charts that could not be read, to pictures inside text or effects, and to parts that were kept as they are.
        ExternalResourceInfo[] rest = [.. context.Presentation.GetExternalResources()];
        if (rest.Length > 0)
        {
            context.Stays(
                SanitizeCategory.ExternalLinks,
                "A link of a chart that could not be read, of a picture inside text or effects, or of a kept part cannot be removed.",
                [.. rest.Select(static item => ElementRef.TryParse(item.OwnerRef, out ElementRef? owner) ? owner : null).OfType<ElementRef>()],
                [.. rest.Select(static item => item.SourcePartName).OfType<string>()]);
        }
    }

    // The links that the security scan reports: scripts, files, programs, and a text that shows another domain.
    private static void RemoveUnsafeLinks(SanitizeContext context)
    {
        HyperlinkUse[] unsafeUses = [.. HyperlinkChecks.UsesOf(context.Presentation).Where(static use => HyperlinkChecks.UnsafeSchemeOf(use.Value) is not null)];
        HyperlinkUse[] deceptive = [.. HyperlinkChecks.UsesOf(context.Presentation).Where(static use => HyperlinkChecks.FindDeceptiveHosts(use) is not null).SelectMany(HyperlinkChecks.RunsOf)];
        ElementRef[] refs = [.. unsafeUses.Concat(deceptive).Select(static use => SanitizeContext.RefOf(use.Container))];
        foreach (HyperlinkUse use in unsafeUses.Concat(deceptive))
        {
            HyperlinkQuery.SetSlot(use.Container, use.Trigger, null);
        }

        if (refs.Length > 0)
        {
            context.Removed(SanitizeCategory.UnsafeLinks, refs);
        }

        string[] parts = [.. context.Presentation.GetExternalResources()
            .Where(static item => item is { IsHyperlink: true, SourcePartName: not null } && LinkAddress.IsScriptOrFile(LinkAddress.SchemeOf(item.Target)))
            .Select(static item => item.SourcePartName!)];
        if (parts.Length > 0)
        {
            context.Stays(SanitizeCategory.UnsafeLinks, "A link of a part that is kept as it is cannot be removed.", null, parts);
        }
    }

    // ---- macros ----------------------------------------------------------------------------------------------------------------------------

    // The file is saved without macros; its extension and content type are those of the format that the caller saves in.
    private static void RemoveMacros(SanitizeContext context)
    {
        if (context.Presentation.IsVbaProjectLoaded || context.Presentation.VbaProject is not null)
        {
            context.Presentation.DetachVbaProject();
            context.Removed(SanitizeCategory.Macros);
        }

        MetadataRemovers.RemoveInspectedParts(context, SanitizeCategory.Macros, InspectionCategory.Macros);
        HyperlinkUse[] uses = [.. HyperlinkChecks.UsesOf(context.Presentation).Where(static use => use.Value.ActionType == HyperlinkActionType.Macro)];
        ElementRef[] refs = [.. uses.Select(static use => SanitizeContext.RefOf(use.Container))];
        foreach (HyperlinkUse use in uses)
        {
            HyperlinkQuery.SetSlot(use.Container, use.Trigger, null);
        }

        if (refs.Length > 0)
        {
            context.Removed(SanitizeCategory.Macros, refs);
        }
    }

    // ---- recordings and timings ------------------------------------------------------------------------------------------------------------

    private static void RemoveRecordings(SanitizeContext context)
    {
        foreach (Slide slide in context.Presentation.Slides)
        {
            ElementRef page = SanitizeContext.RefOf(slide);
            bool found = false;
            if (slide.Transition is { AdvanceAfter: not null } transition)
            {
                transition.AdvanceAfter = null;
                found = true;
            }

            foreach (MediaFrame narration in slide.Shapes.Descendants().OfType<MediaFrame>().Where(static frame => frame.IsNarration).ToArray())
            {
                found |= SanitizeContext.Remove(narration);
            }

            if (found)
            {
                context.Removed(SanitizeCategory.RecordingsAndTimings, [page]);
            }

            if (SlideTiming.Of(slide)?.RootOrNull is { } root && EffectNodes.NodesOf(root).Any(static node => node is MediaTimeNode { IsNarration: true }))
            {
                context.Stays(SanitizeCategory.RecordingsAndTimings, "The timing of the slide names a narration that no shape plays.", [page]);
            }
        }

        foreach (PreservedItem item in context.PreservedItems())
        {
            if (PackageDetectors.RecordingKindOf(item.Payload) is not null && item.Owner.PreservedOrNull is { } content && content.Remove(item.Payload))
            {
                context.Removed(SanitizeCategory.RecordingsAndTimings, [item.OwnerRef ?? ElementRef.Deck], bytes: item.Bytes);
            }
        }
    }

    // ---- fonts, masters and layouts --------------------------------------------------------------------------------------------------------

    private static void RemoveFonts(SanitizeContext context)
    {
        InspectionFinding[] before = [.. context.Inspect(InspectionCategory.EmbeddedFonts)];
        PresentationFonts fonts = context.Presentation.Fonts;
        foreach (string typeface in fonts.EmbeddedFonts.Select(static font => font.Typeface).ToArray())
        {
            _ = fonts.RemoveEmbeddedFont(typeface);
        }

        foreach (InspectionFinding finding in before)
        {
            context.Removed(SanitizeCategory.EmbeddedFonts, finding.Refs, finding.PartNames, finding.Bytes ?? 0);
        }

        MetadataRemovers.RemoveInspectedParts(context, SanitizeCategory.EmbeddedFonts, InspectionCategory.EmbeddedFonts);
    }

    private static void RemoveUnusedMasters(SanitizeContext context)
    {
        MasterCollection masters = context.Presentation.Masters;
        SlideMaster[] unused = [.. masters.FindUnused(ignorePreserve: true).Where(master => !ReferenceEquals(master, masters[0]))];
        ElementRef[] refs = [.. unused.Select(SanitizeContext.RefOf)];
        foreach (SlideMaster master in unused)
        {
            masters.Remove(master);
        }

        if (refs.Length > 0)
        {
            context.Removed(SanitizeCategory.UnusedMasters, refs);
        }
    }

    // Every master keeps one layout, because PowerPoint needs one to add a slide.
    private static void RemoveUnusedLayouts(SanitizeContext context)
    {
        foreach (SlideMaster master in context.Presentation.Masters)
        {
            List<SlideLayout> unused = [.. master.Layouts.Where(static layout => layout.DependentSlides.Count == 0)];
            if (ReferenceEquals(master, context.Presentation.Masters[0]) && master.Layouts.Count > 0)
            {
                // The first layout is the one of new slides; the inspector does not list it either.
                _ = unused.Remove(master.Layouts[0]);
            }

            if (unused.Count > 0 && unused.Count == master.Layouts.Count)
            {
                context.Stays(SanitizeCategory.UnusedLayouts, "A master keeps one layout.", [SanitizeContext.RefOf(unused[0])]);
                unused.RemoveAt(0);
            }

            ElementRef[] refs = [.. unused.Select(SanitizeContext.RefOf)];
            foreach (SlideLayout layout in unused)
            {
                master.Layouts.Remove(layout);
            }

            if (refs.Length > 0)
            {
                context.Removed(SanitizeCategory.UnusedLayouts, refs);
            }
        }
    }
}
