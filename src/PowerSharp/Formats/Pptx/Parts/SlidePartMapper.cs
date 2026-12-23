// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx.Parts;

/// <summary>What <see cref="SlidePartMapper.Read"/> found besides the slide it filled: what the save needs, and the parts the slide relates to.</summary>
internal sealed class SlidePartReadResult
{
    internal SlidePartReadResult(PagePartLayout layout, PartGraphNode? layoutPart, bool layoutRepaired, PartGraphNode? notesPart)
    {
        Layout = layout;
        LayoutPart = layoutPart;
        LayoutRepaired = layoutRepaired;
        NotesPart = notesPart;
    }

    /// <summary>Gets what the save of the part needs besides the model (<see cref="PageWriteOptions.Layout"/>).</summary>
    public PagePartLayout Layout { get; }

    /// <summary>
    /// Gets the part of the layout that the slide is bound to: the target of its <c>slideLayout</c> relationship, or, when the slide has none that leads to a
    /// layout part, the fallback that the loader gave (the first layout of the first master, PS0704). <see langword="null"/> when there was neither.
    /// </summary>
    public PartGraphNode? LayoutPart { get; }

    /// <summary>Gets a value indicating whether the slide had no valid layout and <see cref="LayoutPart"/> is the fallback (PS0704 was reported).</summary>
    public bool LayoutRepaired { get; }

    /// <summary>Gets the part of the notes slide of the slide (its <c>notesSlide</c> relationship), or <see langword="null"/> when it has none.</summary>
    public PartGraphNode? NotesPart { get; }
}

/// <summary>
/// Reads and writes slide parts, <c>p:sld</c> (spec 21 section 5.3, FR-PPTX-132, FR-PPTX-140, SR-PPTX-030, SR-PPTX-035; spec 07 SR-DOM-020): the attributes
/// <c>showMasterSp</c>, <c>showMasterPhAnim</c> and <c>show</c> (all default true, <see cref="Slide.Hidden"/> is <c>show="0"</c>), <c>p:cSld</c> and the hand-offs
/// through <see cref="CommonSlideDataMapper"/>, the relationships to the layout and to the notes slide, and the repairs PS0704 and PS2119.
/// </summary>
/// <remarks>
/// <para>
/// <b>Layout.</b> The model has no layout binding yet (T07.09.04), so the read returns the part of the layout with the slide and the loader binds them. A slide part
/// without a <c>slideLayout</c> relationship that the part graph followed to a layout part is bound to the fallback the loader gives, the first layout of the first
/// master, with PS0704 (spec 07 section 8). PS0704 is a warning of chapter 07, not a repair of the catalog of spec 21 section 6.10, so it goes through the reporter
/// of the operation, which makes it fail the load under <see cref="RepairPolicy.Strict"/>.
/// </para>
/// <para>
/// <b>Notes.</b> The model has no notes link yet (T07.11.01): the read returns the part of the notes slide, which <see cref="NotesSlidePartMapper"/> reads, and
/// <see cref="PlanRelationships"/> gives the slide part its relationships to its layout and its notes slide (SR-PPTX-035).
/// </para>
/// <para>
/// <b>Slides not listed.</b> <see cref="FindUnlistedSlides"/> finds the slide parts that the presentation part relates to but that <c>p:sldIdLst</c> does not list
/// (FR-PPTX-140): they are reported with PS2119, which fails under <see cref="RepairPolicy.Strict"/>, and are neither read nor written.
/// </para>
/// </remarks>
internal static class SlidePartMapper
{
    private const string ShowMasterShapes = "showMasterSp";
    private const string ShowMasterPlaceholderAnimations = "showMasterPhAnim";
    private const string Show = "show";

    private static readonly string s_layoutRelationshipType = PptxPartTable.Get(PartKind.SlideLayout).RelationshipTypes[0];
    private static readonly string s_notesRelationshipType = PptxPartTable.Get(PartKind.NotesSlide).RelationshipTypes[0];

    /// <summary>Reads a slide part into a slide.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader of the part, before its first node or on its root; on return it is on the end tag of the root.</param>
    /// <param name="slide">The slide, as the presentation-part reader made it: its shape tree holds no shapes.</param>
    /// <param name="part">The slide part, as a node of the part graph, whose relationships lead to the layout and the notes slide.</param>
    /// <param name="fallbackLayout">The part of the first layout of the first master, which a slide without a valid layout is bound to, or <see langword="null"/>.</param>
    /// <param name="options">The options of the read, or <see langword="null"/> for <see cref="PageReadOptions.Default"/>.</param>
    /// <returns>What the save needs, and the related parts.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="fallbackLayout"/> and <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The root element of the part is not <c>p:sld</c>.</exception>
    /// <exception cref="CorruptDocumentException">A repair under <see cref="RepairPolicy.Strict"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of the operation was exceeded.</exception>
    /// <exception cref="System.Xml.XmlException">The part is not well-formed.</exception>
    public static SlidePartReadResult Read(
        PptxReadContext context,
        PptxPartReader reader,
        Slide slide,
        PartGraphNode part,
        PartGraphNode? fallbackLayout = null,
        PageReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentNullException.ThrowIfNull(part);

        // The relationships are resolved first, so that a strict load fails before the content is read.
        PartGraphNode? layoutPart = CommonSlideDataMapper.FindRelated(part, PartKind.SlideLayout);
        bool repaired = layoutPart is null;
        if (repaired)
        {
            string partName = part.Name.Value;
            context.Scope.Diagnostics.Report(DiagnosticDescriptors.SlideLayoutMissing, new DiagnosticLocation(PartName: partName), default, partName);
            layoutPart = fallbackLayout;
        }

        PartGraphNode? notesPart = CommonSlideDataMapper.FindRelated(part, PartKind.NotesSlide);
        PagePartLayout layout = CommonSlideDataMapper.Read(context, reader, slide, PageSchema.Slide, values => ReadRootAttributes(values, slide), options);
        return new SlidePartReadResult(layout, layoutPart, repaired, notesPart);
    }

    /// <summary>Writes a slide part.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="output">The stream that receives the part; it is not closed.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <param name="partName">The name of the part.</param>
    /// <param name="options">The options of the write, with the layout of the read for a slide that was read; <see langword="null"/> for <see cref="PageWriteOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The shape tree holds content that its writer cannot write yet.</exception>
    public static void Write(Slide slide, Stream output, OperationScope scope, string partName, PageWriteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(slide);
        CommonSlideDataMapper.Write(slide, PageSchema.Slide, writer => WriteRootAttributes(writer, slide), output, scope, partName, options);
    }

    /// <summary>
    /// Gives a slide part its relationships to its layout and to its notes slide (SR-PPTX-035): one that exists to the same target keeps its identifier, and a new one
    /// is appended with the next free identifier. A slide has one layout, so the relationship to an earlier one leads to the new one; PowerPoint refuses a slide with two. Nothing in <c>p:sld</c> names them, so the identifiers are not returned.
    /// </summary>
    /// <param name="relationships">The relationships of the slide part as planned so far.</param>
    /// <param name="slidePart">The name of the slide part in the saved package.</param>
    /// <param name="layoutPart">The name of the part of the slide's layout.</param>
    /// <param name="notesPart">The name of the part of the slide's notes slide, or <see langword="null"/> when it has none.</param>
    /// <returns>The relationships.</returns>
    /// <exception cref="ArgumentException"><paramref name="relationships"/> is not initialized.</exception>
    public static ImmutableArray<Relationship> PlanRelationships(ImmutableArray<Relationship> relationships, PartName slidePart, PartName layoutPart, PartName? notesPart)
    {
        ImmutableArray<Relationship> planned = CustomerDataMapper.EnsureRelationship(PointToLayout(relationships, slidePart, layoutPart), s_layoutRelationshipType, slidePart, layoutPart, out _);
        if (notesPart is { } notes)
        {
            planned = CustomerDataMapper.EnsureRelationship(planned, s_notesRelationshipType, slidePart, notes, out _);
        }

        return planned;
    }

    private static ImmutableArray<Relationship> PointToLayout(ImmutableArray<Relationship> relationships, PartName slidePart, PartName layoutPart)
    {
        if (relationships.IsDefaultOrEmpty)
        {
            return relationships;
        }

        bool isThere = relationships.Any(relationship => IsLayout(relationship) && relationship.ResolvedTarget == layoutPart);
        ImmutableArray<Relationship>.Builder? kept = null;
        for (int i = 0; i < relationships.Length; i++)
        {
            Relationship relationship = relationships[i];
            if (!IsLayout(relationship) || relationship.ResolvedTarget == layoutPart)
            {
                kept?.Add(relationship);
                continue;
            }

            if (kept is null)
            {
                kept = ImmutableArray.CreateBuilder<Relationship>(relationships.Length);
                kept.AddRange(relationships.AsSpan(0, i));
            }

            if (!isThere)
            {
                kept.Add(new Relationship(relationship.Id, s_layoutRelationshipType, slidePart.MakeRelative(layoutPart), TargetMode.Internal) { ResolvedTarget = layoutPart });
                isThere = true;
            }
        }

        return kept?.ToImmutable() ?? relationships;
    }

    private static bool IsLayout(Relationship relationship)
    {
        return relationship.TargetMode == TargetMode.Internal
            && (string.Equals(OoxmlNamespaces.ToTransitionalRelationshipType(relationship.Type), s_layoutRelationshipType, StringComparison.Ordinal) || string.Equals(relationship.OriginalType, s_layoutRelationshipType, StringComparison.Ordinal));
    }

    /// <summary>
    /// Finds the slide parts that the presentation part relates to but that <c>p:sldIdLst</c> does not list (FR-PPTX-140), and reports each with PS2119: through the
    /// repair log of the load when there is one, which fails the load under <see cref="RepairPolicy.Strict"/>, otherwise through the reporter of the operation. The
    /// loader neither reads nor writes them.
    /// </summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="presentationPart">The presentation part, as a node of the part graph.</param>
    /// <param name="presentation">What the presentation-part reader read from it.</param>
    /// <param name="report">The report of the load, or <see langword="null"/>.</param>
    /// <returns>The parts, in relationship order, each once.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="report"/> is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">A slide is not listed and the repair policy is <see cref="RepairPolicy.Strict"/>.</exception>
    public static IReadOnlyList<PartGraphNode> FindUnlistedSlides(
        PptxReadContext context,
        PartGraphNode presentationPart,
        PresentationPartReadResult presentation,
        LoadReportBuilder? report = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(presentationPart);
        ArgumentNullException.ThrowIfNull(presentation);
        var listed = new HashSet<PartGraphNode>(ReferenceEqualityComparer.Instance);
        foreach (PresentationPagePart<Slide> page in presentation.Slides)
        {
            _ = listed.Add(page.Part);
        }

        var unlisted = new List<PartGraphNode>();
        foreach (PartGraphEdge edge in presentationPart.Outgoing)
        {
            if (!PresentationPartReader.IsKind(edge, PartKind.Slide) || !listed.Add(edge.Target))
            {
                continue;
            }

            unlisted.Add(edge.Target);
            string partName = edge.Target.Name.Value;
            if (report is not null)
            {
                _ = report.Repairs.Report(DiagnosticDescriptors.SlideNotListed, partName);
            }
            else
            {
                context.Scope.Diagnostics.Report(DiagnosticDescriptors.SlideNotListed, new DiagnosticLocation(PartName: partName), default, partName);
            }
        }

        return unlisted;
    }

    // SR-DOM-020.
    private static void ReadRootAttributes(PptxValueReader values, Slide slide)
    {
        if (values.TryReadBoolean(ShowMasterShapes, out bool flag))
        {
            slide.ShowMasterShapes = flag;
        }

        if (values.TryReadBoolean(ShowMasterPlaceholderAnimations, out flag))
        {
            slide.ShowMasterPlaceholderAnimations = flag;
        }

        if (values.TryReadBoolean(Show, out flag))
        {
            slide.Hidden = !flag;
        }
    }

    // In the order of CT_Slide, each left out at its default.
    private static void WriteRootAttributes(PptxXmlWriter writer, Slide slide)
    {
        writer.WriteBoolean(ShowMasterShapes, slide.ShowMasterShapes, omitWhen: true);
        writer.WriteBoolean(ShowMasterPlaceholderAnimations, slide.ShowMasterPlaceholderAnimations, omitWhen: true);
        writer.WriteBoolean(Show, !slide.Hidden, omitWhen: true);
    }
}
