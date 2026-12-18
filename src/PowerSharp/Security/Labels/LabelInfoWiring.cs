// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security;

/// <summary>The label metadata part that a load found, as the save needs to know it.</summary>
/// <param name="Part">The name of the part in the source package.</param>
/// <param name="Content">The part of the source package, whose bytes the save copies when the part could not be read.</param>
/// <param name="Relationships">The relationships of the part as the source package has them (a label metadata part has none in practice).</param>
/// <param name="Usable">
/// <see langword="false"/> when the part is not well-formed (PS2103) or its root is not <c>clbl:labelList</c> (PS2108): it was not read and is kept as it was read, uninterpreted
/// (spec 21 section 6.10).
/// </param>
internal sealed record LoadedLabelInfo(PartName Part, OpcPart Content, ImmutableArray<Relationship> Relationships, bool Usable);

/// <summary>
/// The label metadata part of one save and its package relationship, as <see cref="LabelInfoWiring.Plan"/> works them out (FR-SEC-183). The plan holds the part to write
/// (<see cref="Part"/>, <see langword="null"/> when the save writes none) and relates the package to it (<see cref="RelatePackage"/>).
/// </summary>
internal sealed class LabelInfoPlan
{
    private static readonly string s_relationshipType = PptxPartTable.Get(PartKind.SensitivityLabels).RelationshipTypes[0];

    internal LabelInfoPlan(CustomDataPartContent? part)
    {
        Part = part;
    }

    /// <summary>Gets the part that the save writes with the writer of its content, or <see langword="null"/> when the document has no labels (FR-SEC-183).</summary>
    public CustomDataPartContent? Part { get; }

    /// <summary>
    /// Gives the package relationships of the save: the relationship to the label metadata part is kept (with its identifier) when the source had it, added with the next free identifier when
    /// the save writes a new part, and every relationship of that type that does not lead to the part of this plan is dropped, which is all of them when the save writes no part. Other
    /// relationships are kept as they are.
    /// </summary>
    /// <param name="existing">The package relationships so far, with their internal targets resolved to the names of the saved package.</param>
    /// <returns>The relationships; <paramref name="existing"/> itself when nothing changes.</returns>
    /// <exception cref="ArgumentException"><paramref name="existing"/> is not initialized.</exception>
    public ImmutableArray<Relationship> RelatePackage(ImmutableArray<Relationship> existing)
    {
        if (existing.IsDefault)
        {
            throw new ArgumentException("The relationships are not initialized.", nameof(existing));
        }

        PartName? target = Part?.Entry.Name;
        ImmutableArray<Relationship>.Builder kept = ImmutableArray.CreateBuilder<Relationship>(existing.Length + 1);
        var ids = new RelationshipIdAllocator();
        bool found = false;
        bool changed = false;
        foreach (Relationship relationship in existing)
        {
            _ = ids.Reserve(relationship.Id);
            if (!IsLabelRelationship(relationship))
            {
                kept.Add(relationship);
                continue;
            }

            if (target is { } name && !found && relationship.TargetMode == TargetMode.Internal && relationship.ResolvedTarget == name)
            {
                found = true;
                kept.Add(relationship);
                continue;
            }

            changed = true;
        }

        if (target is { } added && !found)
        {
            string id = ids.Allocate();
            kept.Add(new Relationship(id, s_relationshipType, added.Value.TrimStart('/'), TargetMode.Internal) { ResolvedTarget = added });
            changed = true;
        }

        return changed ? kept.ToImmutable() : existing;
    }

    private static bool IsLabelRelationship(Relationship relationship)
    {
        return string.Equals(relationship.Type, s_relationshipType, StringComparison.Ordinal)
            || string.Equals(relationship.OriginalType, s_relationshipType, StringComparison.Ordinal);
    }
}

/// <summary>
/// Reads the label metadata part of a load and plans the part of a save (spec 32 section 3.3, FR-SEC-180, FR-SEC-183, SR-SEC-012; spec 21 sections 6.4 and 6.6): the package-level wiring of
/// <see cref="LabelInfoReader"/> and <see cref="LabelInfoWriter"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> <see cref="Read"/> finds the part of kind <see cref="PartKind.SensitivityLabels"/> (<c>/docMetadata/LabelInfo.xml</c>, reached by the package relationship
/// <c>http://schemas.microsoft.com/office/2020/02/relationships/classificationlabels</c>) and reads it with a context in which <c>clbl</c> is an understood namespace, so that the
/// <c>clbl:ext</c> extensions are kept without PS2110. The part is scanned to its end first, so that a damaged part leaves no half-read labels behind. A part that is not well-formed is
/// reported with PS2103 and, like one with another root, is kept as it was read. What was preserved on the list itself is on the <see cref="SecuritySettings"/>.
/// </para>
/// <para>
/// <b>Saving.</b> <see cref="Plan"/> plans the part under its loaded name or <c>/docMetadata/LabelInfo.xml</c> when the document has labels (or preserved content of the list), and no part
/// when it has none; the planner copies the part verbatim while the labels are unchanged (the tracker registers the security settings, and so the labels, with the part). A part that could not be read is copied
/// as it was read unless labels were set since, in which case the labels of the model are written.
/// </para>
/// </remarks>
internal static class LabelInfoWiring
{
    private static readonly string s_contentType = PptxPartTable.Get(PartKind.SensitivityLabels).WriteContentType!;

    /// <summary>Reads the label metadata part of a package into the labels of <paramref name="settings"/>.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="parts">The dispatched parts of the package in the order of the part graph; parts of other kinds are ignored, and so is a second part of the kind.</param>
    /// <param name="settings">The security settings that receive the labels.</param>
    /// <param name="tracker">The tracker of the source parts, which registers the security settings with the part, or <see langword="null"/>.</param>
    /// <param name="report">The report of the load, or <see langword="null"/>.</param>
    /// <returns>What the save needs to know of the part, or <see langword="null"/> when the package has none.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="tracker"/> and <paramref name="report"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The part has more labels than a document may hold.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static LoadedLabelInfo? Read(
        PptxReadContext context,
        IEnumerable<DispatchedPart> parts,
        SecuritySettings settings,
        SourcePartTracker? tracker = null,
        LoadReportBuilder? report = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(settings);
        foreach (DispatchedPart dispatched in parts)
        {
            context.Scope.Cancellation.ThrowIfCancellationRequested();
            if (dispatched.Kind == PartKind.SensitivityLabels)
            {
                return ReadPart(context, dispatched.Node, settings, tracker, report);
            }
        }

        return null;
    }

    /// <summary>Plans the label metadata part of a save (FR-SEC-183).</summary>
    /// <param name="settings">The security settings whose labels are saved.</param>
    /// <param name="names">The names of the save; the loaded names are reserved in it already.</param>
    /// <param name="source">What the load read, or <see langword="null"/> for a presentation that was not loaded from a package or whose package had no such part.</param>
    /// <returns>The plan; its part is <see langword="null"/> when the document has no label and nothing preserved of the list.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="settings"/> or <paramref name="names"/> is <see langword="null"/>.</exception>
    public static LabelInfoPlan Plan(SecuritySettings settings, PartNameAllocator names, LoadedLabelInfo? source)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(names);

        bool fromModel = LabelInfoWriter.HasContent(settings, settings);
        bool copyRaw = source is { Usable: false } && !fromModel;
        if (!fromModel && !copyRaw)
        {
            return new LabelInfoPlan(null);
        }

        if (source is not null)
        {
            _ = names.Reserve(source.Part);
        }

        PartName name = source?.Part ?? names.Allocate(PartKind.SensitivityLabels);
        if (copyRaw)
        {
            OpcPart content = source!.Content;
            var raw = new PlannedPart(name, s_contentType, source.Relationships) { Source = source.Part };
            return new LabelInfoPlan(new CustomDataPartContent(new PartPlanEntry(raw, PartKind.SensitivityLabels), (output, _, _) => CopyRaw(content, output)));
        }

        // A part that could not be read is replaced by the labels of the model, which is a new part as far as the planner is concerned.
        LoadedLabelInfo? owner = source is { Usable: true } ? source : null;
        var planned = new PlannedPart(name, s_contentType, []) { Source = owner?.Part };
        string partName = name.Value;
        return new LabelInfoPlan(new CustomDataPartContent(
            new PartPlanEntry(planned, PartKind.SensitivityLabels),
            (output, scope, conformance) => WritePart(settings, output, scope, partName, conformance)));
    }

    /// <summary>Writes the label metadata part (FR-SEC-183, SR-SEC-012).</summary>
    /// <param name="settings">The security settings.</param>
    /// <param name="output">The stream of the part; it stays open.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <param name="partName">The name of the part, for diagnostics.</param>
    /// <param name="conformance">The conformance class of the save; not <see cref="OoxmlConformance.AsLoaded"/>.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="conformance"/> is <see cref="OoxmlConformance.AsLoaded"/> or not a member.</exception>
    public static void WritePart(
        SecuritySettings settings,
        Stream output,
        OperationScope scope,
        string partName,
        OoxmlConformance conformance = OoxmlConformance.Transitional)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scope);
        using var writer = new PptxXmlWriter(output, scope, partName, conformance);
        LabelInfoWriter.Write(writer, new PreservedXmlEmitter(scope), settings, settings);
    }

    private static LoadedLabelInfo ReadPart(PptxReadContext context, PartGraphNode node, SecuritySettings settings, SourcePartTracker? tracker, LoadReportBuilder? report)
    {
        PptxReadContext labels = WithLabelNamespace(context);
        LabelInfoPartRead? read = ThemePartWiring.ScanThenRead(
            labels,
            node,
            reader => ReadContent(labels, reader, settings, report),
            out int? line,
            out int? column,
            out bool wellFormed);
        if (!wellFormed)
        {
            // Spec 21 section 6.10, PS2103: a part that is not well-formed is kept as it was read, uninterpreted.
            if (report is not null)
            {
                _ = report.Repairs.Report(DiagnosticDescriptors.PartUnreadable, node.Name.Value);
            }
            else
            {
                context.Scope.Diagnostics.Report(DiagnosticDescriptors.PartUnreadable, new DiagnosticLocation(PartName: node.Name.Value, Line: line, Column: column));
            }
        }

        bool usable = read is { IsLabelList: true };
        if (usable && tracker is not null && tracker.TryGetPart(node.Name, out _))
        {
            tracker.Register(settings, node.Name);
        }

        return new LoadedLabelInfo(node.Name, node.Part, [.. node.Part.Relationships], usable);
    }

    private static LabelInfoPartRead ReadContent(PptxReadContext context, PptxPartReader reader, SecuritySettings settings, LoadReportBuilder? report)
    {
        var recorder = new PreservedXmlRecorder(reader, settings, context.Scope, report);
        LabelInfoReadResult result = LabelInfoReader.Read(context, reader, settings, recorder);
        while (reader.Read())
        {
        }

        recorder.Complete();
        if (settings.HasPreserved)
        {
            settings.Presentation?.RegisterPreservedHolder(settings);
        }

        return new LabelInfoPartRead(result.IsLabelList);
    }

    // The label namespace is understood by this reader: without it, the clbl:ext extensions that are kept would count as non-ignorable unknown content (PS2110, FR-PPTX-107).
    private static PptxReadContext WithLabelNamespace(PptxReadContext context)
    {
        if (context.Mce.Understood.IsUnderstood(LabelInfoReader.Namespace))
        {
            return context;
        }

        return new PptxReadContext(
            context.Scope,
            context.Names,
            context.Mce with { Understood = context.Mce.Understood.With(LabelInfoReader.Namespace) },
            context.Conformance);
    }

    private static void CopyRaw(OpcPart content, Stream output)
    {
        using Stream input = content.OpenRead();
        input.CopyTo(output);
    }

    // The result of reading the content, as a class for the scan-then-read helper.
    private sealed record LabelInfoPartRead(bool IsLabelList);
}
