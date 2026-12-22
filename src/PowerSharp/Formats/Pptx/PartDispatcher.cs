// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Formats.Pptx;

/// <summary>What decided the kind of a dispatched part (spec 21 section 6.10, PS2101 and PS2102).</summary>
internal enum PartDispatchBasis
{
    /// <summary>The content type identified the kind, and no relationship type contradicted it.</summary>
    ContentType = 0,

    /// <summary>The relationship type decided the kind: the content type was missing, was shared, did not match, or the relationship type refines it (the thumbnail).</summary>
    RelationshipType,

    /// <summary>Neither the content type nor a relationship type identifies the part: it is an unknown part, preserved as read.</summary>
    None,
}

/// <summary>The result of dispatching one part of the part graph.</summary>
/// <param name="Node">The part, as a node of the part graph.</param>
/// <param name="Row">The row of the part table that serves the part; the row of <see cref="PartKind.Unknown"/> when no row claims it.</param>
/// <param name="Basis">What decided the row.</param>
/// <param name="RelationshipRow">
/// The row that the relationship type of the first known incoming relationship names, or <see langword="null"/> when every relationship that
/// leads to the part has a type that the table does not list (FR-PPTX-032 preserves such a part through the relationship it was reached by).
/// </param>
internal sealed record DispatchedPart(PartGraphNode Node, PptxPartRow Row, PartDispatchBasis Basis, PptxPartRow? RelationshipRow)
{
    /// <summary>Gets the kind that serves the part.</summary>
    public PartKind Kind => Row.Kind;

    /// <summary>Gets a value indicating whether the part is preserved as read, with its relationships, because no row of the part table claims it (FR-PPTX-021).</summary>
    public bool IsPreserved => Row.Kind == PartKind.Unknown;
}

/// <summary>
/// Dispatches the parts of the part graph to part kinds (spec 21 section 4.2 and 6.10, FR-PPTX-021, FR-PPTX-022): by content type through the
/// static part table, with the relationship type as the fallback and the witness when the content type is missing or contradicts it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Content type first.</b> A content type that identifies a row (<see cref="PptxPartTable.TryGetByContentType(string?, out PptxPartRow?)"/>)
/// decides the kind. It agrees with a relationship type that leads to the part when the relationship's row is the same row, when the content
/// type is one that the relationship's row lists as shared (<c>application/xml</c> for a custom XML item, <c>image/jpeg</c> for the thumbnail,
/// whose content type alone says "image"), or when the relationship is the Microsoft media relationship and the content type is an audio or
/// video type (the content type then chooses between <see cref="PartKind.Audio"/> and <see cref="PartKind.Video"/>). The kind is that of the
/// first incoming relationship in graph order that agrees. A part that is reached only through relationship types that the table does not
/// know is dispatched by its content type alone, without a diagnostic.
/// </para>
/// <para>
/// <b>Relationship type as the fallback.</b> When the content type identifies no row, or when it identifies one that no known relationship
/// type of the part agrees with, the first incoming relationship in graph order whose type is in the table decides the kind. Two cases are
/// reported once per part: PS2101 when the content type is missing, and PS2102 when it is present but does not match. A content type is
/// missing when it is empty or is <c>application/octet-stream</c>, which is what the package layer gives a part that had none and whose
/// extension and first bytes it cannot name (PS0623); the extension step of the repair "infer from relationship type, then extension" has
/// then already run in the package layer, which infers a content type from the media sniffer and the extension table. A content type that is
/// present but generic, such as <c>application/xml</c>, is a content type that does not match when a relationship names a row that does not
/// list it as shared.
/// </para>
/// <para>
/// <b>Unknown parts.</b> A part that neither its content type nor any relationship type identifies is dispatched to the row of
/// <see cref="PartKind.Unknown"/> and is preserved with its relationships (<see cref="DispatchedPart.IsPreserved"/>). It is reported with
/// PS2101 only when its content type is missing. Relationship types compare case-sensitively; the package layer has already corrected the case
/// of the types it knows (PS0634).
/// </para>
/// </remarks>
internal static class PartDispatcher
{
    private const string OctetStream = "application/octet-stream";

    /// <summary>Dispatches every part of a graph, in the order of <see cref="PartGraph.Nodes"/>, and reports PS2101 and PS2102.</summary>
    /// <param name="graph">The part graph.</param>
    /// <param name="scope">The operation, which supplies the diagnostics reporter and the cancellation.</param>
    /// <param name="repairs">
    /// The repair log of the load, or <see langword="null"/>: with a log PS2101 and PS2102 go through it, once per part (FR-PPTX-240); without one they are
    /// reported to the reporter of <paramref name="scope"/> directly.
    /// </param>
    /// <param name="undeclared">
    /// The parts that <c>[Content_Types].xml</c> gave no content type, whose content type the package layer inferred (PS0623), or <see langword="null"/> when
    /// that is not known; see <see cref="Dispatch"/>.
    /// </param>
    /// <returns>One result per node, in node order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="graph"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static IReadOnlyList<DispatchedPart> DispatchAll(PartGraph graph, OperationScope scope, RepairLog? repairs = null, IReadOnlySet<PartName>? undeclared = null)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(scope);
        DiagnosticsReporter diagnostics = scope.Diagnostics;
        CancellationCheckpoint checkpoint = scope.CreateCheckpoint();

        var result = new List<DispatchedPart>(graph.Nodes.Count);
        foreach (PartGraphNode node in graph.Nodes)
        {
            checkpoint.Tick();
            result.Add(Dispatch(node, diagnostics, repairs, undeclared is null || !undeclared.Contains(node.Name)));
        }

        return new ReadOnlyCollection<DispatchedPart>(result);
    }

    /// <summary>Dispatches one part and reports PS2101 or PS2102 when the content type is missing or does not match.</summary>
    /// <param name="node">The part, as a node of the part graph.</param>
    /// <param name="diagnostics">The reporter of the operation.</param>
    /// <param name="repairs">The repair log of the load, or <see langword="null"/> to report to <paramref name="diagnostics"/> directly.</param>
    /// <param name="contentTypeDeclared">
    /// <see langword="false"/> when <c>[Content_Types].xml</c> gave the part no content type and the package layer inferred one from the extension and the first
    /// bytes (PS0623). The part is then a part without content type whatever was inferred: it is reported with PS2101, and the content type is inferred "from
    /// relationship type, then extension" (spec 21 section 6.10): the first incoming relationship whose type the table knows decides, or the inferred content type
    /// when the two agree as described for <see cref="DispatchAll"/>; without such a relationship the inferred content type decides.
    /// </param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> or <paramref name="diagnostics"/> is <see langword="null"/>.</exception>
    public static DispatchedPart Dispatch(PartGraphNode node, DiagnosticsReporter diagnostics, RepairLog? repairs = null, bool contentTypeDeclared = true)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(diagnostics);

        string contentType = node.Part.ContentType;
        bool hasContentRow = PptxPartTable.TryGetByContentType(contentType, out PptxPartRow? contentRow);
        if (!contentTypeDeclared)
        {
            return DispatchUndeclared(node, contentType, hasContentRow ? contentRow : null, diagnostics, repairs);
        }

        PptxPartRow? firstKnown = null;
        foreach (PartGraphEdge edge in node.Incoming)
        {
            if (!PptxPartTable.TryGetByRelationshipType(edge.Relationship.Type, out PptxPartRow? relationshipRow))
            {
                continue;
            }

            firstKnown ??= relationshipRow;
            if (hasContentRow)
            {
                if (TryAgree(contentRow!, relationshipRow, contentType, out PptxPartRow? kind, out PartDispatchBasis basis))
                {
                    return new DispatchedPart(node, kind, basis, relationshipRow);
                }
            }
            else if (Lists(relationshipRow.SharedContentTypes, contentType))
            {
                return new DispatchedPart(node, relationshipRow, PartDispatchBasis.RelationshipType, relationshipRow);
            }
        }

        bool missing = IsMissing(contentType);
        if (firstKnown is null)
        {
            // Reached through relationship types that the table does not list: the content type decides, or the part is an unknown part.
            if (hasContentRow)
            {
                return new DispatchedPart(node, contentRow!, PartDispatchBasis.ContentType, null);
            }

            if (missing)
            {
                Report(DiagnosticDescriptors.ContentTypeMissing, node, diagnostics, repairs);
            }

            return new DispatchedPart(node, PptxPartTable.Get(PartKind.Unknown), PartDispatchBasis.None, null);
        }

        // A known relationship type and no agreeing content type: the relationship type wins (FR-PPTX-022).
        Report(missing ? DiagnosticDescriptors.ContentTypeMissing : DiagnosticDescriptors.ContentTypeMismatch, node, diagnostics, repairs);
        return new DispatchedPart(node, firstKnown, PartDispatchBasis.RelationshipType, firstKnown);
    }

    // A part without a declared content type (PS2101): the relationship type first, then the content type that the package layer inferred from the extension.
    private static DispatchedPart DispatchUndeclared(PartGraphNode node, string contentType, PptxPartRow? contentRow, DiagnosticsReporter diagnostics, RepairLog? repairs)
    {
        Report(DiagnosticDescriptors.ContentTypeMissing, node, diagnostics, repairs);
        foreach (PartGraphEdge edge in node.Incoming)
        {
            if (!PptxPartTable.TryGetByRelationshipType(edge.Relationship.Type, out PptxPartRow? relationshipRow))
            {
                continue;
            }

            if (contentRow is not null && TryAgree(contentRow, relationshipRow, contentType, out PptxPartRow? agreed, out PartDispatchBasis basis))
            {
                return new DispatchedPart(node, agreed, basis, relationshipRow);
            }

            return new DispatchedPart(node, relationshipRow, PartDispatchBasis.RelationshipType, relationshipRow);
        }

        return contentRow is not null
            ? new DispatchedPart(node, contentRow, PartDispatchBasis.ContentType, null)
            : new DispatchedPart(node, PptxPartTable.Get(PartKind.Unknown), PartDispatchBasis.None, null);
    }

    private static void Report(DiagnosticDescriptor descriptor, PartGraphNode node, DiagnosticsReporter diagnostics, RepairLog? repairs)
    {
        if (repairs is not null)
        {
            _ = repairs.Report(descriptor, node.Name.Value);
            return;
        }

        diagnostics.Report(descriptor, new DiagnosticLocation(PartName: node.Name.Value));
    }

    // Whether the content type of a part and the row of a relationship type that leads to it describe one kind, and which row serves the part.
    private static bool TryAgree(PptxPartRow contentRow, PptxPartRow relationshipRow, string contentType, out PptxPartRow row, out PartDispatchBasis basis)
    {
        if (relationshipRow.Kind == contentRow.Kind || IsMediaFile(relationshipRow, contentRow) || IsInk(relationshipRow, contentRow))
        {
            row = contentRow;
            basis = PartDispatchBasis.ContentType;
            return true;
        }

        if (Lists(relationshipRow.SharedContentTypes, contentType))
        {
            row = relationshipRow;
            basis = PartDispatchBasis.RelationshipType;
            return true;
        }

        row = contentRow;
        basis = PartDispatchBasis.ContentType;
        return false;
    }

    // The Microsoft media relationship leads to audio or video; the content type decides which.
    private static bool IsMediaFile(PptxPartRow relationshipRow, PptxPartRow contentRow)
    {
        return relationshipRow.Kind == PartKind.MediaFile && contentRow.Kind is PartKind.Audio or PartKind.Video;
    }

    // A p:contentPart leads to its ink through the relationship type of custom XML; the content type tells them apart.
    private static bool IsInk(PptxPartRow relationshipRow, PptxPartRow contentRow)
    {
        return relationshipRow.Kind == PartKind.CustomXmlItem && contentRow.Kind == PartKind.Ink;
    }

    private static bool Lists(ImmutableArray<string> contentTypes, string contentType)
    {
        ReadOnlySpan<char> mediaType = PptxVariants.MediaTypeOf(contentType);
        foreach (string listed in contentTypes)
        {
            if (mediaType.Equals(listed, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsMissing(string contentType)
    {
        ReadOnlySpan<char> mediaType = PptxVariants.MediaTypeOf(contentType);
        return mediaType.IsEmpty || mediaType.Equals(OctetStream, StringComparison.OrdinalIgnoreCase);
    }
}
