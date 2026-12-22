// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Pptx.Themes;

/// <summary>
/// Reads and writes the theme override part of a slide, a slide layout or a notes slide (<c>a:themeOverride</c>, ECMA-376 Part 1 section 20.1.6.10; spec 08 sections 3.3 and
/// 5.2, SR-THM-020, SR-THM-021, FR-THM-101, FR-THM-102; spec 21 section 5): the part that the page relates to with the <c>themeOverride</c> relationship, and the relationship
/// itself.
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> <see cref="ReadForPage"/> finds the <c>themeOverride</c> relationship of a page part, reads its part with <see cref="ThemePartReader.ReadOverride"/> and gives
/// the override to the page (<c>Slide.ThemeOverride</c>, <c>SlideLayout.ThemeOverride</c>, <c>NotesSlide.ThemeOverride</c>). Each of colors, fonts and formats is present or
/// not as the part has it, so a partial override reads as a partial override. The first such relationship of a page is the page's override; a second one is not modelled, and the
/// load keeps it as a preserved link (<see cref="ThemePartSources.IsRead"/>).
/// </para>
/// <para>
/// <b>Overrides that cannot be read (SR-THM-021).</b> A part that is not well-formed, or whose root is not <c>a:themeOverride</c>, leaves the page without an override, is
/// reported with <c>PS0806</c> (warning, with the position of the failure when there is one) and is remembered as unusable (<see cref="ThemePartSources.IsUnusable"/>): the
/// load treats the relationship to it as unmodelled, so the part is preserved as it was read, with its relationships, and is ignored when colors and fonts are resolved. The
/// part is scanned to its end before it is read, so that a damaged part never leaves a half-read override. No repair of the catalog of spec 21 section 6.10 is reported besides
/// <c>PS0806</c> for a part that is not well-formed (PS2103 would repeat the same fact); a part with another root element has its <c>PS2108</c> from the reader.
/// </para>
/// <para>
/// <b>Writing.</b> <see cref="Plan"/> plans the part of one override. A page without an override, and an override that <see cref="ThemeOverride.IsEmpty"/>, get no part and no
/// relationship (FR-THM-102): the planner then drops the part that was loaded. Otherwise the part is the loaded one, under its name and as a copy while nothing changed, or a new
/// <c>/ppt/theme/themeOverride{n}.xml</c> for an override that was not read from a part and for one that shares its part with an earlier page. The content is written by
/// <see cref="ThemePartWriter.WriteOverride"/>: the schemes that the override has, in the order <c>a:clrScheme</c>, <c>a:fontScheme</c>, <c>a:fmtScheme</c>. The relationships of a
/// loaded part are kept for the identifiers that the content still refers to and dropped otherwise (<see cref="ThemeRelationshipReferences"/>). <see cref="PlanRelationships"/>
/// gives the page part its relationship to the planned part.
/// </para>
/// </remarks>
internal static class ThemeOverridePartMapper
{
    private static readonly string s_overrideRelationshipType = PptxPartTable.Get(PartKind.ThemeOverride).RelationshipTypes[0];
    private static readonly string s_contentType = PptxPartTable.Get(PartKind.ThemeOverride).WriteContentType!;

    /// <summary>Reads the theme override of a page and gives it to the page.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="page">The slide, slide layout or notes slide.</param>
    /// <param name="pagePart">The part of the page, as a node of the part graph, whose relationships lead to the override part.</param>
    /// <param name="sources">What the load remembers about theme parts; it receives the record of the override that was read, or of the part that could not be read.</param>
    /// <param name="tracker">The tracker of the source parts, which registers the override with its part, or <see langword="null"/>.</param>
    /// <param name="report">The report of the load, or <see langword="null"/>.</param>
    /// <param name="images">The image reader and the presentation of the load, or <see langword="null"/>; with it the targets of the relationships of the part are recorded on the override (<see cref="ThemeRelationshipWiring.Capture"/>).</param>
    /// <returns>The override that was given to the page, or <see langword="null"/> when the page has no override relationship or the part cannot be used (<c>PS0806</c>).</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="tracker"/> and <paramref name="report"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="page"/> is not a slide, a slide layout or a notes slide.</exception>
    /// <exception cref="CorruptDocumentException">A repair under <see cref="RepairPolicy.Strict"/> (PS0806).</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of the operation was exceeded.</exception>
    public static ThemeOverride? ReadForPage(
        PptxReadContext context,
        SlideBase page,
        PartGraphNode pagePart,
        ThemePartSources sources,
        SourcePartTracker? tracker = null,
        LoadReportBuilder? report = null,
        ThemeImages? images = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(pagePart);
        ArgumentNullException.ThrowIfNull(sources);
        CheckPage(page);
        PartGraphNode? node = CommonSlideDataMapper.FindRelated(pagePart, PartKind.ThemeOverride);
        if (node is null)
        {
            return null;
        }

        ThemeOverride? themeOverride = Read(context, node, sources, tracker, report, images);
        if (themeOverride is not null)
        {
            SetOverride(page, themeOverride);
        }

        return themeOverride;
    }

    /// <summary>Reads a theme override part (SR-THM-020, SR-THM-021).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="part">The override part.</param>
    /// <param name="sources">What the load remembers about theme parts.</param>
    /// <param name="tracker">The tracker of the source parts, or <see langword="null"/>.</param>
    /// <param name="report">The report of the load, or <see langword="null"/>.</param>
    /// <param name="images">The image reader and the presentation of the load, or <see langword="null"/>; with it the targets of the relationships of the part are recorded on the override (<see cref="ThemeRelationshipWiring.Capture"/>).</param>
    /// <returns>The override, which has no owner; <see langword="null"/> when the part cannot be used, with <c>PS0806</c>.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="tracker"/> and <paramref name="report"/> is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">A repair under <see cref="RepairPolicy.Strict"/> (PS0806).</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of the operation was exceeded.</exception>
    public static ThemeOverride? Read(
        PptxReadContext context,
        PartGraphNode part,
        ThemePartSources sources,
        SourcePartTracker? tracker = null,
        LoadReportBuilder? report = null,
        ThemeImages? images = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(sources);
        PartName name = part.Name;
        if (sources.IsUnusable(name))
        {
            // Another page related to the same part, which was reported when it was first found.
            return null;
        }

        ThemeOverride? themeOverride = ThemePartWiring.ScanThenRead(
            context,
            part,
            reader => ThemePartReader.ReadOverride(context, reader, report),
            out int? line,
            out int? column,
            out _);
        if (themeOverride is null)
        {
            sources.RecordUnusable(name);
            context.Scope.Diagnostics.Report(DiagnosticDescriptors.ThemeOverrideIgnored, new DiagnosticLocation(PartName: name.Value, Line: line, Column: column));
            return null;
        }

        if (images is not null)
        {
            ThemeRelationshipWiring.Capture(ThemeNodes.Of(themeOverride), part, images, sources);
            ThemeRelationshipTargets.Attach(images.Presentation, ThemeNodes.Of(themeOverride));
        }

        _ = sources.Record(themeOverride, name, [.. part.Part.Relationships]);
        if (tracker is not null && tracker.TryGetPart(name, out _))
        {
            tracker.Register(themeOverride, name);
        }

        return themeOverride;
    }

    /// <summary>
    /// Plans the part of the theme override of a page (FR-THM-102, SR-THM-020): no part for a page without an override or for an override that is empty; otherwise the part with
    /// the name and the source of the part the override was read from, or a new one, and the writer of its content.
    /// </summary>
    /// <param name="themeOverride">The override of the page, or <see langword="null"/>.</param>
    /// <param name="names">The names of the save; the loaded names are reserved in it already. A new part takes the next free <c>/ppt/theme/themeOverride{n}.xml</c>.</param>
    /// <param name="sources">What the load read, or <see langword="null"/> for a presentation that was not loaded from a package.</param>
    /// <param name="images">The writer of the image parts of the save, or <see langword="null"/>; with it an override that came from another part gets relationships of its own to its pictures (<see cref="ThemeRelationshipWiring.Plan"/>).</param>
    /// <returns>The part with the writer of its content, or <see langword="null"/> when the page gets no override part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="names"/> is <see langword="null"/>.</exception>
    public static CustomDataPartContent? Plan(ThemeOverride? themeOverride, PartNameAllocator names, ThemePartSources? sources, ImagePartWriter? images = null)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (themeOverride is null || themeOverride.IsEmpty)
        {
            return null;
        }

        LoadedThemePart? found = null;
        _ = sources?.TryGet(themeOverride, out found);

        // A part that an earlier page owns is not taken again: this override is saved with a part of its own.
        LoadedThemePart? owner = found is { Shared: false } ? found : null;
        PartName name;
        if (owner is not null)
        {
            _ = names.Reserve(owner.Part);
            name = owner.Part;
        }
        else
        {
            name = names.Allocate(PartKind.ThemeOverride);
        }

        ThemeRelationshipPlan relationships = ThemeRelationshipWiring.Plan(
            [.. ThemeNodes.Of(themeOverride)],
            ThemeRelationshipReferences.Of(themeOverride),
            found,
            sources,
            images,
            ThemeRelationshipTargets.PresentationOf(themeOverride));
        var part = new PlannedPart(name, s_contentType, relationships.Relationships) { Source = relationships.KeepsSource ? owner?.Part : null };
        string partName = name.Value;
        Func<string, string?>? relationshipIds = relationships.RelationshipIds;
        return new CustomDataPartContent(
            new PartPlanEntry(part, PartKind.ThemeOverride),
            (output, scope, conformance) => WritePart(themeOverride, output, scope, partName, conformance, relationshipIds));
    }

    /// <summary>Writes a theme override part: <c>a:themeOverride</c> with the schemes that the override has, in schema order (SR-THM-020).</summary>
    /// <param name="themeOverride">The override.</param>
    /// <param name="output">The stream of the part; it stays open.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <param name="partName">The name of the part, for diagnostics.</param>
    /// <param name="conformance">The conformance class of the save; not <see cref="OoxmlConformance.AsLoaded"/>.</param>
    /// <param name="relationshipIds">Maps a relationship identifier as read to the identifier in the saved part, or gives <see langword="null"/> to keep it; <see langword="null"/> keeps every identifier.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="relationshipIds"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="conformance"/> is <see cref="OoxmlConformance.AsLoaded"/> or not a member.</exception>
    public static void WritePart(
        ThemeOverride themeOverride,
        Stream output,
        OperationScope scope,
        string partName,
        OoxmlConformance conformance = OoxmlConformance.Transitional,
        Func<string, string?>? relationshipIds = null)
    {
        ArgumentNullException.ThrowIfNull(themeOverride);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scope);
        using var writer = new PptxXmlWriter(output, scope, partName, conformance);
        ThemePartWriter.WriteOverride(writer, new PreservedXmlEmitter(scope), themeOverride, relationshipIds);
    }

    /// <summary>
    /// Gives a page part its relationship to its override part: one that exists to the same target keeps its identifier, and a new one is appended with the next free
    /// identifier. A <c>themeOverride</c> relationship to another target, left from an override that was replaced or cleared, is dropped, except a relationship to a part that the
    /// load preserved because it could not be read. Every other relationship is kept as it is.
    /// </summary>
    /// <param name="relationships">The relationships of the page part so far, with their internal targets resolved to the names of the saved package.</param>
    /// <param name="pagePart">The name of the page part in the saved package.</param>
    /// <param name="overridePart">The name of the override part, or <see langword="null"/> when the page gets none.</param>
    /// <param name="sources">What the load read, which names the preserved override parts, or <see langword="null"/>.</param>
    /// <returns>The relationships.</returns>
    /// <exception cref="ArgumentException"><paramref name="relationships"/> is not initialized.</exception>
    public static ImmutableArray<Relationship> PlanRelationships(
        ImmutableArray<Relationship> relationships,
        PartName pagePart,
        PartName? overridePart,
        ThemePartSources? sources = null)
    {
        ImmutableArray<Relationship> kept = SlideMasterPartMapper.DropStale(
            relationships,
            PartKind.ThemeOverride,
            target => target == overridePart || (sources is not null && sources.IsUnusable(target)));
        return overridePart is { } target
            ? CustomerDataMapper.EnsureRelationship(kept, s_overrideRelationshipType, pagePart, target, out _)
            : kept;
    }

    /// <summary>Gets the theme override of a page.</summary>
    /// <param name="page">The slide, slide layout or notes slide.</param>
    /// <returns>The override, or <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="page"/> is not a slide, a slide layout or a notes slide.</exception>
    internal static ThemeOverride? GetOverride(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page switch
        {
            Slide slide => slide.ThemeOverride,
            SlideLayout layout => layout.ThemeOverride,
            NotesSlide notes => notes.ThemeOverride,
            _ => throw NotAPage(),
        };
    }

    private static void SetOverride(SlideBase page, ThemeOverride themeOverride)
    {
        switch (page)
        {
            case Slide slide:
                slide.ThemeOverride = themeOverride;
                break;
            case SlideLayout layout:
                layout.ThemeOverride = themeOverride;
                break;
            case NotesSlide notes:
                notes.ThemeOverride = themeOverride;
                break;
            default:
                throw NotAPage();
        }
    }

    private static void CheckPage(SlideBase page)
    {
        if (page is not (Slide or SlideLayout or NotesSlide))
        {
            throw NotAPage();
        }
    }

    private static ArgumentException NotAPage()
    {
        return new ArgumentException("Only a slide, a slide layout or a notes slide has a theme override.", "page");
    }
}
