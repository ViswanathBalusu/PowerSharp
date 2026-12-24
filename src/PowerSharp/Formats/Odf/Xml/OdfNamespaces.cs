// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Globalization;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Xml;

/// <summary>The XML namespaces that an OpenDocument file can use and that PowerSharp knows by name (FR-ODP-032).</summary>
internal enum OdfNamespace
{
    /// <summary>A namespace that the table does not list: foreign content, to be preserved (FR-ODP-033).</summary>
    Unknown = 0,

    /// <summary>A namespace of the OpenOffice.org 1.x format (<c>http://openoffice.org/2000/...</c>), which PowerSharp does not read.</summary>
    LegacyOpenOffice,

    /// <summary><c>office:</c>, the document and body elements.</summary>
    Office,

    /// <summary><c>style:</c>, styles and master pages.</summary>
    Style,

    /// <summary><c>text:</c>, paragraphs, spans and lists.</summary>
    Text,

    /// <summary><c>table:</c>, tables.</summary>
    Table,

    /// <summary><c>draw:</c>, pages and shapes.</summary>
    Draw,

    /// <summary><c>fo:</c>, the XSL-FO compatible properties.</summary>
    Fo,

    /// <summary><c>xlink:</c>, links.</summary>
    Xlink,

    /// <summary><c>dc:</c>, Dublin Core metadata.</summary>
    Dc,

    /// <summary><c>meta:</c>, document metadata.</summary>
    Meta,

    /// <summary><c>number:</c>, data styles.</summary>
    Number,

    /// <summary><c>presentation:</c>, presentation objects, animations and settings.</summary>
    Presentation,

    /// <summary><c>svg:</c>, the SVG compatible properties.</summary>
    Svg,

    /// <summary><c>chart:</c>, charts.</summary>
    Chart,

    /// <summary><c>dr3d:</c>, 3D scenes.</summary>
    Dr3d,

    /// <summary><c>math:</c>, MathML.</summary>
    Math,

    /// <summary><c>form:</c>, form controls.</summary>
    Form,

    /// <summary><c>script:</c>, scripts and event listeners.</summary>
    Script,

    /// <summary><c>config:</c>, the settings part.</summary>
    Config,

    /// <summary><c>anim:</c>, animation elements.</summary>
    Anim,

    /// <summary><c>smil:</c>, SMIL compatible animation attributes.</summary>
    Smil,

    /// <summary><c>manifest:</c>, the package manifest.</summary>
    Manifest,

    /// <summary><c>db:</c>, database front ends.</summary>
    Db,

    /// <summary><c>field:</c>, ODF 1.2 field attributes.</summary>
    Field,

    /// <summary><c>of:</c>, OpenFormula.</summary>
    OpenFormula,

    /// <summary><c>dsig:</c>, the OpenDocument digital signature parts.</summary>
    DigitalSignature,

    /// <summary><c>ds:</c>, XML Signature.</summary>
    XmlSignature,

    /// <summary><c>xforms:</c>, XForms.</summary>
    Xforms,

    /// <summary><c>dom:</c>, XML events.</summary>
    Dom,

    /// <summary><c>xhtml:</c>, RDFa attributes.</summary>
    Xhtml,

    /// <summary><c>grddl:</c>, GRDDL transformations.</summary>
    Grddl,

    /// <summary><c>css3t:</c>, CSS3 text properties.</summary>
    Css3Text,

    /// <summary><c>xsd:</c>, XML Schema datatypes.</summary>
    XmlSchema,

    /// <summary><c>xsi:</c>, XML Schema instance.</summary>
    XmlSchemaInstance,

    /// <summary><c>xml:</c>, the namespace that XML itself binds (<c>xml:id</c>, <c>xml:space</c>).</summary>
    Xml,

    /// <summary><c>ooo:</c>, OpenOffice.org 2004 extensions.</summary>
    Ooo,

    /// <summary><c>ooow:</c>, OpenOffice.org 2004 writer extensions.</summary>
    Ooow,

    /// <summary><c>oooc:</c>, OpenOffice.org 2004 calc extensions.</summary>
    Oooc,

    /// <summary><c>officeooo:</c>, OpenOffice.org 2009 office extensions.</summary>
    Officeooo,

    /// <summary><c>tableooo:</c>, OpenOffice.org 2009 table extensions.</summary>
    Tableooo,

    /// <summary><c>drawooo:</c>, OpenOffice.org 2010 draw extensions.</summary>
    Drawooo,

    /// <summary><c>loext:</c>, LibreOffice extensions (multi-stop gradients, glow, soft edges, and others).</summary>
    Loext,

    /// <summary><c>calcext:</c>, LibreOffice calc extensions.</summary>
    Calcext,

    /// <summary><c>ps:</c>, the PowerSharp round-trip markers (FR-ODP-089).</summary>
    PowerSharp,
}

/// <summary>
/// The table of OpenDocument namespaces, matched by URI and never by prefix (OASIS ODF 1.4 Part 1 section 3.1 and appendix; FR-ODP-032). A
/// producer may bind any prefix to a namespace, so every reader asks <see cref="Identify"/> what a namespace URI is and works with the answer.
/// </summary>
/// <remarks>
/// <para>
/// The table lists the namespaces of ODF 1.4, the newest edition (ADR-0008), which are the same URIs as in 1.0 to 1.3, the namespaces of the W3C
/// vocabularies that ODF borrows, the extension namespaces of OpenOffice.org and LibreOffice that are common in the wild, and the PowerSharp
/// round-trip namespace. A URI that is not in the table is <see cref="OdfNamespace.Unknown"/>, which is foreign content and not an error.
/// </para>
/// <para>
/// The OpenOffice.org 1.x format (<c>.sxi</c>, <c>.stx</c> and <c>.sxd</c> files) used namespaces under <c>http://openoffice.org/2000/</c>. They
/// are recognized as <see cref="OdfNamespace.LegacyOpenOffice"/> and refused: <see cref="OdfXmlReaderFactory"/> raises
/// <see cref="UnsupportedFormatException"/> when the root element of a part is in one of them. The 2004 and later OpenOffice.org extension
/// namespaces are not legacy; they are extensions of ODF.
/// </para>
/// <para>
/// The prefixes in the table are the conventional ones a writer uses (FR-ODP-370); they play no part in recognition.
/// </para>
/// </remarks>
internal static class OdfNamespaces
{
    /// <summary>The URI of <see cref="OdfNamespace.Office"/>.</summary>
    public const string OfficeUri = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";

    /// <summary>The URI of <see cref="OdfNamespace.Style"/>.</summary>
    public const string StyleUri = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";

    /// <summary>The URI of <see cref="OdfNamespace.Text"/>.</summary>
    public const string TextUri = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";

    /// <summary>The URI of <see cref="OdfNamespace.Chart"/>.</summary>
    public const string ChartUri = "urn:oasis:names:tc:opendocument:xmlns:chart:1.0";

    /// <summary>The URI of <see cref="OdfNamespace.Table"/>.</summary>
    public const string TableUri = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";

    /// <summary>The URI of <see cref="OdfNamespace.Draw"/>.</summary>
    public const string DrawUri = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";

    /// <summary>The URI of <see cref="OdfNamespace.Fo"/>.</summary>
    public const string FoUri = "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0";

    /// <summary>The URI of <see cref="OdfNamespace.Xlink"/>.</summary>
    public const string XlinkUri = "http://www.w3.org/1999/xlink";

    /// <summary>The URI of <see cref="OdfNamespace.Dc"/>.</summary>
    public const string DcUri = "http://purl.org/dc/elements/1.1/";

    /// <summary>The URI of <see cref="OdfNamespace.Meta"/>.</summary>
    public const string MetaUri = "urn:oasis:names:tc:opendocument:xmlns:meta:1.0";

    /// <summary>The URI of <see cref="OdfNamespace.Number"/>.</summary>
    public const string NumberUri = "urn:oasis:names:tc:opendocument:xmlns:datastyle:1.0";

    /// <summary>The URI of <see cref="OdfNamespace.Presentation"/>.</summary>
    public const string PresentationUri = "urn:oasis:names:tc:opendocument:xmlns:presentation:1.0";

    /// <summary>The URI of <see cref="OdfNamespace.Svg"/>.</summary>
    public const string SvgUri = "urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0";

    /// <summary>The URI of <see cref="OdfNamespace.Anim"/>.</summary>
    public const string AnimUri = "urn:oasis:names:tc:opendocument:xmlns:animation:1.0";

    /// <summary>The URI of <see cref="OdfNamespace.Smil"/>.</summary>
    public const string SmilUri = "urn:oasis:names:tc:opendocument:xmlns:smil-compatible:1.0";

    /// <summary>The URI of <see cref="OdfNamespace.Manifest"/>.</summary>
    public const string ManifestUri = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";

    /// <summary>The URI of <see cref="OdfNamespace.Xml"/>.</summary>
    public const string XmlUri = "http://www.w3.org/XML/1998/namespace";

    /// <summary>The URI of <see cref="OdfNamespace.Loext"/>.</summary>
    public const string LoextUri = "urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0";

    /// <summary>The URI of <see cref="OdfNamespace.PowerSharp"/> (FR-ODP-089; the proposed default of the open question on the marker namespace).</summary>
    public const string PowerSharpUri = "urn:powersharp:odf:2026";

    /// <summary>The start of every namespace URI of the OpenOffice.org 1.x format.</summary>
    public const string LegacyUriPrefix = "http://openoffice.org/2000/";

    private static readonly NamespaceEntry[] s_entries =
    [
        new(OdfNamespace.Office, "office", OfficeUri),
        new(OdfNamespace.Style, "style", StyleUri),
        new(OdfNamespace.Text, "text", TextUri),
        new(OdfNamespace.Table, "table", TableUri),
        new(OdfNamespace.Draw, "draw", DrawUri),
        new(OdfNamespace.Fo, "fo", FoUri),
        new(OdfNamespace.Xlink, "xlink", XlinkUri),
        new(OdfNamespace.Dc, "dc", DcUri),
        new(OdfNamespace.Meta, "meta", MetaUri),
        new(OdfNamespace.Number, "number", NumberUri),
        new(OdfNamespace.Presentation, "presentation", PresentationUri),
        new(OdfNamespace.Svg, "svg", SvgUri),
        new(OdfNamespace.Chart, "chart", ChartUri),
        new(OdfNamespace.Dr3d, "dr3d", "urn:oasis:names:tc:opendocument:xmlns:dr3d:1.0"),
        new(OdfNamespace.Math, "math", "http://www.w3.org/1998/Math/MathML"),
        new(OdfNamespace.Form, "form", "urn:oasis:names:tc:opendocument:xmlns:form:1.0"),
        new(OdfNamespace.Script, "script", "urn:oasis:names:tc:opendocument:xmlns:script:1.0"),
        new(OdfNamespace.Config, "config", "urn:oasis:names:tc:opendocument:xmlns:config:1.0"),
        new(OdfNamespace.Anim, "anim", AnimUri),
        new(OdfNamespace.Smil, "smil", SmilUri),
        new(OdfNamespace.Manifest, "manifest", ManifestUri),
        new(OdfNamespace.Db, "db", "urn:oasis:names:tc:opendocument:xmlns:database:1.0"),
        new(OdfNamespace.Field, "field", "urn:openoffice:names:experimental:ooo-ms-interop:xmlns:field:1.0"),
        new(OdfNamespace.OpenFormula, "of", "urn:oasis:names:tc:opendocument:xmlns:of:1.2"),
        new(OdfNamespace.DigitalSignature, "dsig", "urn:oasis:names:tc:opendocument:xmlns:digitalsignature:1.0"),
        new(OdfNamespace.XmlSignature, "ds", "http://www.w3.org/2000/09/xmldsig#"),
        new(OdfNamespace.Xforms, "xforms", "http://www.w3.org/2002/xforms"),
        new(OdfNamespace.Dom, "dom", "http://www.w3.org/2001/xml-events"),
        new(OdfNamespace.Xhtml, "xhtml", "http://www.w3.org/1999/xhtml"),
        new(OdfNamespace.Grddl, "grddl", "http://www.w3.org/2003/g/data-view#"),
        new(OdfNamespace.Css3Text, "css3t", "http://www.w3.org/TR/css3-text/"),
        new(OdfNamespace.XmlSchema, "xsd", "http://www.w3.org/2001/XMLSchema"),
        new(OdfNamespace.XmlSchemaInstance, "xsi", "http://www.w3.org/2001/XMLSchema-instance"),
        new(OdfNamespace.Xml, "xml", XmlUri),
        new(OdfNamespace.Ooo, "ooo", "http://openoffice.org/2004/office"),
        new(OdfNamespace.Ooow, "ooow", "http://openoffice.org/2004/writer"),
        new(OdfNamespace.Oooc, "oooc", "http://openoffice.org/2004/calc"),
        new(OdfNamespace.Officeooo, "officeooo", "http://openoffice.org/2009/office"),
        new(OdfNamespace.Tableooo, "tableooo", "http://openoffice.org/2009/table"),
        new(OdfNamespace.Drawooo, "drawooo", "http://openoffice.org/2010/draw"),
        new(OdfNamespace.Loext, "loext", LoextUri),
        new(OdfNamespace.Calcext, "calcext", "urn:org:documentfoundation:names:experimental:calc:xmlns:calcext:1.0"),
        new(OdfNamespace.PowerSharp, "ps", PowerSharpUri),
    ];

    private static readonly FrozenDictionary<string, OdfNamespace> s_byUri = BuildByUri();

    // Indexed by the value of OdfNamespace; the entries for Unknown and LegacyOpenOffice stay null.
    private static readonly NamespaceEntry?[] s_byNamespace = BuildByNamespace();

    /// <summary>Tells what a namespace URI is. The comparison is ordinal: namespace names are case-sensitive.</summary>
    /// <param name="namespaceUri">The namespace name of an element or attribute; <see langword="null"/> and empty mean no namespace.</param>
    /// <returns>
    /// The namespace from the table, <see cref="OdfNamespace.LegacyOpenOffice"/> for a URI that starts with
    /// <see cref="LegacyUriPrefix"/>, and <see cref="OdfNamespace.Unknown"/> for anything else, including no namespace.
    /// </returns>
    public static OdfNamespace Identify(string? namespaceUri)
    {
        if (string.IsNullOrEmpty(namespaceUri))
        {
            return OdfNamespace.Unknown;
        }

        if (s_byUri.TryGetValue(namespaceUri, out OdfNamespace known))
        {
            return known;
        }

        return IsLegacy(namespaceUri) ? OdfNamespace.LegacyOpenOffice : OdfNamespace.Unknown;
    }

    /// <summary>Tells whether a namespace URI belongs to the OpenOffice.org 1.x format (FR-ODP-032).</summary>
    /// <param name="namespaceUri">The namespace name, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the URI starts with <see cref="LegacyUriPrefix"/>.</returns>
    public static bool IsLegacy(string? namespaceUri)
    {
        return namespaceUri is not null && namespaceUri.StartsWith(LegacyUriPrefix, StringComparison.Ordinal);
    }

    /// <summary>Gets the URI of a namespace of the table.</summary>
    /// <param name="ns">The namespace.</param>
    /// <returns>The URI, or <see langword="null"/> for <see cref="OdfNamespace.Unknown"/>, <see cref="OdfNamespace.LegacyOpenOffice"/> and a value outside the enumeration.</returns>
    public static string? UriOf(OdfNamespace ns)
    {
        return Entry(ns)?.Uri;
    }

    /// <summary>Gets the conventional prefix that writers use for a namespace of the table.</summary>
    /// <param name="ns">The namespace.</param>
    /// <returns>The prefix, or <see langword="null"/> when <see cref="UriOf"/> has no URI for it.</returns>
    public static string? PrefixOf(OdfNamespace ns)
    {
        return Entry(ns)?.Prefix;
    }

    /// <summary>Tells whether the reader is on an element of a namespace and a local name, whatever prefix the document gave the namespace.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="ns">The namespace of the table.</param>
    /// <param name="localName">The local name, without a prefix.</param>
    /// <returns><see langword="true"/> when the current node is such an element (a start tag or an empty element).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> or <paramref name="localName"/> is <see langword="null"/>.</exception>
    public static bool IsElement(XmlReader reader, OdfNamespace ns, string localName)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(localName);
        if (reader.NodeType != XmlNodeType.Element || !string.Equals(reader.LocalName, localName, StringComparison.Ordinal))
        {
            return false;
        }

        string? uri = UriOf(ns);
        return uri is not null && string.Equals(reader.NamespaceURI, uri, StringComparison.Ordinal);
    }

    /// <summary>Reads an attribute of the current element by namespace and local name, whatever prefix the document gave the namespace.</summary>
    /// <param name="reader">The reader, on an element.</param>
    /// <param name="ns">The namespace of the table.</param>
    /// <param name="localName">The local name, without a prefix.</param>
    /// <returns>The value, or <see langword="null"/> when the attribute is absent or <paramref name="ns"/> has no URI.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> or <paramref name="localName"/> is <see langword="null"/>.</exception>
    public static string? GetAttribute(XmlReader reader, OdfNamespace ns, string localName)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(localName);
        string? uri = UriOf(ns);
        return uri is null ? null : reader.GetAttribute(localName, uri);
    }

    private static NamespaceEntry? Entry(OdfNamespace ns)
    {
        int index = (int)ns;
        return (uint)index < (uint)s_byNamespace.Length ? s_byNamespace[index] : null;
    }

    private static FrozenDictionary<string, OdfNamespace> BuildByUri()
    {
        var map = new System.Collections.Generic.Dictionary<string, OdfNamespace>(s_entries.Length, StringComparer.Ordinal);
        foreach (NamespaceEntry entry in s_entries)
        {
            map.Add(entry.Uri, entry.Namespace);
        }

        return map.ToFrozenDictionary(StringComparer.Ordinal);
    }

    private static NamespaceEntry?[] BuildByNamespace()
    {
        int max = 0;
        foreach (NamespaceEntry entry in s_entries)
        {
            max = Math.Max(max, (int)entry.Namespace);
        }

        var table = new NamespaceEntry?[max + 1];
        foreach (NamespaceEntry entry in s_entries)
        {
            table[(int)entry.Namespace] = entry;
        }

        return table;
    }

    private sealed record NamespaceEntry(OdfNamespace Namespace, string Prefix, string Uri);
}

/// <summary>Where the version of an ODF document came from (FR-ODP-031).</summary>
internal enum OdfVersionOrigin
{
    /// <summary><c>office:version</c> named an edition that PowerSharp knows, 1.0 to 1.4.</summary>
    Declared,

    /// <summary><c>office:version</c> is missing: the document is read as 1.1, the last edition without the attribute requirement.</summary>
    AssumedMissing,

    /// <summary><c>office:version</c> is not a version number (PS2308): the document is read as 1.1.</summary>
    AssumedInvalid,

    /// <summary><c>office:version</c> names an edition newer than the newest PowerSharp knows: read best effort (PS2304).</summary>
    Newer,
}

/// <summary>The version of an ODF document as read from <c>office:version</c> (FR-ODP-031).</summary>
/// <param name="Major">The major number: 1 for every edition so far.</param>
/// <param name="Minor">The minor number.</param>
/// <param name="Origin">Where the version came from.</param>
internal readonly record struct OdfDocumentVersion(int Major, int Minor, OdfVersionOrigin Origin)
{
    /// <summary>Gets a value indicating whether the version is newer than the newest edition PowerSharp knows.</summary>
    public bool IsNewer => Origin == OdfVersionOrigin.Newer;

    /// <summary>Tells whether the version is at least a given one; a newer version is at least every known one.</summary>
    /// <param name="major">The major number.</param>
    /// <param name="minor">The minor number.</param>
    /// <returns><see langword="true"/> when this version is the same or later.</returns>
    public bool IsAtLeast(int major, int minor)
    {
        return Major > major || (Major == major && Minor >= minor);
    }

    /// <summary>Gets the version as <c>major.minor</c>, culture-invariant.</summary>
    /// <returns>The text, for example <c>1.2</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}");
    }
}

/// <summary>The rules for the <c>office:version</c> of a document (FR-ODP-031, OASIS ODF 1.4 Part 1 section 3.1.3).</summary>
/// <remarks>
/// 1.0, 1.1, 1.2, 1.3 and 1.4 are read as they are, 1.4 being the newest edition (ADR-0008). A missing attribute is read as 1.1. A value that is
/// not a version number is read as 1.1 too and reported with PS2308. A later edition is read best effort and reported once with PS2304.
/// </remarks>
internal static class OdfVersions
{
    /// <summary>The major number of the newest edition that PowerSharp knows.</summary>
    public const int NewestMajor = 1;

    /// <summary>The minor number of the newest edition that PowerSharp knows.</summary>
    public const int NewestMinor = 4;

    /// <summary>The version of a document without <c>office:version</c>.</summary>
    public static readonly OdfDocumentVersion Default = new(1, 1, OdfVersionOrigin.AssumedMissing);

    // A number with more digits than this is not a version of any edition; it is invalid and does not overflow.
    private const int MaxDigits = 6;

    /// <summary>Interprets the value of <c>office:version</c> and reports what is wrong with it.</summary>
    /// <param name="value">The attribute value, or <see langword="null"/> when the root element has none.</param>
    /// <param name="scope">The operation scope that receives PS2304 or PS2308.</param>
    /// <param name="location">Where the attribute is, or <see langword="null"/>.</param>
    /// <returns>The version to read the document as.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    public static OdfDocumentVersion Resolve(string? value, OperationScope scope, DiagnosticLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (value is null || value.AsSpan().Trim().IsEmpty)
        {
            return Default;
        }

        if (!TryParse(value, out int major, out int minor))
        {
            scope.Diagnostics.Report(DiagnosticDescriptors.InvalidAttributeValueIgnored, location, deduplicationKey: "office:version");
            return new OdfDocumentVersion(Default.Major, Default.Minor, OdfVersionOrigin.AssumedInvalid);
        }

        bool newer = major > NewestMajor || (major == NewestMajor && minor > NewestMinor);
        if (newer)
        {
            scope.Diagnostics.Report(DiagnosticDescriptors.NewerODFVersionReadBestEffort, location, deduplicationKey: "office:version");
        }

        return new OdfDocumentVersion(major, minor, newer ? OdfVersionOrigin.Newer : OdfVersionOrigin.Declared);
    }

    /// <summary>
    /// Parses <c>major.minor</c>, with further <c>.number</c> components allowed and ignored. White space around the value is ignored. A major number
    /// below 1 is not a version.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <param name="major">The major number, when the method returns <see langword="true"/>.</param>
    /// <param name="minor">The minor number, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the text is a version number.</returns>
    public static bool TryParse(ReadOnlySpan<char> value, out int major, out int minor)
    {
        major = 0;
        minor = 0;
        ReadOnlySpan<char> rest = value.Trim();
        if (!TakeNumber(ref rest, out major) || major < 1 || rest.IsEmpty || rest[0] != '.')
        {
            return false;
        }

        rest = rest[1..];
        if (!TakeNumber(ref rest, out minor))
        {
            return false;
        }

        while (!rest.IsEmpty)
        {
            if (rest[0] != '.')
            {
                return false;
            }

            rest = rest[1..];
            if (!TakeNumber(ref rest, out _))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TakeNumber(ref ReadOnlySpan<char> text, out int number)
    {
        number = 0;
        int length = 0;
        while (length < text.Length && text[length] is >= '0' and <= '9')
        {
            if (length == MaxDigits)
            {
                return false;
            }

            number = (number * 10) + (text[length] - '0');
            length++;
        }

        text = text[length..];
        return length > 0;
    }
}
