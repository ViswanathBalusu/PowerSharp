// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Mapping;

/// <summary>
/// Maps the core properties part <c>/docProps/core.xml</c> (<c>cp:coreProperties</c>, ECMA-376 Part 2 clause 11) to <see cref="CoreProperties"/> and
/// back (T07.17.01, SR-DOM-060, SR-DOM-061, FR-DOM-180).
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> The XML of the part is read by <see cref="CorePropertiesCodec"/> of the packaging layer, which accepts every W3CDTF precision with
/// and without an offset, and the mapper copies its result into the model: <c>dc:title</c>, <c>dc:subject</c>, <c>dc:creator</c>,
/// <c>cp:keywords</c>, <c>dc:description</c>, <c>cp:lastModifiedBy</c>, <c>cp:revision</c>, <c>cp:lastPrinted</c>, <c>dcterms:created</c>,
/// <c>dcterms:modified</c>, <c>cp:category</c>, <c>cp:contentStatus</c>, <c>cp:contentType</c>, <c>dc:identifier</c>, <c>dc:language</c> and
/// <c>cp:version</c>. An element that the part does not have leaves the property <see langword="null"/>; an empty element is the empty string.
/// A date keeps the offset that the text had; a date without a time zone designator is a floating time and is read as UTC (offset zero). A date
/// that is not W3CDTF is dropped by the codec, which reports it. Text is decoded with the <c>_xHHHH_</c> escapes of <c>ST_Xstring</c> (FR-CORE-285),
/// the same as the writer encodes, so that a character that XML 1.0 forbids survives a round trip.
/// </para>
/// <para>
/// <b>Writing.</b> The elements are written in the order of the schema. <c>dcterms:created</c> and <c>dcterms:modified</c> are written as
/// <c>xsi:type="dcterms:W3CDTF"</c> in UTC to whole seconds (<c>YYYY-MM-DDThh:mm:ssZ</c>); <c>cp:lastPrinted</c> is written in the same form without a type.
/// A property that is <see langword="null"/> is not written.
/// </para>
/// <para>
/// <b>Unknown content.</b> Elements that neither the codec nor the model know are kept as <see cref="PreservedPayload"/>s at part level of the
/// <see cref="CoreProperties"/> (as self-contained XML, so they need no declarations from outside) and written back after the known elements, in
/// document order.
/// </para>
/// <para>
/// <b>Language of the text elements.</b> <c>xml:lang</c> of a text element (FR-PKG-202) has no public property; <see cref="CoreProperties"/> keeps it
/// as loader state next to the text it described. The writer writes it back while the property still holds that text, so it survives a save
/// and a change of any other property (FR-PKG-205). When a property gets another text, the tag is not written: it declared the language of the
/// old text, nobody declared one for the new text, and a missing tag says that truthfully where a stale one would not. Setting the property back
/// to the loaded text, for example by rolling a transaction back, writes the tag again.
/// </para>
/// </remarks>
internal static class CorePropertiesMapper
{
    private const string ContentTypeName = "contentType";

    private static readonly XmlReaderSettings s_fragmentSettings = new()
    {
        ConformanceLevel = ConformanceLevel.Fragment,
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
    };

    /// <summary>Reads the part into <paramref name="target"/>.</summary>
    /// <param name="input">The bytes of the part. The method does not close the stream.</param>
    /// <param name="scope">The operation, which gives the limits and the diagnostics.</param>
    /// <param name="part">The name of the part, for diagnostics, or <see langword="null"/>.</param>
    /// <param name="target">The core properties that receive the values; elements the part does not have leave the properties as they are.</param>
    /// <exception cref="ArgumentNullException"><paramref name="input"/>, <paramref name="scope"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="XmlException">The part is not well-formed XML.</exception>
    public static void Read(Stream input, OperationScope scope, PartName? part, CoreProperties target)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(target);
        Map(CorePropertiesCodec.Read(input, scope, part), target);
    }

    /// <summary>Copies what the codec read into the model.</summary>
    /// <param name="data">The properties of the part.</param>
    /// <param name="target">The core properties that receive the values.</param>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    public static void Map(CorePropertiesData data, CoreProperties target)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(target);
        target.Title = Decode(data.Title) ?? target.Title;
        target.Subject = Decode(data.Subject) ?? target.Subject;
        target.Creator = Decode(data.Creator) ?? target.Creator;
        target.Keywords = Decode(data.Keywords) ?? target.Keywords;
        target.Description = Decode(data.Description) ?? target.Description;
        target.LastModifiedBy = Decode(data.LastModifiedBy) ?? target.LastModifiedBy;
        target.Revision = Decode(data.Revision) ?? target.Revision;
        target.LastPrinted = data.LastPrinted?.Value ?? target.LastPrinted;
        target.Created = data.Created?.Value ?? target.Created;
        target.Modified = data.Modified?.Value ?? target.Modified;
        target.Category = Decode(data.Category) ?? target.Category;
        target.ContentStatus = Decode(data.ContentStatus) ?? target.ContentStatus;
        target.Identifier = Decode(data.Identifier) ?? target.Identifier;
        target.Language = Decode(data.Language) ?? target.Language;
        target.Version = Decode(data.Version) ?? target.Version;
        MapLanguages(data, target);
        foreach (string fragment in data.PreservedElements)
        {
            MapUnknown(fragment, target);
        }
    }

    /// <summary>Builds the codec's view of the model: the known properties as text and UTC dates, and the preserved elements as fragments.</summary>
    /// <param name="source">The core properties.</param>
    /// <returns>The data that <see cref="CorePropertiesCodec.Write"/> writes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    public static CorePropertiesData ToData(CoreProperties source)
    {
        ArgumentNullException.ThrowIfNull(source);
        List<string> preserved = [];
        if (source.ContentType is { } contentType)
        {
            preserved.Add(ContentTypeFragment(contentType));
        }

        PreservedContent? content = source.PreservedOrNull;
        if (content is not null)
        {
            foreach (PreservedPayload payload in content.GetOfKind(PreservedAnchorKind.PartLevel))
            {
                if (payload is { Format: PreservedFormat.Ooxml, Kind: PreservedKind.Element, Text: { } text, Namespaces.Count: 0 })
                {
                    preserved.Add(text);
                }
            }
        }

        return new CorePropertiesData
        {
            Title = Encode(source.Title),
            Subject = Encode(source.Subject),
            Creator = Encode(source.Creator),
            Keywords = Encode(source.Keywords),
            Description = Encode(source.Description),
            LastModifiedBy = Encode(source.LastModifiedBy),
            Revision = Encode(source.Revision),
            LastPrinted = ToW3c(source.LastPrinted),
            Created = ToW3c(source.Created),
            Modified = ToW3c(source.Modified),
            Category = Encode(source.Category),
            ContentStatus = Encode(source.ContentStatus),
            Identifier = Encode(source.Identifier),
            Language = Encode(source.Language),
            Version = Encode(source.Version),
            ElementLanguages = Languages(source),
            PreservedElements = preserved.Count == 0 ? [] : preserved,
        };
    }

    /// <summary>Writes the core properties part.</summary>
    /// <param name="source">The core properties, already prepared by the save policy (modified time, revision).</param>
    /// <param name="output">The stream that receives the part. The method does not close it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    public static void Write(CoreProperties source, Stream output)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(output);
        CorePropertiesCodec.Write(ToData(source), output);
    }

    // The text elements of the part, by the local name that CorePropertiesData.ElementLanguages uses, with the value the model holds for each.
    private static (string Element, string? Text)[] TextElements(CoreProperties properties)
    {
        return
        [
            ("title", properties.Title),
            ("subject", properties.Subject),
            ("creator", properties.Creator),
            ("keywords", properties.Keywords),
            ("description", properties.Description),
            ("lastModifiedBy", properties.LastModifiedBy),
            ("revision", properties.Revision),
            ("category", properties.Category),
            ("contentStatus", properties.ContentStatus),
            ("identifier", properties.Identifier),
            ("language", properties.Language),
            ("version", properties.Version),
        ];
    }

    // The tag of an element that the part has is the one it carries now; an element the part does not have leaves the model's entry alone.
    private static void MapLanguages(CorePropertiesData data, CoreProperties target)
    {
        (string Element, string? Text)[] loaded = TextElements(target);
        string?[] present =
        [
            data.Title,
            data.Subject,
            data.Creator,
            data.Keywords,
            data.Description,
            data.LastModifiedBy,
            data.Revision,
            data.Category,
            data.ContentStatus,
            data.Identifier,
            data.Language,
            data.Version,
        ];
        for (int i = 0; i < present.Length; i++)
        {
            if (present[i] is null)
            {
                continue;
            }

            string element = loaded[i].Element;
            string? language = data.ElementLanguages.TryGetValue(element, out string? tag) ? tag : null;
            target.SetElementLanguage(element, language, loaded[i].Text);
        }
    }

    private static IReadOnlyDictionary<string, string> Languages(CoreProperties source)
    {
        Dictionary<string, string>? languages = null;
        foreach ((string element, string? text) in TextElements(source))
        {
            if (source.GetElementLanguage(element, text) is { } language)
            {
                languages ??= new Dictionary<string, string>(StringComparer.Ordinal);
                languages[element] = language;
            }
        }

        return languages ?? (IReadOnlyDictionary<string, string>)FrozenDictionary<string, string>.Empty;
    }

    private static string? Decode(string? text)
    {
        return text is null ? null : OoxmlValues.DecodeXstring(text).Value;
    }

    private static string? Encode(string? text)
    {
        return text is null ? null : OoxmlValues.EncodeXstring(text);
    }

    private static W3cDateTime? ToW3c(DateTimeOffset? date)
    {
        return date is { } value ? W3cDateTime.FromUtc(value) : null;
    }

    private static string ContentTypeFragment(string contentType)
    {
        return "<cp:" + ContentTypeName + " xmlns:cp=\"" + CorePropertiesCodec.Namespace + "\">" + EscapeText(OoxmlValues.EncodeXstring(contentType)) + "</cp:" + ContentTypeName + ">";
    }

    private static string EscapeText(string text)
    {
        return text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);
    }

    // Whether the element at the reader has an attribute other than a namespace declaration (the fragments declare their prefixes).
    private static bool HasAttributes(XmlReader reader)
    {
        if (!reader.MoveToFirstAttribute())
        {
            return false;
        }

        do
        {
            if (!string.Equals(reader.NamespaceURI, "http://www.w3.org/2000/xmlns/", StringComparison.Ordinal))
            {
                _ = reader.MoveToElement();
                return true;
            }
        }
        while (reader.MoveToNextAttribute());

        _ = reader.MoveToElement();
        return false;
    }

    // One element that the codec kept: cp:contentType belongs to the model; anything else is preserved as it is.
    private static void MapUnknown(string fragment, CoreProperties target)
    {
        string? namespaceUri;
        string localName;
        string? prefix;
        string? contentText = null;
        try
        {
            using var text = new StringReader(fragment);
            using var reader = XmlReader.Create(text, s_fragmentSettings);
            if (reader.MoveToContent() != XmlNodeType.Element)
            {
                return;
            }

            namespaceUri = reader.NamespaceURI;
            localName = reader.LocalName;
            prefix = reader.Prefix;
            if (string.Equals(namespaceUri, CorePropertiesCodec.Namespace, StringComparison.Ordinal)
                && string.Equals(localName, ContentTypeName, StringComparison.Ordinal)
                && target.ContentType is null
                && !HasAttributes(reader))
            {
                contentText = reader.ReadElementContentAsString();
            }
        }
        catch (XmlException)
        {
            return;
        }

        if (contentText is not null)
        {
            target.ContentType = Decode(contentText);
            return;
        }

        target.Preserved.Add(PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.PartLevel,
            namespaceUri,
            localName,
            fragment,
            prefix));
    }
}
