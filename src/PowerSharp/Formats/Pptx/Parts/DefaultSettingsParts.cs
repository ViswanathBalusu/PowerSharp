// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Parts;

/// <summary>The settings parts that the presentation part of a package relates to (spec 21 section 4.5, FR-PPTX-139), found by <see cref="DefaultSettingsParts.Find"/>.</summary>
/// <param name="PresentationProperties">The presentation-properties part (<c>p:presentationPr</c>), or <see langword="null"/> when the package has none.</param>
/// <param name="ViewProperties">The view-properties part (<c>p:viewPr</c>), or <see langword="null"/> when the package has none.</param>
/// <param name="TableStyles">The table-styles part (<c>a:tblStyleLst</c>), or <see langword="null"/> when the package has none.</param>
internal readonly record struct SettingsPartsFound(PartGraphNode? PresentationProperties, PartGraphNode? ViewProperties, PartGraphNode? TableStyles)
{
    /// <summary>Gets the part of one of the three kinds.</summary>
    /// <param name="kind">One of <see cref="DefaultSettingsParts.Kinds"/>.</param>
    /// <returns>The part, or <see langword="null"/> when the package has none.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a settings kind.</exception>
    public PartGraphNode? Get(PartKind kind)
    {
        return kind switch
        {
            PartKind.PresentationProperties => PresentationProperties,
            PartKind.ViewProperties => ViewProperties,
            PartKind.TableStyles => TableStyles,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind is not a settings part."),
        };
    }

    /// <summary>Gets the kinds that the package lacks, in the order of <see cref="DefaultSettingsParts.Kinds"/>.</summary>
    public ImmutableArray<PartKind> Missing
    {
        get
        {
            ImmutableArray<PartKind>.Builder missing = ImmutableArray.CreateBuilder<PartKind>(3);
            foreach (PartKind kind in DefaultSettingsParts.Kinds)
            {
                if (Get(kind) is null)
                {
                    missing.Add(kind);
                }
            }

            return missing.ToImmutable();
        }
    }
}

/// <summary>What a save adds so that the three settings parts exist (spec 21 FR-PPTX-076): see <see cref="DefaultSettingsParts.Plan"/>.</summary>
/// <remarks>The plan belongs to one save and one thread.</remarks>
internal sealed class DefaultSettingsPlan
{
    private readonly ImmutableArray<PartPlanEntry> _entries;
    private readonly ImmutableArray<PresentationPartTarget> _targets;

    internal DefaultSettingsPlan(ImmutableArray<PartPlanEntry> entries, ImmutableArray<PresentationPartTarget> targets)
    {
        _entries = entries;
        _targets = targets;
    }

    /// <summary>Gets the parts the save adds to its candidates, with default content: one for each kind that has no part, in the order of <see cref="DefaultSettingsParts.Kinds"/>.</summary>
    public ImmutableArray<PartPlanEntry> Entries => _entries;

    /// <summary>
    /// Gets the three settings parts as targets of the presentation part, in the order of SR-PPTX-005 (presentation properties, view properties, table styles), the
    /// existing ones and the added ones; the save passes them, with the theme targets, as the other targets of <see cref="PresentationPartWriter.PlanRelationships"/>.
    /// </summary>
    public ImmutableArray<PresentationPartTarget> Targets => _targets;

    /// <summary>Writes the content of an entry of the plan, when the entry is one of <see cref="Entries"/>.</summary>
    /// <param name="entry">The part the writer asks the content of (<see cref="IPptxPartContent.WritePart"/>).</param>
    /// <param name="output">The stream of the entry; it is not closed.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <param name="conformance">The conformance class of the save: Transitional, Strict or the first edition of ECMA-376.</param>
    /// <returns><see langword="true"/> when the entry is one of the default parts and was written; <see langword="false"/> when it is another part, which the caller writes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/>, <paramref name="output"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="conformance"/> is <see cref="OoxmlConformance.AsLoaded"/> or not a member.</exception>
    public bool TryWrite(PartPlanEntry entry, Stream output, OperationScope scope, OoxmlConformance conformance = OoxmlConformance.Transitional)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scope);
        foreach (PartPlanEntry added in _entries)
        {
            if (added.Kind == entry.Kind && added.Name == entry.Name)
            {
                DefaultSettingsParts.Write(entry.Kind, output, scope, entry.Name.Value, conformance);
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// The presentation-properties, view-properties and table-styles parts with their default content, and what the loader and the writer do about a package that lacks
/// them (spec 21 section 4.5, FR-PPTX-076, FR-PPTX-139).
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> <see cref="Find"/> looks for the three parts through the relationships of the presentation part and reports <c>PS2114</c> (information) for each
/// that is missing, naming the part under its usual name (<c>/ppt/presProps.xml</c>, <c>/ppt/viewProps.xml</c>, <c>/ppt/tableStyles.xml</c>). A missing part reads as
/// defaults: the model of the presentation holds its defaults already, so nothing else is done for a missing part (the table-styles owner of chapter 13 applies its own
/// default when the part is missing, <c>TableStylesPartMapper</c> reports that outcome). A relationship that leads nowhere was dropped by the part graph (PS2104), so
/// the part it named is missing here. A part that exists is passed to the mapper of its kind; this class does not read it.
/// </para>
/// <para>
/// <b>Writing.</b> PowerPoint always writes the three parts, so a save does too. For each kind that the save has no part for, <see cref="Plan"/> adds a part under
/// the fixed name of its kind and <see cref="Write"/> writes the content PowerPoint writes for a new presentation: an empty <c>p:presentationPr</c>, a
/// <c>p:viewPr</c> with the normal, slide and notes-text views at 100 percent and a grid of 76,200 EMU, and a <c>a:tblStyleLst</c> whose <c>def</c> is
/// <c>{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}</c>, Medium Style 2 - Accent 1 (spec 13 FR-TBL-067). A save that has content for a kind from its mapper, or a part that it
/// copies as read, passes its name to <see cref="Plan"/> and gets no default part for the kind.
/// </para>
/// <para>
/// <b>Calling it once the mappers exist.</b> The loader calls <see cref="Find"/> with the presentation part and hands the three nodes to the mappers of the kinds. The
/// save builds the names of the parts its mappers (and the verbatim copies) write, calls <see cref="Plan"/> with a function that gives them, adds
/// <see cref="DefaultSettingsPlan.Entries"/> to the candidates of the part plan, passes <see cref="DefaultSettingsPlan.Targets"/> to
/// <see cref="PresentationPartWriter.PlanRelationships"/>, and asks <see cref="DefaultSettingsPlan.TryWrite"/> first from <see cref="IPptxPartContent.WritePart"/>.
/// </para>
/// </remarks>
internal static class DefaultSettingsParts
{
    private const string P = PptxNames.PresentationMl;
    private const string PrefixP = "p";
    private const string PrefixA = "a";

    // The element roots: p:presentationPr, p:viewPr and a:tblStyleLst.
    private const string PresentationPropertiesRoot = "presentationPr";
    private const string ViewPropertiesRoot = "viewPr";
    private const string TableStylesRoot = "tblStyleLst";

    // The view of a new presentation: the left pane at 15.62 percent and the top pane at 94.66 percent of the normal view (ST_PositiveFixedPercentage in 1/100,000), both as PowerPoint writes them.
    private const int RestoredLeftUnits = 15_620;
    private const int RestoredTopUnits = 94_660;

    // The grid of a new presentation: 76,200 EMU, 6 points.
    private const long GridSpacingEmu = 76_200;

    private static readonly PptxAttributeOrder s_restoredOrder = new("sz", "autoAdjust");
    private static readonly PptxAttributeOrder s_commonViewOrder = new("varScale");
    private static readonly PptxAttributeOrder s_ratioOrder = new("n", "d");
    private static readonly PptxAttributeOrder s_originOrder = new("x", "y");
    private static readonly PptxAttributeOrder s_gridOrder = new("cx", "cy");
    private static readonly PptxAttributeOrder s_tableStylesOrder = new("def");

    private static readonly ImmutableArray<PartKind> s_kinds = [PartKind.PresentationProperties, PartKind.ViewProperties, PartKind.TableStyles];

    /// <summary>Gets the three kinds, in the order of SR-PPTX-005: presentation properties, view properties, table styles.</summary>
    public static ImmutableArray<PartKind> Kinds => s_kinds;

    /// <summary>Gets the style that <c>def</c> names in the table-styles part of a new presentation: Medium Style 2 - Accent 1.</summary>
    public static Guid DefaultTableStyleId { get; } = new("5C22544A-7EE6-4342-B048-85BDC9FD1C3A");

    /// <summary>Tells whether a kind is one of the three settings kinds.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> for presentation properties, view properties and table styles.</returns>
    public static bool IsSettingsKind(PartKind kind)
    {
        return kind is PartKind.PresentationProperties or PartKind.ViewProperties or PartKind.TableStyles;
    }

    /// <summary>Gets the usual name of a settings part, which a missing part is reported under and a new part gets.</summary>
    /// <param name="kind">One of <see cref="Kinds"/>.</param>
    /// <returns>The name, such as <c>/ppt/presProps.xml</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a settings kind.</exception>
    public static string GetDefaultName(PartKind kind)
    {
        RequireSettingsKind(kind);
        return PptxPartTable.Get(kind).NamePattern!;
    }

    // ---- reading ------------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Finds the three settings parts through the relationships of the presentation part, in relationship order (the first relationship of a kind wins), and reports
    /// <c>PS2114</c> for each kind that is missing (FR-PPTX-139).
    /// </summary>
    /// <param name="presentationPart">The presentation part, as a node of the part graph.</param>
    /// <param name="scope">The operation of the load, which receives the diagnostics when there is no <paramref name="report"/>.</param>
    /// <param name="report">The report of the load, whose repair log takes PS2114 once for each part; <see langword="null"/> to report through the reporter of the operation only.</param>
    /// <returns>The parts that exist; a kind without a part is <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentationPart"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    public static SettingsPartsFound Find(PartGraphNode presentationPart, OperationScope scope, LoadReportBuilder? report = null)
    {
        ArgumentNullException.ThrowIfNull(presentationPart);
        ArgumentNullException.ThrowIfNull(scope);

        PartGraphNode? properties = null;
        PartGraphNode? views = null;
        PartGraphNode? tableStyles = null;
        foreach (PartGraphEdge edge in presentationPart.Outgoing)
        {
            if (!PptxPartTable.TryGetByRelationshipType(edge.Relationship.Type, out PptxPartRow? row))
            {
                continue;
            }

            switch (row.Kind)
            {
                case PartKind.PresentationProperties:
                    properties ??= edge.Target;
                    break;
                case PartKind.ViewProperties:
                    views ??= edge.Target;
                    break;
                case PartKind.TableStyles:
                    tableStyles ??= edge.Target;
                    break;
            }
        }

        var found = new SettingsPartsFound(properties, views, tableStyles);
        foreach (PartKind kind in found.Missing)
        {
            string name = GetDefaultName(kind);
            if (report is not null)
            {
                _ = report.Repairs.Report(DiagnosticDescriptors.SettingsPartMissing, name);
            }
            else
            {
                scope.Diagnostics.Report(DiagnosticDescriptors.SettingsPartMissing, new DiagnosticLocation(PartName: name));
            }
        }

        return found;
    }

    // ---- writing ------------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Plans the three settings parts of a save (FR-PPTX-076): a default part, under the fixed name of its kind, for each kind that the save has no part for.
    /// </summary>
    /// <param name="existing">
    /// Gives the name, in the saved package, of the part that the save writes or copies for a kind (the mapper's part, or the part copied as read), or
    /// <see langword="null"/> when it has none. The name must be reserved in <paramref name="names"/> already.
    /// </param>
    /// <param name="names">The name allocator of the save, which names the added parts.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="existing"/> or <paramref name="names"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The fixed name of a kind that has no part is taken by another part.</exception>
    public static DefaultSettingsPlan Plan(Func<PartKind, PartName?> existing, PartNameAllocator names)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(names);

        ImmutableArray<PartPlanEntry>.Builder entries = ImmutableArray.CreateBuilder<PartPlanEntry>(s_kinds.Length);
        ImmutableArray<PresentationPartTarget>.Builder targets = ImmutableArray.CreateBuilder<PresentationPartTarget>(s_kinds.Length);
        foreach (PartKind kind in s_kinds)
        {
            PartName? present = existing(kind);
            if (present is { } name)
            {
                targets.Add(new PresentationPartTarget(kind, name));
                continue;
            }

            PptxPartRow row = PptxPartTable.Get(kind);
            PartName added = names.Allocate(kind);
            var planned = new PlannedPart(added, row.WriteContentType!, []);
            entries.Add(new PartPlanEntry(planned, kind));
            targets.Add(new PresentationPartTarget(kind, added));
        }

        return new DefaultSettingsPlan(entries.ToImmutable(), targets.ToImmutable());
    }

    /// <summary>Writes the default content of a settings part: what PowerPoint writes for a new presentation.</summary>
    /// <param name="kind">One of <see cref="Kinds"/>.</param>
    /// <param name="output">The stream that receives the part; it is not closed.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <param name="partName">The name of the part, for diagnostics.</param>
    /// <param name="conformance">The conformance class of the save: Transitional, Strict or the first edition of ECMA-376.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/>, <paramref name="scope"/> or <paramref name="partName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a settings kind, or <paramref name="conformance"/> is <see cref="OoxmlConformance.AsLoaded"/> or not a member.</exception>
    public static void Write(PartKind kind, Stream output, OperationScope scope, string partName, OoxmlConformance conformance = OoxmlConformance.Transitional)
    {
        RequireSettingsKind(kind);
        using var writer = new PptxXmlWriter(output, scope, partName, conformance);
        switch (kind)
        {
            case PartKind.PresentationProperties:
                WritePresentationProperties(writer);
                break;
            case PartKind.ViewProperties:
                WriteViewProperties(writer);
                break;
            default:
                WriteTableStyles(writer);
                break;
        }

        writer.Complete();
    }

    private static void WritePresentationProperties(PptxXmlWriter writer)
    {
        writer.StartRoot(PresentationPropertiesRoot, PresentationRoot());
        writer.EndElement();
    }

    private static void WriteViewProperties(PptxXmlWriter writer)
    {
        writer.StartRoot(ViewPropertiesRoot, PresentationRoot());

        writer.StartElement(PrefixP, "normalViewPr");
        writer.StartElement(PrefixP, "restoredLeft", s_restoredOrder);
        writer.WritePercentage("sz", new Ratio(RestoredLeftUnits), PercentageType.PositiveFixedPercentage);
        writer.EndElement();
        writer.StartElement(PrefixP, "restoredTop", s_restoredOrder);
        writer.WritePercentage("sz", new Ratio(RestoredTopUnits), PercentageType.PositiveFixedPercentage);
        writer.EndElement();
        writer.EndElement();

        writer.StartElement(PrefixP, "slideViewPr");
        writer.StartElement(PrefixP, "cSldViewPr");
        WriteCommonView(writer, 100, variableScale: true);
        writer.StartElement(PrefixP, "guideLst");
        writer.EndElement();
        writer.EndElement();
        writer.EndElement();

        writer.StartElement(PrefixP, "notesTextViewPr");
        WriteCommonView(writer, 1, variableScale: false);
        writer.EndElement();

        writer.StartElement(PrefixP, "gridSpacing", s_gridOrder);
        writer.WriteCoordinate("cx", new Length(GridSpacingEmu), CoordinateType.PositiveCoordinate);
        writer.WriteCoordinate("cy", new Length(GridSpacingEmu), CoordinateType.PositiveCoordinate);
        writer.EndElement();

        writer.EndElement();
    }

    // p:cViewPr with the scale n/d on both axes, the origin at zero, and varScale for the slide view.
    private static void WriteCommonView(PptxXmlWriter writer, int scale, bool variableScale)
    {
        writer.StartElement(PrefixP, "cViewPr", s_commonViewOrder);
        if (variableScale)
        {
            writer.WriteBoolean("varScale", true);
        }

        writer.StartElement(PrefixP, "scale");
        writer.StartElement(PrefixA, "sx", s_ratioOrder);
        writer.WriteInt32("n", scale);
        writer.WriteInt32("d", scale);
        writer.EndElement();
        writer.StartElement(PrefixA, "sy", s_ratioOrder);
        writer.WriteInt32("n", scale);
        writer.WriteInt32("d", scale);
        writer.EndElement();
        writer.EndElement();
        writer.StartElement(PrefixP, "origin", s_originOrder);
        writer.WriteCoordinate("x", Length.Zero, CoordinateType.Coordinate);
        writer.WriteCoordinate("y", Length.Zero, CoordinateType.Coordinate);
        writer.EndElement();
        writer.EndElement();
    }

    private static void WriteTableStyles(PptxXmlWriter writer)
    {
        var namespaces = new NamespaceOrder(PrefixA, PptxNames.DrawingMl);
        writer.StartRoot(TableStylesRoot, namespaces, s_tableStylesOrder);
        writer.WriteGuid("def", DefaultTableStyleId);
        writer.EndElement();
    }

    // The roots of the two PresentationML parts declare p, a and r, as PowerPoint writes them.
    private static NamespaceOrder PresentationRoot()
    {
        var namespaces = new NamespaceOrder(PrefixP, P);
        _ = namespaces.UseKnown(PrefixA);
        _ = namespaces.UseKnown("r");
        return namespaces;
    }

    private static void RequireSettingsKind(PartKind kind)
    {
        if (!IsSettingsKind(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind is not a settings part.");
        }
    }
}
