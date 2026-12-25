// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Shapes;

namespace PowerSharp.Inspection;

/// <summary>
/// The detectors of the metadata categories of a document inspection (spec 40 FR-ENH-080, T40.12.04): personal document properties, custom
/// properties, custom XML parts and tags, the thumbnail, and revision and creation IDs. They read the document model and the inventory of the
/// parts that the model preserves; they never read a payload (NFR-ENH-003).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Detect"/> runs the detectors of the categories that <see cref="InspectionOptions.Categories"/> selects. A finding never holds the
/// value of a property, the name of a custom property or tag, or any text of a part: the <see cref="InspectionFinding.Detail"/> states counts
/// and the names of the kinds of data (<c>author</c>, <c>company</c>), nothing else.
/// </para>
/// <para>
/// What the model does not hold is found where it is kept: the thumbnail and the revision information parts are not modelled, so they are
/// reported from <see cref="Presentation.PreservedContent"/> (name and size from the package directory). A thumbnail or revision part that a
/// reader models in the future must be added to the detector then.
/// </para>
/// <para>
/// Properties and creation IDs describe the document as a whole, so their findings carry <see cref="ElementRef.Deck"/> or the refs of the pages
/// that hold the IDs; the part names are the fixed names of the part table of spec 21 (<c>/docProps/core.xml</c> and so on).
/// </para>
/// </remarks>
internal static class MetadataDetectors
{
    private const string ThumbnailRelationshipSuffix = "/metadata/thumbnail";

    private const string ThumbnailNamePrefix = "/docProps/thumbnail";

    private const string RevisionInfoRelationshipSuffix = "/revisionInfo";

    private const string ChangesInfoRelationshipSuffix = "/changesInfo";

    private const string RevisionInfoContentType = "revisioninfo";

    private const string ChangesInfoContentType = "changesinfo";

    private const string RevisionInfoPartName = "/ppt/revisionInfo.xml";

    private const string ChangesInfoNamePrefix = "/ppt/changesInfos/";

    /// <summary>The categories that <see cref="Detect"/> can report.</summary>
    internal static IReadOnlyList<InspectionCategory> Categories { get; } =
    [
        InspectionCategory.PersonalDocumentProperties,
        InspectionCategory.CustomProperties,
        InspectionCategory.CustomXmlParts,
        InspectionCategory.Thumbnails,
        InspectionCategory.RevisionAndCreationIds,
        InspectionCategory.OperationLog,
    ];

    /// <summary>Runs the metadata detectors of the categories that <paramref name="options"/> selects.</summary>
    /// <param name="presentation">The presentation to inspect.</param>
    /// <param name="options">The options; only <see cref="InspectionOptions.Categories"/> is used.</param>
    /// <returns>The findings; empty when there are none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    internal static IReadOnlyList<InspectionFinding> Detect(Presentation presentation, InspectionOptions options)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        var selected = new HashSet<InspectionCategory>(options.Categories);
        var findings = new List<InspectionFinding>();
        if (selected.Contains(InspectionCategory.PersonalDocumentProperties))
        {
            findings.AddRange(DetectPersonalProperties(presentation));
        }

        if (selected.Contains(InspectionCategory.CustomProperties))
        {
            findings.AddRange(DetectCustomProperties(presentation));
        }

        if (selected.Contains(InspectionCategory.CustomXmlParts))
        {
            findings.AddRange(DetectCustomXml(presentation));
        }

        bool thumbnails = selected.Contains(InspectionCategory.Thumbnails);
        bool revisions = selected.Contains(InspectionCategory.RevisionAndCreationIds);
        if (revisions)
        {
            findings.AddRange(DetectCreationIds(presentation));
        }

        if (thumbnails || revisions)
        {
            // One inventory for both: it is a snapshot of every preserved payload and part.
            IReadOnlyList<PreservedPartInfo> parts = presentation.PreservedContent.Parts;
            if (thumbnails)
            {
                findings.AddRange(DetectThumbnail(parts, LoadedThumbnails(presentation)));
            }

            if (revisions)
            {
                findings.AddRange(DetectRevisionParts(parts));
            }
        }

        if (selected.Contains(InspectionCategory.OperationLog))
        {
            findings.AddRange(DetectOperationLog(presentation));
        }

        return findings;
    }

    /// <summary>
    /// Reports the operation log (FR-ENH-263): one finding for the log that the package holds, with the name and the size of the part, and one for the entries in memory, with the size that they
    /// have in a file. The file gets those only when the save embeds the log.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The findings; none without a log.</returns>
    internal static IEnumerable<InspectionFinding> DetectOperationLog(Presentation presentation)
    {
        IReadOnlyList<PreservedPart> parts = EmbeddedOperationLogPart.Find(presentation);
        if (parts.Count > 0)
        {
            yield return new InspectionFinding(
                InspectionCategory.OperationLog,
                parts.Count,
                refs: [ElementRef.Deck],
                partNames: [.. parts.Select(static part => part.Name.Value)],
                bytes: parts.Sum(static part => part.Length ?? 0),
                detail: Quantity(parts.Count, "embedded operation log", "embedded operation logs"));
        }

        if (presentation.OperationLog is { Count: > 0 } entries)
        {
            yield return new InspectionFinding(
                InspectionCategory.OperationLog,
                entries.Count,
                refs: [ElementRef.Deck],
                bytes: EmbeddedOperationLogPart.Write(entries).Length,
                detail: Quantity(entries.Count, "entry in memory, which a save writes when it embeds the log", "entries in memory, which a save writes when it embeds the log"));
        }
    }

    /// <summary>
    /// Reports the personal document properties that are set: the author, the user who last modified the document, the company and the manager.
    /// The count is the number of those properties that have a value, and the detail names which kinds are set (<c>2 of 4 personal properties set:
    /// author, company</c>) but never their values. A property that is empty or only white space counts as not set.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The finding, or nothing when none of the four is set.</returns>
    internal static IEnumerable<InspectionFinding> DetectPersonalProperties(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        DocumentProperties properties = presentation.Properties;
        var set = new List<string>(4);
        bool inCore = false;
        bool inApp = false;
        if (HasText(properties.Core.Creator))
        {
            set.Add("author");
            inCore = true;
        }

        if (HasText(properties.Core.LastModifiedBy))
        {
            set.Add("last modified by");
            inCore = true;
        }

        if (HasText(properties.Extended.Company))
        {
            set.Add("company");
            inApp = true;
        }

        if (HasText(properties.Extended.Manager))
        {
            set.Add("manager");
            inApp = true;
        }

        if (set.Count == 0)
        {
            yield break;
        }

        var partNames = new List<string>(2);
        if (inCore)
        {
            partNames.Add(PartNameOf(PartKind.CoreProperties));
        }

        if (inApp)
        {
            partNames.Add(PartNameOf(PartKind.ExtendedProperties));
        }

        yield return new InspectionFinding(
            InspectionCategory.PersonalDocumentProperties,
            set.Count,
            refs: [ElementRef.Deck],
            partNames: partNames,
            detail: string.Create(CultureInfo.InvariantCulture, $"{set.Count} of 4 personal properties set: ") + string.Join(", ", set));
    }

    /// <summary>
    /// Reports the custom document properties: the number of properties and nothing of their names, types or values.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The finding, or nothing when there is no custom property.</returns>
    internal static IEnumerable<InspectionFinding> DetectCustomProperties(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        int count = presentation.Properties.Custom.Count;
        if (count > 0)
        {
            yield return new InspectionFinding(
                InspectionCategory.CustomProperties,
                count,
                refs: [ElementRef.Deck],
                partNames: [PartNameOf(PartKind.CustomProperties)],
                detail: Quantity(count, "custom property", "custom properties"));
        }
    }

    /// <summary>
    /// Reports the custom XML parts and the tags. One finding counts the custom XML parts of the presentation, with their total size and the refs
    /// of the deck and of every page whose customer data refers to a part; then one finding for the deck and one for each page that has tags
    /// counts its tags, those of its shapes included. Item IDs, schema URIs, names and values are never part of a finding.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The findings.</returns>
    internal static IEnumerable<InspectionFinding> DetectCustomXml(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        CustomXmlPartCollection parts = presentation.CustomXmlParts;
        if (parts.Count > 0)
        {
            long bytes = 0;
            foreach (CustomXmlPart part in parts)
            {
                bytes += part.Length;
            }

            var refs = new List<ElementRef> { ElementRef.Deck };
            foreach (SlideBase page in Pages(presentation))
            {
                if (page.ExistingCustomData is { Parts.Count: > 0 } || page.Shapes.Descendants().Any(static shape => shape.ExistingCustomData is { Parts.Count: > 0 }))
                {
                    refs.Add(PageRef(page));
                }
            }

            yield return new InspectionFinding(
                InspectionCategory.CustomXmlParts,
                parts.Count,
                refs,
                bytes: bytes,
                detail: Quantity(parts.Count, "custom XML part", "custom XML parts"));
        }

        if (presentation.ExistingCustomData is { Tags.Count: > 0 } deckData)
        {
            yield return TagsFinding(deckData.Tags.Count, ElementRef.Deck);
        }

        foreach (SlideBase page in Pages(presentation))
        {
            int count = (page.ExistingCustomData?.Tags.Count ?? 0) + page.Shapes.Descendants().Sum(static shape => shape.ExistingCustomData?.Tags.Count ?? 0);
            if (count > 0)
            {
                yield return TagsFinding(count, PageRef(page));
            }
        }
    }

    /// <summary>
    /// Reports the creation IDs of the pages (<c>p14:creationId</c>) and of the shapes (<c>a16:creationId</c>) as one finding: the count is the
    /// number of IDs, the refs are the pages that carry an ID or hold a shape that carries one, and the detail splits the count in page and shape
    /// IDs. The IDs themselves are not reported.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The finding, or nothing when no page and no shape has a creation ID.</returns>
    internal static IEnumerable<InspectionFinding> DetectCreationIds(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        long pageIds = 0;
        long shapeIds = 0;
        var refs = new List<ElementRef>();
        foreach (SlideBase page in Pages(presentation))
        {
            bool holds = false;
            if (page.CreationId is not null)
            {
                pageIds++;
                holds = true;
            }

            foreach (Shape shape in page.Shapes.Descendants())
            {
                if (shape.CreationId is not null)
                {
                    shapeIds++;
                    holds = true;
                }
            }

            if (holds)
            {
                refs.Add(PageRef(page));
            }
        }

        if (pageIds + shapeIds > 0)
        {
            yield return new InspectionFinding(
                InspectionCategory.RevisionAndCreationIds,
                pageIds + shapeIds,
                refs,
                detail: Quantity(pageIds, "page creation ID", "page creation IDs") + ", " + Quantity(shapeIds, "shape creation ID", "shape creation IDs"));
        }
    }

    /// <summary>
    /// Reports the thumbnail part: the part name and its size from the package directory.
    /// </summary>
    /// <param name="parts">The preserved parts of the presentation.</param>
    /// <param name="loaded">The thumbnails that the package itself names, which are not among the preserved parts.</param>
    /// <returns>The finding, or nothing when no part is a thumbnail.</returns>
    internal static IEnumerable<InspectionFinding> DetectThumbnail(IReadOnlyList<PreservedPartInfo> parts, IEnumerable<(string Name, long? Bytes)>? loaded = null)
    {
        ArgumentNullException.ThrowIfNull(parts);
        var names = new List<string>();
        long? bytes = null;
        foreach (PreservedPartInfo part in parts)
        {
            if (part.RelationshipType.EndsWith(ThumbnailRelationshipSuffix, StringComparison.OrdinalIgnoreCase)
                || part.PartName.StartsWith(ThumbnailNamePrefix, StringComparison.OrdinalIgnoreCase))
            {
                names.Add(part.PartName);
                bytes = AddKnown(bytes, part.Bytes);
            }
        }

        foreach ((string name, long? size) in loaded ?? [])
        {
            if (!names.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                names.Add(name);
                bytes = AddKnown(bytes, size);
            }
        }

        if (names.Count > 0)
        {
            yield return new InspectionFinding(
                InspectionCategory.Thumbnails,
                names.Count,
                refs: [ElementRef.Deck],
                partNames: names,
                bytes: bytes,
                detail: Quantity(names.Count, "thumbnail", "thumbnails"));
        }
    }

    // The save plans the thumbnail anew, so the load does not count it among the preserved parts; only the relationships of the package tell of it.
    private static IEnumerable<(string Name, long? Bytes)> LoadedThumbnails(Presentation presentation)
    {
        if (presentation.SourcePackage is not { } source)
        {
            yield break;
        }

        foreach (Relationship relationship in source.Content.Tracker?.PackageRelationships ?? [])
        {
            if (CommentPartsWiring.KindOf(relationship) == PartKind.Thumbnail && relationship.ResolvedTarget is { } name && !presentation.IsPreservedPartRemoved(name)
                && source.Package.GetPart(name) is { } part)
            {
                yield return (name.Value, part.Length);
            }
        }
    }

    /// <summary>
    /// Reports the revision information parts among the preserved parts (<c>/ppt/revisionInfo.xml</c> and the change information parts): the
    /// part names and their total size from the package directory.
    /// </summary>
    /// <param name="parts">The preserved parts of the presentation.</param>
    /// <returns>The finding, or nothing when no part is a revision information part.</returns>
    internal static IEnumerable<InspectionFinding> DetectRevisionParts(IReadOnlyList<PreservedPartInfo> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        var names = new List<string>();
        long? bytes = null;
        foreach (PreservedPartInfo part in parts)
        {
            if (IsRevisionPart(part))
            {
                names.Add(part.PartName);
                bytes = AddKnown(bytes, part.Bytes);
            }
        }

        if (names.Count > 0)
        {
            yield return new InspectionFinding(
                InspectionCategory.RevisionAndCreationIds,
                names.Count,
                refs: [ElementRef.Deck],
                partNames: names,
                bytes: bytes,
                detail: Quantity(names.Count, "revision information part", "revision information parts"));
        }
    }

    private static bool IsRevisionPart(PreservedPartInfo part)
    {
        return part.RelationshipType.EndsWith(RevisionInfoRelationshipSuffix, StringComparison.OrdinalIgnoreCase)
            || part.RelationshipType.EndsWith(ChangesInfoRelationshipSuffix, StringComparison.OrdinalIgnoreCase)
            || part.ContentType.Contains(RevisionInfoContentType, StringComparison.OrdinalIgnoreCase)
            || part.ContentType.Contains(ChangesInfoContentType, StringComparison.OrdinalIgnoreCase)
            || part.PartName.Equals(RevisionInfoPartName, StringComparison.OrdinalIgnoreCase)
            || part.PartName.StartsWith(ChangesInfoNamePrefix, StringComparison.OrdinalIgnoreCase);
    }

    private static InspectionFinding TagsFinding(int count, ElementRef owner)
    {
        return new InspectionFinding(InspectionCategory.CustomXmlParts, count, refs: [owner], detail: Quantity(count, "tag", "tags"));
    }

    // The sum of the sizes that the package directory gave; null while none is known.
    private static long? AddKnown(long? total, long? size)
    {
        return size is null ? total : (total ?? 0) + size.Value;
    }

    private static bool HasText(string? value)
    {
        return !string.IsNullOrWhiteSpace(value);
    }

    // The fixed name of a package-level part from the part table of spec 21.
    private static string PartNameOf(PartKind kind)
    {
        return PptxPartTable.Get(kind).NamePattern
            ?? throw new InvalidOperationException("The part table has no fixed name for " + kind + ".");
    }

    // The slides in order, then each master followed by its layouts.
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

    private static ElementRef PageRef(SlideBase page)
    {
        return ElementRef.TryOf(page, out ElementRef? reference) ? reference : ElementRef.Deck;
    }

    private static string Quantity(long count, string singular, string plural)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? singular : plural)}");
    }
}
