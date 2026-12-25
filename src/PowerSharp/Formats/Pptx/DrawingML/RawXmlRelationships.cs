// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;

namespace PowerSharp.Formats.Pptx.DrawingML;

/// <summary>An attribute of raw XML that names a relationship (<c>r:embed</c>, <c>r:link</c>, <c>r:id</c> and every other attribute of the relationships namespace).</summary>
/// <param name="Element">The local name of the element.</param>
/// <param name="ElementNamespace">The namespace of the element.</param>
/// <param name="Attribute">The local name of the attribute.</param>
/// <param name="Id">The relationship identifier as written.</param>
internal readonly record struct RawRelationshipAttribute(string Element, string ElementNamespace, string Attribute, string Id);

/// <summary>What a relationship identifier inside preserved XML led to in the part that was read: an image, a linked image, or something else.</summary>
/// <param name="Id">The identifier as written.</param>
/// <param name="Image">The image of an internal relationship, or <see langword="null"/>.</param>
/// <param name="Link">The target of an external image relationship, or <see langword="null"/>.</param>
/// <param name="IsImageLayer">Whether the relationship has the HD Photo type, which the original image of an image layer has.</param>
internal readonly record struct RawRelationship(string Id, ImageReference? Image, Uri? Link, bool IsImageLayer)
{
    /// <summary>Gets the relationship when the part that was read has one that is neither an image nor a linked image (a hyperlink, a missing image part), or <see langword="null"/>.</summary>
    public Relationship? Other { get; init; }
}

/// <summary>
/// The relationship identifiers inside the raw XML that the blip reader and the effect readers keep (spec 14 SR-IMG-017, spec 10 SR-FMT-038): finds them, remembers what each led to in the part that
/// was read, and replaces them by the identifiers of the part that is written.
/// </summary>
/// <remarks>
/// The identifiers belong to the part that was read, so text that is written into another part, or into the same part after its relationships were renumbered, would name whatever relationship
/// has the identifier there. Everything else of the text is kept. When no identifier changes the text is returned as it is.
/// </remarks>
internal static class RawXmlRelationships
{
    private const string ImageTypeSuffix = "/image";

    // The raw XML of an element is well-formed, was read under the limits of the part and has no document type declaration.
    private static readonly XmlReaderSettings s_readerSettings = new()
    {
        ConformanceLevel = ConformanceLevel.Fragment,
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        CheckCharacters = false,
        IgnoreComments = false,
        IgnoreProcessingInstructions = false,
        IgnoreWhitespace = false,
    };

    private static readonly XmlWriterSettings s_writerSettings = new()
    {
        ConformanceLevel = ConformanceLevel.Fragment,
        OmitXmlDeclaration = true,
        Indent = false,
        NewLineHandling = NewLineHandling.Entitize,
        CheckCharacters = false,
    };

    /// <summary>Tells whether an attribute is in the namespace of relationships, of either conformance class.</summary>
    /// <param name="namespaceUri">The namespace of the attribute.</param>
    /// <returns><see langword="true"/> when the value of the attribute is a relationship identifier.</returns>
    internal static bool IsRelationshipNamespace(string namespaceUri)
    {
        return string.Equals(namespaceUri, OoxmlNamespaces.RelationshipsTransitional, StringComparison.Ordinal)
            || string.Equals(namespaceUri, OoxmlNamespaces.RelationshipsStrict, StringComparison.Ordinal);
    }

    /// <summary>Finds the relationships that raw XML names and what they lead to in the part that is read. Nothing is reported.</summary>
    /// <param name="xml">The element as raw XML.</param>
    /// <param name="host">The part that holds the element.</param>
    /// <param name="mapped">An identifier that a member of the model holds, whose image is not one that only the kept content refers to, or <see langword="null"/>.</param>
    /// <returns>The relationships, each once, in document order; none when the host has no relationships or the XML cannot be read on its own (a prefix that only an ancestor declares).</returns>
    internal static ImmutableArray<RawRelationship> Capture(string xml, IBlipReadHost host, string? mapped = null)
    {
        if (!host.HasRelationships || !xml.Contains("relationships", StringComparison.Ordinal))
        {
            return [];
        }

        ImmutableArray<RawRelationship>.Builder? found = null;
        try
        {
            using var text = new StringReader(xml);
            using var reader = XmlReader.Create(text, s_readerSettings);
            HashSet<string>? seen = null;
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element || !reader.MoveToFirstAttribute())
                {
                    continue;
                }

                do
                {
                    if (IsRelationshipNamespace(reader.NamespaceURI) && (seen ??= new HashSet<string>(StringComparer.Ordinal)).Add(reader.Value))
                    {
                        RawRelationship relationship = Resolve(reader.Value, host);
                        (found ??= ImmutableArray.CreateBuilder<RawRelationship>()).Add(relationship);
                        if (relationship.Image is { } image && !string.Equals(relationship.Id, mapped, StringComparison.Ordinal))
                        {
                            host.OnKeptImage(image, relationship.Id);
                        }
                    }
                }
                while (reader.MoveToNextAttribute());
            }
        }
        catch (XmlException)
        {
            return [];
        }

        return found?.ToImmutable() ?? [];
    }

    /// <summary>Replaces the identifiers in raw XML by those of the part that is written (SR-IMG-017).</summary>
    /// <param name="xml">The element as raw XML.</param>
    /// <param name="relationships">What the identifiers led to when the element was read (<see cref="Capture"/>).</param>
    /// <param name="host">The part that is written.</param>
    /// <returns>The XML; <paramref name="xml"/> itself when no identifier changes.</returns>
    internal static string Remap(string xml, ImmutableArray<RawRelationship> relationships, IBlipWriteHost host)
    {
        return relationships.IsDefaultOrEmpty ? xml : Rewrite(xml, attribute => GetNewId(attribute, relationships, host));
    }

    /// <summary>Gets the identifier of the part that is written for one attribute of preserved XML.</summary>
    /// <param name="attribute">The attribute as read.</param>
    /// <param name="relationships">What the identifiers led to when the element was read.</param>
    /// <param name="host">The part that is written.</param>
    /// <returns>The identifier, or <see langword="null"/> to leave the attribute out, because the part that is written has nothing that it could name.</returns>
    internal static string? GetNewId(RawRelationshipAttribute attribute, ImmutableArray<RawRelationship> relationships, IBlipWriteHost host)
    {
        foreach (RawRelationship relationship in relationships)
        {
            if (!string.Equals(relationship.Id, attribute.Id, StringComparison.Ordinal))
            {
                continue;
            }

            if (relationship.Image is { } image)
            {
                return host.AddImageRelationship(host.GetKeptImage(relationship.Id, image), relationship.IsImageLayer ? BlipImageRole.ImageLayer : GetRole(attribute.Element));
            }

            if (relationship.Link is { } link)
            {
                return host.AddLinkRelationship(link);
            }

            return relationship.Other is { } other ? host.KeepOtherRelationship(other) : host.KeepUnresolvedRelationship(relationship.Id);
        }

        return host.KeepUnresolvedRelationship(attribute.Id);
    }

    /// <summary>Gets the identifier of the part that is written for a relationship of another part, which content of that part names (a clone, or a shape that was moved from there).</summary>
    /// <param name="id">The identifier in the part that was read.</param>
    /// <param name="read">The part that was read.</param>
    /// <param name="written">The part that is written.</param>
    /// <returns>The identifier; an empty one stays empty. When the relationship leads nowhere it is one that the part that is written does not have, so that the content does not get a target it never had.</returns>
    internal static string Carry(string id, IBlipReadHost read, IBlipWriteHost written)
    {
        if (id.Length == 0)
        {
            // An empty identifier names nothing in any part; a link that only has an action is written so.
            return id;
        }

        RawRelationship relationship = Resolve(id, read);
        string? carried = relationship switch
        {
            { Image: { } image } => written.AddImageRelationship(image, relationship.IsImageLayer ? BlipImageRole.ImageLayer : BlipImageRole.Image),
            { Link: { } link } => written.AddLinkRelationship(link),
            { Other: { } other } => written.CarryRelationship(other),
            _ => null,
        };
        return carried ?? GetMissingId(written);
    }

    /// <summary>Gets an identifier that a part does not have, for content whose relationship leads nowhere.</summary>
    /// <param name="written">The part that is written.</param>
    /// <returns>The identifier.</returns>
    internal static string GetMissingId(IBlipWriteHost written)
    {
        string missing = "rIdMissing";
        while (written.KeepUnresolvedRelationship(missing) is not null)
        {
            missing += "0";
        }

        return missing;
    }

    /// <summary>Replaces the identifiers in the extensions of a hyperlink of a shape that was read from another part.</summary>
    /// <param name="extensions">The extensions as read, or default for none.</param>
    /// <param name="map">Gives the identifier of the part that is written (<see cref="Preservation.PreservedXmlEmitter.MapRelationship"/>), or <see langword="null"/> for a shape of the part itself.</param>
    /// <returns>The extensions to write.</returns>
    internal static ImmutableArray<string> RewriteExtensions(ImmutableArray<string> extensions, Func<string, string?>? map)
    {
        return extensions.IsDefaultOrEmpty || map is null ? extensions : [.. extensions.Select(xml => Rewrite(xml, attribute => map(attribute.Id) ?? attribute.Id))];
    }

    /// <summary>Gets what the image of an <c>r:embed</c> is used for from the element that holds the attribute.</summary>
    /// <param name="element">The local name of the element.</param>
    /// <returns>The role.</returns>
    internal static BlipImageRole GetRole(string element)
    {
        return element switch
        {
            "svgBlip" => BlipImageRole.Svg,
            "imgLayer" => BlipImageRole.ImageLayer,
            _ => BlipImageRole.Image,
        };
    }

    /// <summary>Copies raw XML with every relationship identifier replaced by what a function gives for it.</summary>
    /// <param name="xml">The element as raw XML, which can be read on its own.</param>
    /// <param name="map">Gives the new identifier, or <see langword="null"/> to leave the attribute out; it is called once for each attribute, in document order.</param>
    /// <returns>The XML; <paramref name="xml"/> itself when nothing changes.</returns>
    /// <exception cref="XmlException">The XML cannot be read on its own.</exception>
    internal static string Rewrite(string xml, Func<RawRelationshipAttribute, string?> map)
    {
        bool changed = false;
        var output = new StringBuilder(xml.Length + 16);
        using (var text = new StringReader(xml))
        using (var reader = XmlReader.Create(text, s_readerSettings))
        using (var copy = XmlWriter.Create(output, s_writerSettings))
        {
            while (reader.Read())
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element:
                        changed |= CopyElement(reader, copy, map);
                        break;
                    case XmlNodeType.EndElement:
                        copy.WriteFullEndElement();
                        break;
                    case XmlNodeType.Text:
                        copy.WriteString(reader.Value);
                        break;
                    case XmlNodeType.CDATA:
                        copy.WriteCData(reader.Value);
                        break;
                    case XmlNodeType.Whitespace:
                    case XmlNodeType.SignificantWhitespace:
                        copy.WriteWhitespace(reader.Value);
                        break;
                    case XmlNodeType.Comment:
                        copy.WriteComment(reader.Value);
                        break;
                    case XmlNodeType.ProcessingInstruction:
                        copy.WriteProcessingInstruction(reader.Name, reader.Value);
                        break;
                    default:
                        break;
                }
            }
        }

        return changed ? output.ToString() : xml;
    }

    // Copies a start tag with its attributes, the namespace declarations as written; returns whether a relationship identifier changed.
    private static bool CopyElement(XmlReader reader, XmlWriter copy, Func<RawRelationshipAttribute, string?> map)
    {
        bool changed = false;
        bool isEmpty = reader.IsEmptyElement;
        string element = reader.LocalName;
        string elementNamespace = reader.NamespaceURI;
        copy.WriteStartElement(reader.Prefix, element, elementNamespace);
        if (reader.MoveToFirstAttribute())
        {
            do
            {
                string? value = reader.Value;
                if (IsRelationshipNamespace(reader.NamespaceURI))
                {
                    string? id = map(new RawRelationshipAttribute(element, elementNamespace, reader.LocalName, value));
                    changed |= !string.Equals(id, value, StringComparison.Ordinal);
                    value = id;
                }

                if (value is not null)
                {
                    copy.WriteAttributeString(reader.Prefix, reader.LocalName, reader.NamespaceURI, value);
                }
            }
            while (reader.MoveToNextAttribute());

            _ = reader.MoveToElement();
        }

        if (isEmpty)
        {
            copy.WriteEndElement();
        }

        return changed;
    }

    /// <summary>Finds out what an identifier leads to in the part that is read.</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="host">The part.</param>
    /// <returns>The relationship.</returns>
    internal static RawRelationship Resolve(string id, IBlipReadHost host)
    {
        if (id.Length == 0 || host.GetRelationship(id) is not { } relationship)
        {
            return new RawRelationship(id, null, null, false);
        }

        bool isImageLayer = string.Equals(relationship.Type, RelationshipBlipWriteHost.HdPhotoRelationshipType, StringComparison.Ordinal);
        if (host.TryGetImage(relationship, out ImageReference image))
        {
            return new RawRelationship(id, image, null, isImageLayer);
        }

        // A link of another type (a hyperlink, for example) is not an image link: writing it as one would change what the content means.
        Uri? link = relationship.TargetMode == TargetMode.External
            && relationship.Type.EndsWith(ImageTypeSuffix, StringComparison.Ordinal)
            && Uri.TryCreate(relationship.Target, UriKind.RelativeOrAbsolute, out Uri? target)
            ? target
            : null;
        return new RawRelationship(id, null, link, isImageLayer) { Other = link is null ? relationship : null };
    }
}
