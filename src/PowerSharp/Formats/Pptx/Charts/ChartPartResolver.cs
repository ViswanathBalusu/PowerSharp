// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Finds the chart parts that one page shows, with what their relationships lead to (SR-CHM-001 to SR-CHM-003). No part is opened for it.</summary>
/// <param name="relationships">The relationships of the page.</param>
/// <param name="findPart">Finds a part of the package.</param>
/// <param name="images">Makes the image host of the relationships of a part.</param>
/// <param name="hyperlinks">Makes the hyperlink host of the relationships of a part.</param>
/// <param name="late">Reads parts after the load.</param>
internal sealed class ChartPartResolver(
    RelationshipCollection relationships,
    Func<PartName, OpcPart?> findPart,
    Func<RelationshipCollection, IBlipReadHost> images,
    Func<RelationshipCollection, IHyperlinkReadHost> hyperlinks,
    LatePartReads late)
{
    /// <summary>Gets what reads chart parts after the load.</summary>
    public LatePartReads Late { get; } = late;

    /// <summary>Gets a value indicating whether the application properties name Office 2007, whose <c>CT_Boolean</c> without a value is false (SR-CHM-130).</summary>
    public Func<bool> IsOffice2007 { get; init; } = static () => false;

    /// <summary>Finds the part of a chart by relationship type and content type.</summary>
    /// <param name="id">The relationship ID of the frame, or <see langword="null"/>.</param>
    /// <param name="kind">The kind of the chart.</param>
    /// <returns>The part with its related parts, or <see langword="null"/> when it is missing or of another kind.</returns>
    public ChartPartSet? Find(string? id, ChartKind kind)
    {
        ChartPartFamily family = kind == ChartKind.Classic ? ChartPartFamily.Chart : ChartPartFamily.ChartEx;
        return id is not null
            && relationships.GetById(id) is { TargetMode: TargetMode.Internal, ResolvedTarget: { } name } relationship
            && ChartPartFamilies.TryGetByRelationshipType(relationship.Type, external: false, out ChartPartFamilyRow? byRelationship)
            && byRelationship.Family == family
            && findPart(name) is { } part
            && ChartPartFamilies.TryGetByContentType(part.ContentType, out ChartPartFamilyRow? byContent)
            && byContent.Family == family
                ? new ChartPartSet(part, kind, id, FindMembers(part))
                : null;
    }

    /// <summary>Returns whether the chart part shows images or has hyperlinks. They become part of the presentation, which only the load can do, so such a chart is read with its page.</summary>
    /// <param name="parts">The parts.</param>
    /// <returns><see langword="true"/> when the part must be read with the page.</returns>
    public static bool MustReadNow(ChartPartSet parts)
    {
        foreach (ChartPartMember member in parts.Members)
        {
            if (member.Family is ChartPartFamily.Image or ChartPartFamily.Hyperlink || (member.Family == ChartPartFamily.ChartUserShapes && member.Part is { } drawing && HasTargets(drawing)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Creates the image host of a chart part. Every image that is found counts as used by the frame, because the frame keeps the part.</summary>
    /// <param name="parts">The parts.</param>
    /// <param name="frame">The frame.</param>
    /// <returns>The host.</returns>
    public IBlipReadHost CreateImageHost(ChartPartSet parts, ChartFrame frame)
    {
        return MustReadNow(parts) ? new ChartImageHost(images(parts.Chart.Relationships), parts.Chart.Name.Value, frame) : HyperlinkTargets.None;
    }

    /// <summary>Creates the hyperlink host of a chart part.</summary>
    /// <param name="parts">The parts.</param>
    /// <returns>The host.</returns>
    public IHyperlinkReadHost CreateHyperlinkHost(ChartPartSet parts)
    {
        return MustReadNow(parts) ? hyperlinks(parts.Chart.Relationships) : HyperlinkTargets.None;
    }

    /// <summary>Creates the image host of the drawing part of a chart.</summary>
    /// <param name="parts">The parts of the chart.</param>
    /// <param name="drawing">The drawing part.</param>
    /// <param name="frame">The frame.</param>
    /// <returns>The host.</returns>
    public IBlipReadHost CreateImageHost(ChartPartSet parts, OpcPart drawing, ChartFrame frame)
    {
        return MustReadNow(parts) ? new ChartImageHost(images(drawing.Relationships), drawing.Name.Value, frame) : HyperlinkTargets.None;
    }

    /// <summary>Creates the hyperlink host of the drawing part of a chart.</summary>
    /// <param name="parts">The parts of the chart.</param>
    /// <param name="drawing">The drawing part.</param>
    /// <returns>The host.</returns>
    public IHyperlinkReadHost CreateHyperlinkHost(ChartPartSet parts, OpcPart drawing)
    {
        return MustReadNow(parts) ? hyperlinks(drawing.Relationships) : HyperlinkTargets.None;
    }

    private static bool HasTargets(OpcPart drawing)
    {
        foreach (Relationship relationship in drawing.Relationships)
        {
            if (ChartPartFamilies.TryGetByRelationshipType(relationship.Type, relationship.TargetMode == TargetMode.External, out ChartPartFamilyRow? row)
                && row.Family is ChartPartFamily.Image or ChartPartFamily.Hyperlink)
            {
                return true;
            }
        }

        return false;
    }

    private ImmutableArray<ChartPartMember> FindMembers(OpcPart chart)
    {
        ImmutableArray<ChartPartMember>.Builder members = ImmutableArray.CreateBuilder<ChartPartMember>();
        foreach (Relationship relationship in chart.Relationships)
        {
            bool isExternal = relationship.TargetMode == TargetMode.External;
            OpcPart? part = !isExternal && relationship.ResolvedTarget is { } name ? findPart(name) : null;
            ChartPartFamily? family = null;
            if (ChartPartFamilies.TryGetByRelationshipType(relationship.Type, isExternal, out ChartPartFamilyRow? row))
            {
                // Every format of a workbook has the same relationship type.
                family = row.IsEmbeddedWorkbook && ChartPartFamilies.TryGetWorkbookByContentType(part?.ContentType, out ChartPartFamilyRow? workbook) ? workbook.Family : row.Family;
            }

            members.Add(new ChartPartMember(family, relationship, part));
        }

        return members.ToImmutable();
    }

    private sealed class ChartImageHost(IBlipReadHost inner, string partName, ChartFrame frame) : IBlipReadHost
    {
        public DiagnosticDescriptor MissingImageDescriptor => inner.MissingImageDescriptor;

        public bool HasRelationships => inner.HasRelationships;

        public Relationship? GetRelationship(string id)
        {
            return inner.GetRelationship(id);
        }

        public bool TryGetImage(Relationship relationship, out ImageReference image)
        {
            if (!inner.TryGetImage(relationship, out image))
            {
                return false;
            }

            Record(image, relationship.Id);
            return true;
        }

        public void RecordPreservedImage(ImageReference image, ModelNode owner, string relationshipId)
        {
            Record(image, relationshipId);
        }

        // Two chart parts can use the same ID for different images.
        private void Record(ImageReference image, string relationshipId)
        {
            inner.RecordPreservedImage(image, frame, partName + "#" + relationshipId);
        }
    }
}
