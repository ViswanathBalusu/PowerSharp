// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Pptx.Repairs;

/// <summary>What <see cref="StructureRepairs.FindParts"/> found through the relationships of the presentation part.</summary>
/// <param name="Settings">The presentation-properties, view-properties and table-styles parts; a missing one reads as defaults (PS2114).</param>
/// <param name="UnlistedSlides">The slide parts that the presentation part relates to but <c>p:sldIdLst</c> does not list (PS2119), in relationship order: not read, not written.</param>
internal sealed record StructureFindings(SettingsPartsFound Settings, IReadOnlyList<PartGraphNode> UnlistedSlides);

/// <summary>
/// The structure repairs of the repair catalog of spec 21 section 6.10 (FR-PPTX-139, FR-PPTX-140, FR-PPTX-240): PS2114 (a settings part is missing: defaults), PS2119
/// (a slide related but not listed: ignored), PS2120 (a layout related from a slide but listed by no master: attached to the master it relates to) and PS2121 (a master
/// without layouts: a blank layout is added), each reported once per part through the <see cref="RepairLog"/> of the load when there is one.
/// </summary>
/// <remarks>
/// <para>
/// <b>Stages.</b> The repairs run at three points of a load, because each needs what the one before it read. <see cref="FindParts"/> runs after the presentation part
/// is read and before any page is: it finds the settings parts (<see cref="DefaultSettingsParts.Find"/>) and the slides that the loader must not read
/// (<see cref="SlidePartMapper.FindUnlistedSlides"/>). <see cref="AttachUnlistedLayouts"/> runs once the masters, their listed layouts and the slides are read: it
/// attaches each layout that a slide relates to but no master lists (<see cref="SlideLayoutPartMapper.AttachUnlistedLayouts"/>) and returns them for the loader to read.
/// <see cref="AddBlankLayouts"/> runs last, once every layout is read and the unreadable ones are dropped (<see cref="UnreadablePartRepairs.DropLayout"/>), so that a
/// master that lost all its layouts gets the blank layout too (<see cref="SlideMasterPartMapper.AddBlankLayouts"/>).
/// </para>
/// <para>
/// <b>The blank layout.</b> The catalog says "from the default content", the team-authored layouts of spec 07 section 6.12 (FR-DOM-321, T07.12.01). Until that content
/// exists the blank layout has the type <see cref="SlideLayoutType.Blank"/>, the name <c>Blank</c>, a new ID and an empty shape tree;
/// <see cref="SlideMasterPartMapper.AddBlankLayouts"/> is the one place that makes it.
/// </para>
/// <para>
/// <b>Strict.</b> PS2119, PS2120 and PS2121 are marked "strict fails": under <see cref="RepairPolicy.Strict"/> the <see cref="RepairingDiagnosticsSink"/> of the load
/// makes the first of them abort the operation, and each stage ends with a checkpoint, so the load stops there. PS2114 is information and never fails.
/// </para>
/// </remarks>
internal static class StructureRepairs
{
    /// <summary>
    /// Finds the settings parts and the slides that are related but not listed, reporting PS2114 for each settings part that is missing and PS2119 for each such slide
    /// (FR-PPTX-139, FR-PPTX-140).
    /// </summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="presentationPart">The presentation part, as a node of the part graph.</param>
    /// <param name="presentation">What the presentation-part reader read from it.</param>
    /// <param name="report">The report of the load, or <see langword="null"/> to report through the reporter of the operation.</param>
    /// <returns>The settings parts and the slides that the loader neither reads nor writes.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="report"/> is <see langword="null"/>.</exception>
    /// <exception cref="DiagnosticAbortedException">A repair aborted the operation, as <see cref="RepairPolicy.Strict"/> makes PS2119 do.</exception>
    public static StructureFindings FindParts(PptxReadContext context, PartGraphNode presentationPart, PresentationPartReadResult presentation, LoadReportBuilder? report = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(presentationPart);
        ArgumentNullException.ThrowIfNull(presentation);
        SettingsPartsFound settings = DefaultSettingsParts.Find(presentationPart, context.Scope, report);
        IReadOnlyList<PartGraphNode> unlisted = SlidePartMapper.FindUnlistedSlides(context, presentationPart, presentation, report);
        context.Scope.Diagnostics.ThrowIfAborted();
        return new StructureFindings(settings, unlisted);
    }

    /// <summary>
    /// Attaches each layout that a slide of the load relates to but that no master lists to the master that the layout relates to, with PS2120 (FR-PPTX-140). A layout
    /// part that was dropped as unreadable is passed over: the slides that use it are rebound instead (<see cref="UnreadablePartRepairs.TryRebind"/>).
    /// </summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="slides">What <see cref="SlidePartMapper.Read"/> returned for the slides that were read, in slide order; <see langword="null"/> items are passed over.</param>
    /// <param name="masters">What <see cref="SlideMasterPartMapper.Read"/> returned for the masters that were read, after <see cref="SlideMasterPartMapper.AttachLayouts"/>.</param>
    /// <param name="report">The report of the load, or <see langword="null"/>.</param>
    /// <param name="unreadable">The PS2103 repairs of the load, whose dropped layout parts are passed over, or <see langword="null"/>.</param>
    /// <returns>The layouts that were attached, each with its part, in the order their parts first appear; the loader reads each part into its layout.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="slides"/> or <paramref name="masters"/> is <see langword="null"/>.</exception>
    /// <exception cref="DiagnosticAbortedException">A repair aborted the operation, as <see cref="RepairPolicy.Strict"/> makes PS2120 do.</exception>
    /// <exception cref="ResourceLimitExceededException">The master-and-layout ID space is exhausted, or a limit of the operation was exceeded.</exception>
    public static IReadOnlyList<MasterLayoutPart> AttachUnlistedLayouts(
        PptxReadContext context,
        IEnumerable<SlidePartReadResult?> slides,
        IReadOnlyList<SlideMasterPartReadResult> masters,
        LoadReportBuilder? report = null,
        UnreadablePartRepairs? unreadable = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(slides);
        ArgumentNullException.ThrowIfNull(masters);
        var layoutParts = new List<PartGraphNode?>();
        foreach (SlidePartReadResult? slide in slides)
        {
            if (slide?.LayoutPart is { } part && (unreadable is null || !unreadable.IsDropped(part)))
            {
                layoutParts.Add(part);
            }
        }

        IReadOnlyList<MasterLayoutPart> attached = SlideLayoutPartMapper.AttachUnlistedLayouts(context, layoutParts, masters, report);
        context.Scope.Diagnostics.ThrowIfAborted();
        return attached;
    }

    /// <summary>
    /// Gives every slide master of the presentation that has no layouts a blank layout, with PS2121 naming the part of the master (spec 21 section 6.10). Call it after
    /// every layout was read and the unreadable ones were dropped, and before the slides are bound to their layouts.
    /// </summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="presentation">The presentation; its masters are the ones that are left after the repairs.</param>
    /// <param name="masters">What <see cref="SlideMasterPartMapper.Read"/> returned for the masters that were read, which name the parts of the masters.</param>
    /// <param name="report">The report of the load, or <see langword="null"/>.</param>
    /// <returns>The layouts that were added, in the order of their masters.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="presentation"/> or <paramref name="masters"/> is <see langword="null"/>.</exception>
    /// <exception cref="DiagnosticAbortedException">A repair aborted the operation, as <see cref="RepairPolicy.Strict"/> makes PS2121 do.</exception>
    /// <exception cref="ResourceLimitExceededException">The master-and-layout ID space is exhausted.</exception>
    public static IReadOnlyList<SlideLayout> AddBlankLayouts(
        PptxReadContext context,
        Presentation presentation,
        IReadOnlyList<SlideMasterPartReadResult> masters,
        LoadReportBuilder? report = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(masters);
        var parts = new Dictionary<SlideMaster, string>(masters.Count, ReferenceEqualityComparer.Instance);
        foreach (SlideMasterPartReadResult master in masters)
        {
            ArgumentNullException.ThrowIfNull(master, nameof(masters));
            _ = parts.TryAdd(master.Master, master.Part.Name.Value);
        }

        IReadOnlyList<SlideLayout> added = SlideMasterPartMapper.AddBlankLayouts(context, presentation.Masters, report, master => parts.GetValueOrDefault(master));
        context.Scope.Diagnostics.ThrowIfAborted();
        return added;
    }
}
