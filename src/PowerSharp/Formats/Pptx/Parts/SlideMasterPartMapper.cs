// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Defaults;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Formats.Pptx.Parts;

/// <summary>A layout of a master with the part it is read from.</summary>
/// <param name="Layout">The layout.</param>
/// <param name="Part">The slide-layout part, as a node of the part graph.</param>
/// <param name="RelationshipId">
/// The identifier of the relationship of the master part that leads to the layout part: the <c>r:id</c> of its <c>p:sldLayoutId</c> entry, or for a layout that the
/// master does not list (PS2120) the relationship the master part has to it anyway, <see langword="null"/> when it has none.
/// </param>
internal readonly record struct MasterLayoutPart(SlideLayout Layout, PartGraphNode Part, string? RelationshipId);

/// <summary>What <see cref="SlideMasterPartMapper.Read"/> found besides the master it filled: what the save needs, the theme part and the layouts it lists.</summary>
internal sealed class SlideMasterPartReadResult
{
    private readonly HashSet<SlideLayout> _withoutFileIds;
    private readonly Dictionary<SlideLayout, DiagnosticLocation> _locations;

    internal SlideMasterPartReadResult(
        SlideMaster master,
        PartGraphNode part,
        PagePartLayout layout,
        PartGraphNode? themePart,
        IReadOnlyList<MasterLayoutPart> layouts,
        HashSet<SlideLayout> withoutFileIds,
        Dictionary<SlideLayout, DiagnosticLocation> locations)
    {
        Master = master;
        Part = part;
        Layout = layout;
        ThemePart = themePart;
        Layouts = layouts;
        _withoutFileIds = withoutFileIds;
        _locations = locations;
    }

    /// <summary>Gets the master that the read filled.</summary>
    public SlideMaster Master { get; }

    /// <summary>Gets the slide-master part, as a node of the part graph.</summary>
    public PartGraphNode Part { get; }

    /// <summary>Gets what the save of the part needs besides the model (<see cref="PageWriteOptions.Layout"/>).</summary>
    public PagePartLayout Layout { get; }

    /// <summary>
    /// Gets the part of the master's theme (its <c>theme</c> relationship, FR-PPTX-134), which the theme reader of chapter 08 reads into
    /// <see cref="SlideMaster.Theme"/>, or <see langword="null"/> when the master has none: the master then keeps the default theme, which the theme repairs of
    /// chapter 08 report (PS0801).
    /// </summary>
    public PartGraphNode? ThemePart { get; }

    /// <summary>
    /// Gets the layouts of <c>p:sldLayoutIdLst</c> in list order, each made for its part with the ID of its entry and not yet attached:
    /// <see cref="SlideMasterPartMapper.AttachLayouts"/> attaches them to <see cref="SlideMaster.Layouts"/>.
    /// </summary>
    public IReadOnlyList<MasterLayoutPart> Layouts { get; }

    // An entry without an id attribute, which the schema allows: the layout gets the next ID without a diagnostic.
    internal bool HasFileId(SlideLayout layout)
    {
        return !_withoutFileIds.Contains(layout);
    }

    internal DiagnosticLocation? LocationOf(SlideLayout layout)
    {
        return _locations.TryGetValue(layout, out DiagnosticLocation? location) ? location : null;
    }
}

/// <summary>
/// The relationships of a slide-master part that a save writes, with the identifiers that <c>p:sldLayoutIdLst</c> writes (FR-PPTX-134).
/// <see cref="SlideMasterPartMapper.PlanRelationships"/> makes it.
/// </summary>
internal sealed class SlideMasterPartRelationships
{
    private readonly Dictionary<SlideLayout, string> _layoutIds;

    internal SlideMasterPartRelationships(ImmutableArray<Relationship> relationships, Dictionary<SlideLayout, string> layoutIds)
    {
        Relationships = relationships;
        _layoutIds = layoutIds;
    }

    /// <summary>Gets every relationship of the slide-master part; the relationships part is written from this list.</summary>
    public ImmutableArray<Relationship> Relationships { get; }

    /// <summary>Gets the identifier of the relationship that leads to the part of a layout.</summary>
    /// <param name="layout">A layout of the master.</param>
    /// <param name="id">The identifier, or <see langword="null"/> when the plan has no relationship for the layout.</param>
    /// <returns><see langword="true"/> when the plan has a relationship for the layout.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
    public bool TryGetId(SlideLayout layout, [NotNullWhen(true)] out string? id)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return _layoutIds.TryGetValue(layout, out id);
    }
}

/// <summary>
/// Reads and writes slide-master parts, <c>p:sldMaster</c> (spec 21 section 5.5, FR-PPTX-134, SR-PPTX-032; spec 07 SR-DOM-022): the attribute <c>preserve</c>,
/// <c>p:cSld</c> and the hand-offs of <c>p:clrMap</c> (chapter 08), <c>p:transition</c> and <c>p:timing</c> (chapter 20), <c>p:hf</c> (chapter 07) and
/// <c>p:txStyles</c> (chapter 11) through <see cref="CommonSlideDataMapper"/>, <c>p:sldLayoutIdLst</c>, the required relationships to the layouts and the theme, and
/// the repair PS2121.
/// </summary>
/// <remarks>
/// <para>
/// <b>Layouts.</b> Each <c>p:sldLayoutId</c> names its part through <c>r:id</c>, resolved through the part graph. An entry without <c>r:id</c> is dropped with PS0410;
/// one whose relationship is missing or leads to a part of another kind is dropped with PS2104 (unless the part graph already reported the relationship); one
/// that names a part an earlier entry, of this master or of an earlier master of the load, named is dropped with PS2109. <c>MaxLayoutsPerMaster</c> is checked
/// before a layout is made. The read makes a detached layout per entry, with the ID of the entry, and <see cref="AttachLayouts"/> attaches the layouts of every
/// master of the load once all their IDs are known: IDs that are out of range or repeated get new IDs with PS0702, all valid IDs being reserved before any new
/// one is given, as the presentation-part reader does for the masters (SR-DOM-003). The content of an entry (its <c>p:extLst</c>) and unknown attributes of the
/// list are passed over: no model node owns them. A second <c>p:sldLayoutIdLst</c> is read into the same list.
/// </para>
/// <para>
/// <b>Theme.</b> The theme part is the theme reader's (chapter 08, T08.01.05): the read returns it as <see cref="SlideMasterPartReadResult.ThemePart"/> and
/// <see cref="PlanRelationships"/> relates the saved master part to the part of the master's theme.
/// </para>
/// <para>
/// <b>Hand-offs.</b> <c>p:hf</c> is mapped into <see cref="SlideMaster.HeaderFooter"/> by <see cref="HeaderFooterMapper"/> (T07.06.05). While the rows of <c>p:clrMap</c> and
/// <c>p:txStyles</c> are placeholders their elements are preserved at their slots and written back in the order of SR-PPTX-032. The text styles of SR-DOM-022 come with the handler of chapter 11 (T07.10.01).
/// </para>
/// <para>
/// <b>Masters without layouts.</b> <see cref="AddBlankLayouts"/> gives a master that ends the load without layouts a blank layout, with PS2121; call it after
/// <see cref="SlideLayoutPartMapper.AttachUnlistedLayouts"/>, which may give such a master its layouts.
/// </para>
/// </remarks>
internal static class SlideMasterPartMapper
{
    /// <summary>The local name of the list of the layouts of a master, <c>p:sldLayoutIdLst</c>.</summary>
    internal const string LayoutIdList = "sldLayoutIdLst";

    /// <summary>The name that <see cref="AddBlankLayouts"/> gives the layout it adds (spec 07 section 6.12).</summary>
    internal const string BlankLayoutName = "Blank";

    private const string P = PptxNames.PresentationMl;
    private const string R = PptxNames.Relationships;
    private const string LayoutIdEntry = "sldLayoutId";
    private const string RelationshipIdAttribute = "r:id";
    private const string Preserve = "preserve";

    private static readonly DiagnosticDescriptor s_invalidValue = new(
        DiagnosticCode.Parse("PS0410", CultureInfo.InvariantCulture),
        "InvalidValue",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.SourceCorruption,
        CompositeFormatTemplate.Parse("A value could not be parsed for its type, or a required value is missing; the default is used."),
        "ps0410");

    private static readonly PptxAttributeOrder s_entryOrder = new("id", RelationshipIdAttribute);
    private static readonly string s_layoutRelationshipType = PptxPartTable.Get(PartKind.SlideLayout).RelationshipTypes[0];
    private static readonly string s_themeRelationshipType = PptxPartTable.Get(PartKind.Theme).RelationshipTypes[0];

    /// <summary>Reads a slide-master part into a master; see the remarks of the class.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader of the part, before its first node or on its root; on return it is on the end tag of the root.</param>
    /// <param name="master">The master, as the presentation-part reader made and attached it: its shape tree holds no shapes and it has no layouts.</param>
    /// <param name="part">The slide-master part, as a node of the part graph, whose relationships resolve the <c>r:id</c> of the layouts and lead to the theme.</param>
    /// <param name="options">The options of the read, or <see langword="null"/> for <see cref="PageReadOptions.Default"/>.</param>
    /// <param name="claimedLayouts">
    /// The layout parts that the masters read so far in this load listed, which this read adds its own to, or <see langword="null"/> when the master is read on
    /// its own: a part that a master listed is not listed again.
    /// </param>
    /// <returns>What the save needs, the theme part and the layouts.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="options"/> and <paramref name="claimedLayouts"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The root element of the part is not <c>p:sldMaster</c>.</exception>
    /// <exception cref="CorruptDocumentException">A repair under <see cref="RepairPolicy.Strict"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of the operation was exceeded.</exception>
    /// <exception cref="XmlException">The part is not well-formed.</exception>
    public static SlideMasterPartReadResult Read(
        PptxReadContext context,
        PptxPartReader reader,
        SlideMaster master,
        PartGraphNode part,
        PageReadOptions? options = null,
        ISet<PartGraphNode>? claimedLayouts = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(master);
        ArgumentNullException.ThrowIfNull(part);
        var list = new LayoutListReading(context, master, part, options?.Report, claimedLayouts ?? new HashSet<PartGraphNode>(ReferenceEqualityComparer.Instance));
        PagePartLayout layout = CommonSlideDataMapper.Read(context, reader, master, PageSchema.Master, values => ReadRootAttributes(values, master), options, list.ReadRootChild);
        return new SlideMasterPartReadResult(
            master,
            part,
            layout,
            CommonSlideDataMapper.FindRelated(part, PartKind.Theme),
            list.Layouts,
            list.WithoutFileIds,
            list.Locations);
    }

    /// <summary>
    /// Attaches the layouts that <see cref="Read"/> made for every master of a load to <see cref="SlideMaster.Layouts"/>, in list order: the IDs of the entries are
    /// reserved first, for all masters in order, then an ID that is out of range or that an earlier master or layout took gets a new one with PS0702, and an entry
    /// without an ID gets the next one without a diagnostic (SR-DOM-003, INV-DOM-2).
    /// </summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="masters">What <see cref="Read"/> returned for each master of the load, in the order of <c>p:sldMasterIdLst</c>.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The layouts were attached before.</exception>
    /// <exception cref="ResourceLimitExceededException">The master-and-layout ID space is exhausted.</exception>
    public static void AttachLayouts(PptxReadContext context, IReadOnlyList<SlideMasterPartReadResult> masters)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(masters);
        if (masters.Count == 0)
        {
            return;
        }

        Presentation presentation = masters[0].Master.HomePresentation;
        var withFileIds = new List<SlideBase>();
        var withoutIds = new List<SlideLayout>();
        foreach (SlideMasterPartReadResult master in masters)
        {
            ArgumentNullException.ThrowIfNull(master, nameof(masters));
            foreach (MasterLayoutPart entry in master.Layouts)
            {
                if (master.HasFileId(entry.Layout))
                {
                    withFileIds.Add(entry.Layout);
                }
                else
                {
                    withoutIds.Add(entry.Layout);
                }
            }
        }

        foreach (PageIdRepair repair in presentation.PageIds.ReserveFileIds(withFileIds))
        {
            var layout = (SlideLayout)repair.Page;
            DiagnosticLocation? location = null;
            foreach (SlideMasterPartReadResult master in masters)
            {
                location ??= master.LocationOf(layout);
            }

            context.Scope.Diagnostics.Report(DiagnosticDescriptors.MasterLayoutIdRepaired, location, default, location?.PartName ?? string.Empty);
        }

        foreach (SlideLayout layout in withoutIds)
        {
            _ = presentation.PageIds.AssignNewId(layout);
        }

        foreach (SlideMasterPartReadResult master in masters)
        {
            var layouts = new List<SlideLayout>(master.Layouts.Count);
            foreach (MasterLayoutPart entry in master.Layouts)
            {
                layouts.Add(entry.Layout);
            }

            master.Master.Layouts.AttachRangeAt(master.Master.Layouts.Count, layouts);
        }
    }

    /// <summary>
    /// Gives every master that has no layouts a blank layout, with PS2121 (spec 21 section 6.10): through the repair log of the load when there is one, which fails
    /// the load under <see cref="RepairPolicy.Strict"/>, otherwise through the reporter of the operation. The layout has the type
    /// <see cref="SlideLayoutType.Blank"/>, the name <see cref="BlankLayoutName"/>, a new ID and the content of the blank layout of the default template (FR-DOM-321): the date,
    /// footer and slide-number placeholders, which take their frames and formats from those of the master. It has no part, so the save writes a new one.
    /// </summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="masters">The masters of the load.</param>
    /// <param name="report">The report of the load, or <see langword="null"/>.</param>
    /// <param name="partName">Gives the name of the part of a master, which the diagnostic names, or <see langword="null"/> to name none.</param>
    /// <returns>The layouts that were added, in the order of their masters.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="masters"/> is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">A master has no layouts and the repair policy is <see cref="RepairPolicy.Strict"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The master-and-layout ID space is exhausted.</exception>
    public static IReadOnlyList<SlideLayout> AddBlankLayouts(
        PptxReadContext context,
        IEnumerable<SlideMaster> masters,
        LoadReportBuilder? report = null,
        Func<SlideMaster, string?>? partName = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(masters);
        var added = new List<SlideLayout>();
        foreach (SlideMaster master in masters)
        {
            ArgumentNullException.ThrowIfNull(master, nameof(masters));
            if (master.Layouts.Count > 0)
            {
                continue;
            }

            string name = partName?.Invoke(master) ?? master.DiagnosticName;
            if (report is not null)
            {
                _ = report.Repairs.Report(DiagnosticDescriptors.MasterWithoutLayouts, name);
            }
            else
            {
                context.Scope.Diagnostics.Report(DiagnosticDescriptors.MasterWithoutLayouts, new DiagnosticLocation(PartName: name), default, name);
            }

            var layout = new SlideLayout(master.HomePresentation) { LayoutType = SlideLayoutType.Blank };
            LayoutTemplates.ApplyTo(layout, SlideLayoutType.Blank);
            layout.Name = BlankLayoutName;
            _ = master.HomePresentation.PageIds.AssignNewId(layout);
            master.Layouts.AttachRangeAt(0, [layout]);
            added.Add(layout);
        }

        return added;
    }

    /// <summary>Writes a slide-master part.</summary>
    /// <param name="master">The master.</param>
    /// <param name="relationships">The relationships of the part, from <see cref="PlanRelationships"/> for this master, which give the <c>r:id</c> of the layouts.</param>
    /// <param name="output">The stream that receives the part; it is not closed.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <param name="partName">The name of the part.</param>
    /// <param name="options">The options of the write, with the layout of the read for a master that was read; <see langword="null"/> for <see cref="PageWriteOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The relationships have no relationship for a layout of the master, or the shape tree holds content that its writer cannot write yet.</exception>
    public static void Write(SlideMaster master, SlideMasterPartRelationships relationships, Stream output, OperationScope scope, string partName, PageWriteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(master);
        ArgumentNullException.ThrowIfNull(relationships);
        CommonSlideDataMapper.Write(
            master,
            PageSchema.Master,
            writer => writer.WriteBoolean(Preserve, master.Preserve, omitWhen: false),
            output,
            scope,
            partName,
            options,
            (writer, localName) => WriteRootChild(writer, localName, master, relationships));
    }

    /// <summary>
    /// Plans the relationships of a slide-master part (FR-PPTX-134): one to the part of each layout, in layout order, then one to the theme part. A relationship
    /// that exists to the same target keeps its identifier, a new one is appended with the next free identifier, and a relationship to a layout part or a theme
    /// part that the master no longer uses is dropped: nothing refers to it. Every other relationship is kept as it is, so that preserved content keeps its target.
    /// </summary>
    /// <param name="master">The master.</param>
    /// <param name="existing">The relationships of the master part so far, with their internal targets resolved to the names of the saved package; empty for a new part.</param>
    /// <param name="masterPart">The name of the slide-master part in the saved package.</param>
    /// <param name="layoutPart">Gives the name, in the saved package, of the part of each layout of the master.</param>
    /// <param name="themePart">The name of the part of the master's theme in the saved package.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="master"/> or <paramref name="layoutPart"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="existing"/> is not initialized.</exception>
    public static SlideMasterPartRelationships PlanRelationships(
        SlideMaster master,
        ImmutableArray<Relationship> existing,
        PartName masterPart,
        Func<SlideLayout, PartName> layoutPart,
        PartName themePart)
    {
        ArgumentNullException.ThrowIfNull(master);
        ArgumentNullException.ThrowIfNull(layoutPart);
        var targets = new List<PartName>(master.Layouts.Count);
        var used = new HashSet<PartName>();
        foreach (SlideLayout layout in master.Layouts)
        {
            PartName target = layoutPart(layout);
            targets.Add(target);
            _ = used.Add(target);
        }

        ImmutableArray<Relationship> planned = DropStale(existing, PartKind.SlideLayout, used.Contains);
        planned = DropStale(planned, PartKind.Theme, target => target == themePart);
        var ids = new Dictionary<SlideLayout, string>(master.Layouts.Count, ReferenceEqualityComparer.Instance);
        for (int i = 0; i < targets.Count; i++)
        {
            planned = CustomerDataMapper.EnsureRelationship(planned, s_layoutRelationshipType, masterPart, targets[i], out string id);
            ids[master.Layouts[i]] = id;
        }

        planned = CustomerDataMapper.EnsureRelationship(planned, s_themeRelationshipType, masterPart, themePart, out _);
        return new SlideMasterPartRelationships(planned, ids);
    }

    /// <summary>Drops the internal relationships whose type is of a part kind and whose target is not to be kept.</summary>
    /// <param name="relationships">The relationships.</param>
    /// <param name="kind">The kind of the targets.</param>
    /// <param name="keep">Says whether a relationship of the kind to a target is kept.</param>
    /// <returns>The relationships, the same array when none was dropped.</returns>
    /// <exception cref="ArgumentException"><paramref name="relationships"/> is not initialized or holds <see langword="null"/>.</exception>
    internal static ImmutableArray<Relationship> DropStale(ImmutableArray<Relationship> relationships, PartKind kind, Func<PartName, bool> keep)
    {
        if (relationships.IsDefault)
        {
            throw new ArgumentException("The relationships are not initialized.", nameof(relationships));
        }

        ImmutableArray<Relationship>.Builder? kept = null;
        for (int i = 0; i < relationships.Length; i++)
        {
            Relationship relationship = relationships[i] ?? throw new ArgumentException("A relationship is null.", nameof(relationships));
            bool stale = relationship.TargetMode == TargetMode.Internal
                && PptxPartTable.TryGetByRelationshipType(relationship.Type, out PptxPartRow? row)
                && row.Kind == kind
                && (relationship.ResolvedTarget is not { } target || !keep(target));
            if (stale && kept is null)
            {
                kept = ImmutableArray.CreateBuilder<Relationship>(relationships.Length);
                for (int j = 0; j < i; j++)
                {
                    kept.Add(relationships[j]);
                }
            }

            if (!stale)
            {
                kept?.Add(relationship);
            }
        }

        return kept is null ? relationships : kept.ToImmutable();
    }

    // SR-DOM-022.
    private static void ReadRootAttributes(PptxValueReader values, SlideMaster master)
    {
        if (values.TryReadBoolean(Preserve, out bool flag))
        {
            master.Preserve = flag;
        }
    }

    // p:sldLayoutIdLst with an entry per layout, left out when the master has none (the schema allows that; a load gives every master one, PS2121).
    private static bool WriteRootChild(PptxXmlWriter writer, string localName, SlideMaster master, SlideMasterPartRelationships relationships)
    {
        if (!string.Equals(localName, LayoutIdList, StringComparison.Ordinal))
        {
            return false;
        }

        if (master.Layouts.Count == 0)
        {
            return true;
        }

        writer.StartElement("p", LayoutIdList);
        foreach (SlideLayout layout in master.Layouts)
        {
            if (!relationships.TryGetId(layout, out string? id))
            {
                throw new InvalidOperationException("The relationship plan of the master part has no relationship for " + layout.DiagnosticName + ".");
            }

            writer.StartElement("p", LayoutIdEntry, s_entryOrder);
            writer.WriteInt64("id", layout.PageId);
            writer.WriteAttribute(RelationshipIdAttribute, id);
            writer.EndElement();
        }

        writer.EndElement();
        return true;
    }

    // The read of the p:sldLayoutIdLst of one master part.
    private sealed class LayoutListReading
    {
        private readonly PptxReadContext _context;
        private readonly SlideMaster _master;
        private readonly PartGraphNode _part;
        private readonly LoadReportBuilder? _report;
        private readonly ISet<PartGraphNode> _claimed;
        private readonly string _partName;
        private readonly List<MasterLayoutPart> _layouts = [];
        private bool _full;

        public LayoutListReading(PptxReadContext context, SlideMaster master, PartGraphNode part, LoadReportBuilder? report, ISet<PartGraphNode> claimed)
        {
            _context = context;
            _master = master;
            _part = part;
            _report = report;
            _claimed = claimed;
            _partName = part.Name.Value;
        }

        public IReadOnlyList<MasterLayoutPart> Layouts => _layouts;

        public HashSet<SlideLayout> WithoutFileIds { get; } = new(ReferenceEqualityComparer.Instance);

        public Dictionary<SlideLayout, DiagnosticLocation> Locations { get; } = new(ReferenceEqualityComparer.Instance);

        // Reads the entries of p:sldLayoutIdLst up to its end tag; other elements, and the content of the entries, are passed over.
        public bool ReadRootChild(PptxPartReader reader, string localName)
        {
            if (!string.Equals(localName, LayoutIdList, StringComparison.Ordinal))
            {
                return false;
            }

            if (reader.IsEmptyElement)
            {
                return true;
            }

            int depth = reader.Depth;
            CancellationCheckpoint checkpoint = _context.Scope.CreateCheckpoint();
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
                {
                    break;
                }

                if (reader.NodeType != XmlNodeType.Element || reader.Depth != depth + 1
                    || !string.Equals(reader.NamespaceURI, P, StringComparison.Ordinal) || !string.Equals(reader.LocalName, LayoutIdEntry, StringComparison.Ordinal))
                {
                    continue;
                }

                checkpoint.Tick();
                ReadEntry(reader);
            }

            return true;
        }

        private void ReadEntry(PptxPartReader reader)
        {
            DiagnosticLocation location = reader.CurrentLocation();
            if (!TryResolve(reader, location, out PartGraphEdge? edge))
            {
                return;
            }

            if (!_claimed.Add(edge.Target))
            {
                ReportRepair(DiagnosticDescriptors.IdListDuplicate, location);
                return;
            }

            if (_full)
            {
                return;
            }

            if (_context.Scope.Budget.Check(LimitIds.MaxLayoutsPerMaster, _layouts.Count + 1L, location) == LimitDecision.Clamp)
            {
                // The entries over the limit are left out (PS0510 was reported).
                _full = true;
                return;
            }

            var layout = new SlideLayout(_master.HomePresentation);
            string? idText = reader.GetAttribute("id");
            if (idText is null)
            {
                _ = WithoutFileIds.Add(layout);
            }
            else if (uint.TryParse(idText, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out uint fileId))
            {
                layout.PageId = fileId;
            }

            Locations[layout] = location;
            _layouts.Add(new MasterLayoutPart(layout, edge.Target, edge.Relationship.Id));
        }

        // Resolves the r:id of the entry the reader is on to an edge of the part graph that leads to a slide-layout part.
        private bool TryResolve(PptxPartReader reader, DiagnosticLocation location, [NotNullWhen(true)] out PartGraphEdge? edge)
        {
            edge = null;
            string? relationshipId = reader.GetAttribute("id", R);
            if (string.IsNullOrEmpty(relationshipId))
            {
                _context.Scope.Diagnostics.Report(s_invalidValue, reader.CurrentLocation(RelationshipIdAttribute), default, RelationshipIdAttribute);
                return false;
            }

            edge = _part.FindOutgoing(relationshipId);
            if (edge is null)
            {
                // A relationship that the part graph dropped was reported there (PS2104, PS2107); one that the part does not have at all is reported here.
                if (_part.Part.Relationships.GetById(relationshipId) is null)
                {
                    ReportRepair(DiagnosticDescriptors.RelationshipTargetMissing, location);
                }

                return false;
            }

            if (!PresentationPartReader.IsKind(edge, PartKind.SlideLayout))
            {
                ReportRepair(DiagnosticDescriptors.RelationshipTargetMissing, location);
                edge = null;
                return false;
            }

            return true;
        }

        // A repair of the catalog of spec 21 section 6.10: through the repair log of the load when there is one, once per part (FR-PPTX-240).
        private void ReportRepair(DiagnosticDescriptor descriptor, DiagnosticLocation location)
        {
            if (_report is not null)
            {
                _ = _report.Repairs.Report(descriptor, _partName);
                return;
            }

            _context.Scope.Diagnostics.Report(descriptor, location, default, _partName);
        }
    }
}
