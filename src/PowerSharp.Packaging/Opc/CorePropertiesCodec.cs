// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// Finds, reads and writes the core properties part, <c>/docProps/core.xml</c> in a presentation (ECMA-376-2:2021 clause 11, FR-PKG-200 to
/// FR-PKG-205, SR-PKG-006, SR-PKG-007).
/// </summary>
/// <remarks>
/// <para>
/// <b>Finding.</b> <see cref="FindPart"/> looks for the package relationship of type <see cref="RelationshipType"/> and, when there is none, for
/// the one of the legacy type <see cref="LegacyRelationshipType"/>, which some early producers wrote and which writers never write (spec 06
/// section 6.6). Only internal relationships count; the first of the type wins.
/// </para>
/// <para>
/// <b>Reading.</b> The part is read with the safe XML reader. The root must be <c>cp:coreProperties</c>; any other root gives empty data. The
/// fifteen elements are read in any order (the schema is <c>xsd:all</c>), by namespace and local name, so the prefixes of the file do not
/// matter. The text of an element is the text and CDATA content of the element; a child element inside it is ignored. The first occurrence of an
/// element wins and a repeat is ignored. <c>xml:lang</c> of the text elements is kept in <see cref="CorePropertiesData.ElementLanguages"/>.
/// <c>dcterms:created</c>, <c>dcterms:modified</c> and <c>cp:lastPrinted</c> are read with
/// <see cref="OoxmlValues.ParseW3cDateTime(ReadOnlySpan{char})"/>, whatever their <c>xsi:type</c>; a value that is not a date-time is dropped with
/// PS0416 and one with more than seven fraction digits is rounded with PS0413. An element that is not one of the fifteen is kept as a
/// self-contained XML fragment in <see cref="CorePropertiesData.PreservedElements"/>.
/// </para>
/// <para>
/// <b>Forbidden markup.</b> ECMA-376-2 forbids markup-compatibility attributes and elements (the namespace
/// <c>http://schemas.openxmlformats.org/markup-compatibility/2006</c>) and a document type declaration in the part. Each is reported with PS0640
/// and ignored: the attribute is dropped, the element is dropped with its content, the declaration is skipped unprocessed (so nothing it names is
/// fetched), and none of them is ever written (FR-PKG-204).
/// </para>
/// <para>
/// <b>Writing.</b> The output is the deterministic XML of <see cref="SafeXml"/>: the standalone declaration, the root with the five prefixes cp, dc,
/// dcterms, dcmitype and xsi declared in that order (SR-PKG-006), then the present elements in the order title, subject, creator, keywords,
/// description, lastModifiedBy, revision, lastPrinted, created, modified, category, contentStatus, identifier, language, version (SR-PKG-007),
/// then the preserved elements. <c>created</c> and <c>modified</c> carry <c>xsi:type="dcterms:W3CDTF"</c> and are written with
/// <see cref="W3cDateTime"/>, which writes a date as it was read. The codec never reads the clock: a caller that wants a new
/// <c>modified</c> sets it (FR-PKG-205).
/// </para>
/// </remarks>
public static class CorePropertiesCodec
{
    /// <summary>The namespace of <c>cp:coreProperties</c> and its <c>cp:</c> elements (SR-PKG-006).</summary>
    public const string Namespace = "http://schemas.openxmlformats.org/package/2006/metadata/core-properties";

    /// <summary>The type of the package relationship that names the core properties part (SR-PKG-009).</summary>
    public const string RelationshipType = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties";

    /// <summary>The type that some early producers wrote for that relationship; readers accept it and writers never write it (spec 06 section 6.6).</summary>
    public const string LegacyRelationshipType = "http://schemas.openxmlformats.org/officedocument/2006/relationships/metadata/core-properties";

    /// <summary>The content type of the core properties part (SR-PKG-008).</summary>
    public const string PartContentType = "application/vnd.openxmlformats-package.core-properties+xml";

    private const string DublinCoreNamespace = "http://purl.org/dc/elements/1.1/";
    private const string DublinCoreTermsNamespace = "http://purl.org/dc/terms/";
    private const string DublinCoreTypeNamespace = "http://purl.org/dc/dcmitype/";
    private const string XsiNamespace = "http://www.w3.org/2001/XMLSchema-instance";
    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";
    private const string MceNamespace = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string W3cdtfType = "dcterms:W3CDTF";
    private const string RootName = "coreProperties";

    // The schema order of SR-PKG-007; the index of a field is its place in this table.
    private const int Title = 0;
    private const int Subject = 1;
    private const int Creator = 2;
    private const int Keywords = 3;
    private const int Description = 4;
    private const int LastModifiedBy = 5;
    private const int Revision = 6;
    private const int LastPrinted = 7;
    private const int Created = 8;
    private const int Modified = 9;
    private const int Category = 10;
    private const int ContentStatus = 11;
    private const int Identifier = 12;
    private const int Language = 13;
    private const int Version = 14;
    private const int FieldCount = 15;

    private static readonly SafeXmlReaderOptions s_readerOptions = new(XmlDtdPolicy.Ignore);

    // The registry's PS0413 and PS0416 belong to the primitives assembly, whose descriptors are internal; the same codes are raised here for the
    // date values that this codec reads.
    private static readonly DiagnosticDescriptor s_invalidDateTime = new(
        DiagnosticCode.Parse("PS0416", CultureInfo.InvariantCulture),
        "InvalidDateTime",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.SourceCorruption,
        CompositeFormatTemplate.Parse("Not a W3CDTF date-time."),
        "ps0416");

    private static readonly DiagnosticDescriptor s_precisionReduced = new(
        DiagnosticCode.Parse("PS0413", CultureInfo.InvariantCulture),
        "PrecisionReduced",
        DiagnosticSeverity.Info,
        DiagnosticCategory.MinorFormattingLoss,
        CompositeFormatTemplate.Parse("A value was rounded to model precision."),
        "ps0413");

    /// <summary>Finds the core properties part among the package relationships (FR-PKG-200).</summary>
    /// <param name="packageRelationships">The relationships of the package, from <c>/_rels/.rels</c>.</param>
    /// <returns>
    /// The target of the first internal relationship of type <see cref="RelationshipType"/>, else the target of the first of type
    /// <see cref="LegacyRelationshipType"/>; <see langword="null"/> when there is neither, or the target is not a valid part name.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="packageRelationships"/> is <see langword="null"/>.</exception>
    public static PartName? FindPart(RelationshipCollection packageRelationships)
    {
        ArgumentNullException.ThrowIfNull(packageRelationships);
        PartName? legacy = null;
        foreach (Relationship relationship in packageRelationships)
        {
            if (relationship.TargetMode != TargetMode.Internal || relationship.ResolvedTarget is not { } target)
            {
                continue;
            }

            if (string.Equals(relationship.Type, RelationshipType, StringComparison.Ordinal))
            {
                return target;
            }

            if (legacy is null && string.Equals(relationship.Type, LegacyRelationshipType, StringComparison.Ordinal))
            {
                legacy = target;
            }
        }

        return legacy;
    }

    /// <summary>Reads the core properties part (FR-PKG-201 to FR-PKG-204).</summary>
    /// <param name="input">The bytes of the part. The method does not close it.</param>
    /// <param name="scope">The operation, which gives the limits, the diagnostics and the cancellation.</param>
    /// <param name="part">The name of the part, for diagnostics and limit failures, or <see langword="null"/>.</param>
    /// <returns>The properties; every property is <see langword="null"/> when the root is not <c>cp:coreProperties</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="input"/> cannot be read.</exception>
    /// <exception cref="ResourceLimitExceededException">The part exceeds an XML limit.</exception>
    /// <exception cref="XmlException">The part is not well-formed XML.</exception>
    /// <exception cref="CorruptDocumentException">
    /// An element that is kept as a preserved element has a name or prefix that XML reserves, such as <c>&lt;xmlns:x/&gt;</c>, and cannot be copied (PS0610,
    /// spec gap: chapter 06 section 8.2 has no code of its own); or the part has a character that XML 1.0 forbids and it is not recovered (PS0692).
    /// </exception>
    public static CorePropertiesData Read(Stream input, OperationScope scope, PartName? part = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(scope);
        if (!input.CanRead)
        {
            throw new ArgumentException("The stream cannot be read.", nameof(input));
        }

        string? partText = part is { } name ? MessageText.Sanitize(name.Value) : null;
        if (input.CanSeek)
        {
            return ReadDocument(input, scope, partText);
        }

        // A document type declaration is found by looking at the part once more, so the part has to be readable twice.
        using var copy = new MemoryStream();
        using (var limited = new LimitedReadStream(input, scope.Budget, LimitIds.MaxXmlPartBytes, LocationOf(partText), leaveOpen: true))
        {
            limited.CopyTo(copy);
        }

        copy.Position = 0;
        return ReadDocument(copy, scope, partText);
    }

    private static DiagnosticLocation? LocationOf(string? partText)
    {
        return partText is null ? null : new DiagnosticLocation(PartName: partText);
    }

    // The safe reader ignores a document type declaration without a trace, so one is found by a reader that prohibits it: it fails on the
    // declaration, and on nothing else that matters before the root element (characters are not checked, the real read does that). Only the prolog
    // is read.
    private static bool HasDocumentType(Stream source, OperationScope scope, string? partText)
    {
        long start = source.Position;
        try
        {
            using var limited = new LimitedReadStream(source, scope.Budget, LimitIds.MaxXmlPartBytes, LocationOf(partText), leaveOpen: true);
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CheckCharacters = false, CloseInput = false };
            using var probe = XmlReader.Create(limited, settings);
            while (probe.Read() && probe.NodeType != XmlNodeType.Element)
            {
            }

            return false;
        }
        catch (XmlException)
        {
            return true;
        }
        finally
        {
            source.Position = start;
        }
    }

    private static CorePropertiesData ReadDocument(Stream source, OperationScope scope, string? partText)
    {
        bool hasDocumentType = HasDocumentType(source, scope, partText);
        var context = new ReadContext(scope.Diagnostics, partText);
        using XmlReader reader = SafeXml.CreateReader(source, s_readerOptions, scope, partText);
        bool more = reader.Read();
        while (more && reader.NodeType != XmlNodeType.Element)
        {
            more = reader.Read();
        }

        if (!more
            || !string.Equals(reader.NamespaceURI, Namespace, StringComparison.Ordinal)
            || !string.Equals(reader.LocalName, RootName, StringComparison.Ordinal))
        {
            return new CorePropertiesData();
        }

        if (hasDocumentType)
        {
            context.ReportForbidden(reader, "dtd", null);
        }
        const string RootPath = "/cp:coreProperties";
        context.ReportForbiddenAttributes(reader, RootPath);
        var fields = new Fields();
        List<string> preserved = [];
        more = !reader.IsEmptyElement && reader.Read();
        while (more)
        {
            if (reader.NodeType == XmlNodeType.EndElement)
            {
                more = false;
            }
            else
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    ReadChild(reader, context, fields, preserved);
                }
                else
                {
                    reader.Read();
                }

                more = !reader.EOF;
            }
        }

        // The rest of the document (comments, white space) must be well-formed too.
        while (reader.Read())
        {
        }

        return fields.ToData(preserved);
    }

    /// <summary>Writes the core properties part (FR-PKG-201 to FR-PKG-205, SR-PKG-006, SR-PKG-007).</summary>
    /// <param name="data">The properties.</param>
    /// <param name="output">The stream that receives the part. The method does not close it. Nothing is written to it when the method throws.</param>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> or <paramref name="output"/> is <see langword="null"/>, or an item of <see cref="CorePropertiesData.PreservedElements"/> is.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="output"/> cannot be written; a value has a character that XML forbids; or an item of
    /// <see cref="CorePropertiesData.PreservedElements"/> is not well-formed XML made of elements.
    /// </exception>
    public static void Write(CorePropertiesData data, Stream output)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(output);
        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream cannot be written.", nameof(output));
        }

        // The part is small; building it first keeps a failure in a preserved element from leaving half a part in the stream.
        using var buffer = new MemoryStream();
        WriteDocument(data, buffer);
        output.Write(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
    }

    private static void WriteDocument(CorePropertiesData data, MemoryStream buffer)
    {
        IReadOnlyDictionary<string, string> languages = data.ElementLanguages;
        using XmlWriter writer = SafeXml.CreateWriter(buffer, SafeXmlWriterOptions.Default);
        writer.WriteStartElement("cp", RootName, Namespace);
        var declarations = new NamespaceDeclarations(["cp", "dc", "dcterms", "dcmitype", "xsi"]);
        declarations.Add("cp", Namespace);
        declarations.Add("dc", DublinCoreNamespace);
        declarations.Add("dcterms", DublinCoreTermsNamespace);
        declarations.Add("dcmitype", DublinCoreTypeNamespace);
        declarations.Add("xsi", XsiNamespace);
        declarations.WriteTo(writer);

        WriteText(writer, "dc", DublinCoreNamespace, "title", data.Title, languages);
        WriteText(writer, "dc", DublinCoreNamespace, "subject", data.Subject, languages);
        WriteText(writer, "dc", DublinCoreNamespace, "creator", data.Creator, languages);
        WriteText(writer, "cp", Namespace, "keywords", data.Keywords, languages);
        WriteText(writer, "dc", DublinCoreNamespace, "description", data.Description, languages);
        WriteText(writer, "cp", Namespace, "lastModifiedBy", data.LastModifiedBy, languages);
        WriteText(writer, "cp", Namespace, "revision", data.Revision, languages);
        WriteDate(writer, "cp", Namespace, "lastPrinted", data.LastPrinted, typed: false);
        WriteDate(writer, "dcterms", DublinCoreTermsNamespace, "created", data.Created, typed: true);
        WriteDate(writer, "dcterms", DublinCoreTermsNamespace, "modified", data.Modified, typed: true);
        WriteText(writer, "cp", Namespace, "category", data.Category, languages);
        WriteText(writer, "cp", Namespace, "contentStatus", data.ContentStatus, languages);
        WriteText(writer, "dc", DublinCoreNamespace, "identifier", data.Identifier, languages);
        WriteText(writer, "dc", DublinCoreNamespace, "language", data.Language, languages);
        WriteText(writer, "cp", Namespace, "version", data.Version, languages);
        foreach (string fragment in data.PreservedElements)
        {
            WritePreserved(writer, fragment);
        }

        writer.WriteEndElement();
    }

    private static void WriteText(XmlWriter writer, string prefix, string ns, string name, string? value, IReadOnlyDictionary<string, string> languages)
    {
        if (value is null)
        {
            return;
        }

        writer.WriteStartElement(prefix, name, ns);
        if (languages.TryGetValue(name, out string? language) && language is not null)
        {
            writer.WriteAttributeString("xml", "lang", XmlNamespace, language);
        }

        writer.WriteString(value);
        writer.WriteFullEndElement();
    }

    private static void WriteDate(XmlWriter writer, string prefix, string ns, string name, W3cDateTime? value, bool typed)
    {
        if (value is not { } date)
        {
            return;
        }

        writer.WriteStartElement(prefix, name, ns);
        if (typed)
        {
            writer.WriteAttributeString("xsi", "type", XsiNamespace, W3cdtfType);
        }

        writer.WriteString(date.ToString());
        writer.WriteFullEndElement();
    }

    // A preserved element goes through a reader and the writer, not straight into the output, so that its namespace declarations agree with the
    // root's, markup that the part must not have is dropped, and a fragment that is not XML is caught.
    private static void WritePreserved(XmlWriter writer, string fragment)
    {
        ArgumentNullException.ThrowIfNull(fragment);
        var settings = new XmlReaderSettings
        {
            ConformanceLevel = ConformanceLevel.Fragment,
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            CheckCharacters = true,
            CloseInput = true,
        };
        try
        {
            using var reader = XmlReader.Create(new StringReader(fragment), settings);
            bool more = reader.Read();
            while (more)
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element when string.Equals(reader.NamespaceURI, MceNamespace, StringComparison.Ordinal):
                        reader.Skip();
                        more = !reader.EOF;
                        break;
                    case XmlNodeType.Element:
                        CopyElement(reader, writer, null);
                        more = reader.Read();
                        break;
                    case XmlNodeType.Whitespace:
                    case XmlNodeType.Comment:
                    case XmlNodeType.ProcessingInstruction:
                    case XmlNodeType.XmlDeclaration:
                        more = reader.Read();
                        break;
                    default:
                        throw new ArgumentException("An item of PreservedElements must be XML elements only.");
                }
            }
        }
        catch (XmlException exception)
        {
            throw new ArgumentException("An item of PreservedElements is not well-formed XML: " + exception.Message, exception);
        }
    }

    // Copies the element the reader is on, with its content, into the writer, leaving the reader on the end tag of the element (or on the element
    // when it is empty). Markup-compatibility attributes are not copied. It is iterative, so that nesting cannot exhaust the stack.
    private static void CopyElement(XmlReader reader, XmlWriter writer, Action<XmlReader>? onForbiddenAttribute)
    {
        int startDepth = reader.Depth;
        bool empty = reader.IsEmptyElement;
        CopyStartTag(reader, writer, onForbiddenAttribute);
        if (empty)
        {
            writer.WriteEndElement();
            return;
        }

        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    bool childIsEmpty = reader.IsEmptyElement;
                    CopyStartTag(reader, writer, onForbiddenAttribute);
                    if (childIsEmpty)
                    {
                        writer.WriteEndElement();
                    }

                    break;
                case XmlNodeType.EndElement:
                    writer.WriteEndElement();
                    if (reader.Depth == startDepth)
                    {
                        return;
                    }

                    break;
                case XmlNodeType.Text:
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    writer.WriteString(reader.Value);
                    break;
                case XmlNodeType.CDATA:
                    writer.WriteCData(reader.Value);
                    break;
                case XmlNodeType.Comment:
                    writer.WriteComment(reader.Value);
                    break;
                case XmlNodeType.ProcessingInstruction:
                    writer.WriteProcessingInstruction(reader.Name, reader.Value);
                    break;
                default:
                    break;
            }
        }
    }

    private static void CopyStartTag(XmlReader reader, XmlWriter writer, Action<XmlReader>? onForbiddenAttribute)
    {
        writer.WriteStartElement(reader.Prefix, reader.LocalName, reader.NamespaceURI);
        if (!reader.MoveToFirstAttribute())
        {
            return;
        }

        do
        {
            string ns = reader.NamespaceURI;
            if (string.Equals(ns, MceNamespace, StringComparison.Ordinal))
            {
                onForbiddenAttribute?.Invoke(reader);
                continue;
            }

            writer.WriteStartAttribute(reader.Prefix, reader.LocalName, ns);
            writer.WriteString(reader.Value);
            writer.WriteEndAttribute();
        }
        while (reader.MoveToNextAttribute());
        reader.MoveToElement();
    }

    private static void ReadChild(XmlReader reader, ReadContext context, Fields fields, List<string> preserved)
    {
        string ns = reader.NamespaceURI;
        string path = "/cp:coreProperties/" + MessageText.Sanitize(reader.Name);
        if (string.Equals(ns, MceNamespace, StringComparison.Ordinal))
        {
            context.ReportForbidden(reader, "mc-element", path);
            reader.Skip();
            return;
        }

        int index = FieldIndex(ns, reader.LocalName);
        if (index < 0)
        {
            preserved.Add(context.CopyToString(reader, path));
            reader.Skip();
            return;
        }

        context.ReportForbiddenAttributes(reader, path);
        if (fields.IsSet(index))
        {
            // The schema allows each element once; a repeat adds nothing.
            reader.Skip();
            return;
        }

        string? language = reader.GetAttribute("lang", XmlNamespace);
        string text = ReadText(reader);
        if (index is LastPrinted or Created or Modified)
        {
            fields.SetDate(index, ParseDate(text, reader, context, path));
        }
        else
        {
            fields.SetText(index, text, language);
        }

        reader.Skip();
    }

    private static W3cDateTime? ParseDate(string text, XmlReader reader, ReadContext context, string path)
    {
        ValueParseResult<W3cDateTime> result = OoxmlValues.ParseW3cDateTime(text);
        switch (result.Status)
        {
            case ValueParseStatus.Invalid:
                context.Report(s_invalidDateTime, reader, path);
                return null;
            case ValueParseStatus.Empty:
                return null;
            case ValueParseStatus.Rounded:
                context.Report(s_precisionReduced, reader, path);
                return result.Value;
            default:
                return result.Value;
        }
    }

    // The text and CDATA content of the element the reader is on; child elements are skipped. The reader is left on the end tag, or on the
    // element when it is empty.
    private static string ReadText(XmlReader reader)
    {
        if (reader.IsEmptyElement)
        {
            return string.Empty;
        }

        int depth = reader.Depth;
        var text = new StringBuilder();
        reader.Read();
        while (reader.Depth > depth && !reader.EOF)
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    text.Append(reader.Value);
                    reader.Read();
                    break;
                case XmlNodeType.Element:
                    reader.Skip();
                    break;
                default:
                    reader.Read();
                    break;
            }
        }

        return text.ToString();
    }

    private static int FieldIndex(string ns, string local)
    {
        if (string.Equals(ns, DublinCoreNamespace, StringComparison.Ordinal))
        {
            return local switch
            {
                "title" => Title,
                "subject" => Subject,
                "creator" => Creator,
                "description" => Description,
                "identifier" => Identifier,
                "language" => Language,
                _ => -1,
            };
        }

        if (string.Equals(ns, Namespace, StringComparison.Ordinal))
        {
            return local switch
            {
                "keywords" => Keywords,
                "lastModifiedBy" => LastModifiedBy,
                "revision" => Revision,
                "lastPrinted" => LastPrinted,
                "category" => Category,
                "contentStatus" => ContentStatus,
                "version" => Version,
                _ => -1,
            };
        }

        if (string.Equals(ns, DublinCoreTermsNamespace, StringComparison.Ordinal))
        {
            return local switch
            {
                "created" => Created,
                "modified" => Modified,
                _ => -1,
            };
        }

        return -1;
    }

    /// <summary>What the reading of the elements collected.</summary>
    private sealed class Fields
    {
        private readonly string?[] _text = new string?[FieldCount];
        private readonly W3cDateTime?[] _dates = new W3cDateTime?[FieldCount];
        private readonly bool[] _seen = new bool[FieldCount];
        private Dictionary<string, string>? _languages;

        public bool IsSet(int index)
        {
            return _seen[index];
        }

        public void SetText(int index, string text, string? language)
        {
            _seen[index] = true;
            _text[index] = text;
            if (language is not null)
            {
                _languages ??= new Dictionary<string, string>(StringComparer.Ordinal);
                _languages[LocalName(index)] = language;
            }
        }

        public void SetDate(int index, W3cDateTime? value)
        {
            _seen[index] = true;
            _dates[index] = value;
        }

        public CorePropertiesData ToData(List<string> preserved)
        {
            return new CorePropertiesData
            {
                Title = _text[Title],
                Subject = _text[Subject],
                Creator = _text[Creator],
                Keywords = _text[Keywords],
                Description = _text[Description],
                LastModifiedBy = _text[LastModifiedBy],
                Revision = _text[Revision],
                LastPrinted = _dates[LastPrinted],
                Created = _dates[Created],
                Modified = _dates[Modified],
                Category = _text[Category],
                ContentStatus = _text[ContentStatus],
                Identifier = _text[Identifier],
                Language = _text[Language],
                Version = _text[Version],
                ElementLanguages = _languages is null ? FrozenDictionary<string, string>.Empty : _languages.ToFrozenDictionary(StringComparer.Ordinal),
                PreservedElements = preserved.Count == 0 ? [] : preserved.ToArray(),
            };
        }

        private static string LocalName(int index)
        {
            return index switch
            {
                Title => "title",
                Subject => "subject",
                Creator => "creator",
                Keywords => "keywords",
                Description => "description",
                LastModifiedBy => "lastModifiedBy",
                Revision => "revision",
                Category => "category",
                ContentStatus => "contentStatus",
                Identifier => "identifier",
                Language => "language",
                _ => "version",
            };
        }
    }

    /// <summary>The diagnostics of one read.</summary>
    private sealed class ReadContext
    {
        private readonly DiagnosticsReporter _diagnostics;
        private readonly string? _partText;

        public ReadContext(DiagnosticsReporter diagnostics, string? partText)
        {
            _diagnostics = diagnostics;
            _partText = partText;
        }

        // Reports PS0640 for a markup-compatibility attribute on the element the reader is on, for each one.
        public void ReportForbiddenAttributes(XmlReader reader, string path)
        {
            if (reader.AttributeCount == 0 || !reader.MoveToFirstAttribute())
            {
                return;
            }

            do
            {
                if (string.Equals(reader.NamespaceURI, MceNamespace, StringComparison.Ordinal))
                {
                    ReportForbidden(reader, "mc-attribute:" + reader.LocalName, path);
                }
            }
            while (reader.MoveToNextAttribute());
            reader.MoveToElement();
        }

        public void ReportForbidden(XmlReader reader, string what, string? path)
        {
            DiagnosticLocation location = LocationOf(reader, path);
            string key = string.Create(CultureInfo.InvariantCulture, $"{what}:{location.Line}:{location.Column}");
            _diagnostics.Report(DiagnosticDescriptors.ForbiddenMarkupInCoreProperties, location, deduplicationKey: key);
        }

        public void Report(DiagnosticDescriptor descriptor, XmlReader reader, string path)
        {
            DiagnosticLocation location = LocationOf(reader, path);
            string key = string.Create(CultureInfo.InvariantCulture, $"{path}:{location.Line}:{location.Column}");
            _diagnostics.Report(descriptor, location, deduplicationKey: key);
        }

        // The element the reader is on, as a self-contained fragment: the writer declares the namespaces it needs.
        public string CopyToString(XmlReader reader, string path)
        {
            XmlWriterSettings settings = SafeXml.CreateWriterSettings();
            settings.ConformanceLevel = ConformanceLevel.Fragment;
            var builder = new StringBuilder();
            try
            {
                using var stringWriter = new StringWriter(builder, CultureInfo.InvariantCulture);
                using var writer = XmlWriter.Create(stringWriter, settings);
                CopyElement(reader, writer, attribute => ReportForbidden(attribute, "mc-attribute:" + attribute.LocalName, path));
            }
            catch (Exception exception) when (UnwritableXml.IsRefusal(exception))
            {
                // The reader accepts names that XML reserves (an element named xmlns:x), and the writer refuses them: damaged input is a corrupt
                // document, never a raw framework exception.
                UnwritableXml.Throw(_diagnostics, LocationOf(reader, path), exception, "preserved element of the core properties part");
            }

            return builder.ToString();
        }

        private DiagnosticLocation LocationOf(XmlReader reader, string? path)
        {
            return reader is IXmlLineInfo { } info && info.HasLineInfo()
                ? new DiagnosticLocation(PartName: _partText, Line: info.LineNumber, Column: info.LinePosition, XmlPath: path)
                : new DiagnosticLocation(PartName: _partText, XmlPath: path);
        }
    }
}
