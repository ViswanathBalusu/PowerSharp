// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Export.Pdf.Metadata;

/// <summary>
/// The identification that the profile puts into XMP (spec 27 SR-PDF-008, FR-PDF-292, FR-PDF-341 to FR-PDF-343): PDF/A in <c>pdfaid</c>,
/// PDF/UA in <c>pdfuaid</c> and PDF Declarations in <c>pdfd:declarations</c>. A part of 0 leaves that schema out.
/// </summary>
internal sealed record XmpIdentification
{
    /// <summary>Gets the PDF/A part, 1 to 4, or 0 for none.</summary>
    public int PdfAPart { get; init; }

    /// <summary>Gets the PDF/A conformance level: <c>A</c>, <c>B</c> or <c>U</c> for parts 1 to 3, <c>F</c> or <c>E</c> for part 4, or <see langword="null"/> for none.</summary>
    public string? PdfAConformance { get; init; }

    /// <summary>Gets the PDF/A revision for <c>pdfaid:rev</c> (2020 for part 4), or 0 for none.</summary>
    public int PdfARevision { get; init; }

    /// <summary>Gets the PDF/UA part, 1 or 2, or 0 for none.</summary>
    public int PdfUaPart { get; init; }

    /// <summary>Gets the PDF/UA revision for <c>pdfuaid:rev</c> (2024 for part 2), or 0 for none.</summary>
    public int PdfUaRevision { get; init; }

    /// <summary>Gets the URIs of the PDF Declarations (<c>pdfd:conformsTo</c>), in the order in which they are written; empty for none.</summary>
    public IReadOnlyList<string> Declarations { get; init; } = [];
}

/// <summary>A simple text property in a schema that is not one of the fixed ones: what the export extension hook and the custom properties add (FR-PDF-278, FR-PDF-286).</summary>
/// <param name="NamespaceUri">The namespace URI of the schema.</param>
/// <param name="Prefix">The prefix; an XML name without a colon that is not one of the fixed prefixes.</param>
/// <param name="Name">The local name of the property; an XML name without a colon.</param>
/// <param name="Value">The text value.</param>
internal sealed record XmpProperty(string NamespaceUri, string Prefix, string Name, string Value);

/// <summary>A property declaration of the PDF/A extension schema container (<c>pdfaProperty</c>).</summary>
/// <param name="Name">The property name.</param>
/// <param name="ValueType">The value type, for example <c>Text</c>, <c>Integer</c>, <c>Boolean</c>, <c>Real</c> or <c>Date</c>.</param>
/// <param name="Category"><c>external</c> or <c>internal</c>.</param>
/// <param name="Description">The description.</param>
internal sealed record XmpExtensionProperty(string Name, string ValueType, string Category, string Description);

/// <summary>A schema declaration of the PDF/A extension schema container (<c>pdfaSchema</c>) for PDF/A-1, 2 and 3 (FR-PDF-299).</summary>
/// <param name="Description">The description of the schema (<c>pdfaSchema:schema</c>).</param>
/// <param name="NamespaceUri">The namespace URI that the schema declares.</param>
/// <param name="Prefix">The preferred prefix.</param>
/// <param name="Properties">The declared properties, in the order in which they are written.</param>
internal sealed record XmpExtensionSchema(string Description, string NamespaceUri, string Prefix, IReadOnlyList<XmpExtensionProperty> Properties);

/// <summary>What the XMP packet carries besides the values of the information dictionary (spec 27 FR-PDF-273, FR-PDF-278, FR-PDF-281, FR-PDF-299).</summary>
internal sealed record XmpMetadata
{
    /// <summary>Gets the document language as a BCP 47 tag for <c>dc:language</c>, or <see langword="null"/> or empty for none.</summary>
    public string? Language { get; init; }

    /// <summary>Gets <c>xmpMM:DocumentID</c>, or <see langword="null"/> for none (FR-PDF-279).</summary>
    public Guid? DocumentId { get; init; }

    /// <summary>Gets <c>xmpMM:InstanceID</c>, or <see langword="null"/> for none (FR-PDF-279).</summary>
    public Guid? InstanceId { get; init; }

    /// <summary>Gets a value that tells whether <c>xmpTPg:NPages</c> is written with the page count (FR-PDF-281).</summary>
    public bool IncludePageCount { get; init; } = true;

    /// <summary>Gets the identification of the profile.</summary>
    public XmpIdentification? Identification { get; init; }

    /// <summary>Gets the properties of other schemas, written after the fixed ones in the order given.</summary>
    public IReadOnlyList<XmpProperty> ExtraProperties { get; init; } = [];

    /// <summary>Gets the extension schema declarations, written last in the order given.</summary>
    public IReadOnlyList<XmpExtensionSchema> ExtensionSchemas { get; init; } = [];
}

/// <summary>The XMP packet and the information dictionary values that agree with it.</summary>
/// <param name="Content">The UTF-8 bytes of the packet, from the <c>xpacket</c> header to the trailer.</param>
/// <param name="Information">The information values after characters that XML 1.0 does not allow were removed from the strings; write the information dictionary from these, so that both agree (FR-PDF-274).</param>
internal sealed record XmpPacket(ReadOnlyMemory<byte> Content, PdfInformation Information);

/// <summary>
/// Builds and writes the XMP metadata packet (ISO 16684-1, ISO 32000-2 section 14.3.2; spec 27 FR-PDF-272 to FR-PDF-274, FR-PDF-280,
/// FR-PDF-281, SR-PDF-005, SR-PDF-008): one <c>rdf:Description</c> with fixed prefixes and a fixed property order, in a UTF-8
/// <c>xpacket</c> with the read-only trailer, as an unfiltered <c>/Type /Metadata /Subtype /XML</c> stream.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> The prefixes are declared in the order <c>dc</c>, <c>pdf</c>, <c>xmp</c>, <c>xmpMM</c>, <c>xmpTPg</c>, <c>pdfaid</c>,
/// <c>pdfuaid</c>, <c>pdfd</c>, then the schemas of <see cref="XmpMetadata.ExtraProperties"/>, then <c>pdfaExtension</c>, <c>pdfaSchema</c>
/// and <c>pdfaProperty</c>, and only the ones that are used are declared. The properties follow the same order; within <c>dc</c> they are
/// <c>title</c>, <c>creator</c>, <c>description</c>, <c>format</c> and <c>language</c>. Lines end with LF, children are indented by two spaces.
/// </para>
/// <para>
/// <b>Values.</b> They come from the same <see cref="PdfInformation"/> that the information dictionary writes: no value is invented and no
/// clock is read. Dates are written in ISO 8601 with the offset of the source and without fractions of a second, which is the instant that
/// the PDF date carries. Characters that XML 1.0 does not allow (control characters except tab, line feed and carriage return, unpaired
/// surrogates, U+FFFE and U+FFFF) are removed from every string and <c>PS2725</c> is reported once; the removal applies to the values that
/// <see cref="XmpPacket.Information"/> returns, so the information dictionary and the packet stay equivalent.
/// </para>
/// </remarks>
internal static class XmpWriter
{
    /// <summary>The largest packet, in bytes (spec 27 section 8.2).</summary>
    public const int MaxPacketBytes = 1024 * 1024;

    /// <summary>The identifier of the size limit that a packet over <see cref="MaxPacketBytes"/> reports.</summary>
    public static readonly LimitId PacketLimit = new("XmpPacketBytes");

    private const string XpacketId = "W5M0MpCehiHzreSzNTczkc9d";
    private const string RdfNamespace = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
    private const string DublinCore = "http://purl.org/dc/elements/1.1/";
    private const string AdobePdf = "http://ns.adobe.com/pdf/1.3/";
    private const string XmpBasic = "http://ns.adobe.com/xap/1.0/";
    private const string XmpMediaManagement = "http://ns.adobe.com/xap/1.0/mm/";
    private const string XmpPagedText = "http://ns.adobe.com/xap/1.0/t/pg/";
    private const string PdfAIdentification = "http://www.aiim.org/pdfa/ns/id/";
    private const string PdfUaIdentification = "http://www.aiim.org/pdfua/ns/id/";
    private const string PdfDeclarations = "http://pdfa.org/declarations/";
    private const string PdfAExtension = "http://www.aiim.org/pdfa/ns/extension/";
    private const string PdfASchema = "http://www.aiim.org/pdfa/ns/schema#";
    private const string PdfAProperty = "http://www.aiim.org/pdfa/ns/property#";

    private static readonly string[] s_reservedPrefixes =
        ["x", "rdf", "xml", "dc", "pdf", "xmp", "xmpMM", "xmpTPg", "pdfaid", "pdfuaid", "pdfd", "pdfaExtension", "pdfaSchema", "pdfaProperty"];

    private static readonly string[] s_reservedNamespaces =
    [
        "adobe:ns:meta/", RdfNamespace, DublinCore, AdobePdf, XmpBasic, XmpMediaManagement, XmpPagedText, PdfAIdentification,
        PdfUaIdentification, PdfDeclarations, PdfAExtension, PdfASchema, PdfAProperty,
    ];

    /// <summary>Builds the packet.</summary>
    /// <param name="information">The resolved values of the information dictionary, or <see langword="null"/> when there are none.</param>
    /// <param name="metadata">The other content of the packet.</param>
    /// <param name="pageCount">The number of pages, for <c>xmpTPg:NPages</c>; 0 or less leaves it out.</param>
    /// <param name="reporter">The reporter that receives <c>PS2725</c> (info) once when characters were removed, or <see langword="null"/> for none.</param>
    /// <returns>The packet and the information values that agree with it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="metadata"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An extra property or an extension schema has an invalid or reserved prefix or name, a reserved namespace, or repeats a property, or the identification is not valid.</exception>
    /// <exception cref="ResourceLimitExceededException">The packet would be larger than <see cref="MaxPacketBytes"/>.</exception>
    /// <exception cref="DiagnosticAbortedException">A diagnostic aborted the export.</exception>
    public static XmpPacket Build(PdfInformation? information, XmpMetadata metadata, int pageCount, DiagnosticsReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ValidateStructure(metadata);

        // The sum of the lengths is a lower bound of the UTF-8 size: check it before anything is copied (damaged or hostile values).
        long characters = CountCharacters(information, metadata);
        if (characters > MaxPacketBytes)
        {
            ThrowTooLarge(reporter, characters);
        }

        bool removed = false;
        information ??= new PdfInformation();
        PdfInformation clean = information with
        {
            Title = Clean(information.Title, ref removed),
            Author = Clean(information.Author, ref removed),
            Subject = Clean(information.Subject, ref removed),
            Keywords = Clean(information.Keywords, ref removed),
            Creator = Clean(information.Creator, ref removed),
            Producer = Clean(information.Producer, ref removed),
            CustomEntries = CleanEntries(information.CustomEntries, ref removed),
        };
        string? language = Clean(metadata.Language, ref removed);

        Body body = new();
        WriteDublinCore(body, clean, language);
        WriteAdobePdf(body, clean);
        WriteXmpBasic(body, clean);
        WriteMediaManagement(body, metadata);
        if (metadata.IncludePageCount && pageCount > 0)
        {
            body.Use("xmpTPg", XmpPagedText);
            body.Simple("xmpTPg", "NPages", pageCount.ToString(CultureInfo.InvariantCulture));
        }

        WriteIdentification(body, metadata.Identification);
        WriteExtraProperties(body, metadata.ExtraProperties, ref removed);
        WriteExtensionSchemas(body, metadata.ExtensionSchemas, ref removed);

        string packet = body.Finish();
        byte[] bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetBytes(packet);
        if (bytes.Length > MaxPacketBytes)
        {
            ThrowTooLarge(reporter, bytes.Length);
        }

        if (removed)
        {
            ReportRemoved(reporter);
        }

        return new XmpPacket(bytes, clean);
    }

    /// <summary>Writes the packet as the metadata stream, object <paramref name="objectNumber"/>: <c>/Type /Metadata /Subtype /XML</c>, unfiltered (FR-PDF-042, FR-PDF-272).</summary>
    /// <param name="objects">The object layer.</param>
    /// <param name="streams">The stream writer over the same object layer.</param>
    /// <param name="objectNumber">An allocated number that is not written yet.</param>
    /// <param name="packet">The packet bytes of <see cref="Build"/>.</param>
    /// <param name="identityCryptFilter">Whether the stream stays unencrypted in an encrypted file and says so with the <c>/Identity</c> crypt filter (AES with <c>EncryptMetadata</c> false, FR-PDF-371).</param>
    /// <returns>The <c>/Length</c> of the stream.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="objects"/> or <paramref name="streams"/> is <see langword="null"/>.</exception>
    public static int WriteStream(PdfObjectWriter objects, PdfStreamWriter streams, int objectNumber, ReadOnlySpan<byte> packet, bool identityCryptFilter = false)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(streams);
        return streams.Write(
            objectNumber,
            packet,
            PdfStreamFilter.None,
            identityCryptFilter,
            static (values, identity) =>
            {
                values.WriteName("Type"u8);
                values.WriteName("Metadata"u8);
                values.WriteName("Subtype"u8);
                values.WriteName("XML"u8);
                if (identity)
                {
                    values.WriteName("Filter"u8);
                    values.BeginArray();
                    values.WriteName("Crypt"u8);
                    values.EndArray();
                    values.WriteName("DecodeParms"u8);
                    values.BeginArray();
                    values.BeginDictionary();
                    values.WriteName("Type"u8);
                    values.WriteName("CryptFilterDecodeParms"u8);
                    values.WriteName("Name"u8);
                    values.WriteName("Identity"u8);
                    values.EndDictionary();
                    values.EndArray();
                }
            },
            encrypt: !identityCryptFilter);
    }

    /// <summary>Removes the characters that XML 1.0 does not allow: controls other than tab, line feed and carriage return, unpaired surrogates, U+FFFE and U+FFFF.</summary>
    /// <param name="value">The text.</param>
    /// <param name="removed">Set to <see langword="true"/> when at least one character was removed; never reset to <see langword="false"/>.</param>
    /// <returns>The same instance when nothing was removed; otherwise the cleaned text.</returns>
    public static string RemoveInvalidXmlCharacters(string value, ref bool removed)
    {
        ArgumentNullException.ThrowIfNull(value);
        int first = FirstInvalid(value, 0);
        if (first < 0)
        {
            return value;
        }

        removed = true;
        StringBuilder builder = new(value.Length);
        int start = 0;
        int index = first;
        while (index >= 0)
        {
            builder.Append(value, start, index - start);
            start = index + 1;
            index = FirstInvalid(value, start);
        }

        builder.Append(value, start, value.Length - start);
        return builder.ToString();
    }

    /// <summary>Formats a date for XMP: <c>yyyy-MM-ddTHH:mm:ss</c> followed by <c>Z</c> or the offset as <c>+HH:mm</c>, without fractions of a second (ISO 16684-1 section 7.3.4).</summary>
    /// <param name="value">The date and its offset.</param>
    /// <returns>The text; culture independent.</returns>
    public static string FormatDate(DateTimeOffset value)
    {
        StringBuilder builder = new(25);
        AppendDigits(builder, value.Year, 4);
        builder.Append('-');
        AppendDigits(builder, value.Month, 2);
        builder.Append('-');
        AppendDigits(builder, value.Day, 2);
        builder.Append('T');
        AppendDigits(builder, value.Hour, 2);
        builder.Append(':');
        AppendDigits(builder, value.Minute, 2);
        builder.Append(':');
        AppendDigits(builder, value.Second, 2);
        TimeSpan offset = value.Offset;
        if (offset == TimeSpan.Zero)
        {
            builder.Append('Z');
        }
        else
        {
            int minutes = (int)(Math.Abs(offset.Ticks) / TimeSpan.TicksPerMinute);
            builder.Append(offset < TimeSpan.Zero ? '-' : '+');
            AppendDigits(builder, minutes / 60, 2);
            builder.Append(':');
            AppendDigits(builder, minutes % 60, 2);
        }

        return builder.ToString();
    }

    private static void AppendDigits(StringBuilder builder, int value, int width)
    {
        Span<char> digits = stackalloc char[width];
        for (int index = width - 1; index >= 0; index--)
        {
            digits[index] = (char)('0' + (value % 10));
            value /= 10;
        }

        builder.Append(digits);
    }

    private static void WriteDublinCore(Body body, PdfInformation information, string? language)
    {
        body.Use("dc", DublinCore);
        if (!string.IsNullOrEmpty(information.Title))
        {
            body.Container("dc", "title", "Alt", information.Title, defaultLanguage: true);
        }

        if (!string.IsNullOrEmpty(information.Author))
        {
            body.Container("dc", "creator", "Seq", information.Author, defaultLanguage: false);
        }

        if (!string.IsNullOrEmpty(information.Subject))
        {
            body.Container("dc", "description", "Alt", information.Subject, defaultLanguage: true);
        }

        body.Simple("dc", "format", "application/pdf");
        if (!string.IsNullOrEmpty(language))
        {
            body.Container("dc", "language", "Bag", language, defaultLanguage: false);
        }
    }

    private static void WriteAdobePdf(Body body, PdfInformation information)
    {
        if (string.IsNullOrEmpty(information.Keywords) && string.IsNullOrEmpty(information.Producer))
        {
            return;
        }

        body.Use("pdf", AdobePdf);
        if (!string.IsNullOrEmpty(information.Keywords))
        {
            body.Simple("pdf", "Keywords", information.Keywords);
        }

        if (!string.IsNullOrEmpty(information.Producer))
        {
            body.Simple("pdf", "Producer", information.Producer);
        }
    }

    private static void WriteXmpBasic(Body body, PdfInformation information)
    {
        if (string.IsNullOrEmpty(information.Creator) && information.CreationDate is null && information.ModificationDate is null)
        {
            return;
        }

        body.Use("xmp", XmpBasic);
        if (!string.IsNullOrEmpty(information.Creator))
        {
            body.Simple("xmp", "CreatorTool", information.Creator);
        }

        if (information.CreationDate is { } created)
        {
            body.Simple("xmp", "CreateDate", FormatDate(created));
        }

        // SR-PDF-005: the modification date also stands for the metadata date; without one the clock would be needed, so both are left out.
        if (information.ModificationDate is { } modified)
        {
            string text = FormatDate(modified);
            body.Simple("xmp", "ModifyDate", text);
            body.Simple("xmp", "MetadataDate", text);
        }
    }

    private static void WriteMediaManagement(Body body, XmpMetadata metadata)
    {
        if (metadata.DocumentId is null && metadata.InstanceId is null)
        {
            return;
        }

        body.Use("xmpMM", XmpMediaManagement);
        if (metadata.DocumentId is { } document)
        {
            body.Simple("xmpMM", "DocumentID", Uuid(document));
        }

        if (metadata.InstanceId is { } instance)
        {
            body.Simple("xmpMM", "InstanceID", Uuid(instance));
        }
    }

    private static string Uuid(Guid value)
    {
        // The "D" format is lowercase hexadecimal with hyphens, the form of the URN (RFC 9562 section 4).
        return "uuid:" + value.ToString("D", CultureInfo.InvariantCulture);
    }

    private static void WriteIdentification(Body body, XmpIdentification? identification)
    {
        if (identification is null)
        {
            return;
        }

        if (identification.PdfAPart != 0)
        {
            body.Use("pdfaid", PdfAIdentification);
            body.Simple("pdfaid", "part", identification.PdfAPart.ToString(CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(identification.PdfAConformance))
            {
                body.Simple("pdfaid", "conformance", identification.PdfAConformance);
            }

            if (identification.PdfARevision != 0)
            {
                body.Simple("pdfaid", "rev", identification.PdfARevision.ToString(CultureInfo.InvariantCulture));
            }
        }

        if (identification.PdfUaPart != 0)
        {
            body.Use("pdfuaid", PdfUaIdentification);
            body.Simple("pdfuaid", "part", identification.PdfUaPart.ToString(CultureInfo.InvariantCulture));
            if (identification.PdfUaRevision != 0)
            {
                body.Simple("pdfuaid", "rev", identification.PdfUaRevision.ToString(CultureInfo.InvariantCulture));
            }
        }

        if (identification.Declarations.Count > 0)
        {
            body.Use("pdfd", PdfDeclarations);
            body.BeginProperty("pdfd", "declarations");
            body.BeginContainer("Bag");
            foreach (string uri in identification.Declarations)
            {
                body.Line(5, "<rdf:li rdf:parseType=\"Resource\">");
                body.Line(6, "<pdfd:conformsTo rdf:resource=\"" + EscapeAttribute(uri) + "\"/>");
                body.Line(5, "</rdf:li>");
            }

            body.EndContainer("Bag");
            body.EndProperty("pdfd", "declarations");
        }
    }

    private static void WriteExtraProperties(Body body, IReadOnlyList<XmpProperty> properties, ref bool removed)
    {
        foreach (XmpProperty property in properties)
        {
            body.Use(property.Prefix, property.NamespaceUri);
            body.Simple(property.Prefix, property.Name, Clean(property.Value, ref removed) ?? string.Empty);
        }
    }

    private static void WriteExtensionSchemas(Body body, IReadOnlyList<XmpExtensionSchema> schemas, ref bool removed)
    {
        if (schemas.Count == 0)
        {
            return;
        }

        body.Use("pdfaExtension", PdfAExtension);
        body.Use("pdfaSchema", PdfASchema);
        body.Use("pdfaProperty", PdfAProperty);
        body.BeginProperty("pdfaExtension", "schemas");
        body.BeginContainer("Bag");
        foreach (XmpExtensionSchema schema in schemas)
        {
            body.Line(5, "<rdf:li rdf:parseType=\"Resource\">");
            body.Line(6, "<pdfaSchema:schema>" + EscapeText(Clean(schema.Description, ref removed) ?? string.Empty) + "</pdfaSchema:schema>");
            body.Line(6, "<pdfaSchema:namespaceURI rdf:resource=\"" + EscapeAttribute(schema.NamespaceUri) + "\"/>");
            body.Line(6, "<pdfaSchema:prefix>" + EscapeText(schema.Prefix) + "</pdfaSchema:prefix>");
            if (schema.Properties.Count > 0)
            {
                body.Line(6, "<pdfaSchema:property>");
                body.Line(7, "<rdf:Seq>");
                foreach (XmpExtensionProperty property in schema.Properties)
                {
                    body.Line(8, "<rdf:li rdf:parseType=\"Resource\">");
                    body.Line(9, "<pdfaProperty:name>" + EscapeText(property.Name) + "</pdfaProperty:name>");
                    body.Line(9, "<pdfaProperty:valueType>" + EscapeText(property.ValueType) + "</pdfaProperty:valueType>");
                    body.Line(9, "<pdfaProperty:category>" + EscapeText(property.Category) + "</pdfaProperty:category>");
                    body.Line(9, "<pdfaProperty:description>" + EscapeText(Clean(property.Description, ref removed) ?? string.Empty) + "</pdfaProperty:description>");
                    body.Line(8, "</rdf:li>");
                }

                body.Line(7, "</rdf:Seq>");
                body.Line(6, "</pdfaSchema:property>");
            }

            body.Line(5, "</rdf:li>");
        }

        body.EndContainer("Bag");
        body.EndProperty("pdfaExtension", "schemas");
    }

    // Checks what the serializer cannot repair: names that would make the packet not well-formed or that clash with the fixed schemas.
    private static void ValidateStructure(XmpMetadata metadata)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);
        Dictionary<string, string> prefixes = new(StringComparer.Ordinal);
        foreach (XmpProperty property in metadata.ExtraProperties)
        {
            ValidateProperty(property);
            if (prefixes.TryGetValue(property.Prefix, out string? bound) && !string.Equals(bound, property.NamespaceUri, StringComparison.Ordinal))
            {
                throw new ArgumentException("The prefix '" + property.Prefix + "' is bound to two namespaces.", nameof(metadata));
            }

            prefixes[property.Prefix] = property.NamespaceUri;
            if (!seen.Add(property.NamespaceUri + "\n" + property.Name))
            {
                throw new ArgumentException("The property '" + property.Prefix + ":" + property.Name + "' is given twice.", nameof(metadata));
            }
        }

        foreach (XmpExtensionSchema schema in metadata.ExtensionSchemas)
        {
            ArgumentNullException.ThrowIfNull(schema);
            ArgumentNullException.ThrowIfNull(schema.Description);
            ArgumentNullException.ThrowIfNull(schema.Properties);
            RequireName(schema.Prefix, "extension schema prefix");
            RequireNamespace(schema.NamespaceUri);
            foreach (XmpExtensionProperty property in schema.Properties)
            {
                ArgumentNullException.ThrowIfNull(property);
                RequireName(property.Name, "extension property name");
                ArgumentNullException.ThrowIfNull(property.ValueType);
                ArgumentNullException.ThrowIfNull(property.Description);
                if (property.Category is not ("external" or "internal"))
                {
                    throw new ArgumentException("The category of an extension property is 'external' or 'internal'.", nameof(metadata));
                }
            }
        }

        XmpIdentification? identification = metadata.Identification;
        if (identification is null)
        {
            return;
        }

        if (identification.PdfAPart is < 0 or > 4 || identification.PdfUaPart is < 0 or > 2 || identification.PdfARevision < 0 || identification.PdfUaRevision < 0)
        {
            throw new ArgumentException("The PDF/A part is 0 to 4, the PDF/UA part 0 to 2, and a revision is not negative.", nameof(metadata));
        }

        if (identification.PdfAPart == 0 && (identification.PdfAConformance is not null || identification.PdfARevision != 0))
        {
            throw new ArgumentException("A PDF/A conformance level or revision needs a PDF/A part.", nameof(metadata));
        }

        if (identification.PdfAConformance is not (null or "A" or "B" or "U" or "F" or "E"))
        {
            throw new ArgumentException("The PDF/A conformance level is A, B, U, F or E.", nameof(metadata));
        }

        if (identification.PdfUaPart == 0 && identification.PdfUaRevision != 0)
        {
            throw new ArgumentException("A PDF/UA revision needs a PDF/UA part.", nameof(metadata));
        }

        ArgumentNullException.ThrowIfNull(identification.Declarations);
        foreach (string declaration in identification.Declarations)
        {
            ArgumentException.ThrowIfNullOrEmpty(declaration);
        }
    }

    /// <summary>Tells whether a prefix or a namespace belongs to a schema that the writer fills itself (the fixed schemas of the packet), so that no other property may use it.</summary>
    /// <param name="prefix">The prefix.</param>
    /// <param name="namespaceUri">The namespace URI.</param>
    /// <returns><see langword="true"/> when either one is reserved.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="prefix"/> or <paramref name="namespaceUri"/> is <see langword="null"/>.</exception>
    public static bool IsReserved(string prefix, string namespaceUri)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(namespaceUri);
        return Array.IndexOf(s_reservedPrefixes, prefix) >= 0 || Array.IndexOf(s_reservedNamespaces, namespaceUri) >= 0;
    }

    /// <summary>Checks one property of <see cref="XmpMetadata.ExtraProperties"/> the way <see cref="Build"/> does: valid names, a namespace, and neither a reserved prefix nor a reserved namespace.</summary>
    /// <param name="property">The property.</param>
    /// <exception cref="ArgumentNullException"><paramref name="property"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A name is not a valid XML name without a colon, the namespace is empty, or the prefix or namespace is reserved.</exception>
    public static void ValidateProperty(XmpProperty property)
    {
        ArgumentNullException.ThrowIfNull(property);
        RequireName(property.Prefix, "prefix");
        RequireName(property.Name, "name");
        RequireNamespace(property.NamespaceUri);
        if (Array.IndexOf(s_reservedPrefixes, property.Prefix) >= 0)
        {
            throw new ArgumentException("The prefix '" + property.Prefix + "' belongs to a schema that the writer fills itself.", nameof(property));
        }

        if (Array.IndexOf(s_reservedNamespaces, property.NamespaceUri) >= 0)
        {
            throw new ArgumentException("The namespace '" + property.NamespaceUri + "' belongs to a schema that the writer fills itself.", nameof(property));
        }
    }

    private static void RequireName(string? name, string what)
    {
        if (string.IsNullOrEmpty(name) || !IsNcName(name) || name.StartsWith("xml", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The " + what + " is not a valid XML name without a colon, or starts with 'xml'.");
        }
    }

    private static void RequireNamespace(string? uri)
    {
        if (string.IsNullOrEmpty(uri))
        {
            throw new ArgumentException("A namespace URI must not be empty.");
        }
    }

    // The ASCII subset of NCName: enough for prefixes and property names, and never ambiguous in a packet.
    private static bool IsNcName(string name)
    {
        for (int index = 0; index < name.Length; index++)
        {
            char c = name[index];
            bool letter = c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or '_';
            bool other = c is (>= '0' and <= '9') or '-' or '.';
            if (!(letter || (index > 0 && other)))
            {
                return false;
            }
        }

        return true;
    }

    private static long CountCharacters(PdfInformation? information, XmpMetadata metadata)
    {
        long total = Length(information?.Title) + Length(information?.Author) + Length(information?.Subject) + Length(information?.Keywords)
            + Length(information?.Creator) + Length(information?.Producer) + Length(metadata.Language);
        if (information is not null)
        {
            foreach (PdfInfoEntry entry in information.CustomEntries)
            {
                total += Length(entry.Value);
            }
        }

        foreach (XmpProperty property in metadata.ExtraProperties)
        {
            total += Length(property.NamespaceUri) + Length(property.Prefix) + Length(property.Name) + Length(property.Value);
        }

        foreach (XmpExtensionSchema schema in metadata.ExtensionSchemas)
        {
            total += Length(schema.Description) + Length(schema.NamespaceUri) + Length(schema.Prefix);
            foreach (XmpExtensionProperty property in schema.Properties)
            {
                total += Length(property.Name) + Length(property.ValueType) + Length(property.Description);
            }
        }

        if (metadata.Identification is { } identification)
        {
            foreach (string declaration in identification.Declarations)
            {
                total += Length(declaration);
            }
        }

        return total;
    }

    private static int Length(string? value)
    {
        return value?.Length ?? 0;
    }

    private static string? Clean(string? value, ref bool removed)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        string cleaned = RemoveInvalidXmlCharacters(value, ref removed);
        return cleaned.Length == 0 ? null : cleaned;
    }

    // The additional information keys: values lose the characters XML 1.0 forbids (FR-PDF-274), and a value that becomes empty is omitted.
    private static IReadOnlyList<PdfInfoEntry> CleanEntries(IReadOnlyList<PdfInfoEntry> entries, ref bool removed)
    {
        if (entries.Count == 0)
        {
            return entries;
        }

        bool changed = false;
        List<PdfInfoEntry> cleaned = new(entries.Count);
        foreach (PdfInfoEntry entry in entries)
        {
            string? value = Clean(entry.Value, ref removed);
            if (!ReferenceEquals(value, entry.Value))
            {
                changed = true;
            }

            if (value is not null)
            {
                cleaned.Add(ReferenceEquals(value, entry.Value) ? entry : entry with { Value = value });
            }
        }

        return changed ? cleaned : entries;
    }

    private static int FirstInvalid(string value, int start)
    {
        for (int index = start; index < value.Length; index++)
        {
            char c = value[index];
            if (char.IsHighSurrogate(c) && index + 1 < value.Length && char.IsLowSurrogate(value[index + 1]))
            {
                index++;
                continue;
            }

            if (!IsXmlCharacter(c))
            {
                return index;
            }
        }

        return -1;
    }

    // XML 1.0 production Char, for a UTF-16 unit that is not part of a valid surrogate pair.
    private static bool IsXmlCharacter(char c)
    {
        return c is '\t' or '\n' or '\r' or (>= ' ' and <= '퟿') or (>= '' and <= '�');
    }

    private static string EscapeText(string value)
    {
        return Escape(value, attribute: false);
    }

    private static string EscapeAttribute(string value)
    {
        return Escape(value, attribute: true);
    }

    private static string Escape(string value, bool attribute)
    {
        StringBuilder? builder = null;
        for (int index = 0; index < value.Length; index++)
        {
            char c = value[index];
            string? replacement = c switch
            {
                '&' => "&amp;",
                '<' => "&lt;",
                '>' => "&gt;",
                '\r' => "&#xD;",
                '"' when attribute => "&quot;",
                '\n' when attribute => "&#xA;",
                '\t' when attribute => "&#x9;",
                _ => null,
            };
            if (replacement is null)
            {
                builder?.Append(c);
                continue;
            }

            builder ??= new StringBuilder(value.Length + 16).Append(value, 0, index);
            builder.Append(replacement);
        }

        return builder is null ? value : builder.ToString();
    }

    private static void ThrowTooLarge(DiagnosticsReporter? reporter, long observed)
    {
        (reporter ?? new DiagnosticsReporter(DiagnosticsSinks.Null)).ThrowLimitExceeded(PacketLimit, MaxPacketBytes, observed);
    }

    private static void ReportRemoved(DiagnosticsReporter? reporter)
    {
        if (reporter is null)
        {
            return;
        }

        DiagnosticDescriptor descriptor = DiagnosticDescriptors.CharactersNotAllowedInXMLRemoved;
        if (reporter.IsEnabled(descriptor))
        {
            reporter.Report(descriptor, null, default, "PS2725");
        }

        reporter.ThrowIfAborted();
    }

    // Collects the property lines and the namespaces in order of first use, then wraps them in the packet.
    private sealed class Body
    {
        private readonly StringBuilder _lines = new();
        private readonly List<KeyValuePair<string, string>> _namespaces = [];

        public void Use(string prefix, string uri)
        {
            foreach (KeyValuePair<string, string> declared in _namespaces)
            {
                if (string.Equals(declared.Key, prefix, StringComparison.Ordinal))
                {
                    return;
                }
            }

            _namespaces.Add(new KeyValuePair<string, string>(prefix, uri));
        }

        public void Line(int depth, string text)
        {
            _lines.Append(' ', depth * 2).Append(text).Append('\n');
        }

        public void Simple(string prefix, string name, string value)
        {
            Line(3, "<" + prefix + ":" + name + ">" + EscapeText(value) + "</" + prefix + ":" + name + ">");
        }

        public void Container(string prefix, string name, string kind, string value, bool defaultLanguage)
        {
            BeginProperty(prefix, name);
            BeginContainer(kind);
            Line(5, (defaultLanguage ? "<rdf:li xml:lang=\"x-default\">" : "<rdf:li>") + EscapeText(value) + "</rdf:li>");
            EndContainer(kind);
            EndProperty(prefix, name);
        }

        public void BeginProperty(string prefix, string name)
        {
            Line(3, "<" + prefix + ":" + name + ">");
        }

        public void EndProperty(string prefix, string name)
        {
            Line(3, "</" + prefix + ":" + name + ">");
        }

        public void BeginContainer(string kind)
        {
            Line(4, "<rdf:" + kind + ">");
        }

        public void EndContainer(string kind)
        {
            Line(4, "</rdf:" + kind + ">");
        }

        public string Finish()
        {
            StringBuilder packet = new(_lines.Length + 512);

            // The begin attribute holds U+FEFF, which marks the packet as UTF-8 (ISO 16684-1 section 7.3.2).
            packet.Append("<?xpacket begin=\"﻿\" id=\"").Append(XpacketId).Append("\"?>\n");
            packet.Append("<x:xmpmeta xmlns:x=\"adobe:ns:meta/\">\n");
            packet.Append("  <rdf:RDF xmlns:rdf=\"").Append(RdfNamespace).Append("\">\n");
            packet.Append("    <rdf:Description rdf:about=\"\"");
            foreach (KeyValuePair<string, string> declared in _namespaces)
            {
                packet.Append("\n        xmlns:").Append(declared.Key).Append("=\"").Append(EscapeAttribute(declared.Value)).Append('"');
            }

            packet.Append(">\n");
            packet.Append(_lines);
            packet.Append("    </rdf:Description>\n");
            packet.Append("  </rdf:RDF>\n");
            packet.Append("</x:xmpmeta>\n");
            packet.Append("<?xpacket end=\"r\"?>");
            return packet.ToString();
        }
    }
}
