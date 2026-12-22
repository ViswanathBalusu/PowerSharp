// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// Reads the content of one <c>ext</c> element that the extension table hands to its owner (spec 21 section 5.6, FR-PPTX-102). The reader is on the start tag of the
/// <c>ext</c> element, with its <c>uri</c> attribute available. The handler may consume the element or any part of it; the caller skips what is left, as for a
/// <see cref="PptxElementReadHandler"/>.
/// </summary>
/// <param name="context">The read context of the load.</param>
/// <param name="reader">The reader, on the start tag of the <c>ext</c> element.</param>
/// <param name="owner">The model object that owns the extension list: the object that was given to <c>ExtensionListHandler.Read</c>.</param>
internal delegate void PptxExtensionReadHandler(PptxReadContext context, PptxPartReader reader, object owner);

/// <summary>
/// Writes the content of one <c>ext</c> element: the children of the element, which the extension list handler has started with its <c>uri</c> attribute (spec 21
/// section 5.6, FR-PPTX-104, SR-PPTX-043). The handler does not end the <c>ext</c> element.
/// </summary>
/// <param name="writer">The writer, inside the <c>ext</c> element.</param>
/// <param name="owner">The model object that owns the extension list.</param>
internal delegate void PptxExtensionWriteHandler(PptxXmlWriter writer, object owner);

/// <summary>Tells whether the owner has the content of an extension to write now; an extension that the owner does not have is not written (FR-PPTX-104).</summary>
/// <param name="owner">The model object that owns the extension list.</param>
/// <returns><see langword="true"/> when the owner has the extension.</returns>
internal delegate bool PptxExtensionPresence(object owner);

/// <summary>Where the URI of a row of the extension table comes from (spec 21 section 5.6).</summary>
internal enum PptxExtensionStatus
{
    /// <summary>The URI is confirmed in the cited section of a published specification.</summary>
    Confirmed = 0,

    /// <summary>The URI was seen in files that PowerPoint wrote and is not published; the citation names the specification of the element.</summary>
    Observed,
}

/// <summary>An element that carries an <c>extLst</c>: the first half of the key of a row of the extension table (FR-PPTX-102).</summary>
/// <param name="Namespace">The namespace URI of the element, in its Transitional form.</param>
/// <param name="LocalName">The local name of the element.</param>
internal readonly record struct PptxExtensionParent(string Namespace, string LocalName);

/// <summary>
/// One row of the extension table of spec 21 section 5.6: the extensions of one or more parent elements with one URI, the chapters that own them, and the delegates
/// that the owner chapter registers (FR-PPTX-102). A row without a read delegate is a placeholder: its extensions are preserved.
/// </summary>
internal sealed class PptxExtensionRow
{
    /// <summary>Initializes a row.</summary>
    /// <param name="parents">The elements whose extension list holds the extension; at least one.</param>
    /// <param name="uri">The URI of the table, in any case and with or without braces; <see cref="Uri"/> holds it in the upper-case form with braces.</param>
    /// <param name="element">The element that the extension holds, as the table names it (for example <c>p14:sectionLst</c>).</param>
    /// <param name="elementNamespace">The namespace URI of the element, or <see langword="null"/> when the table names no element with a prefix.</param>
    /// <param name="status">Whether the URI is confirmed or observed.</param>
    /// <param name="citation">The specification section that confirms the URI, or that defines the element of an observed URI.</param>
    /// <param name="owners">The numbers of the owner chapters, the one that maps the extension first; at least one.</param>
    /// <param name="read">The read delegate, or <see langword="null"/> while the owner has not registered one.</param>
    /// <param name="write">The write delegate, or <see langword="null"/> while the owner has not registered one.</param>
    /// <param name="isPresent">Tells whether the owner has the extension to write; <see langword="null"/> means that the write delegate always writes.</param>
    /// <exception cref="ArgumentException"><paramref name="parents"/> or <paramref name="owners"/> is empty or default, or <paramref name="uri"/> is empty once its braces are removed.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="uri"/>, <paramref name="element"/> or <paramref name="citation"/> is <see langword="null"/>.</exception>
    public PptxExtensionRow(
        ImmutableArray<PptxExtensionParent> parents,
        string uri,
        string element,
        string? elementNamespace,
        PptxExtensionStatus status,
        string citation,
        ImmutableArray<int> owners,
        PptxExtensionReadHandler? read = null,
        PptxExtensionWriteHandler? write = null,
        PptxExtensionPresence? isPresent = null)
    {
        ArgumentNullException.ThrowIfNull(uri);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(citation);
        if (parents.IsDefaultOrEmpty)
        {
            throw new ArgumentException("A row covers at least one parent element.", nameof(parents));
        }

        if (owners.IsDefaultOrEmpty)
        {
            throw new ArgumentException("A row has at least one owner chapter.", nameof(owners));
        }

        if (PptxExtensionTable.StripBraces(uri).IsEmpty)
        {
            throw new ArgumentException("The URI of a row is not empty.", nameof(uri));
        }

        Parents = parents;
        Uri = PptxExtensionTable.ToCanonicalUri(uri);
        Element = element;
        ElementNamespace = elementNamespace;
        Status = status;
        Citation = citation;
        Owners = owners;
        Read = read;
        Write = write;
        IsPresent = isPresent;
    }

    /// <summary>Gets the elements whose extension list holds the extension.</summary>
    public ImmutableArray<PptxExtensionParent> Parents { get; }

    /// <summary>Gets the URI in the form a writer uses for an extension that is new: upper case with braces (SR-PPTX-043).</summary>
    public string Uri { get; }

    /// <summary>Gets the element that the extension holds, as the table of section 5.6 names it.</summary>
    public string Element { get; }

    /// <summary>Gets the namespace URI of <see cref="Element"/>, or <see langword="null"/> when the table names the element without a prefix.</summary>
    public string? ElementNamespace { get; }

    /// <summary>Gets whether the URI is confirmed in a published specification or observed in files.</summary>
    public PptxExtensionStatus Status { get; }

    /// <summary>Gets the specification section that confirms the URI, or that defines the element of an observed URI.</summary>
    public string Citation { get; }

    /// <summary>Gets the numbers of the owner chapters, the first being the chapter that maps the extension.</summary>
    public ImmutableArray<int> Owners { get; }

    /// <summary>Gets the number of the chapter that maps the extension.</summary>
    public int Owner => Owners[0];

    /// <summary>Gets the read delegate, or <see langword="null"/> when none is registered and the extension is preserved.</summary>
    public PptxExtensionReadHandler? Read { get; }

    /// <summary>Gets the write delegate, or <see langword="null"/> when none is registered.</summary>
    public PptxExtensionWriteHandler? Write { get; }

    /// <summary>Gets the delegate that tells whether the owner has the extension to write, or <see langword="null"/> when the write delegate always writes.</summary>
    public PptxExtensionPresence? IsPresent { get; }

    /// <summary>Gets a value indicating whether a read delegate is registered.</summary>
    public bool IsRegistered => Read is not null;

    /// <summary>Returns whether the extension list of <paramref name="parent"/> can hold the extension of this row.</summary>
    /// <param name="parent">The element that carries the extension list.</param>
    /// <returns><see langword="true"/> when the row lists the parent.</returns>
    public bool HasParent(PptxExtensionParent parent)
    {
        foreach (PptxExtensionParent candidate in Parents)
        {
            if (candidate == parent)
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// An extension table: maps (parent element, extension URI) to a <see cref="PptxExtensionRow"/> (spec 21 section 5.6, FR-PPTX-102, FR-PPTX-103). The shipped table is
/// <see cref="PptxExtensions.Default"/>; a table can be built over other rows, which is how the tests dispatch to fake handlers.
/// </summary>
/// <remarks>
/// <para>
/// <b>URIs.</b> A URI is compared ignoring the case of its letters and its surrounding braces (FR-PPTX-103): <c>{521415d9-…}</c>, <c>521415D9-…</c> and
/// <c>{521415D9-…</c> find the same row. The comparison is ordinal and does not depend on the culture, and a lookup does not allocate.
/// </para>
/// <para>
/// <b>Parents.</b> A URI finds a row only under a parent element that the row lists; the same URI under another parent is unknown. Names are in the Transitional
/// namespaces; Strict input is translated before it reaches the table (FR-PPTX-025).
/// </para>
/// </remarks>
internal sealed class PptxExtensionTable
{
    private readonly FrozenDictionary<string, PptxExtensionRow[]> _byUri;
    private readonly FrozenDictionary<PptxExtensionParent, ImmutableArray<PptxExtensionRow>> _byParent;

    /// <summary>Initializes a table over rows.</summary>
    /// <param name="rows">The rows, in table order.</param>
    /// <exception cref="ArgumentNullException"><paramref name="rows"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Two rows list the same URI under the same parent.</exception>
    public PptxExtensionTable(IEnumerable<PptxExtensionRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var all = new List<PptxExtensionRow>();
        var byUri = new Dictionary<string, List<PptxExtensionRow>>(StringComparer.OrdinalIgnoreCase);
        var byParent = new Dictionary<PptxExtensionParent, List<PptxExtensionRow>>();
        foreach (PptxExtensionRow row in rows)
        {
            ArgumentNullException.ThrowIfNull(row);
            all.Add(row);
            string key = PptxExtensionTable.StripBraces(row.Uri).ToString();
            if (!byUri.TryGetValue(key, out List<PptxExtensionRow>? sameUri))
            {
                sameUri = [];
                byUri.Add(key, sameUri);
            }

            foreach (PptxExtensionParent parent in row.Parents)
            {
                foreach (PptxExtensionRow other in sameUri)
                {
                    if (other.HasParent(parent))
                    {
                        throw new ArgumentException("Two rows list " + row.Uri + " under " + parent.LocalName + ".", nameof(rows));
                    }
                }

                if (!byParent.TryGetValue(parent, out List<PptxExtensionRow>? ofParent))
                {
                    ofParent = [];
                    byParent.Add(parent, ofParent);
                }

                ofParent.Add(row);
            }

            sameUri.Add(row);
        }

        Rows = [.. all];
        var uris = new Dictionary<string, PptxExtensionRow[]>(byUri.Count, StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, List<PptxExtensionRow>> pair in byUri)
        {
            uris.Add(pair.Key, [.. pair.Value]);
        }

        _byUri = uris.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        var parents = new Dictionary<PptxExtensionParent, ImmutableArray<PptxExtensionRow>>(byParent.Count);
        foreach (KeyValuePair<PptxExtensionParent, List<PptxExtensionRow>> pair in byParent)
        {
            parents.Add(pair.Key, [.. pair.Value]);
        }

        _byParent = parents.ToFrozenDictionary();
    }

    /// <summary>Gets the rows of the table, in the order they were given.</summary>
    public ImmutableArray<PptxExtensionRow> Rows { get; }

    /// <summary>Finds the row of an extension (FR-PPTX-102, FR-PPTX-103).</summary>
    /// <param name="parentNamespace">The namespace URI of the element that carries the extension list.</param>
    /// <param name="parentLocalName">The local name of that element.</param>
    /// <param name="uri">The <c>uri</c> attribute of the <c>ext</c> element, in any case and with or without braces.</param>
    /// <param name="row">The row, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the table lists the extension under the parent. The row may still be a placeholder; see <see cref="PptxExtensionRow.IsRegistered"/>.</returns>
    public bool TryGet(string parentNamespace, string parentLocalName, ReadOnlySpan<char> uri, [NotNullWhen(true)] out PptxExtensionRow? row)
    {
        row = null;
        ReadOnlySpan<char> key = StripBraces(uri);
        if (key.IsEmpty || !_byUri.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(key, out PptxExtensionRow[]? candidates))
        {
            return false;
        }

        var parent = new PptxExtensionParent(parentNamespace, parentLocalName);
        foreach (PptxExtensionRow candidate in candidates)
        {
            if (candidate.HasParent(parent))
            {
                row = candidate;
                return true;
            }
        }

        return false;
    }

    /// <summary>Gets the rows of the extensions that a parent element can hold, in table order: the order in which new extensions are appended (FR-PPTX-104).</summary>
    /// <param name="parentNamespace">The namespace URI of the element that carries the extension list.</param>
    /// <param name="parentLocalName">The local name of that element.</param>
    /// <returns>The rows; empty when the table lists none for the parent.</returns>
    public ImmutableArray<PptxExtensionRow> GetRows(string parentNamespace, string parentLocalName)
    {
        return _byParent.TryGetValue(new PptxExtensionParent(parentNamespace, parentLocalName), out ImmutableArray<PptxExtensionRow> rows)
            ? rows
            : [];
    }

    /// <summary>Returns whether two URIs are the same extension URI: equal ignoring case and surrounding braces (FR-PPTX-103).</summary>
    /// <param name="left">The first URI.</param>
    /// <param name="right">The second URI.</param>
    /// <returns><see langword="true"/> when they are the same.</returns>
    public static bool AreSameUri(ReadOnlySpan<char> left, ReadOnlySpan<char> right)
    {
        return StripBraces(left).Equals(StripBraces(right), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Returns the URI in the form that a writer uses for a new extension: upper case with braces (SR-PPTX-043).</summary>
    /// <param name="uri">The URI, in any case and with or without braces.</param>
    /// <returns>The upper-case URI in braces.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="uri"/> is <see langword="null"/>.</exception>
    public static string ToCanonicalUri(string uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        return string.Create(CultureInfo.InvariantCulture, $"{{{StripBraces(uri).ToString().ToUpperInvariant()}}}");
    }

    // Removes one opening brace in front and one closing brace behind, each when present.
    internal static ReadOnlySpan<char> StripBraces(ReadOnlySpan<char> uri)
    {
        if (!uri.IsEmpty && uri[0] == '{')
        {
            uri = uri[1..];
        }

        if (!uri.IsEmpty && uri[^1] == '}')
        {
            uri = uri[..^1];
        }

        return uri;
    }
}

/// <summary>
/// The static extension table of spec 21 section 5.6 (FR-PPTX-102, IR-PPTX-003): which extension of which parent element belongs to which area chapter, with the
/// read and write delegates that chapter registers.
/// </summary>
/// <remarks>
/// <para>
/// <b>Adding a handler.</b> The rows are one entry each in <see cref="s_rows"/>, in the order of the table of section 5.6, which is the order in which new
/// extensions are appended (FR-PPTX-104). An area epic fills in its row by naming its static methods in the trailing <c>read:</c>, <c>write:</c> and
/// <c>isPresent:</c> arguments of that entry, and by nothing else: no switch, no reflection and no module initializer (AP6); the delegates are method groups, so the
/// table is trimming and NativeAOT safe. A row without a read delegate is a placeholder: its extensions are preserved at the <c>ExtensionList</c> anchor, so a deck
/// round-trips before the area epics exist.
/// </para>
/// <para>
/// <b>Verification.</b> TR-PPTX-008 checks every row against the cited section and the corpus; a row marked <see cref="PptxExtensionStatus.Observed"/> cites the
/// section of the element, not of the URI.
/// </para>
/// </remarks>
internal static class PptxExtensions
{
    private const string P = PptxNames.PresentationMl;
    private const string A = PptxNames.DrawingMl;
    private const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";

    private const string MsPptx = "[MS-PPTX] ";
    private const string MsOdrawXml = "[MS-ODRAWXML] ";

    private static readonly ImmutableArray<PptxExtensionParent> s_presentation = [new(P, "presentation")];
    private static readonly ImmutableArray<PptxExtensionParent> s_sldMaster = [new(P, "sldMaster")];
    private static readonly ImmutableArray<PptxExtensionParent> s_sldLayout = [new(P, "sldLayout")];
    private static readonly ImmutableArray<PptxExtensionParent> s_notesMaster = [new(P, "notesMaster")];
    private static readonly ImmutableArray<PptxExtensionParent> s_handoutMaster = [new(P, "handoutMaster")];
    private static readonly ImmutableArray<PptxExtensionParent> s_cSld = [new(P, "cSld")];
    private static readonly ImmutableArray<PptxExtensionParent> s_nvPr = [new(P, "nvPr")];
    private static readonly ImmutableArray<PptxExtensionParent> s_sld = [new(P, "sld")];
    private static readonly ImmutableArray<PptxExtensionParent> s_cm = [new(P, "cm")];
    private static readonly ImmutableArray<PptxExtensionParent> s_cmAuthor = [new(P, "cmAuthor")];
    private static readonly ImmutableArray<PptxExtensionParent> s_presentationPr = [new(P, "presentationPr")];
    private static readonly ImmutableArray<PptxExtensionParent> s_showPr = [new(P, "showPr")];
    private static readonly ImmutableArray<PptxExtensionParent> s_sldId = [new(P, "sldId")];
    private static readonly ImmutableArray<PptxExtensionParent> s_p14Media = [new(P14, "media")];
    private static readonly ImmutableArray<PptxExtensionParent> s_blip = [new(A, "blip")];
    private static readonly ImmutableArray<PptxExtensionParent> s_grpSpPr = [new(P, "grpSpPr"), new(A, "grpSpPr")];
    private static readonly ImmutableArray<PptxExtensionParent> s_spPr = [new(P, "spPr"), new(A, "spPr")];
    private static readonly ImmutableArray<PptxExtensionParent> s_cNvPr = [new(P, "cNvPr"), new(A, "cNvPr")];
    private static readonly ImmutableArray<PptxExtensionParent> s_hyperlinks = [new(A, "hlinkClick"), new(A, "hlinkHover"), new(A, "hlinkMouseOver")];
    private static readonly ImmutableArray<PptxExtensionParent> s_gridCol = [new(A, "gridCol")];
    private static readonly ImmutableArray<PptxExtensionParent> s_tr = [new(A, "tr")];
    private static readonly ImmutableArray<PptxExtensionParent> s_theme = [new(A, "theme")];

    // Column order of section 5.6: parent, ext URI, element, status (with the citation), owner chapters. An owner chapter registers its handlers by adding read:,
    // write: and isPresent: to its lines.
    private static readonly PptxExtensionRow[] s_rows =
    [
        // p:presentation, the masters and the pages
        Confirmed(
            s_presentation,
            "{521415D9-36F7-43E2-AB2F-B90AF26B5E84}",
            "p14:sectionLst",
            MsPptx + "2.2.5",
            7,
            read: Mapping.SectionListMapper.ReadExtension,
            write: Mapping.SectionListMapper.WriteExtension,
            isPresent: Mapping.SectionListMapper.HasSections),
        Confirmed(
            s_presentation,
            "{EFAFB233-063F-42B5-8137-9DF3F51BA10A}",
            "p15:sldGuideLst",
            MsPptx + "2.2.11",
            7,
            read: Mapping.GuideListMapper.ReadExtension,
            write: Mapping.GuideListMapper.WriteExtension,
            isPresent: Mapping.GuideListMapper.HasGuides),
        Confirmed(
            s_presentation,
            "{2D200454-40CA-4A62-9FC3-DE9A4176ACB9}",
            "p15:notesGuideLst",
            MsPptx + "2.2.11",
            7,
            read: Mapping.GuideListMapper.ReadNotesExtension,
            write: Mapping.GuideListMapper.WriteNotesExtension,
            isPresent: Mapping.GuideListMapper.HasNotesGuides),
        Confirmed(
            s_sldMaster,
            "{27BBF7A9-308A-43DC-89C8-2F10F3537804}",
            "p15:sldGuideLst",
            MsPptx + "2.2.11",
            7,
            read: Mapping.GuideListMapper.ReadExtension,
            write: Mapping.GuideListMapper.WriteExtension,
            isPresent: Mapping.GuideListMapper.HasGuides),
        Confirmed(
            s_sldLayout,
            "{DCECCB84-F9BA-43D5-87BE-67443E8EF086}",
            "p15:sldGuideLst",
            MsPptx + "2.2.11",
            7,
            read: Mapping.GuideListMapper.ReadExtension,
            write: Mapping.GuideListMapper.WriteExtension,
            isPresent: Mapping.GuideListMapper.HasGuides),
        Confirmed(
            s_notesMaster,
            "{620B2872-D7B9-4A21-9093-7833F8D536E1}",
            "p15:sldGuideLst",
            MsPptx + "2.2.11",
            7,
            read: Mapping.GuideListMapper.ReadExtension,
            write: Mapping.GuideListMapper.WriteExtension,
            isPresent: Mapping.GuideListMapper.HasGuides),
        Confirmed(
            s_handoutMaster,
            "{56416CCD-93CA-4268-BC5B-53C4BB910035}",
            "p15:sldGuideLst",
            MsPptx + "2.2.11",
            7,
            read: Mapping.GuideListMapper.ReadExtension,
            write: Mapping.GuideListMapper.WriteExtension,
            isPresent: Mapping.GuideListMapper.HasGuides),
        Confirmed(
            s_cSld,
            "{BB962C8B-B14F-4D97-AF65-F5344CB8AC3E}",
            "p14:creationId",
            MsPptx + "2.2.9",
            7,
            read: Parts.CommonSlideDataMapper.ReadCreationId,
            write: Parts.CommonSlideDataMapper.WriteCreationId,
            isPresent: Parts.CommonSlideDataMapper.HasCreationId),
        Confirmed(s_nvPr, "{D42A27DB-BD31-4B8C-83A1-F6EECF244321}", "p14:modId", MsPptx + "2.2.9", 9),

        // Comments
        Confirmed(
            s_sld,
            "{6950BFC3-D8DA-4A85-94F7-54DA5524770B}",
            "p188:commentRel",
            MsPptx + "2.2.10",
            7,
            read: Mapping.CommentPartsWiring.ReadCommentRelationship,
            write: Mapping.CommentPartsWiring.WriteCommentRelationship,
            isPresent: Mapping.CommentPartsWiring.HasCommentRelationship),
        Confirmed(s_cm, "{C676402C-5697-4E1C-873F-D02D1690AC5C}", "p15:threadingInfo", MsPptx + "2.2.10", 7),
        Confirmed(s_cmAuthor, "{19B8F6BF-5375-455C-9EA6-DF929625EA0E}", "p15:presenceInfo", MsPptx + "2.2.10", 7),

        // Presentation properties and show properties
        Confirmed(
            s_presentationPr,
            "{E76CE94A-603C-4142-B9EB-6D1370010A27}",
            "p14:discardImageEditData",
            MsPptx + "2.2.7",
            14,
            read: Pictures.ImageSettingsMapping.ReadDiscardImageEditData,
            write: Pictures.ImageSettingsMapping.WriteDiscardImageEditData,
            isPresent: Pictures.ImageSettingsMapping.HasDiscardImageEditData),
        Confirmed(
            s_presentationPr,
            "{D31A062A-798A-4329-ABDD-BBA856620510}",
            "p14:defaultImageDpi",
            MsPptx + "2.2.7",
            14,
            read: Pictures.ImageSettingsMapping.ReadDefaultImageDpi,
            write: Pictures.ImageSettingsMapping.WriteDefaultImageDpi,
            isPresent: Pictures.ImageSettingsMapping.HasDefaultImageDpi),
        Confirmed(
            s_presentationPr,
            "{FD5EFAAD-0ECE-453E-9831-46B23BE46B34}",
            "p15:chartTrackingRefBased",
            MsPptx + "2.2.12",
            16,
            read: PresentationChartProperties.Read,
            write: PresentationChartProperties.Write,
            isPresent: PresentationChartProperties.IsPresent),
        Confirmed(s_presentationPr, "{4599F94E-CEE6-441E-89CC-EB005ECD8F06}", "a14:m (math settings)", MsPptx + "2.2.8", 19),
        Confirmed(s_presentationPr, "{1BD7E111-0CB8-44D6-8891-C1BB2F81B7CC}", "read-only recommended", MsPptx + "2.2.16", 32),
        Confirmed(s_showPr, "{F99C55AA-B7CB-42B0-86F8-08522FDF87E8}", "p14:browseMode", MsPptx + "2.2.6", 7),
        Confirmed(s_showPr, "{EC167BDD-8182-4AB7-AECC-EB403E3ABB37}", "p14:laserClr", MsPptx + "2.2.6", 7),
        Confirmed(s_showPr, "{2FDB2607-1784-4EEB-B798-7EB5836EED8A}", "p14:showMediaCtrls", MsPptx + "2.2.4", 7),

        // Recordings and media
        Confirmed(s_sld, "{3A86A75C-4F4B-4683-9AE1-C65F6400EC91}", "p14:laserTraceLst (recordings)", MsPptx + "2.2.6", 7),
        Confirmed(s_sld, "{E180D4A7-C9FB-4DFB-919C-405C955672EB}", "p14:showEvtLst (recordings)", MsPptx + "2.2.6", 7),
        Confirmed(s_nvPr, "{DAA4B4D4-6D71-4841-9C94-3DE7FCFB9230}", "p14:media", MsPptx + "2.2.4", 15),
        Confirmed(s_p14Media, "{3AFAAA56-56D3-431D-BCD4-E75A35582382}", "tracks information (captions)", MsPptx + "2.2.4.1", 15),
        Confirmed(s_nvPr, "{42D2F446-02D8-4167-A562-619A0277C38B}", "p15:isNarration", MsPptx + "2.2.14", 7, 15),

        // Designer
        Confirmed(s_nvPr, "{386F3935-93C4-4BCD-93E2-E3B085C9AB24}", "designer designElem", MsPptx + "2.2.17", 7),
        Confirmed(s_nvPr, "{1162E1C5-73C7-4A58-AE30-91384D911F3F}", "placeholder classification", MsPptx + "2.2.18", 7),
        Confirmed(s_nvPr, "{E7BDC344-281C-4309-B0C6-D0EE65EED2A8}", "designer designPr", MsPptx + "2.2.19", 7),
        Confirmed(s_sldId, "{E3EDB536-0D56-4F60-86BA-61A60CA02DAB}", "designer designTagLst", MsPptx + "2.2.20", 7),

        // DrawingML: pictures, shapes and hyperlinks
        Confirmed(s_blip, "{28A0092B-C50C-407E-A947-70E740481C1C}", "a14:useLocalDpi", MsOdrawXml + "2.3.1.13", 14),
        Confirmed(s_blip, "{BEBA8EAE-BF5A-486C-A8C5-ECC9F3942E4B}", "a14:imgProps", MsOdrawXml + "2.3.1.9", 14),
        Observed(s_blip, "{96DAC541-7B7A-43D3-8B79-37D633B846F1}", "asvg:svgBlip", MsOdrawXml + "2.26", 14),
        Confirmed(s_grpSpPr, "{42C33886-CC25-47F2-ACA8-312CCD89CECE}", "a14:isCanvas", MsOdrawXml + "2.3.1.10", 9),
        Confirmed(s_spPr, "{53640926-AAD7-44D8-BBD7-CCE9431645EC}", "a14:shadowObscured", MsOdrawXml + "2.3.1.12", 10),
        Observed(s_spPr, "{909E8E84-426E-40DD-AFC4-6F175D3DCCD1}", "a14:hiddenFill", MsOdrawXml + "2.3.1.5", 10),
        Observed(s_spPr, "{91240B29-F687-4F45-9708-019B960494DF}", "a14:hiddenLine", MsOdrawXml + "2.3.1.6", 10),
        Observed(s_spPr, "{AF507438-7753-43E0-B8FC-AC1667EBCBE1}", "a14:hiddenEffects", MsOdrawXml + "2.3.1.4", 10),
        Observed(s_cNvPr, "{FF2B5EF4-FFF2-40B4-BE49-F238E27FC236}", "a16:creationId", MsOdrawXml + "2.25.1.2", 9),
        Observed(s_cNvPr, "{C183D7F6-B498-43B3-948B-1728B52AA6E4}", "adec:decorative", MsOdrawXml + "2.34", 9),
        Observed(s_hyperlinks, "{A12FA001-AC4F-418D-AE19-62706E023703}", "ahyp:hlinkClr", MsOdrawXml + "2.35", 7),

        // Tables and themes
        Observed(s_gridCol, "{9D8B030D-6E8A-4147-A177-3AD203B41FA5}", "a16:colId", MsOdrawXml + "2.25.1.1", 13),
        Observed(s_tr, "{0D108BD9-81ED-4DB2-BD59-A6C34878D82A}", "a16:rowId", MsOdrawXml + "2.25.1.5", 13),
        Observed(s_theme, "{05A4C25C-085E-4340-85A3-A5531E510DB2}", "thm15:themeFamily", MsOdrawXml + "2.4.1.1", 8),
    ];

    /// <summary>Gets the shipped extension table, over the rows of spec 21 section 5.6.</summary>
    public static PptxExtensionTable Default { get; } = new(s_rows);

    private static PptxExtensionRow Confirmed(
        ImmutableArray<PptxExtensionParent> parents,
        string uri,
        string element,
        string citation,
        int owner,
        int? secondOwner = null,
        PptxExtensionReadHandler? read = null,
        PptxExtensionWriteHandler? write = null,
        PptxExtensionPresence? isPresent = null)
    {
        return Create(parents, uri, element, PptxExtensionStatus.Confirmed, citation, owner, secondOwner, read, write, isPresent);
    }

    private static PptxExtensionRow Observed(
        ImmutableArray<PptxExtensionParent> parents,
        string uri,
        string element,
        string citation,
        int owner,
        PptxExtensionReadHandler? read = null,
        PptxExtensionWriteHandler? write = null,
        PptxExtensionPresence? isPresent = null)
    {
        return Create(parents, uri, element, PptxExtensionStatus.Observed, citation, owner, null, read, write, isPresent);
    }

    private static PptxExtensionRow Create(
        ImmutableArray<PptxExtensionParent> parents,
        string uri,
        string element,
        PptxExtensionStatus status,
        string citation,
        int owner,
        int? secondOwner,
        PptxExtensionReadHandler? read,
        PptxExtensionWriteHandler? write,
        PptxExtensionPresence? isPresent)
    {
        ImmutableArray<int> owners = secondOwner is { } second ? [owner, second] : [owner];
        return new PptxExtensionRow(parents, uri, element, NamespaceOf(element), status, citation, owners, read, write, isPresent);
    }

    // The namespace of the element of a row from the prefix that the table names it with; null for a description without a prefix.
    private static string? NamespaceOf(string element)
    {
        int colon = element.IndexOf(':', StringComparison.Ordinal);
        if (colon <= 0 || element.AsSpan(0, colon).Contains(' '))
        {
            return null;
        }

        string prefix = element[..colon];
        foreach ((string knownPrefix, string namespaceUri) in PptxNames.KnownNamespaces)
        {
            if (string.Equals(knownPrefix, prefix, StringComparison.Ordinal))
            {
                return namespaceUri;
            }
        }

        return null;
    }
}
