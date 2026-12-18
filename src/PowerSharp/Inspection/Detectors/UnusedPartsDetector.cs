// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Inspection.Detectors;

/// <summary>Gives the slide layout that a slide is based on, or <see langword="null"/> when it has none.</summary>
/// <param name="slide">The slide.</param>
/// <returns>The layout.</returns>
internal delegate SlideLayout? SlideLayoutResolver(Slide slide);

/// <summary>Gives the package part that a master or layout was read from, with its size in the package directory.</summary>
/// <param name="page">The master or layout.</param>
/// <returns>The part, or <see langword="null"/> when the page has no source part (it was made in memory).</returns>
internal delegate PartLocation? PartLocator(SlideBase page);

/// <summary>The name and size of a package part.</summary>
/// <param name="PartName">The part name, as the package layer writes it.</param>
/// <param name="Bytes">The size in bytes from the package directory, or <see langword="null"/> when the directory does not give one.</param>
internal readonly record struct PartLocation(string PartName, long? Bytes);

/// <summary>
/// Finds what a deck keeps without using it (spec 40 FR-ENH-080): slide masters that no used layout belongs to, slide layouts that no slide uses and
/// media parts that nothing refers to.
/// </summary>
/// <remarks>
/// <para>
/// <b>Masters and layouts</b> come from the model. A layout is used when a slide is based on it; a master is used when one of its layouts is. The first
/// master of the presentation and its first layout are never reported, whatever the slides use (the default design that a new slide falls back to).
/// A master or layout is one finding with its ref, a count of 1 and, when the caller gives a <see cref="PartLocator"/>, the name and size of its part.
/// A master that is unused has unused layouts too, and both are reported, each in its own category, because a sanitize removes layouts first.
/// </para>
/// <para>
/// <b>Media</b> come from the directory of the package (<c>package</c>): a part of a media kind (image, audio, video or a Microsoft media file, or a
/// part under <c>/ppt/media/</c>) that no relationship of the package or of any part leads to. It is one finding with the part names, their count and
/// the sum of their sizes. The directory is read and no payload is: sizes come from the directory and only relationships parts are opened. A media part
/// that a relationship leads to but that no element of the owner uses cannot be told from the directory; that check belongs to the picture and media
/// models. Without a package no media finding is made.
/// </para>
/// <para>
/// <b>Slide to layout.</b> The model has no binding from a slide to its layout yet (spec 07 FR-DOM-028, T07.09.01). Until it has, the detector cannot
/// know which layouts are used, so it reports no master and no layout rather than calling used ones unused; a caller that knows the binding passes it
/// as <c>layoutOf</c>, and <see cref="DefaultLayoutResolver"/> is the one place to change when the model gets it.
/// </para>
/// </remarks>
internal static class UnusedPartsDetector
{
    private const string MediaFolder = "/ppt/media/";
    private const string DocumentPropertiesFolder = "/docProps/";

    // The model has no slide-to-layout binding yet (T07.09.01). When Slide gets one, return it here and every caller is correct.
    private static SlideLayoutResolver? DefaultLayoutResolver => null;

    /// <summary>
    /// Finds the unused masters, layouts and media of a deck. Only the unused categories of <paramref name="options"/> are inspected.
    /// </summary>
    /// <param name="presentation">The deck.</param>
    /// <param name="options">The options; only <see cref="InspectionOptions.Categories"/> is used.</param>
    /// <returns>The findings; empty when nothing is found, which is always the case until the model binds slides to layouts and a package is given.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    internal static IReadOnlyList<InspectionFinding> Detect(Presentation presentation, InspectionOptions options)
    {
        return Detect(presentation, options, null, null, null);
    }

    /// <summary>The categories that <see cref="Detect(Presentation, InspectionOptions)"/> can report.</summary>
    internal static IReadOnlyList<InspectionCategory> Categories { get; } =
    [
        InspectionCategory.UnusedMasters,
        InspectionCategory.UnusedLayouts,
        InspectionCategory.UnusedMedia,
    ];

    /// <summary>
    /// Finds the unused masters, layouts and media of a deck with what the caller knows beyond the model: the layout of every slide, the part of
    /// every master and layout, and the open package.
    /// </summary>
    /// <param name="presentation">The deck.</param>
    /// <param name="options">The options; only <see cref="InspectionOptions.Categories"/> is used.</param>
    /// <param name="layoutOf">The layout of a slide, or <see langword="null"/> for the model's own binding (none yet: no master and no layout is reported).</param>
    /// <param name="locate">Finds the part and size of a master or layout, or <see langword="null"/> to report them without a part name and size.</param>
    /// <param name="package">The open package, for the unused media, or <see langword="null"/> for no media finding. No payload is read from it.</param>
    /// <returns>The findings: unused masters, then unused layouts, then unused media; empty when nothing is found.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    internal static IReadOnlyList<InspectionFinding> Detect(
        Presentation presentation,
        InspectionOptions options,
        SlideLayoutResolver? layoutOf,
        PartLocator? locate,
        OpcPackage? package)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        var wanted = new HashSet<InspectionCategory>(options.Categories);
        var findings = new List<InspectionFinding>();

        bool wantMasters = wanted.Contains(InspectionCategory.UnusedMasters);
        bool wantLayouts = wanted.Contains(InspectionCategory.UnusedLayouts);
        SlideLayoutResolver? resolver = layoutOf ?? DefaultLayoutResolver;
        if ((wantMasters || wantLayouts) && resolver is not null)
        {
            DetectMastersAndLayouts(presentation, resolver, locate, wantMasters, wantLayouts, findings);
        }

        if (package is not null && wanted.Contains(InspectionCategory.UnusedMedia))
        {
            DetectMedia(package, findings);
        }

        return findings;
    }

    /// <summary>Makes a locator that gives the part and size of a master or layout from what a load recorded.</summary>
    /// <param name="tracker">The source parts of the load.</param>
    /// <param name="package">The package the presentation was read from.</param>
    /// <returns>The locator.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static PartLocator CreateLocator(SourcePartTracker tracker, OpcPackage package)
    {
        ArgumentNullException.ThrowIfNull(tracker);
        ArgumentNullException.ThrowIfNull(package);
        return page => tracker.TryGetSourcePart(page, out PartName name) ? new PartLocation(name.Value, package.GetPart(name)?.Length) : null;
    }

    private static void DetectMastersAndLayouts(
        Presentation presentation,
        SlideLayoutResolver layoutOf,
        PartLocator? locate,
        bool wantMasters,
        bool wantLayouts,
        List<InspectionFinding> findings)
    {
        var used = new HashSet<SlideLayout>(ReferenceEqualityComparer.Instance);
        foreach (Slide slide in presentation.Slides)
        {
            if (layoutOf(slide) is { } layout)
            {
                used.Add(layout);
            }
        }

        SlideMaster? defaultMaster = presentation.Masters.Count > 0 ? presentation.Masters[0] : null;
        SlideLayout? defaultLayout = defaultMaster is { Layouts.Count: > 0 } ? defaultMaster.Layouts[0] : null;
        var masterFindings = new List<InspectionFinding>();
        var layoutFindings = new List<InspectionFinding>();
        foreach (SlideMaster master in presentation.Masters)
        {
            bool masterUsed = false;
            foreach (SlideLayout layout in master.Layouts)
            {
                if (used.Contains(layout))
                {
                    masterUsed = true;
                }
                else if (wantLayouts && !ReferenceEquals(layout, defaultLayout))
                {
                    layoutFindings.Add(CreateFinding(InspectionCategory.UnusedLayouts, layout, locate, null));
                }
            }

            if (wantMasters && !masterUsed && !ReferenceEquals(master, defaultMaster))
            {
                string detail = string.Create(CultureInfo.InvariantCulture, $"Layouts: {master.Layouts.Count}");
                masterFindings.Add(CreateFinding(InspectionCategory.UnusedMasters, master, locate, detail));
            }
        }

        findings.AddRange(masterFindings);
        findings.AddRange(layoutFindings);
    }

    private static InspectionFinding CreateFinding(InspectionCategory category, SlideBase page, PartLocator? locate, string? detail)
    {
        ElementRef? reference = ElementRef.TryOf(page, out ElementRef? pageRef) ? pageRef : null;
        PartLocation? location = locate?.Invoke(page);
        return new InspectionFinding(
            category,
            1,
            refs: reference is null ? null : [reference],
            partNames: location is { } found ? [found.PartName] : null,
            bytes: location?.Bytes,
            detail: detail);
    }

    // A part of a media kind that no relationship leads to. Package relationships count (the thumbnail and the like), and so do relationships of parts
    // that are themselves unreachable: a part that anything refers to is not unreferenced.
    private static void DetectMedia(OpcPackage package, List<InspectionFinding> findings)
    {
        var referenced = new HashSet<string>(StringComparer.Ordinal);
        foreach (Relationship relationship in package.Relationships)
        {
            NoteTarget(relationship, referenced);
        }

        foreach (OpcPart part in package.Parts)
        {
            foreach (Relationship relationship in part.Relationships)
            {
                NoteTarget(relationship, referenced);
            }
        }

        var names = new List<string>();
        var kinds = new SortedDictionary<string, long>(StringComparer.Ordinal);
        long bytes = 0;
        bool anySize = false;
        foreach (OpcPart part in package.Parts)
        {
            string name = part.Name.Value;
            string? kindName = MediaKindOf(part.ContentType, name);
            if (kindName is null || referenced.Contains(name))
            {
                continue;
            }

            names.Add(name);
            kinds[kindName] = kinds.GetValueOrDefault(kindName) + 1;
            if (part.Length is long size)
            {
                bytes += size;
                anySize = true;
            }
        }

        if (names.Count > 0)
        {
            findings.Add(new InspectionFinding(
                InspectionCategory.UnusedMedia,
                names.Count,
                partNames: names,
                bytes: anySize ? bytes : null,
                detail: FormatCounts(kinds)));
        }
    }

    private static void NoteTarget(Relationship relationship, HashSet<string> referenced)
    {
        if (relationship.TargetMode == TargetMode.Internal && relationship.ResolvedTarget is { } target)
        {
            referenced.Add(target.Value);
        }
    }

    // The display name of the media kind of a part, or null when the part is not media. The document-level parts under /docProps (the thumbnail) are
    // the Thumbnails category and never media.
    private static string? MediaKindOf(string contentType, string name)
    {
        if (name.StartsWith(DocumentPropertiesFolder, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (PptxPartTable.TryGetByContentType(contentType, out PptxPartRow? row) && row.Kind is PartKind.Image or PartKind.Audio or PartKind.Video or PartKind.MediaFile)
        {
            return row.DisplayName;
        }

        return name.StartsWith(MediaFolder, StringComparison.OrdinalIgnoreCase) ? PptxPartTable.Get(PartKind.MediaFile).DisplayName : null;
    }

    private static string FormatCounts(SortedDictionary<string, long> counts)
    {
        var text = new StringBuilder();
        foreach ((string name, long count) in counts)
        {
            if (text.Length > 0)
            {
                text.Append(", ");
            }

            text.Append(name).Append(" x").Append(count.ToString(CultureInfo.InvariantCulture));
        }

        return text.ToString();
    }
}
