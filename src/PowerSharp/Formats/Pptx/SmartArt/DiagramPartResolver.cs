// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>The relationship IDs of <c>dgm:relIds</c>, in the part that shows the diagram.</summary>
internal readonly record struct DiagramRelationshipIds(string? Data, string? Layout, string? QuickStyle, string? Colors);

/// <summary>The four required parts of a diagram.</summary>
/// <param name="Data">The data part.</param>
/// <param name="Layout">The layout definition, or <see langword="null"/> when the package has none for the diagram (FR-SMA-405).</param>
/// <param name="QuickStyle">The quick-style definition, or <see langword="null"/> likewise.</param>
/// <param name="Colors">The colors definition, or <see langword="null"/> likewise.</param>
internal sealed record DiagramParts(OpcPart Data, OpcPart? Layout, OpcPart? QuickStyle, OpcPart? Colors);

/// <summary>Finds the parts of the diagrams that one page shows (SR-SMA-001, SR-SMA-002, SR-SMA-005).</summary>
/// <param name="relationships">The relationships of the page.</param>
/// <param name="findPart">Finds a part of the package.</param>
/// <param name="hosts">What the relationships of a diagram part lead to.</param>
/// <param name="late">Reads parts after the load.</param>
/// <param name="claims">The parts that the frames of the package use.</param>
/// <param name="page">The name of the page.</param>
internal sealed class DiagramPartResolver(
    RelationshipCollection relationships,
    Func<PartName, OpcPart?> findPart,
    DataPartRelationships hosts,
    LatePartReads late,
    DiagramPartClaims claims,
    PartName page)
{
    // The relationship IDs of the drawings that the data parts of the page name.
    private HashSet<string>? _claims;

    internal DataPartRelationships Hosts { get; } = hosts;

    internal LatePartReads Late { get; } = late;

    /// <summary>Gets the ID seed of the presentation, from which the repairs take their new IDs (FR-SMA-026).</summary>
    internal Guid IdSeed { get; init; }

    /// <summary>Finds the four required parts by relationship type and content type.</summary>
    /// <param name="ids">The relationship IDs.</param>
    /// <param name="parts">The parts.</param>
    /// <param name="failed">The attribute whose part was not found.</param>
    /// <returns><see langword="false"/> when the data part is missing or a part is of another kind. A definition that is missing is <see langword="null"/> in <paramref name="parts"/>.</returns>
    public bool TryResolve(DiagramRelationshipIds ids, [NotNullWhen(true)] out DiagramParts? parts, [NotNullWhen(false)] out string? failed)
    {
        parts = null;
        failed = null;
        OpcPart? data = Find("dm", ids.Data, PartKind.DiagramData, ref failed);
        if (data is null)
        {
            failed = "dm";
        }

        OpcPart? layout = Find("lo", ids.Layout, PartKind.DiagramLayout, ref failed);
        OpcPart? quickStyle = Find("qs", ids.QuickStyle, PartKind.DiagramQuickStyle, ref failed);
        OpcPart? colors = Find("cs", ids.Colors, PartKind.DiagramColors, ref failed);
        if (data is null || failed is not null)
        {
            failed ??= "dm";
            return false;
        }

        parts = new DiagramParts(data, layout, quickStyle, colors);
        return true;
    }

    /// <summary>Claims the parts of a diagram for the frame that was read.</summary>
    /// <param name="parts">The four required parts.</param>
    /// <param name="drawing">The drawing, or <see langword="null"/>.</param>
    /// <returns>The parts that an earlier frame has, or <see langword="null"/>.</returns>
    public IReadOnlySet<PartName>? Claim(DiagramParts parts, OpcPart? drawing)
    {
        ArgumentNullException.ThrowIfNull(parts);
        OpcPart?[] all = [parts.Data, parts.Layout, parts.QuickStyle, parts.Colors, drawing];
        return claims.Claim(page, [.. all.OfType<OpcPart>().Select(static part => part.Name)]);
    }

    /// <summary>Marks the page as one that the next save writes, because a repair changed a diagram (FR-SMA-406).</summary>
    public void MarkChanged()
    {
        claims.MarkChanged(page);
    }

    /// <summary>
    /// Finds the drawing: the one that the data part names, or else the only one of the page that no data part names and no earlier frame has.
    /// </summary>
    /// <param name="context">The context to read other data parts in.</param>
    /// <param name="drawingId">The relationship ID that the data part names, or <see langword="null"/>.</param>
    /// <param name="foundId">The relationship of the page that leads to the part that was found, or <paramref name="drawingId"/>.</param>
    /// <returns>The drawing part, or <see langword="null"/> when the diagram has none.</returns>
    public OpcPart? FindDrawing(PptxReadContext context, string? drawingId, out string? foundId)
    {
        foundId = drawingId;
        if (drawingId is not null && FindPart(drawingId, PartKind.DiagramDrawing) is { } named)
        {
            return named;
        }

        _claims ??= FindClaims(context);
        OpcPart? found = null;
        string? unnamedId = null;
        foreach (Relationship relationship in relationships)
        {
            if (IsOfKind(relationship, PartKind.DiagramDrawing) && !_claims.Contains(relationship.Id))
            {
                if (found is not null)
                {
                    return null;
                }

                found = FindPart(relationship.Id, PartKind.DiagramDrawing);
                unnamedId = relationship.Id;
            }
        }

        if (found is null || claims.IsClaimed(found.Name))
        {
            return null;
        }

        foundId = unnamedId;
        return found;
    }

    private static bool IsOfKind(Relationship relationship, PartKind kind)
    {
        return PptxPartTable.TryGetByRelationshipType(relationship.Type, out PptxPartRow? row) && row.Kind == kind;
    }

    private OpcPart? Find(string attribute, string? id, PartKind kind, ref string? failed)
    {
        OpcPart? part = id is null ? null : FindPart(id, kind);
        if (part is null && !IsMissing(id, kind))
        {
            failed ??= attribute;
        }

        return part;
    }

    // No relationship, or one of the right type to a part that the package does not have. Anything else leads to a part of another kind (SR-SMA-002).
    private bool IsMissing(string? id, PartKind kind)
    {
        return id is null
            || relationships.GetById(id) is not { } relationship
            || (relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } name } && IsOfKind(relationship, kind) && findPart(name) is null);
    }

    private OpcPart? FindPart(string id, PartKind kind)
    {
        return relationships.GetById(id) is { TargetMode: TargetMode.Internal, ResolvedTarget: { } name } relationship
            && IsOfKind(relationship, kind)
            && findPart(name) is { } part
            && PptxPartTable.TryGetByContentType(part.ContentType, out PptxPartRow? row)
            && row.Kind == kind
            ? part
            : null;
    }

    private HashSet<string> FindClaims(PptxReadContext context)
    {
        var claims = new HashSet<string>(StringComparer.Ordinal);
        foreach (Relationship relationship in relationships)
        {
            if (IsOfKind(relationship, PartKind.DiagramData)
                && FindPart(relationship.Id, PartKind.DiagramData) is { } data
                && RelationshipUse.FindDiagramDrawing(context, data) is { } drawingId)
            {
                _ = claims.Add(drawingId);
            }
        }

        return claims;
    }
}
