// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.IO;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx.Parts;

/// <summary>
/// Reads the table-styles part, <c>a:tblStyleLst</c>, into the model of its owner chapter (spec 21 FR-PPTX-138; spec 13 SR-TBL-030). The reader is on the start tag of
/// the root; the handler consumes the element or any part of it, and the caller skips what is left.
/// </summary>
/// <param name="context">The read context of the load.</param>
/// <param name="reader">The reader, on the start tag of <c>a:tblStyleLst</c>.</param>
/// <param name="presentation">The presentation whose table styles the part holds.</param>
internal delegate void PptxTableStylesReadHandler(PptxReadContext context, PptxPartReader reader, Presentation presentation);

/// <summary>
/// Writes the table-styles part from the model of its owner chapter (spec 21 FR-PPTX-138). The writer has not started the root: the handler starts
/// <c>a:tblStyleLst</c> with its namespaces and attributes, writes the styles and ends the root; the mapper completes the writer.
/// </summary>
/// <param name="writer">The writer of the part, before its root.</param>
/// <param name="presentation">The presentation whose table styles are written.</param>
internal delegate void PptxTableStylesWriteHandler(PptxXmlWriter writer, Presentation presentation);

/// <summary>
/// The handler slot of the table-styles part, which chapter 13 fills (spec 21 FR-PPTX-138): a pair of delegates, registered together or not at all. A slot without
/// delegates is a placeholder, and the part is preserved unchanged.
/// </summary>
internal sealed class PptxTableStylesHandler
{
    /// <summary>Initializes a handler slot.</summary>
    /// <param name="owner">The number of the chapter that owns the part.</param>
    /// <param name="read">The read delegate, or <see langword="null"/> while the owner has not registered one.</param>
    /// <param name="write">The write delegate, or <see langword="null"/> while the owner has not registered one.</param>
    /// <exception cref="ArgumentException">Only one of <paramref name="read"/> and <paramref name="write"/> is given: a part that is read into the model must be written from it.</exception>
    public PptxTableStylesHandler(int owner, PptxTableStylesReadHandler? read = null, PptxTableStylesWriteHandler? write = null)
    {
        if ((read is null) != (write is null))
        {
            throw new ArgumentException("A table-styles handler registers its read and write delegates together.", read is null ? nameof(read) : nameof(write));
        }

        Owner = owner;
        Read = read;
        Write = write;
    }

    /// <summary>Gets the number of the chapter that owns the part.</summary>
    public int Owner { get; }

    /// <summary>Gets the read delegate, or <see langword="null"/> while none is registered.</summary>
    public PptxTableStylesReadHandler? Read { get; }

    /// <summary>Gets the write delegate, or <see langword="null"/> while none is registered.</summary>
    public PptxTableStylesWriteHandler? Write { get; }

    /// <summary>Gets a value indicating whether the delegates are registered.</summary>
    public bool IsRegistered => Read is not null && Write is not null;
}

/// <summary>The table-styles handler slot that ships: chapter 13 registers its delegates on this line, and nothing else changes (spec 21 section 6.2, AP6).</summary>
internal static class PptxTableStylesHandlers
{
    /// <summary>Gets the shipped slot, owned by chapter 13, with the delegates of that chapter.</summary>
    public static PptxTableStylesHandler Default { get; } = new(owner: 13, PowerSharp.Formats.Pptx.Tables.TableStylesPartReader.Read, PowerSharp.Formats.Pptx.Tables.TableStylesPartWriter.Write);
}

/// <summary>What happened to the table-styles part of a load.</summary>
internal enum TableStylesOutcome
{
    /// <summary>The package has no table-styles part (<c>PS2114</c> is the finder's to report); the model keeps its defaults.</summary>
    Missing = 0,

    /// <summary>The registered handler of chapter 13 read the part into the model.</summary>
    HandedOff,

    /// <summary>The part is kept as it was read and copied unchanged on save: no handler is registered, or the part is damaged or has another root.</summary>
    Preserved,
}

/// <summary>What <see cref="TableStylesPartMapper.Read"/> did with the part, and what the loader needs from it.</summary>
internal sealed class TableStylesPartReadResult
{
    private readonly ImmutableArray<(PartName? Owner, string Id)> _keptLinks;

    internal TableStylesPartReadResult(TableStylesOutcome outcome, PartGraphNode? part)
    {
        Outcome = outcome;
        Part = part;
        if (outcome != TableStylesOutcome.Preserved || part is null)
        {
            _keptLinks = [];
            return;
        }

        // The relationships that lead to the part and that the part table knows as table-styles relationships; each is told by its owner and identifier.
        ImmutableArray<(PartName? Owner, string Id)>.Builder links = ImmutableArray.CreateBuilder<(PartName? Owner, string Id)>();
        foreach (PartGraphEdge edge in part.Incoming)
        {
            if (PptxPartTable.TryGetByRelationshipType(edge.Relationship.Type, out PptxPartRow? row) && row.Kind == PartKind.TableStyles)
            {
                links.Add((edge.Source?.Name, edge.Relationship.Id));
            }
        }

        _keptLinks = links.ToImmutable();
    }

    /// <summary>Gets what happened to the part.</summary>
    public TableStylesOutcome Outcome { get; }

    /// <summary>Gets the table-styles part, or <see langword="null"/> when the package has none.</summary>
    public PartGraphNode? Part { get; }

    /// <summary>
    /// Gets a value indicating whether the part is preserved: the loader leaves the relationships that lead to it out of the modelled ones (<see cref="KeepsAsRead"/>), so
    /// that the preserved-part copier keeps the part, with its own relationships, and the save copies it unchanged.
    /// </summary>
    public bool IsPreserved => Outcome == TableStylesOutcome.Preserved;

    /// <summary>
    /// Tells whether a relationship is one that the load keeps as read because it leads to the preserved table-styles part. It has the shape of the predicate that
    /// <see cref="PreservedPartCopier.Collect"/> takes (a relationship is modelled unless this is <see langword="true"/> for it), and answers by the owner and the identifier
    /// of the relationship, so it gives the same answer for the relationship as the part graph holds it and as the part lists it.
    /// </summary>
    /// <param name="owner">The part that holds the relationship, or <see langword="null"/> for a package relationship.</param>
    /// <param name="relationship">The relationship.</param>
    /// <returns><see langword="true"/> when the part is preserved and the relationship is a table-styles relationship to it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relationship"/> is <see langword="null"/>.</exception>
    public bool KeepsAsRead(PartName? owner, Relationship relationship)
    {
        ArgumentNullException.ThrowIfNull(relationship);
        foreach ((PartName? linkOwner, string id) in _keptLinks)
        {
            if (linkOwner == owner && string.Equals(id, relationship.Id, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
/// <summary>
/// Hands the table-styles part to chapter 13, or preserves it, and writes it (spec 21 section 4.5, FR-PPTX-138, FR-PPTX-139, FR-PPTX-076; spec 13 SR-TBL-030,
/// SR-TBL-039).
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> <see cref="Read"/> takes the part that <see cref="DefaultSettingsParts.Find"/> found, or <see langword="null"/>. With a registered handler
/// (<see cref="PptxTableStylesHandler.IsRegistered"/>) the part is opened and, when its root is <c>a:tblStyleLst</c>, handed to the read delegate with the presentation
/// as owner (<see cref="TableStylesOutcome.HandedOff"/>). Without one the part is not even opened: it is <see cref="TableStylesOutcome.Preserved"/>, and the loader
/// keeps it as an unmodelled part (<see cref="TableStylesPartReadResult.KeepsAsRead"/>), so the save copies it byte for byte and its <c>def</c> attribute and styles
/// survive (spec 21 section 4.5, "preserved unchanged"). A part with another root element (PS2108) or one that is not well-formed (PS2103) is preserved the same way,
/// as spec 21 section 6.10 says for the other parts: the bytes are kept and not interpreted. The part is scanned once before the handler sees it, so a damaged part
/// leaves the model as it was.
/// </para>
/// <para>
/// <b>Missing part.</b> A package without the part reads as <see cref="TableStylesOutcome.Missing"/> and no handler is called: the model of chapter 13 starts with its
/// default style (FR-TBL-067). <c>PS2114</c> is reported by <see cref="DefaultSettingsParts.Find"/>, once for the three parts together, not here.
/// </para>
/// <para>
/// <b>Writing.</b> <see cref="Write"/> writes the part from the model through the write delegate when one is registered, and the default part of PowerPoint
/// otherwise (<see cref="DefaultSettingsParts.Write"/>), so the save always has the part (FR-PPTX-076). A preserved part is not written by this method: the copier's plan
/// copies it.
/// </para>
/// </remarks>
internal static class TableStylesPartMapper
{
    /// <summary>Hands the table-styles part to its handler, or marks it preserved.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="presentation">The presentation that owns the table styles.</param>
    /// <param name="part">The table-styles part as <see cref="DefaultSettingsParts.Find"/> found it, or <see langword="null"/> for a package without one.</param>
    /// <param name="handler">The handler slot; <see cref="PptxTableStylesHandlers.Default"/> when <see langword="null"/>.</param>
    /// <param name="report">The report of the load, whose repair log takes PS2103 and PS2108; <see langword="null"/> to report through the reporter of the operation only.</param>
    /// <returns>What happened to the part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">A repair under <see cref="RepairPolicy.Strict"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of the operation was exceeded.</exception>
    public static TableStylesPartReadResult Read(
        PptxReadContext context,
        Presentation presentation,
        PartGraphNode? part,
        PptxTableStylesHandler? handler = null,
        LoadReportBuilder? report = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(presentation);
        if (part is null)
        {
            return new TableStylesPartReadResult(TableStylesOutcome.Missing, null);
        }

        handler ??= PptxTableStylesHandlers.Default;
        // The delegates get no relationships: a part that has some, such as one with picture fills, is kept as it is.
        if (!handler.IsRegistered || part.Outgoing.Count > 0)
        {
            return new TableStylesPartReadResult(TableStylesOutcome.Preserved, part);
        }

        try
        {
            // A first pass checks the root and that the whole part is well-formed, so that a damaged part is preserved before the handler has touched the model.
            using (PptxPartReader scan = context.OpenPart(part.Part))
            {
                if (!IsTableStylesRoot(scan))
                {
                    Repair(context, report, DiagnosticDescriptors.UnexpectedRootElement, part.Name.Value, scan.CurrentLocation());
                    return new TableStylesPartReadResult(TableStylesOutcome.Preserved, part);
                }

                while (scan.Read())
                {
                }
            }

            using PptxPartReader reader = context.OpenPart(part.Part);
            _ = IsTableStylesRoot(reader);
            handler.Read!(context, reader, presentation);
        }
        catch (XmlException exception)
        {
            int? line = exception.LineNumber > 0 ? exception.LineNumber : null;
            int? column = line is not null && exception.LinePosition > 0 ? exception.LinePosition : null;
            Repair(context, report, DiagnosticDescriptors.PartUnreadable, part.Name.Value, new DiagnosticLocation(PartName: part.Name.Value, Line: line, Column: column));
            return new TableStylesPartReadResult(TableStylesOutcome.Preserved, part);
        }

        return new TableStylesPartReadResult(TableStylesOutcome.HandedOff, part);
    }

    /// <summary>
    /// Writes the table-styles part: from the model through the registered write delegate, otherwise the default part of PowerPoint (FR-PPTX-076, SR-TBL-039).
    /// </summary>
    /// <param name="presentation">The presentation whose table styles are written.</param>
    /// <param name="output">The stream that receives the part; it is not closed.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <param name="partName">The name of the part.</param>
    /// <param name="handler">The handler slot; <see cref="PptxTableStylesHandlers.Default"/> when <see langword="null"/>.</param>
    /// <param name="conformance">The conformance class of the save: Transitional, Strict or the first edition of ECMA-376.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/>, <paramref name="output"/>, <paramref name="scope"/> or <paramref name="partName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="conformance"/> is <see cref="OoxmlConformance.AsLoaded"/> or not a member.</exception>
    public static void Write(
        Presentation presentation,
        Stream output,
        OperationScope scope,
        string partName,
        PptxTableStylesHandler? handler = null,
        OoxmlConformance conformance = OoxmlConformance.Transitional)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(partName);
        handler ??= PptxTableStylesHandlers.Default;
        if (!handler.IsRegistered)
        {
            DefaultSettingsParts.Write(PartKind.TableStyles, output, scope, partName, conformance);
            return;
        }

        using var writer = new PptxXmlWriter(output, scope, partName, conformance);
        handler.Write!(writer, presentation);
        writer.Complete();
    }

    // Moves the reader to the root element and tells whether it is a:tblStyleLst.
    private static bool IsTableStylesRoot(PptxPartReader reader)
    {
        return reader.MoveToContent() == XmlNodeType.Element
            && string.Equals(reader.NamespaceURI, PptxNames.DrawingMl, StringComparison.Ordinal)
            && string.Equals(reader.LocalName, "tblStyleLst", StringComparison.Ordinal);
    }

    // A repair of the catalog of spec 21 section 6.10: through the repair log of the load when there is one, once per part.
    private static void Repair(PptxReadContext context, LoadReportBuilder? report, DiagnosticDescriptor descriptor, string partName, DiagnosticLocation location)
    {
        if (report is not null)
        {
            _ = report.Repairs.Report(descriptor, partName);
            return;
        }

        context.Scope.Diagnostics.Report(descriptor, location);
    }
}
