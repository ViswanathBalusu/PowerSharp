// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Media;
using PowerSharp.AgentInterface.Operations.Objects;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Media;

/// <summary>
/// The lint rules of media and objects, PSL1501 to PSL1510 (spec 15 section 12.5, FR-MED-450). They only read: no link is followed, and no
/// embedded object is opened or run. A finding suggests operations only where they can be written without new content.
/// </summary>
internal sealed class MediaLintModule : ILintRuleModule
{
    internal static MediaLintModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new MediaLintModule());

    public string Name => "media";

    public IReadOnlyList<ILintRule> Rules { get; } =
    [
        new ShapeRule("PSL1501", CheckCaptions),
        new ShapeRule("PSL1502", CheckLocalLink),
        new ShapeRule("PSL1503", CheckFormat),
        new ShapeRule("PSL1504", CheckPoster),
        new ShapeRule("PSL1505", CheckSize, new LintThreshold("maxMegabytes", 100, 1, 1_000_000, "The largest embedded media that is not reported, in megabytes of 1,048,576 bytes.")),
        new ControlRule(),
        new ShapeRule("PSL1507", CheckOlePreview),
        new ShapeRule("PSL1508", CheckZoomTargets),
        new ShapeRule("PSL1509", CheckModelPoster),
        new ShapeRule("PSL1510", CheckTrimAndBookmarks),
    ];

    private static void CheckCaptions(LintContext context, Shape shape, ElementRef target)
    {
        if (shape is VideoFrame { Captions.Count: 0 })
        {
            // A track cannot be made up; only a generator of the host writes one.
            context.Report(
                target,
                suggestedOps: context.Presentation.CaptionGenerator is null
                    ? null
                    : [new GenerateCaptionsOperation { Target = target.ToString(), Label = "Captions" }]);
        }
    }

    private static void CheckLocalLink(LintContext context, Shape shape, ElementRef target)
    {
        Uri? link = shape switch
        {
            MediaFrame { Source: LinkedMedia media } => media.Target,
            OleObjectFrame { Source: LinkedOle ole } => ole.Target,
            _ => null,
        };
        if (link is not null && IsLocalPath(link.OriginalString))
        {
            context.Report(target);
        }
    }

    // An absolute path of a drive or of a file system root, a UNC path, or a file: URI.
    private static bool IsLocalPath(string link)
    {
        return link.StartsWith('/') || link.StartsWith('\\')
            || (link.Length >= 3 && char.IsAsciiLetter(link[0]) && link[1] == ':' && link[2] is '\\' or '/')
            || link.StartsWith("file:", StringComparison.OrdinalIgnoreCase);
    }

    private static void CheckFormat(LintContext context, Shape shape, ElementRef target)
    {
        if (shape is not MediaFrame frame)
        {
            return;
        }

        string? format = frame.Source switch
        {
            EmbeddedMedia embedded => LimitedFormat(embedded.Asset.ContentType, embedded.Asset.FileExtension),
            EmbeddedWave wave => LimitedFormat(wave.Asset.ContentType, wave.Asset.FileExtension),
            LinkedMedia linked => LimitedFormat(null, System.IO.Path.GetExtension(linked.Target.OriginalString)),
            _ => null,
        };
        if (format is not null)
        {
            context.Report(target, "The format is {format}.", [new LintValue("format", format)]);
        }
    }

    private static string? LimitedFormat(string? contentType, string? extension)
    {
        return (contentType?.ToUpperInvariant(), extension?.TrimStart('.').ToUpperInvariant()) switch
        {
            ("VIDEO/X-MS-WMV", _) or (_, "WMV") => "WMV",
            ("AUDIO/X-MS-WMA", _) or (_, "WMA") => "WMA",
            ("VIDEO/X-MSVIDEO" or "VIDEO/AVI", _) or (_, "AVI") => "AVI",
            ("AUDIO/MIDI" or "AUDIO/MID" or "AUDIO/X-MIDI", _) or (_, "MID" or "MIDI") => "MIDI",
            ("VIDEO/QUICKTIME", _) or (_, "MOV" or "QT") => "QuickTime",
            _ => null,
        };
    }

    private static void CheckPoster(LintContext context, Shape shape, ElementRef target)
    {
        if (shape is VideoFrame { RendersPlaceholder: true })
        {
            context.Report(target);
        }
    }

    private static void CheckSize(LintContext context, Shape shape, ElementRef target)
    {
        MediaAsset? asset = shape switch
        {
            MediaFrame { Source: EmbeddedMedia embedded } => embedded.Asset,
            MediaFrame { Source: EmbeddedWave wave } => wave.Asset,
            _ => null,
        };
        if (asset is not null && asset.Length > context.GetThreshold("maxMegabytes") * 1024 * 1024)
        {
            context.Report(target, "The media has {bytes} bytes.", [new LintValue("bytes", asset.Length)]);
        }
    }

    private static void CheckOlePreview(LintContext context, Shape shape, ElementRef target)
    {
        if (shape is OleObjectFrame { DisplayAsIcon: false } ole && ole.Preview is null or { Blip: { Image: null, Link: null } })
        {
            context.Report(target, suggestedOps: [new SetOleDisplayOperation { Target = target.ToString(), DisplayAsIcon = true }]);
        }
    }

    private static void CheckZoomTargets(LintContext context, Shape shape, ElementRef target)
    {
        switch (shape)
        {
            case SlideZoomFrame zoom when zoom.IsStale || zoom.Target.Hidden:
                Report(context, target, null, SlideFor(context), null);
                break;
            case SectionZoomFrame zoom when zoom.IsStale || IsHidden(zoom.Target):
                Report(context, target, null, null, SectionFor(context, []));
                break;
            case SummaryZoomFrame summary:
                for (int i = 0; i < summary.Items.Count; i++)
                {
                    SummaryZoomItem item = summary.Items[i];
                    if (item.IsStale || IsHidden(item.Target))
                    {
                        Report(context, target, i, null, SectionFor(context, [.. summary.Items.Select(static other => other.Target)]));
                    }
                }

                break;
            default:
                break;
        }
    }

    private static void Report(LintContext context, ElementRef target, int? item, ElementRef? slide, ElementRef? section)
    {
        context.Report(
            target,
            suggestedOps: slide is null && section is null
                ? null
                : [new SetZoomTargetOperation { Target = target.ToString(), Item = item, Slide = slide?.ToString(), Section = section?.ToString() }]);
    }

    private static bool IsHidden(Section section)
    {
        return section.Slides.All(static slide => slide.Hidden);
    }

    private static ElementRef? SlideFor(LintContext context)
    {
        Slide? other = context.Presentation.Slides.FirstOrDefault(slide => !slide.Hidden && !ReferenceEquals(slide, context.Slide));
        return other is not null && ElementRef.TryOf(other, out ElementRef? reference) ? reference : null;
    }

    private static ElementRef? SectionFor(LintContext context, Section[] taken)
    {
        Section? other = context.Presentation.Sections.FirstOrDefault(section => !IsHidden(section) && Array.IndexOf(taken, section) < 0);
        return other is not null && ElementRef.TryOf(other, out ElementRef? reference) ? reference : null;
    }

    private static void CheckModelPoster(LintContext context, Shape shape, ElementRef target)
    {
        if (shape is Model3DFrame model && (model.IsPosterStale || model.Poster is null or { Blip: { Image: null, Link: null } }))
        {
            context.Report(target);
        }
    }

    private static void CheckTrimAndBookmarks(LintContext context, Shape shape, ElementRef target)
    {
        if (shape is not MediaFrame frame)
        {
            return;
        }

        MediaTrim trim = frame.Trim;
        TimeSpan? duration = MediaTargets.DurationOf(frame);
        TimeSpan? end = duration - trim.End;
        var operations = new List<DeckOperation>(2);
        bool isShort = trim != default && end - trim.Start < TimeSpan.FromSeconds(1);
        if (isShort)
        {
            operations.Add(new SetMediaTrimOperation { Target = target.ToString(), Start = 0, End = 0 });
            (trim, end) = (default, duration);
        }

        MediaBookmark[] inside = [.. frame.Bookmarks.Where(bookmark => bookmark.Time >= trim.Start && !(bookmark.Time > end))];
        if (inside.Length < frame.Bookmarks.Count)
        {
            operations.Add(new SetMediaBookmarksOperation
            {
                Target = target.ToString(),
                Bookmarks = [.. inside.Select(static bookmark => new MediaBookmarkJson { Name = bookmark.Name, Time = (long)bookmark.Time.TotalMilliseconds })],
            });
        }

        if (operations.Count > 0)
        {
            context.Report(target, suggestedOps: operations);
        }
    }

    // A rule over the shapes of a slide, groups included.
    private sealed class ShapeRule(string id, Action<LintContext, Shape, ElementRef> check, params LintThreshold[] thresholds) : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new(id, LintRuleTarget.Slide, thresholds);

        public void Check(LintContext context)
        {
            Walk(context, context.Slide.Shapes.Shapes);
        }

        private void Walk(LintContext context, ShapeCollection shapes)
        {
            foreach (Shape shape in shapes)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                if (shape is GroupShape group)
                {
                    Walk(context, group.Shapes);
                }
                else if (!shape.IsHidden && ElementRef.TryOf(shape, out ElementRef? reference))
                {
                    check(context, shape, reference);
                }
            }
        }
    }

    // PSL1506: the controls of a slide are not in its shape tree.
    private sealed class ControlRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1506", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            if (context.Slide.ControlsOrNull is not { Count: > 0 } controls || !ElementRef.TryOf(context.Slide, out ElementRef? slide))
            {
                return;
            }

            for (int i = 0; i < controls.Count; i++)
            {
                ElementRef target = slide.Append(RefStep.WithId(RefStepKind.Control, (uint)i + 1));
                context.Report(target, suggestedOps: [new DeleteElementOperation { Targets = [target.ToString()] }]);
            }
        }
    }
}
