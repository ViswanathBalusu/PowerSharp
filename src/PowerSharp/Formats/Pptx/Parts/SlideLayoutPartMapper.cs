// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx.Parts;

/// <summary>What <see cref="SlideLayoutPartMapper.Read"/> found besides the layout it filled: what the save needs, and the master part the layout relates to.</summary>
internal sealed class SlideLayoutPartReadResult
{
    internal SlideLayoutPartReadResult(PagePartLayout layout, PartGraphNode? masterPart)
    {
        Layout = layout;
        MasterPart = masterPart;
    }

    /// <summary>Gets what the save of the part needs besides the model (<see cref="PageWriteOptions.Layout"/>).</summary>
    public PagePartLayout Layout { get; }

    /// <summary>
    /// Gets the part of the master that the layout relates to (its <c>slideMaster</c> relationship), or <see langword="null"/> when it has none that the part graph
    /// followed. The layout belongs to the master whose <c>p:sldLayoutIdLst</c> lists it whatever this relationship says; the save writes the relationship to
    /// that master (<see cref="SlideLayoutPartMapper.PlanRelationships"/>).
    /// </summary>
    public PartGraphNode? MasterPart { get; }
}

/// <summary>
/// Reads and writes slide-layout parts, <c>p:sldLayout</c> (spec 21 section 5.5, FR-PPTX-133, FR-PPTX-140, SR-PPTX-031; spec 07 SR-DOM-021): the attributes
/// <c>showMasterSp</c>, <c>showMasterPhAnim</c>, <c>matchingName</c>, <c>type</c>, <c>preserve</c> and <c>userDrawn</c>, <c>p:cSld</c> and the hand-offs of
/// <c>p:clrMapOvr</c> (chapter 08), <c>p:transition</c> and <c>p:timing</c> (chapter 20) and <c>p:hf</c> (chapter 07) through <see cref="CommonSlideDataMapper"/>,
/// the required relationship to the master, and the repair PS2120.
/// </summary>
/// <remarks>
/// <para>
/// <b>Type.</b> The 36 <c>ST_SlideLayoutType</c> tokens map one to one to <see cref="SlideLayoutType"/>; a missing <c>type</c> is the schema default <c>cust</c>
/// (<see cref="SlideLayoutType.Custom"/>), which the write leaves out. Any other token reads as <see cref="SlideLayoutType.Unknown"/> and keeps its spelling in
/// <see cref="SlideLayout.LayoutTypeToken"/>, which the write puts back. <c>matchingName</c> is an <c>xsd:string</c>: a declared empty name is kept apart from
/// none.
/// </para>
/// <para>
/// <b>Layouts not listed.</b> The layouts that a master lists are made by <see cref="SlideMasterPartMapper.Read"/>; <see cref="AttachUnlistedLayouts"/> attaches a
/// layout that a slide relates to but that no master lists to the master that the layout relates to, with PS2120 (FR-PPTX-140).
/// </para>
/// </remarks>
internal static class SlideLayoutPartMapper
{
    private const string ShowMasterShapes = "showMasterSp";
    private const string ShowMasterPlaceholderAnimations = "showMasterPhAnim";
    private const string MatchingName = "matchingName";
    private const string Type = "type";
    private const string Preserve = "preserve";
    private const string UserDrawn = "userDrawn";

    private static readonly string s_masterRelationshipType = PptxPartTable.Get(PartKind.SlideMaster).RelationshipTypes[0];

    /// <summary>Reads a slide-layout part into a layout.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader of the part, before its first node or on its root; on return it is on the end tag of the root.</param>
    /// <param name="layout">The layout, as <see cref="SlideMasterPartMapper.Read"/> or <see cref="AttachUnlistedLayouts"/> made it: its shape tree holds no shapes.</param>
    /// <param name="part">The slide-layout part, as a node of the part graph, whose relationships lead to the master.</param>
    /// <param name="options">The options of the read, or <see langword="null"/> for <see cref="PageReadOptions.Default"/>.</param>
    /// <returns>What the save needs, and the master part.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The root element of the part is not <c>p:sldLayout</c>.</exception>
    /// <exception cref="CorruptDocumentException">A repair under <see cref="RepairPolicy.Strict"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of the operation was exceeded.</exception>
    /// <exception cref="System.Xml.XmlException">The part is not well-formed.</exception>
    public static SlideLayoutPartReadResult Read(PptxReadContext context, PptxPartReader reader, SlideLayout layout, PartGraphNode part, PageReadOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(part);
        PagePartLayout pageLayout = CommonSlideDataMapper.Read(context, reader, layout, PageSchema.Layout, values => ReadRootAttributes(values, reader, layout), options);
        return new SlideLayoutPartReadResult(pageLayout, CommonSlideDataMapper.FindRelated(part, PartKind.SlideMaster));
    }

    /// <summary>Writes a slide-layout part.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="output">The stream that receives the part; it is not closed.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <param name="partName">The name of the part.</param>
    /// <param name="options">The options of the write, with the layout of the read for a layout that was read; <see langword="null"/> for <see cref="PageWriteOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The shape tree holds content that its writer cannot write yet.</exception>
    public static void Write(SlideLayout layout, Stream output, OperationScope scope, string partName, PageWriteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        CommonSlideDataMapper.Write(layout, PageSchema.Layout, writer => WriteRootAttributes(writer, layout), output, scope, partName, options);
    }

    /// <summary>
    /// Gives a slide-layout part its relationship to its master (FR-PPTX-133): one that exists to the same target keeps its identifier, and a new one is appended
    /// with the next free identifier. A relationship to another master part, left from a layout that moved to another master, is dropped: nothing refers to it.
    /// Nothing in <c>p:sldLayout</c> names the relationship, so the identifier is not returned.
    /// </summary>
    /// <param name="relationships">The relationships of the slide-layout part as planned so far.</param>
    /// <param name="layoutPart">The name of the slide-layout part in the saved package.</param>
    /// <param name="masterPart">The name of the part of the layout's master.</param>
    /// <returns>The relationships.</returns>
    /// <exception cref="ArgumentException"><paramref name="relationships"/> is not initialized.</exception>
    public static ImmutableArray<Relationship> PlanRelationships(ImmutableArray<Relationship> relationships, PartName layoutPart, PartName masterPart)
    {
        ImmutableArray<Relationship> kept = SlideMasterPartMapper.DropStale(relationships, PartKind.SlideMaster, target => target == masterPart);
        return CustomerDataMapper.EnsureRelationship(kept, s_masterRelationshipType, layoutPart, masterPart, out _);
    }

    /// <summary>
    /// Attaches the layouts that slides relate to but that no master lists to the master that each such layout relates to, with PS2120 (FR-PPTX-140): through the
    /// repair log of the load when there is one, which fails the load under <see cref="RepairPolicy.Strict"/>, otherwise through the reporter of the operation.
    /// Each layout is appended to the layouts of its master with a new ID. A layout whose master is not one of <paramref name="masters"/>, or that has no
    /// <c>slideMaster</c> relationship, is not attached; its slides are the loader's to repair (PS0704). Call it after <see cref="SlideMasterPartMapper.AttachLayouts"/>.
    /// </summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="slideLayoutParts">The layout parts that the slides of the load relate to (<see cref="SlidePartReadResult.LayoutPart"/>), in slide order; <see langword="null"/> items are passed over.</param>
    /// <param name="masters">What <see cref="SlideMasterPartMapper.Read"/> returned for each master of the load.</param>
    /// <param name="report">The report of the load, or <see langword="null"/>.</param>
    /// <returns>The layouts that were attached, each with its part, in the order their parts first appear; the loader reads each part into its layout.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="report"/> is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">A layout is not listed and the repair policy is <see cref="RepairPolicy.Strict"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The master-and-layout ID space is exhausted, or a limit of the operation was exceeded.</exception>
    public static IReadOnlyList<MasterLayoutPart> AttachUnlistedLayouts(
        PptxReadContext context,
        IEnumerable<PartGraphNode?> slideLayoutParts,
        IReadOnlyList<SlideMasterPartReadResult> masters,
        LoadReportBuilder? report = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(slideLayoutParts);
        ArgumentNullException.ThrowIfNull(masters);
        var seen = new HashSet<PartGraphNode>(ReferenceEqualityComparer.Instance);
        foreach (SlideMasterPartReadResult master in masters)
        {
            ArgumentNullException.ThrowIfNull(master, nameof(masters));
            foreach (MasterLayoutPart listed in master.Layouts)
            {
                _ = seen.Add(listed.Part);
            }
        }

        var attached = new List<MasterLayoutPart>();
        foreach (PartGraphNode? part in slideLayoutParts)
        {
            if (part is null || !seen.Add(part))
            {
                continue;
            }

            SlideMasterPartReadResult? owner = FindMaster(masters, CommonSlideDataMapper.FindRelated(part, PartKind.SlideMaster));
            if (owner is null)
            {
                continue;
            }

            SlideMaster master = owner.Master;
            string partName = part.Name.Value;
            var location = new DiagnosticLocation(PartName: partName);
            if (context.Scope.Budget.Check(LimitIds.MaxLayoutsPerMaster, master.Layouts.Count + 1L, location) == LimitDecision.Clamp)
            {
                continue;
            }

            if (report is not null)
            {
                _ = report.Repairs.Report(DiagnosticDescriptors.LayoutNotListed, partName);
            }
            else
            {
                context.Scope.Diagnostics.Report(DiagnosticDescriptors.LayoutNotListed, location, default, partName);
            }

            var layout = new SlideLayout(master.HomePresentation);
            _ = master.HomePresentation.PageIds.AssignNewId(layout);
            master.Layouts.AttachRangeAt(master.Layouts.Count, [layout]);
            attached.Add(new MasterLayoutPart(layout, part, FindRelationshipId(owner.Part, part)));
        }

        return attached;
    }

    // SR-DOM-021. matchingName is an xsd:string and type an ST_SlideLayoutType token: both are taken as written.
    private static void ReadRootAttributes(PptxValueReader values, PptxPartReader reader, SlideLayout layout)
    {
        if (values.TryReadBoolean(ShowMasterShapes, out bool flag))
        {
            layout.ShowMasterShapes = flag;
        }

        if (values.TryReadBoolean(ShowMasterPlaceholderAnimations, out flag))
        {
            layout.ShowMasterPlaceholderAnimations = flag;
        }

        if (reader.GetAttribute(MatchingName) is { } matchingName)
        {
            layout.MatchingName = matchingName;
        }

        if (reader.GetAttribute(Type) is { } token)
        {
            layout.SetLayoutTypeFromToken(token);
        }

        if (values.TryReadBoolean(Preserve, out flag))
        {
            layout.Preserve = flag;
        }

        if (values.TryReadBoolean(UserDrawn, out flag))
        {
            layout.UserDrawn = flag;
        }
    }

    // In the order of CT_SlideLayout, each left out at its default.
    private static void WriteRootAttributes(PptxXmlWriter writer, SlideLayout layout)
    {
        writer.WriteBoolean(ShowMasterShapes, layout.ShowMasterShapes, omitWhen: true);
        writer.WriteBoolean(ShowMasterPlaceholderAnimations, layout.ShowMasterPlaceholderAnimations, omitWhen: true);
        if (layout.MatchingName is { } matchingName)
        {
            writer.WriteAttribute(MatchingName, CommonSlideDataMapper.ToAttributeText(matchingName));
        }

        if (layout.LayoutType != SlideLayoutType.Custom)
        {
            writer.WriteAttribute(Type, layout.LayoutTypeToken);
        }

        writer.WriteBoolean(Preserve, layout.Preserve, omitWhen: false);
        writer.WriteBoolean(UserDrawn, layout.UserDrawn, omitWhen: false);
    }

    private static SlideMasterPartReadResult? FindMaster(IReadOnlyList<SlideMasterPartReadResult> masters, PartGraphNode? masterPart)
    {
        if (masterPart is null)
        {
            return null;
        }

        foreach (SlideMasterPartReadResult master in masters)
        {
            if (ReferenceEquals(master.Part, masterPart))
            {
                return master;
            }
        }

        return null;
    }

    // The relationship of the master part to the layout part, if it has one although p:sldLayoutIdLst does not list the layout.
    private static string? FindRelationshipId(PartGraphNode masterPart, PartGraphNode layoutPart)
    {
        foreach (PartGraphEdge edge in masterPart.Outgoing)
        {
            if (ReferenceEquals(edge.Target, layoutPart) && PresentationPartReader.IsKind(edge, PartKind.SlideLayout))
            {
                return edge.Relationship.Id;
            }
        }

        return null;
    }
}
