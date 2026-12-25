// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp;
using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx;
using PowerSharp.Objects;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Vba;

namespace PowerSharp.Inspection.Detectors;

/// <summary>
/// The detectors of the document inspection (spec 40 FR-ENH-080) for what a deck carries in its package: embedded files and OLE packages,
/// external links and URLs, macros, recordings and timings, embedded fonts and sensitivity labels.
/// </summary>
/// <remarks>
/// <para>
/// <b>Where the facts come from.</b> The detectors read the model and the inventory of preserved content (<see cref="Presentation.PreservedContent"/>),
/// and, when the caller has the open package, its directory. They never read a payload: sizes are the lengths that the package directory or the
/// inventory gives, a VBA project is only asked for, and the only content read from a package is its relationships parts, which are directory
/// structure and not payload (NFR-ENH-003, acceptance criterion 3 of S40.12).
/// </para>
/// <para>
/// <b>Without a package</b> (<c>package</c> is <see langword="null"/>): parts come from the preserved parts of the presentation; external links come
/// from the model, that is the external hyperlinks of every page (<see cref="Hyperlink.Classify"/> not <see cref="HyperlinkRisk.Internal"/> and not
/// <see cref="HyperlinkRisk.Macro"/>) and the linked resources (<see cref="Presentation.GetExternalResources"/>); the embedded objects and
/// the charts with a workbook are one finding per page, and the embedded fonts of the model are one finding; a VBA project of the model is a macro
/// finding; the custom properties of a sensitivity label (<c>MSIP_Label_</c>) are a label finding. <b>With a package:</b> parts come from its
/// directory, classified by content type, relationship type and name, and external links are the relationships whose target mode is external, so that
/// the finding describes the file as stored. Recordings and timings always come from the model: the advance timing of the transitions, the narrations of the slide timings, and the
/// preserved payloads, which hold the <c>p14:laserTraceLst</c>, <c>p14:showEvtLst</c> and <c>p15:isNarration</c> extensions and a transition that no
/// reader understood.
/// </para>
/// <para>
/// <b>Findings.</b> Parts are one finding per category with the part names sorted, the number of parts as count and the sum of the known sizes as
/// bytes. External hyperlinks and recordings are one finding per page with the refs of the shapes that hold them. A finding never carries a target,
/// a URL, a path, a property value or a label name; the detail says counts and kinds only. The result does not depend on the order in which the
/// sources list their data.
/// </para>
/// <para>
/// The thumbnail and the revision information parts are listed in the same inventory but belong to <see cref="MetadataDetectors"/>; this class does
/// not classify them, so no part is reported twice. Digital signatures and ActiveX parts have no inspection category and are not reported.
/// </para>
/// </remarks>
internal static class PackageDetectors
{
    private const string LaserTraceUri = "{3A86A75C-4F4B-4683-9AE1-C65F6400EC91}";
    private const string ShowEventsUri = "{E180D4A7-C9FB-4DFB-919C-405C955672EB}";
    private const string NarrationUri = "{42D2F446-02D8-4167-A562-619A0277C38B}";
    private const string AdvanceTimingAttribute = "advTm=";
    private const string LabelPropertyPrefix = "MSIP_Label_";
    private const string EmbeddingsFolder = "/ppt/embeddings/";
    private const string LabelInfoPart = "/docMetadata/LabelInfo.xml";
    private const string VbaSignatureContentType = "application/vnd.ms-office.vbaProjectSignature";

    private static readonly InspectionCategory[] s_handled =
    [
        InspectionCategory.EmbeddedObjects,
        InspectionCategory.ExternalLinks,
        InspectionCategory.Macros,
        InspectionCategory.RecordingsAndTimings,
        InspectionCategory.EmbeddedFonts,
        InspectionCategory.SensitivityLabels,
    ];

    /// <summary>The categories that <see cref="Detect(Presentation, InspectionOptions)"/> can report.</summary>
    internal static IReadOnlyList<InspectionCategory> Categories => s_handled;

    /// <summary>
    /// Finds the embedded objects, external links, macros, recordings and timings, embedded fonts and sensitivity labels of a deck. Only the categories of
    /// <paramref name="options"/> that this class handles are inspected.
    /// </summary>
    /// <param name="presentation">The deck.</param>
    /// <param name="options">The options; only <see cref="InspectionOptions.Categories"/> is used.</param>
    /// <returns>The findings in a deterministic order; empty when nothing is found.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    internal static IReadOnlyList<InspectionFinding> Detect(Presentation presentation, InspectionOptions options)
    {
        return Detect(presentation, options, null);
    }

    /// <summary>
    /// Finds the same categories as <see cref="Detect(Presentation, InspectionOptions)"/>, reading the parts and the external relationships from the
    /// directory of the open package the deck came from.
    /// </summary>
    /// <param name="presentation">The deck.</param>
    /// <param name="options">The options; only <see cref="InspectionOptions.Categories"/> is used.</param>
    /// <param name="package">The open package the deck was read from, or <see langword="null"/> to work from the model and the preserved parts. No payload is read from it.</param>
    /// <returns>The findings in a deterministic order; empty when nothing is found.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    internal static IReadOnlyList<InspectionFinding> Detect(Presentation presentation, InspectionOptions options, OpcPackage? package)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        var wanted = new HashSet<InspectionCategory>(options.Categories);
        var findings = new List<InspectionFinding>();

        bool wantParts = wanted.Contains(InspectionCategory.EmbeddedObjects)
            || wanted.Contains(InspectionCategory.Macros)
            || wanted.Contains(InspectionCategory.EmbeddedFonts)
            || wanted.Contains(InspectionCategory.SensitivityLabels);
        bool wantLinks = wanted.Contains(InspectionCategory.ExternalLinks);
        bool wantRecordings = wanted.Contains(InspectionCategory.RecordingsAndTimings);

        PreservedContentInventory? inventory = (package is null && wantParts) || wantRecordings ? presentation.PreservedContent : null;
        var parts = new List<PartEntry>();
        var external = new ExternalRelationships();
        if (package is not null)
        {
            ReadDirectory(package, wantParts, wantLinks, parts, external);
        }
        else if (wantParts && inventory is not null)
        {
            foreach (PreservedPartInfo info in inventory.Parts)
            {
                parts.Add(new PartEntry(info.PartName, info.ContentType, info.RelationshipType, info.Bytes));
            }
        }

        DetectParts(presentation, wanted, parts, findings);
        if (package is null)
        {
            if (wanted.Contains(InspectionCategory.EmbeddedObjects))
            {
                DetectEmbeddedShapes(presentation, findings);
            }

            if (wanted.Contains(InspectionCategory.EmbeddedFonts))
            {
                DetectModelFonts(presentation, findings);
            }
        }

        if (wantLinks)
        {
            if (package is not null)
            {
                AddExternalRelationships(external, findings);
            }
            else
            {
                DetectHyperlinks(presentation, findings);
                DetectLinkedResources(presentation, findings);
            }
        }

        if (wantRecordings && inventory is not null)
        {
            DetectRecordings(presentation, inventory, findings);
        }

        if (wanted.Contains(InspectionCategory.SensitivityLabels))
        {
            DetectLabelProperties(presentation, findings);
        }

        return findings;
    }

    // ---- the package directory -------------------------------------------------------------------------------------------------------------

    // Lists the parts with their sizes and the external relationships. A part gets the type of the first relationship that leads to it, in the order
    // of the package relationships and then of the parts of the directory. Only relationships parts are read, never a payload.
    private static void ReadDirectory(OpcPackage package, bool wantParts, bool wantLinks, List<PartEntry> parts, ExternalRelationships external)
    {
        var typeByTarget = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Relationship relationship in package.Relationships)
        {
            Note(relationship, null, typeByTarget, wantLinks, external);
        }

        foreach (OpcPart part in package.Parts)
        {
            foreach (Relationship relationship in part.Relationships)
            {
                Note(relationship, part.Name.Value, typeByTarget, wantLinks, external);
            }
        }

        if (!wantParts)
        {
            return;
        }

        foreach (OpcPart part in package.Parts)
        {
            string name = part.Name.Value;
            typeByTarget.TryGetValue(name, out string? relationshipType);
            parts.Add(new PartEntry(name, part.ContentType, relationshipType, part.Length));
        }
    }

    private static void Note(Relationship relationship, string? source, Dictionary<string, string> typeByTarget, bool wantLinks, ExternalRelationships external)
    {
        if (relationship.TargetMode == TargetMode.External)
        {
            if (wantLinks)
            {
                external.Add(source);
            }

            return;
        }

        if (relationship.ResolvedTarget is { } target)
        {
            typeByTarget.TryAdd(target.Value, relationship.Type);
        }
    }

    private static void AddExternalRelationships(ExternalRelationships external, List<InspectionFinding> findings)
    {
        if (external.Count == 0)
        {
            return;
        }

        findings.Add(new InspectionFinding(
            InspectionCategory.ExternalLinks,
            external.Count,
            partNames: external.Sources,
            detail: string.Create(CultureInfo.InvariantCulture, $"External relationships: {external.Count}")));
    }

    // ---- parts -----------------------------------------------------------------------------------------------------------------------------

    private static void DetectParts(Presentation presentation, HashSet<InspectionCategory> wanted, List<PartEntry> parts, List<InspectionFinding> findings)
    {
        var groups = new SortedDictionary<InspectionCategory, PartGroup>();
        foreach (PartEntry entry in parts)
        {
            PartKind kind = Classify(entry);
            InspectionCategory? category = CategoryOf(kind);
            if (category is not { } found || !wanted.Contains(found))
            {
                continue;
            }

            if (!groups.TryGetValue(found, out PartGroup? group))
            {
                group = new PartGroup();
                groups.Add(found, group);
            }

            group.Add(entry, PptxPartTable.Get(kind).DisplayName);
        }

        if (wanted.Contains(InspectionCategory.Macros) && !groups.ContainsKey(InspectionCategory.Macros))
        {
            AddModelMacros(presentation, findings);
        }

        foreach ((InspectionCategory category, PartGroup group) in groups)
        {
            findings.Add(new InspectionFinding(category, group.Names.Count, partNames: group.Names, bytes: group.KnownBytes, detail: group.Detail()));
        }
    }

    // The embedded objects and the charts with a workbook of the model, one finding per page. A loaded object is not opened, so its size is not known here.
    private static void DetectEmbeddedShapes(Presentation presentation, List<InspectionFinding> findings)
    {
        foreach (SlideBase page in Pages(presentation))
        {
            var group = new LinkGroup();
            foreach (Shape shape in page.Shapes.Descendants())
            {
                string? kind = shape switch
                {
                    OleObjectFrame { Source: EmbeddedOle } => "Embedded object",
                    ChartFrame { Chart.Data.HasWorkbook: true } => "Chart workbook",
                    _ => null,
                };
                if (kind is not null)
                {
                    group.Add(kind, ElementRef.Of(shape), 0);
                }
            }

            if (group.Count > 0)
            {
                findings.Add(new InspectionFinding(InspectionCategory.EmbeddedObjects, group.Count, refs: group.Refs, detail: group.Detail()));
            }
        }
    }

    private static IEnumerable<SlideBase> Pages(Presentation presentation)
    {
        foreach (Slide slide in presentation.Slides)
        {
            yield return slide;
        }

        foreach (SlideMaster master in presentation.Masters)
        {
            yield return master;
            foreach (SlideLayout layout in master.Layouts)
            {
                yield return layout;
            }
        }
    }

    private static void DetectModelFonts(Presentation presentation, List<InspectionFinding> findings)
    {
        long count = 0;
        long bytes = 0;
        var names = new List<string>();
        foreach (EmbeddedFont font in presentation.Fonts.EmbeddedFonts)
        {
            foreach (IBlobSource? face in (IBlobSource?[])[font.Regular, font.Bold, font.Italic, font.BoldItalic])
            {
                if (face is not null)
                {
                    count++;
                    bytes += face.Length;
                }
            }

            names.AddRange(font.PartNames.OfType<string>());
        }

        if (count > 0)
        {
            findings.Add(new InspectionFinding(
                InspectionCategory.EmbeddedFonts,
                count,
                refs: [ElementRef.Deck],
                partNames: names.Distinct(StringComparer.Ordinal),
                bytes: bytes,
                detail: PptxPartTable.Get(PartKind.EmbeddedFont).DisplayName + " x" + count.ToString(CultureInfo.InvariantCulture)));
        }
    }

    private static void AddModelMacros(Presentation presentation, List<InspectionFinding> findings)
    {
        string detail;
        try
        {
            // A project that nobody has opened is there as it was in the file; it is not opened only to say so.
            if (!presentation.IsVbaProjectUntouched && presentation.VbaProject is null)
            {
                return;
            }

            detail = "VBA project";
        }
        catch (PowerSharpException)
        {
            // The project is there but its compound file cannot be opened: still a macro container that a share would carry.
            detail = "VBA project (unreadable)";
        }

        findings.Add(new InspectionFinding(InspectionCategory.Macros, 1, refs: [ElementRef.Deck], detail: detail));
    }

    private static PartKind Classify(in PartEntry entry)
    {
        if (PptxPartTable.TryGetByContentType(entry.ContentType, out PptxPartRow? byContentType) && CategoryOf(byContentType.Kind) is not null)
        {
            return byContentType.Kind;
        }

        if (PptxPartTable.TryGetByRelationshipType(entry.RelationshipType, out PptxPartRow? byRelationship) && CategoryOf(byRelationship.Kind) is not null)
        {
            return byRelationship.Kind;
        }

        if (entry.ContentType.StartsWith(VbaSignatureContentType, StringComparison.OrdinalIgnoreCase))
        {
            return PartKind.VbaProject;
        }

        if (string.Equals(entry.Name, LabelInfoPart, StringComparison.OrdinalIgnoreCase))
        {
            return PartKind.SensitivityLabels;
        }

        return entry.Name.StartsWith(EmbeddingsFolder, StringComparison.OrdinalIgnoreCase) ? PartKind.OleObject : PartKind.Unknown;
    }

    private static InspectionCategory? CategoryOf(PartKind kind)
    {
        return kind switch
        {
            PartKind.OleObject or PartKind.EmbeddedPackage => InspectionCategory.EmbeddedObjects,
            PartKind.VbaProject => InspectionCategory.Macros,
            PartKind.EmbeddedFont => InspectionCategory.EmbeddedFonts,
            PartKind.SensitivityLabels => InspectionCategory.SensitivityLabels,
            _ => null,
        };
    }

    // ---- external links --------------------------------------------------------------------------------------------------------------------

    private static void DetectHyperlinks(Presentation presentation, List<InspectionFinding> findings)
    {
        var pages = new SortedDictionary<string, LinkGroup>(StringComparer.Ordinal);
        foreach (HyperlinkUse use in presentation.Hyperlinks)
        {
            HyperlinkRisk risk = use.Value.Classify();
            if (risk is HyperlinkRisk.Internal or HyperlinkRisk.Macro)
            {
                continue;
            }

            ElementRef? shape = ShapeRefOf(use.ContainerRef);
            string key = shape is null ? string.Empty : shape.Scope.ToString();
            if (!pages.TryGetValue(key, out LinkGroup? group))
            {
                group = new LinkGroup();
                pages.Add(key, group);
            }

            group.Add(risk.ToString(), shape, 0);
        }

        foreach (LinkGroup group in pages.Values)
        {
            findings.Add(new InspectionFinding(InspectionCategory.ExternalLinks, group.Count, refs: group.Refs, detail: group.Detail()));
        }
    }

    private static void DetectLinkedResources(Presentation presentation, List<InspectionFinding> findings)
    {
        var group = new LinkGroup();
        foreach (ExternalResourceInfo resource in presentation.GetExternalResources())
        {
            // The hyperlinks of the model are the ones DetectHyperlinks classified; only those of preserved parts, which the model does not hold, are new here.
            if (resource.IsHyperlink && resource.SourcePartName is null)
            {
                continue;
            }

            ElementRef? owner = ElementRef.TryParse(resource.OwnerRef, out ElementRef? parsed) ? parsed : null;
            group.Add(resource.IsHyperlink ? "Linked Hyperlink" : "Linked " + resource.Kind.ToString(), owner, 0);
        }

        if (group.Count > 0)
        {
            findings.Add(new InspectionFinding(InspectionCategory.ExternalLinks, group.Count, refs: group.Refs, detail: group.Detail()));
        }
    }

    // The ref of the innermost shape that a container ref passes through, or the page when it has no shape step; null for no ref.
    private static ElementRef? ShapeRefOf(string? containerRef)
    {
        if (!ElementRef.TryParse(containerRef, out ElementRef? parsed))
        {
            return null;
        }

        ElementRef? current = parsed;
        while (current is { Steps.Count: > 0 } && current.Steps[current.Steps.Count - 1].Kind != RefStepKind.Shape)
        {
            current = current.Parent;
        }

        return current;
    }

    // ---- recordings and timings ------------------------------------------------------------------------------------------------------------

    private static void DetectRecordings(Presentation presentation, PreservedContentInventory inventory, List<InspectionFinding> findings)
    {
        var pages = new SortedDictionary<string, LinkGroup>(StringComparer.Ordinal);
        foreach (Slide slide in presentation.Slides)
        {
            var page = ElementRef.Of(slide);
            var group = new LinkGroup();
            if (slide.Transition?.AdvanceAfter is not null)
            {
                group.Add("Advance timing", page, 0);
            }

            if (SlideTiming.Of(slide)?.RootOrNull is { } root)
            {
                foreach (TimeNode node in EffectNodes.NodesOf(root))
                {
                    if (node is MediaTimeNode { IsNarration: true })
                    {
                        group.Add("Narration", page, 0);
                    }
                }
            }

            if (group.Count > 0)
            {
                pages.Add(page.Scope.ToString(), group);
            }
        }

        foreach (PreservedItem item in inventory.Items)
        {
            string? kind = RecordingKindOf(item.Payload);
            if (kind is null)
            {
                continue;
            }

            string key = item.OwnerRef is { } owner ? owner.Scope.ToString() : string.Empty;
            if (!pages.TryGetValue(key, out LinkGroup? group))
            {
                group = new LinkGroup();
                pages.Add(key, group);
            }

            group.Add(kind, item.OwnerRef, item.Bytes);
        }

        foreach (LinkGroup group in pages.Values)
        {
            findings.Add(new InspectionFinding(InspectionCategory.RecordingsAndTimings, group.Count, refs: group.Refs, bytes: group.Bytes, detail: group.Detail()));
        }
    }

    internal static string? RecordingKindOf(PreservedPayload payload)
    {
        if (payload.Kind == PreservedKind.Extension && payload.ExtensionUri is { } uri)
        {
            if (string.Equals(uri, NarrationUri, StringComparison.OrdinalIgnoreCase))
            {
                return "Narration marker";
            }

            if (string.Equals(uri, LaserTraceUri, StringComparison.OrdinalIgnoreCase))
            {
                return "Laser trace";
            }

            return string.Equals(uri, ShowEventsUri, StringComparison.OrdinalIgnoreCase) ? "Show events" : null;
        }

        bool transition = payload.Kind == PreservedKind.AlternateContent
            || (payload.Kind == PreservedKind.Element && string.Equals(payload.LocalName, "transition", StringComparison.Ordinal));
        return transition && payload.Text is { } text && text.Contains(AdvanceTimingAttribute, StringComparison.Ordinal) ? "Advance timing" : null;
    }

    // ---- sensitivity labels in the custom properties ---------------------------------------------------------------------------------------

    // Microsoft Information Protection writes one group of custom properties per label: MSIP_Label_{id}_Enabled, _SiteId, _Method, _Name and so on.
    private static void DetectLabelProperties(Presentation presentation, List<InspectionFinding> findings)
    {
        if (presentation.ExistingProperties is not { } properties)
        {
            return;
        }

        var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long propertyCount = 0;
        foreach (CustomProperty property in properties.Custom)
        {
            string name = property.Name;
            if (!name.StartsWith(LabelPropertyPrefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            propertyCount++;
            ReadOnlySpan<char> rest = name.AsSpan(LabelPropertyPrefix.Length);
            int end = rest.IndexOf('_');
            labels.Add((end < 0 ? rest : rest[..end]).ToString());
        }

        if (propertyCount == 0)
        {
            return;
        }

        findings.Add(new InspectionFinding(
            InspectionCategory.SensitivityLabels,
            labels.Count,
            refs: [ElementRef.Deck],
            detail: string.Create(CultureInfo.InvariantCulture, $"Labels: {labels.Count}; custom properties: {propertyCount}")));
    }

    // ---- helpers ---------------------------------------------------------------------------------------------------------------------------

    private static string FormatCounts(SortedDictionary<string, long> counts)
    {
        var text = new StringBuilder();
        foreach ((string name, long count) in counts)
        {
            if (text.Length > 0)
            {
                text.Append(", ");
            }

            text.Append(name).Append(" x").Append(count.ToString(CultureInfo.InvariantCulture));
        }

        return text.ToString();
    }

    private readonly record struct PartEntry(string Name, string ContentType, string? RelationshipType, long? Bytes);

    // The parts of one category: names, the sum of the known sizes and the number of parts per kind.
    private sealed class PartGroup
    {
        private readonly SortedDictionary<string, long> _kinds = new(StringComparer.Ordinal);
        private long _bytes;
        private bool _anySize;

        public List<string> Names { get; } = [];

        public long? KnownBytes => _anySize ? _bytes : null;

        public void Add(PartEntry entry, string kindName)
        {
            Names.Add(entry.Name);
            if (entry.Bytes is long size)
            {
                _bytes += size;
                _anySize = true;
            }

            _kinds[kindName] = _kinds.GetValueOrDefault(kindName) + 1;
        }

        public string Detail()
        {
            return FormatCounts(_kinds);
        }
    }

    // The external relationships of a package: how many, and the parts that hold them.
    private sealed class ExternalRelationships
    {
        private readonly HashSet<string> _sources = new(StringComparer.Ordinal);

        public long Count { get; private set; }

        public IReadOnlyCollection<string> Sources => _sources;

        public void Add(string? source)
        {
            Count++;
            if (source is not null)
            {
                _sources.Add(source);
            }
        }
    }

    // Items of one page: refs, the number of items per kind and the size they take.
    private sealed class LinkGroup
    {
        private readonly SortedDictionary<string, long> _kinds = new(StringComparer.Ordinal);
        private readonly List<ElementRef> _refs = [];

        public long Count { get; private set; }

        public long? Bytes { get; private set; }

        public IReadOnlyList<ElementRef> Refs => _refs;

        public void Add(string kind, ElementRef? reference, long bytes)
        {
            Count++;
            if (bytes > 0)
            {
                Bytes = (Bytes ?? 0) + bytes;
            }

            if (reference is not null)
            {
                _refs.Add(reference);
            }

            _kinds[kind] = _kinds.GetValueOrDefault(kind) + 1;
        }

        public string Detail()
        {
            return FormatCounts(_kinds);
        }
    }
}
