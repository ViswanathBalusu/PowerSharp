// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Threading;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx.Repairs;

/// <summary>The parts of a package after the package-level repairs: the part graph and the kind of every part in it.</summary>
internal sealed class PackageRepairResult
{
    private readonly Dictionary<PartName, DispatchedPart> _byName;

    internal PackageRepairResult(PartGraph graph, IReadOnlyList<DispatchedPart> parts)
    {
        Graph = graph;
        Parts = parts;
        _byName = new Dictionary<PartName, DispatchedPart>(parts.Count);
        foreach (DispatchedPart part in parts)
        {
            _byName.TryAdd(part.Node.Name, part);
        }
    }

    /// <summary>Gets the part graph: the parts that the package relationships reach, with the relationships that PS2104 and PS2107 dropped among its links.</summary>
    public PartGraph Graph { get; }

    /// <summary>Gets the dispatched parts, one per node of <see cref="Graph"/>, in node order.</summary>
    public IReadOnlyList<DispatchedPart> Parts { get; }

    /// <summary>Gets the dispatched part of a name; names compare ignoring the case of ASCII letters.</summary>
    /// <param name="name">The part name.</param>
    /// <param name="part">The part, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the part is in the graph.</returns>
    public bool TryGetPart(PartName name, [NotNullWhen(true)] out DispatchedPart? part)
    {
        return _byName.TryGetValue(name, out part);
    }
}

/// <summary>
/// The package-level repairs of the repair catalog of spec 21 section 6.10 (FR-PPTX-022, FR-PPTX-033, FR-PPTX-240): PS2101 and PS2102 (content types),
/// PS2104 to PS2107 (relationships and part names), PS2108 (root elements), PS2109 (ID lists) and PS2113 (unreachable parts), each reported once per
/// (code, part) through the <see cref="RepairLog"/> of the load.
/// </summary>
/// <remarks>
/// <para>
/// <b>Who repairs what.</b> <see cref="Run"/> is steps 3 and 4 of the reader pipeline (spec 21 section 3.2): it builds the <see cref="PartGraph"/>
/// (PS2104 drops a relationship whose target is missing, PS2107 one whose target is malformed or leaves the package, PS2113 leaves out an unreachable
/// part, PS2105 names a target spelled in another case), translates the repairs that the package layer has already made into the codes of the catalog
/// (below), and dispatches every part with <see cref="PartDispatcher"/> (PS2101, PS2102). The owners of the elements that referred to a dropped
/// relationship repair those elements themselves ("owners repair referencing elements"). <see cref="CheckRoot(DispatchedPart, string?, string?, OperationScope, LoadReportBuilder?, DiagnosticLocation?, DocumentFormat)"/>
/// is PS2108: the loader calls it on the root element of a part before it hands the part to the reader of its kind; the readers of the page parts expect
/// their root and refuse any other. PS2109, an ID-list entry that repeats a target, is repaired by the readers of the lists (the presentation part, the
/// masters, the comment authors), which keep the first entry.
/// </para>
/// <para>
/// <b>Repairs of the package layer.</b> The package layer of chapter 06 repairs three things before a PPTX reader sees the package, and reports them
/// with its own codes: two items whose names are equal ignoring case (PS0612; the later is ignored), a relationship whose identifier repeats one of the same
/// relationships part (PS0630; the first is kept) and a part that <c>[Content_Types].xml</c> gives no content type (PS0623; one is inferred from the
/// extension). The repairs are the ones that the catalog prescribes (PS2105 "ignore the later part", PS2106 "keep the first relationship", PS2101 "infer
/// from relationship type, then extension"), but a load must also report them with the codes of the catalog, so that the load report lists them and
/// <see cref="RepairPolicy.Strict"/> refuses them. The package layer keeps no record of these repairs other than its diagnostics, so the loader installs a
/// <see cref="PackageRepairObserver"/> in front of the sink of the load (<see cref="PackageRepairObserver.Observe(DiagnosticsOptions, out PackageRepairObserver)"/>)
/// and passes it to <see cref="Run"/>, which reports PS2105 for the part that was kept, PS2106 for the part whose relationships held the duplicate
/// (<c>/_rels/.rels</c> for the package), and dispatches a part without a declared content type by relationship type first with PS2101.
/// </para>
/// <para>
/// <b>Strict.</b> Every repair goes through the reporter of the load, so <see cref="RepairingDiagnosticsSink"/> fails a strict load on the first row marked
/// "strict fails" (all of these except PS2113). <see cref="Run"/> ends with a checkpoint, so such a load stops before any part is parsed.
/// </para>
/// </remarks>
internal static class PackageRepairs
{
    private const string P188 = "http://schemas.microsoft.com/office/powerpoint/2018/8/main";
    private const string CoreProperties = "http://schemas.openxmlformats.org/package/2006/metadata/core-properties";
    private const string ChartStyle = "http://schemas.microsoft.com/office/drawing/2012/chartStyle";
    private const string DiagramDrawing = "http://schemas.microsoft.com/office/drawing/2008/diagram";
    private const string ContentTypesItem = "[Content_Types].xml";

    // The root element of each part kind whose XML has one fixed root (ECMA-376 parts 1 and 2, [MS-PPTX], [MS-ODRAWXML]), in the Transitional namespaces that
    // the reader stack translates Strict names to. Kinds that are not listed (binary parts, custom XML items, VML, ink, unknown parts) are not checked.
    private static readonly FrozenDictionary<PartKind, (string Namespace, string LocalName)> s_roots = new Dictionary<PartKind, (string Namespace, string LocalName)>
    {
        [PartKind.Presentation] = (PptxNames.PresentationMl, PptxNames.Presentation),
        [PartKind.Slide] = (PptxNames.PresentationMl, PptxNames.Sld),
        [PartKind.SlideLayout] = (PptxNames.PresentationMl, PptxNames.SldLayout),
        [PartKind.SlideMaster] = (PptxNames.PresentationMl, PptxNames.SldMaster),
        [PartKind.NotesSlide] = (PptxNames.PresentationMl, PptxNames.Notes),
        [PartKind.NotesMaster] = (PptxNames.PresentationMl, PptxNames.NotesMaster),
        [PartKind.HandoutMaster] = (PptxNames.PresentationMl, PptxNames.HandoutMaster),
        [PartKind.PresentationProperties] = (PptxNames.PresentationMl, "presentationPr"),
        [PartKind.ViewProperties] = (PptxNames.PresentationMl, "viewPr"),
        [PartKind.CommentAuthors] = (PptxNames.PresentationMl, "cmAuthorLst"),
        [PartKind.LegacyComments] = (PptxNames.PresentationMl, "cmLst"),
        [PartKind.Tags] = (PptxNames.PresentationMl, "tagLst"),
        [PartKind.SlideUpdateInfo] = (PptxNames.PresentationMl, "sldSyncPr"),
        [PartKind.ModernAuthors] = (P188, "authorLst"),
        [PartKind.ModernComments] = (P188, "cmLst"),
        [PartKind.Theme] = (PptxNames.DrawingMl, "theme"),
        [PartKind.ThemeOverride] = (PptxNames.DrawingMl, "themeOverride"),
        [PartKind.TableStyles] = (PptxNames.DrawingMl, "tblStyleLst"),
        [PartKind.CustomXmlProperties] = (CustomXmlMapper.DatastoreNamespace, "datastoreItem"),
        [PartKind.CoreProperties] = (CoreProperties, "coreProperties"),
        [PartKind.ExtendedProperties] = (DocPropertiesXml.ExtendedNamespace, "Properties"),
        [PartKind.CustomProperties] = (DocPropertiesXml.CustomNamespace, "Properties"),
        [PartKind.Chart] = (GraphicDataUriTable.ChartUri, "chartSpace"),
        [PartKind.ChartUserShapes] = (GraphicDataUriTable.ChartUri, "userShapes"),
        [PartKind.ChartEx] = (GraphicDataUriTable.ChartExUri, "chartSpace"),
        [PartKind.ChartStyle] = (ChartStyle, "chartStyle"),
        [PartKind.ChartColorStyle] = (ChartStyle, "colorStyle"),
        [PartKind.DiagramData] = (GraphicDataUriTable.SmartArtUri, "dataModel"),
        [PartKind.DiagramLayout] = (GraphicDataUriTable.SmartArtUri, "layoutDef"),
        [PartKind.DiagramQuickStyle] = (GraphicDataUriTable.SmartArtUri, "styleDef"),
        [PartKind.DiagramColors] = (GraphicDataUriTable.SmartArtUri, "colorsDef"),
        [PartKind.DiagramDrawing] = (DiagramDrawing, "drawing"),
    }.ToFrozenDictionary();

    /// <summary>
    /// Runs the package-level repairs of a load: builds the part graph, reports the repairs that the package layer made under the codes of the catalog, and
    /// dispatches every part (steps 3 and 4 of spec 21 section 3.2).
    /// </summary>
    /// <param name="package">The package, opened in the operation of <paramref name="scope"/>.</param>
    /// <param name="scope">The operation of the load, which supplies the reporter, the limits and the cancellation.</param>
    /// <param name="report">
    /// The report of the load, or <see langword="null"/>: with a report the repairs go through its <see cref="LoadReportBuilder.Repairs"/> log and the graph and
    /// dispatch stages are timed; without one the repairs are reported to the reporter of <paramref name="scope"/> directly.
    /// </param>
    /// <param name="observer">
    /// The observer that the sink of the load was wrapped in before the package was opened, or <see langword="null"/>: without it the repairs of the package
    /// layer (PS0612, PS0623, PS0630) are not reported again as PS2105, PS2101 and PS2106.
    /// </param>
    /// <returns>The graph and the dispatched parts.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="package"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    /// <exception cref="DiagnosticAbortedException">A repair aborted the operation, for example one that <see cref="RepairPolicy.Strict"/> refuses.</exception>
    /// <exception cref="ResourceLimitExceededException">A relationships part exceeds a limit.</exception>
    public static PackageRepairResult Run(OpcPackage package, OperationScope scope, LoadReportBuilder? report = null, PackageRepairObserver? observer = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(scope);
        DiagnosticsReporter diagnostics = scope.Diagnostics;
        RepairLog? repairs = report?.Repairs;

        PartGraph graph;
        using (Time(report, LoadStages.Graph))
        {
            graph = PartGraph.Build(package, scope, repairs);
            if (observer is not null)
            {
                ReportDuplicateItems(observer, package, diagnostics, repairs);
                ReportDuplicateRelationshipIds(observer, graph, diagnostics, repairs);
            }
        }

        IReadOnlyList<DispatchedPart> parts;
        using (Time(report, LoadStages.Dispatch))
        {
            parts = PartDispatcher.DispatchAll(graph, scope, repairs, observer is null ? null : UndeclaredParts(observer, graph));
        }

        // A repair that the strict policy refuses has asked the operation to abort; stop here, before any part is parsed.
        diagnostics.ThrowIfAborted();
        return new PackageRepairResult(graph, parts);
    }

    /// <summary>Tells whether an element is the root that parts of a kind must have; a kind without one fixed root accepts any element.</summary>
    /// <param name="kind">The kind of the part.</param>
    /// <param name="namespaceUri">The namespace of the root element, after Strict names were translated to Transitional; <see langword="null"/> when there is none.</param>
    /// <param name="localName">The local name of the root element; <see langword="null"/> when the part has no root element.</param>
    /// <returns><see langword="true"/> when the element is the root of the kind, or the kind has no fixed root.</returns>
    public static bool IsExpectedRoot(PartKind kind, string? namespaceUri, string? localName)
    {
        if (!s_roots.TryGetValue(kind, out (string Namespace, string LocalName) root))
        {
            return true;
        }

        return string.Equals(namespaceUri, root.Namespace, StringComparison.Ordinal) && string.Equals(localName, root.LocalName, StringComparison.Ordinal);
    }

    /// <summary>
    /// Checks the root element of a part against its kind (PS2108, spec 21 section 6.10): a part whose root is not the one of its kind is kept as an unknown
    /// part, preserved as read with its relationships; for the main part the repair is fatal.
    /// </summary>
    /// <param name="part">The dispatched part.</param>
    /// <param name="namespaceUri">The namespace of the root element as the reader of the part reports it (Strict names translated), or <see langword="null"/>.</param>
    /// <param name="localName">The local name of the root element, or <see langword="null"/> when the part has no root element.</param>
    /// <param name="scope">The operation of the load.</param>
    /// <param name="report">The report of the load, or <see langword="null"/> to report to the reporter of <paramref name="scope"/> directly.</param>
    /// <param name="location">Where the root element is (the part, line and column), or <see langword="null"/> to name the part alone.</param>
    /// <param name="format">The format that is being read, recorded on the exception of a main part that is not a presentation.</param>
    /// <returns><paramref name="part"/> when its root is the expected one; otherwise the part dispatched to <see cref="PartKind.Unknown"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">The part is the main part and its root element is not <c>p:presentation</c> (PS2108).</exception>
    public static DispatchedPart CheckRoot(
        DispatchedPart part,
        string? namespaceUri,
        string? localName,
        OperationScope scope,
        LoadReportBuilder? report = null,
        DiagnosticLocation? location = null,
        DocumentFormat format = DocumentFormat.Pptx)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(scope);
        if (IsExpectedRoot(part.Kind, namespaceUri, localName))
        {
            return part;
        }

        string name = part.Node.Name.Value;
        DiagnosticLocation where = location ?? new DiagnosticLocation(PartName: name);
        if (part.Kind == PartKind.Presentation)
        {
            string root = string.IsNullOrEmpty(localName) ? "missing" : MessageText.Sanitize(localName);
            PptxReader.ThrowCorrupt(
                scope.Diagnostics,
                format,
                DiagnosticDescriptors.UnexpectedRootElement.Code,
                "The main part " + MessageText.Sanitize(name) + " is not a presentation: its root element is " + root + ", not p:presentation.",
                where with { PartName = name });
        }

        Repair(DiagnosticDescriptors.UnexpectedRootElement, name, where, scope.Diagnostics, report?.Repairs);
        return part with { Row = PptxPartTable.Get(PartKind.Unknown), Basis = PartDispatchBasis.None };
    }

    /// <summary>
    /// Moves the reader of a part to its root element and checks it against the kind of the part, as
    /// <see cref="CheckRoot(DispatchedPart, string?, string?, OperationScope, LoadReportBuilder?, DiagnosticLocation?, DocumentFormat)"/> does.
    /// </summary>
    /// <param name="part">The dispatched part.</param>
    /// <param name="reader">The reader of the part, before its first node or on its root element; on return it is on the root element when there is one.</param>
    /// <param name="scope">The operation of the load.</param>
    /// <param name="report">The report of the load, or <see langword="null"/>.</param>
    /// <param name="format">The format that is being read.</param>
    /// <returns><paramref name="part"/> when its root is the expected one; otherwise the part dispatched to <see cref="PartKind.Unknown"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="report"/> is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">The part is the main part and its root element is not <c>p:presentation</c> (PS2108).</exception>
    /// <exception cref="XmlException">The part is not well-formed XML before its root element (PS2103 is the loader's).</exception>
    public static DispatchedPart CheckRoot(DispatchedPart part, PptxPartReader reader, OperationScope scope, LoadReportBuilder? report = null, DocumentFormat format = DocumentFormat.Pptx)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(scope);
        return reader.MoveToContent() == XmlNodeType.Element
            ? CheckRoot(part, reader.NamespaceURI, reader.LocalName, scope, report, reader.CurrentLocation(), format)
            : CheckRoot(part, null, null, scope, report, reader.CurrentLocation(), format);
    }

    // PS0612 -> PS2105: the package layer ignored a later item whose name equals an earlier one ignoring case. The repair names the part that was kept.
    private static void ReportDuplicateItems(PackageRepairObserver observer, OpcPackage package, DiagnosticsReporter diagnostics, RepairLog? repairs)
    {
        foreach (DiagnosticLocation location in observer.TakeDuplicatePartItems())
        {
            string? name = NameOfDuplicateItem(package, location.PartName!);
            if (name is not null)
            {
                Repair(DiagnosticDescriptors.PartNameConflict, name, location, diagnostics, repairs);
            }
        }
    }

    // PS0630 -> PS2106: the package layer kept the first of two relationships with one identifier. The repair names the part whose relationships held the
    // duplicate, as the relationship repairs of the graph do; the package layer names the relationships part, sanitized, which is matched the same way.
    private static void ReportDuplicateRelationshipIds(PackageRepairObserver observer, PartGraph graph, DiagnosticsReporter diagnostics, RepairLog? repairs)
    {
        IReadOnlyList<DiagnosticLocation> observed = observer.TakeDuplicateRelationshipIds();
        if (observed.Count == 0)
        {
            return;
        }

        var sources = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [MessageText.Sanitize(PartName.PackageRelationships.Value)] = PartName.PackageRelationships.Value,
        };
        foreach (PartGraphNode node in graph.Nodes)
        {
            sources.TryAdd(MessageText.Sanitize(node.Name.GetRelationshipsPartName().Value), node.Name.Value);
        }

        foreach (DiagnosticLocation location in observed)
        {
            string text = location.PartName!;
            Repair(DiagnosticDescriptors.RelationshipIdDuplicate, sources.GetValueOrDefault(text, text), location, diagnostics, repairs);
        }
    }

    // PS0623 -> PS2101: the parts of the graph whose content type the package layer inferred, matched by their sanitized names.
    private static HashSet<PartName>? UndeclaredParts(PackageRepairObserver observer, PartGraph graph)
    {
        IReadOnlyList<DiagnosticLocation> observed = observer.TakeMissingContentTypes();
        if (observed.Count == 0)
        {
            return null;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (DiagnosticLocation location in observed)
        {
            names.Add(location.PartName!);
        }

        var undeclared = new HashSet<PartName>();
        foreach (PartGraphNode node in graph.Nodes)
        {
            if (names.Contains(MessageText.Sanitize(node.Name.Value)))
            {
                undeclared.Add(node.Name);
            }
        }

        return undeclared;
    }

    // The name that PS2105 reports for an item that the package layer ignored: the name of the part that was kept under the same name ignoring case, the item's
    // own name when it is a relationships part or names no kept part, and null for a second content-types stream, which is no part.
    private static string? NameOfDuplicateItem(OpcPackage package, string itemText)
    {
        ReadOnlySpan<char> item = itemText.AsSpan().TrimStart('/');
        if (item.Equals(ContentTypesItem, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (!PartName.TryParse("/" + item.ToString(), out PartName name, out _))
        {
            return itemText;
        }

        return package.GetPart(name)?.Name.Value ?? name.Value;
    }

    // A repair of the catalog: through the log when there is one (once per code and part), otherwise to the reporter, de-duplicated by part.
    private static void Repair(DiagnosticDescriptor descriptor, string partName, DiagnosticLocation location, DiagnosticsReporter diagnostics, RepairLog? repairs)
    {
        if (repairs is not null)
        {
            _ = repairs.Report(descriptor, partName, location: location);
            return;
        }

        diagnostics.Report(descriptor, location with { PartName = partName }, deduplicationKey: partName);
    }

    private static LoadReportBuilder.StageTimer Time(LoadReportBuilder? report, string stage)
    {
        return report is null ? default : report.Time(stage);
    }
}

/// <summary>
/// A diagnostics sink that watches the repairs of the package layer that the PPTX reader must report under the codes of its repair catalog (spec 21 section
/// 6.10): PS0612 (two items with one name ignoring case; PS2105), PS0623 (a part without content type; PS2101) and PS0630 (a duplicate relationship
/// identifier; PS2106). It records where they occurred and passes every diagnostic on to the sink of the caller; <see cref="PackageRepairs.Run"/> takes the
/// records.
/// </summary>
/// <remarks>
/// <para>
/// <b>Seeing what the caller hides.</b> The three codes must reach the observer even when the caller's options would hide them, so
/// <see cref="Observe(DiagnosticsOptions, out PackageRepairObserver)"/> returns options whose reporter delivers warnings, does not suppress the three codes
/// and does not override their severity; the observer applies the caller's minimum severity, suppression and overrides to what it passes on, so the caller's
/// sink sees what it would have seen. The per-code and total caps of the reporter still apply: past <c>MaxPerCode</c> occurrences of one code the observer
/// sees no more of them, and the parts of those are not reported again.
/// </para>
/// <para>The observer is thread-safe.</para>
/// </remarks>
internal sealed class PackageRepairObserver : IDiagnosticsSink
{
    /// <summary>PS0612, DuplicatePartName, of the package layer.</summary>
    internal static readonly DiagnosticCode DuplicatePartNameCode = Code("PS0612");

    /// <summary>PS0623, MissingContentType, of the package layer.</summary>
    internal static readonly DiagnosticCode MissingContentTypeCode = Code("PS0623");

    /// <summary>PS0630, DuplicateRelationshipId, of the package layer.</summary>
    internal static readonly DiagnosticCode DuplicateRelationshipIdCode = Code("PS0630");

    private readonly IDiagnosticsSink _inner;
    private readonly DiagnosticSeverity _innerMinimum;
    private readonly IReadOnlySet<DiagnosticCode> _innerSuppressed;
    private readonly IReadOnlyDictionary<DiagnosticCode, DiagnosticSeverity> _innerOverrides;
    private readonly Lock _gate = new();
    private readonly List<DiagnosticLocation> _duplicateItems = [];
    private readonly List<DiagnosticLocation> _missingContentTypes = [];
    private readonly List<DiagnosticLocation> _duplicateIds = [];

    private PackageRepairObserver(DiagnosticsOptions options)
    {
        _inner = options.Sink;
        _innerMinimum = options.MinimumSeverity;
        _innerSuppressed = options.Suppressed;
        _innerOverrides = options.SeverityOverrides;
    }

    /// <summary>
    /// Wraps the sink of diagnostics options in an observer, and returns the options that the reporter of the load is made from; the load opens its package
    /// and passes the observer to <see cref="PackageRepairs.Run"/>.
    /// </summary>
    /// <param name="options">The caller's diagnostics options.</param>
    /// <param name="observer">The observer, which passes everything on to the caller's sink as the caller's options would.</param>
    /// <returns>The options with the observer as their sink, a minimum severity of at most <see cref="DiagnosticSeverity.Warning"/>, and the three observed codes neither suppressed nor overridden.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    public static DiagnosticsOptions Observe(DiagnosticsOptions options, out PackageRepairObserver observer)
    {
        ArgumentNullException.ThrowIfNull(options);
        observer = new PackageRepairObserver(options);

        IReadOnlySet<DiagnosticCode> suppressed = options.Suppressed;
        if (IsObserved(suppressed))
        {
            HashSet<DiagnosticCode> kept = [.. suppressed];
            kept.ExceptWith([DuplicatePartNameCode, MissingContentTypeCode, DuplicateRelationshipIdCode]);
            suppressed = kept;
        }

        IReadOnlyDictionary<DiagnosticCode, DiagnosticSeverity> overrides = options.SeverityOverrides;
        if (overrides.ContainsKey(DuplicatePartNameCode) || overrides.ContainsKey(MissingContentTypeCode) || overrides.ContainsKey(DuplicateRelationshipIdCode))
        {
            var kept = new Dictionary<DiagnosticCode, DiagnosticSeverity>();
            foreach (KeyValuePair<DiagnosticCode, DiagnosticSeverity> pair in overrides)
            {
                if (!IsObserved(pair.Key))
                {
                    kept.Add(pair.Key, pair.Value);
                }
            }

            overrides = kept;
        }

        DiagnosticSeverity minimum = options.MinimumSeverity > DiagnosticSeverity.Warning ? DiagnosticSeverity.Warning : options.MinimumSeverity;
        return options with { Sink = observer, MinimumSeverity = minimum, Suppressed = suppressed, SeverityOverrides = overrides };
    }

    /// <inheritdoc/>
    public DiagnosticAction Report(Diagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        Diagnostic delivered = diagnostic;
        if (IsObserved(diagnostic.Code))
        {
            if (diagnostic.Location is { PartName: not null } location)
            {
                lock (_gate)
                {
                    ListOf(diagnostic.Code).Add(location);
                }
            }

            if (_innerSuppressed.Contains(diagnostic.Code))
            {
                return DiagnosticAction.Continue;
            }

            if (_innerOverrides.TryGetValue(diagnostic.Code, out DiagnosticSeverity severity))
            {
                delivered = diagnostic with { Severity = severity };
            }
        }

        return delivered.Severity >= _innerMinimum ? _inner.Report(delivered) : DiagnosticAction.Continue;
    }

    /// <inheritdoc/>
    public bool IsEnabled(DiagnosticSeverity severity)
    {
        // Warnings are wanted whatever the caller's sink accepts, because the observed codes are warnings.
        return severity >= DiagnosticSeverity.Warning || _inner.IsEnabled(severity);
    }

    /// <summary>Takes the locations of the PS0612 diagnostics seen so far (the item names as the package layer reported them), in order of arrival.</summary>
    /// <returns>The locations; the observer forgets them.</returns>
    internal IReadOnlyList<DiagnosticLocation> TakeDuplicatePartItems()
    {
        return Take(_duplicateItems);
    }

    /// <summary>Takes the locations of the PS0623 diagnostics seen so far (the part names, sanitized), in order of arrival.</summary>
    /// <returns>The locations; the observer forgets them.</returns>
    internal IReadOnlyList<DiagnosticLocation> TakeMissingContentTypes()
    {
        return Take(_missingContentTypes);
    }

    /// <summary>Takes the locations of the PS0630 diagnostics seen so far (the relationships parts, sanitized, with line and column), in order of arrival.</summary>
    /// <returns>The locations; the observer forgets them.</returns>
    internal IReadOnlyList<DiagnosticLocation> TakeDuplicateRelationshipIds()
    {
        return Take(_duplicateIds);
    }

    private static bool IsObserved(DiagnosticCode code)
    {
        return code == DuplicatePartNameCode || code == MissingContentTypeCode || code == DuplicateRelationshipIdCode;
    }

    private static bool IsObserved(IReadOnlySet<DiagnosticCode> codes)
    {
        return codes.Contains(DuplicatePartNameCode) || codes.Contains(MissingContentTypeCode) || codes.Contains(DuplicateRelationshipIdCode);
    }

    private static DiagnosticCode Code(string value)
    {
        return DiagnosticCode.Parse(value, CultureInfo.InvariantCulture);
    }

    private List<DiagnosticLocation> ListOf(DiagnosticCode code)
    {
        return code == DuplicatePartNameCode ? _duplicateItems : code == MissingContentTypeCode ? _missingContentTypes : _duplicateIds;
    }

    private ReadOnlyCollection<DiagnosticLocation> Take(List<DiagnosticLocation> list)
    {
        lock (_gate)
        {
            DiagnosticLocation[] taken = [.. list];
            list.Clear();
            return new ReadOnlyCollection<DiagnosticLocation>(taken);
        }
    }
}
