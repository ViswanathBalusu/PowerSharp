// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Packaging.Namespaces;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The namespace URIs and local names that the PPTX mappers know, as constants (spec 21 section 4.2, FR-PPTX-024). A mapper compares the name
/// of the node it is on with these by reference: <c>(object)reader.LocalName == (object)PptxNames.Sld</c>, or
/// <see cref="object.ReferenceEquals"/>.
/// </summary>
/// <remarks>
/// <para>
/// The comparison is sound for readers that <see cref="PptxReadContext"/> creates, because every name here is added to the load's
/// <see cref="PptxNameTable"/> before the first part is read, as the very string that these constants are (a literal, which the runtime keeps
/// once), and the readers hand out the table's strings. A name of another origin, one that was built or read from a document, is made comparable
/// with <see cref="PptxNameTable.Atomize"/>.
/// </para>
/// <para>
/// The namespaces are the Transitional ones; Strict input is translated before it reaches a mapper (FR-PPTX-025). Local names are the
/// ones of the hand-off table of section 6.2, the roots of the page parts, the shape tree and the extension and compatibility wrappers. An area
/// epic adds the names of its elements through <see cref="PptxReadContext"/> options or <see cref="PptxNameTable.AddName"/>.
/// </para>
/// </remarks>
internal static class PptxNames
{
    /// <summary>The PresentationML namespace (<c>p</c>).</summary>
    public const string PresentationMl = OoxmlNamespaces.PresentationMlTransitional;

    /// <summary>The DrawingML main namespace (<c>a</c>).</summary>
    public const string DrawingMl = OoxmlNamespaces.DrawingMlTransitional;

    /// <summary>The namespace of the relationship attributes in markup (<c>r</c>).</summary>
    public const string Relationships = OoxmlNamespaces.RelationshipsTransitional;

    /// <summary>The markup-compatibility namespace (<c>mc</c>).</summary>
    public const string MarkupCompatibility = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    /// <summary>The XML namespace (<c>xml</c>).</summary>
    public const string Xml = "http://www.w3.org/XML/1998/namespace";

    // ---- roots of the parts ----

    /// <summary><c>p:presentation</c>, the root of the presentation part.</summary>
    public const string Presentation = "presentation";

    /// <summary><c>p:sld</c>, the root of a slide.</summary>
    public const string Sld = "sld";

    /// <summary><c>p:sldLayout</c>, the root of a layout.</summary>
    public const string SldLayout = "sldLayout";

    /// <summary><c>p:sldMaster</c>, the root of a slide master.</summary>
    public const string SldMaster = "sldMaster";

    /// <summary><c>p:notes</c>, the root of a notes slide.</summary>
    public const string Notes = "notes";

    /// <summary><c>p:notesMaster</c>, the root of the notes master.</summary>
    public const string NotesMaster = "notesMaster";

    /// <summary><c>p:handoutMaster</c>, the root of the handout master.</summary>
    public const string HandoutMaster = "handoutMaster";

    // ---- children of the roots (section 6.2) ----

    /// <summary><c>p:cSld</c>, the common slide data of every page kind.</summary>
    public const string CSld = "cSld";

    /// <summary><c>p:bg</c>, a page background.</summary>
    public const string Bg = "bg";

    /// <summary><c>p:spTree</c>, the shape tree.</summary>
    public const string SpTree = "spTree";

    /// <summary><c>p:controls</c>, the ActiveX controls of a page.</summary>
    public const string Controls = "controls";

    /// <summary><c>p:custDataLst</c>, the custom data list of a page.</summary>
    public const string CustDataLst = "custDataLst";

    /// <summary><c>p:clrMapOvr</c>, the colour-map override of a slide, layout or notes slide.</summary>
    public const string ClrMapOvr = "clrMapOvr";

    /// <summary><c>p:clrMap</c>, the colour map of a master.</summary>
    public const string ClrMap = "clrMap";

    /// <summary><c>p:transition</c>, a slide transition.</summary>
    public const string Transition = "transition";

    /// <summary><c>p:timing</c>, the animation timing tree.</summary>
    public const string Timing = "timing";

    /// <summary><c>p:hf</c>, the header and footer flags.</summary>
    public const string Hf = "hf";

    /// <summary><c>p:txStyles</c>, the text styles of a slide master.</summary>
    public const string TxStyles = "txStyles";

    /// <summary><c>p:notesStyle</c>, the text style of the notes master.</summary>
    public const string NotesStyle = "notesStyle";

    /// <summary><c>p:embeddedFontLst</c>, the embedded fonts of the presentation.</summary>
    public const string EmbeddedFontLst = "embeddedFontLst";

    /// <summary><c>p:defaultTextStyle</c>, the default text style of the presentation.</summary>
    public const string DefaultTextStyle = "defaultTextStyle";

    /// <summary><c>p:modifyVerifier</c>, the write-protection verifier.</summary>
    public const string ModifyVerifier = "modifyVerifier";

    // ---- the shape tree ----

    /// <summary><c>p:sp</c>, a shape.</summary>
    public const string Sp = "sp";

    /// <summary><c>p:grpSp</c>, a group shape.</summary>
    public const string GrpSp = "grpSp";

    /// <summary><c>p:pic</c>, a picture.</summary>
    public const string Pic = "pic";

    /// <summary><c>p:graphicFrame</c>, a graphic frame (table, chart, SmartArt, OLE object).</summary>
    public const string GraphicFrame = "graphicFrame";

    /// <summary><c>p:cxnSp</c>, a connector.</summary>
    public const string CxnSp = "cxnSp";

    /// <summary><c>p:contentPart</c>, a reference to a content part.</summary>
    public const string ContentPart = "contentPart";

    // ---- extensions and compatibility ----

    /// <summary><c>extLst</c>, an extension list.</summary>
    public const string ExtLst = "extLst";

    /// <summary><c>ext</c>, an extension.</summary>
    public const string Ext = "ext";

    /// <summary><c>mc:AlternateContent</c>.</summary>
    public const string AlternateContent = "AlternateContent";

    /// <summary><c>mc:Choice</c>.</summary>
    public const string Choice = "Choice";

    /// <summary><c>mc:Fallback</c>.</summary>
    public const string Fallback = "Fallback";

    // The conventional prefixes of the namespaces that PowerSharp reads, Transitional names only (spec 06 section 6.8, spec 21 section 6.8). The
    // namespaces of the Office extensions are listed with the prefixes that the writer declares them with.
    internal static readonly (string Prefix, string NamespaceUri)[] KnownNamespaces =
    [
        ("p", PresentationMl),
        ("a", DrawingMl),
        ("r", Relationships),
        ("mc", MarkupCompatibility),
        ("xml", Xml),
        ("p14", "http://schemas.microsoft.com/office/powerpoint/2010/main"),
        ("p15", "http://schemas.microsoft.com/office/powerpoint/2012/main"),
        ("p188", "http://schemas.microsoft.com/office/powerpoint/2018/8/main"),
        ("a14", "http://schemas.microsoft.com/office/drawing/2010/main"),
        ("a16", "http://schemas.microsoft.com/office/drawing/2014/main"),
        ("adec", "http://schemas.microsoft.com/office/drawing/2017/decorative"),
        ("ahyp", "http://schemas.microsoft.com/office/drawing/2018/hyperlinkcolor"),
        ("asvg", "http://schemas.microsoft.com/office/drawing/2016/SVG/main"),
        ("thm15", "http://schemas.microsoft.com/office/thememl/2012/main"),
        ("m", "http://schemas.openxmlformats.org/officeDocument/2006/math"),
        ("c", "http://schemas.openxmlformats.org/drawingml/2006/chart"),
        ("dgm", "http://schemas.openxmlformats.org/drawingml/2006/diagram"),
        ("pic", "http://schemas.openxmlformats.org/drawingml/2006/picture"),
        ("cdr", "http://schemas.openxmlformats.org/drawingml/2006/chartDrawing"),
        ("lc", "http://schemas.openxmlformats.org/drawingml/2006/lockedCanvas"),
        ("ep", "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties"),
        ("cuspr", "http://schemas.openxmlformats.org/officeDocument/2006/custom-properties"),
        ("vt", "http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes"),
        ("ds", "http://schemas.openxmlformats.org/officeDocument/2006/customXml"),
        ("v", "urn:schemas-microsoft-com:vml"),
        ("o", "urn:schemas-microsoft-com:office:office"),
        ("pvml", "urn:schemas-microsoft-com:office:powerpoint"),
    ];

    internal static readonly string[] KnownLocalNames =
    [
        Presentation, Sld, SldLayout, SldMaster, Notes, NotesMaster, HandoutMaster,
        CSld, Bg, SpTree, Controls, CustDataLst, ClrMapOvr, ClrMap, Transition, Timing, Hf, TxStyles, NotesStyle,
        EmbeddedFontLst, DefaultTextStyle, ModifyVerifier,
        Sp, GrpSp, Pic, GraphicFrame, CxnSp, ContentPart,
        ExtLst, Ext, AlternateContent, Choice, Fallback,
    ];
}

/// <summary>
/// The one <see cref="XmlNameTable"/> of a load, pre-populated with every namespace URI and local name that the mappers know (spec 21 section 4.2,
/// FR-PPTX-024). The readers that <see cref="PptxReadContext"/> creates return their names from this table, so a mapper compares them by
/// reference with the constants of <see cref="PptxNames"/>.
/// </summary>
/// <remarks>
/// <para>
/// A part's reader has an <see cref="XmlNameTable"/> of its own, made by the framework reader when the part is opened; the part reader of the
/// context looks every name it hands out up in this table, so the strings are the same instances in every part of the load and survive
/// the end of any one part. The table grows by the distinct names of the document, which the part size limits bound.
/// </para>
/// <para>
/// <b>Threads.</b> <see cref="XmlNameTable"/> is not thread-safe, and neither is this class, unless it is made for several threads. A load that reads parts in parallel
/// (FR-PPTX-034) makes it so, and its workers and mappers then share one table and with it the strings that are compared by reference.
/// </para>
/// </remarks>
internal sealed class PptxNameTable
{
    private static readonly FrozenDictionary<string, string> s_prefixes = CreatePrefixes();

    private readonly XmlNameTable _table;

    /// <summary>Initializes a table with the names of <see cref="PptxNames"/>.</summary>
    /// <param name="additionalNames">More local names or namespace URIs that the mappers in use know, or <see langword="null"/>.</param>
    /// <param name="isConcurrent">Whether several threads use the table at the same time.</param>
    /// <exception cref="ArgumentNullException"><paramref name="additionalNames"/> has a <see langword="null"/> entry.</exception>
    public PptxNameTable(IEnumerable<string>? additionalNames = null, bool isConcurrent = false)
    {
        _table = isConcurrent ? new ConcurrentNameTable() : new NameTable();

        // The empty string is atomized by every table as string.Empty, which is what the readers return for an absent name.
        _table.Add(string.Empty);
        foreach ((string _, string namespaceUri) in PptxNames.KnownNamespaces)
        {
            _table.Add(namespaceUri);
        }

        foreach (string localName in PptxNames.KnownLocalNames)
        {
            _table.Add(localName);
        }

        if (additionalNames is not null)
        {
            foreach (string name in additionalNames)
            {
                AddName(name);
            }
        }
    }

    /// <summary>Gets the table, which the readers of a load report as their <see cref="XmlReader.NameTable"/>.</summary>
    public XmlNameTable Table => _table;

    /// <summary>Returns the instance that the table holds for a name, adding the name when the table does not have it.</summary>
    /// <param name="name">The name: a local name, a prefix or a namespace URI.</param>
    /// <returns>The atomized string, equal to <paramref name="name"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public string Atomize(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _table.Add(name);
    }

    /// <summary>Adds a name that a mapper compares by reference, so that readers return that instance for it.</summary>
    /// <param name="name">The local name or namespace URI.</param>
    /// <returns>The atomized string.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public string AddName(string name)
    {
        return Atomize(name);
    }

    /// <summary>Tells whether the table holds the instance itself, which is when comparing it by reference with another atomized name is sound.</summary>
    /// <param name="name">The string.</param>
    /// <returns><see langword="true"/> when <paramref name="name"/> is the instance of the table.</returns>
    public bool IsAtomized(string? name)
    {
        return name is not null && ReferenceEquals(_table.Get(name), name);
    }

    /// <summary>Gets the conventional prefix of a Transitional namespace that PowerSharp reads (<c>p</c>, <c>a</c>, <c>r</c>, <c>p14</c>, and so on).</summary>
    /// <param name="namespaceUri">The namespace URI.</param>
    /// <returns>The prefix, or <see langword="null"/> when the namespace is not one of the table.</returns>
    public static string? GetCanonicalPrefix(string namespaceUri)
    {
        return namespaceUri is not null && s_prefixes.TryGetValue(namespaceUri, out string? prefix) ? prefix : null;
    }

    private static FrozenDictionary<string, string> CreatePrefixes()
    {
        var map = new Dictionary<string, string>(PptxNames.KnownNamespaces.Length, StringComparer.Ordinal);
        foreach ((string prefix, string namespaceUri) in PptxNames.KnownNamespaces)
        {
            map.Add(namespaceUri, prefix);
        }

        return map.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
