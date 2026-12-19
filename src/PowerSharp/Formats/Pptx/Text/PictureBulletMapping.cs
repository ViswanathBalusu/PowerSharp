// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.IO;
using System.Xml;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Pictures;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>
/// What the reader keeps of an <c>a:buBlip</c> besides its image, so that the writer gives it back (spec 11 SR-TXT-063, spec 14 SR-IMG-041): the element as raw XML of the file, what each
/// relationship identifier inside it led to in the part that was read, and the identifier of the image that the bullet draws. It is the opaque <c>FormatState</c> of a
/// <see cref="Bullet.Picture"/>.
/// </summary>
/// <remarks>
/// <see cref="RelationshipBlipHost"/> and the writer of a blip take the images of the relationships; the rest of the blip (image effects, extensions such as <c>a14:useLocalDpi</c>) stays as
/// the file had it, because the model of a picture bullet holds the image alone (spec 11 section 3.3).
/// </remarks>
internal sealed class PictureBulletState : IPictureFormatState
{
    /// <summary>Initializes the state.</summary>
    /// <param name="rawXml">The <c>a:buBlip</c> element as raw XML, which can be read on its own.</param>
    /// <param name="relationships">What the relationship identifiers inside <paramref name="rawXml"/> led to.</param>
    /// <param name="embedId">The identifier of the <c>r:embed</c> of the <c>a:blip</c> that the bullet draws.</param>
    public PictureBulletState(string rawXml, ImmutableArray<RawRelationship> relationships, string embedId)
    {
        RawXml = rawXml;
        Relationships = relationships;
        EmbedId = embedId;
    }

    /// <summary>Gets the element as raw XML.</summary>
    public string RawXml { get; }

    /// <summary>Gets what the relationship identifiers in <see cref="RawXml"/> led to when the element was read.</summary>
    public ImmutableArray<RawRelationship> Relationships { get; }

    /// <summary>Gets the identifier of the <c>r:embed</c> of the bullet image.</summary>
    public string EmbedId { get; }

    /// <inheritdoc/>
    public object MapImages(Func<ImageReference, ImageReference?> map)
    {
        ImmutableArray<RawRelationship>.Builder builder = ImmutableArray.CreateBuilder<RawRelationship>(Relationships.Length);
        foreach (RawRelationship relationship in Relationships)
        {
            // An image without counterpart leaves the identifier unresolved: the writer then leaves the attribute out unless the part that is written keeps the identifier.
            builder.Add(relationship.Image is { } image ? relationship with { Image = map(image) } : relationship);
        }

        return new PictureBulletState(RawXml, builder.ToImmutable(), EmbedId);
    }
}

/// <summary>
/// Maps <c>a:buBlip</c> (<c>CT_TextBlipBullet</c>, one <c>a:blip</c>) to <see cref="Bullet.Picture"/> and back (spec 11 FR-TXT-063, SR-TXT-063, spec 14 SR-IMG-041, FR-IMG-070).
/// </summary>
internal static class PictureBulletMapping
{
    private static readonly PptxAttributeOrder s_blipOrder = new("r:embed");

    private static readonly XmlReaderSettings s_settings = new()
    {
        ConformanceLevel = ConformanceLevel.Fragment,
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        IgnoreWhitespace = true,
    };

    /// <summary>Reads a picture bullet from the raw XML of an <c>a:buBlip</c>.</summary>
    /// <param name="rawXml">The element as raw XML.</param>
    /// <param name="host">The part that holds the element, for its relationships and images.</param>
    /// <param name="owner">The node that holds the bullet, which owns the images that preserved content inside the blip refers to.</param>
    /// <param name="embedId">The <c>r:embed</c> of the first <c>a:blip</c> as written, or <see langword="null"/> when it has none; set also when the image did not resolve.</param>
    /// <returns>The bullet, or <see langword="null"/> when the element has no <c>a:blip</c>, the <c>a:blip</c> has no <c>r:embed</c>, or the identifier leads to no image of the package.</returns>
    internal static Bullet.Picture? Read(string rawXml, IBlipReadHost host, ModelNode owner, out string? embedId)
    {
        embedId = FindEmbed(rawXml);
        if (embedId is not { Length: > 0 } id || host.GetRelationship(id) is not { } relationship || !host.TryGetImage(relationship, out ImageReference image))
        {
            return null;
        }

        ImmutableArray<RawRelationship> relationships = RawXmlRelationships.Capture(rawXml, host);
        foreach (RawRelationship raw in relationships)
        {
            // An image that the element names besides the bullet image (an effect or an extension) counts as used through the node.
            if (raw.Image is { } other && !string.Equals(raw.Id, id, StringComparison.Ordinal))
            {
                host.RecordPreservedImage(other, owner, raw.Id);
            }
        }

        return new Bullet.Picture(image) { FormatState = new PictureBulletState(rawXml, relationships, id) };
    }

    /// <summary>Writes <c>a:buBlip</c> for a picture bullet.</summary>
    /// <param name="writer">The part writer, with the paragraph property element open.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace.</param>
    /// <param name="picture">The bullet.</param>
    /// <param name="host">The part that is written, or <see langword="null"/> when the caller has none.</param>
    /// <returns>
    /// <see langword="true"/> when the element was written; <see langword="false"/> when there is no host or the save does not write the image, so that the paragraph has no bullet
    /// of this kind and no element was written.
    /// </returns>
    internal static bool Write(PptxXmlWriter writer, string prefix, Bullet.Picture picture, IBlipWriteHost? host)
    {
        if (host is null || host.AddImageRelationship(picture.Image, BlipImageRole.Image) is not { } id)
        {
            return false;
        }

        if (picture.FormatState is PictureBulletState state)
        {
            // What the file had, with the identifier of the bullet image naming the image that the bullet draws now, and every other identifier remapped.
            writer.Writer.WriteRaw(RawXmlRelationships.Remap(state.RawXml, WithImage(state, picture.Image), host));
            return true;
        }

        writer.StartElement(prefix, "buBlip");
        writer.StartElement(prefix, "blip", s_blipOrder);
        writer.WriteAttribute("r:embed", id);
        writer.EndElement();
        writer.EndElement();
        return true;
    }

    // The relationships of the state, with the entry of the bullet image leading to the image that the bullet holds.
    private static ImmutableArray<RawRelationship> WithImage(PictureBulletState state, ImageReference image)
    {
        ImmutableArray<RawRelationship>.Builder builder = ImmutableArray.CreateBuilder<RawRelationship>(state.Relationships.Length);
        bool found = false;
        foreach (RawRelationship relationship in state.Relationships)
        {
            if (string.Equals(relationship.Id, state.EmbedId, StringComparison.Ordinal))
            {
                builder.Add(new RawRelationship(relationship.Id, image, null, false));
                found = true;
            }
            else
            {
                builder.Add(relationship);
            }
        }

        if (!found)
        {
            builder.Add(new RawRelationship(state.EmbedId, image, null, false));
        }

        return builder.ToImmutable();
    }

    // The r:embed of the first a:blip in the raw XML of an a:buBlip; null when there is none or the XML cannot be read.
    private static string? FindEmbed(string rawXml)
    {
        try
        {
            using var text = new StringReader(rawXml);
            using var parsed = XmlReader.Create(text, s_settings);
            while (parsed.Read())
            {
                if (parsed.NodeType == XmlNodeType.Element
                    && string.Equals(parsed.LocalName, "blip", StringComparison.Ordinal)
                    && (string.Equals(parsed.NamespaceURI, OoxmlNamespaces.DrawingMlTransitional, StringComparison.Ordinal)
                        || string.Equals(parsed.NamespaceURI, OoxmlNamespaces.DrawingMlStrict, StringComparison.Ordinal)))
                {
                    return parsed.GetAttribute("embed", OoxmlNamespaces.RelationshipsTransitional)
                        ?? parsed.GetAttribute("embed", OoxmlNamespaces.RelationshipsStrict);
                }
            }
        }
        catch (XmlException)
        {
            // Raw XML that cannot be read on its own has no image to find; the caller keeps the element as it is.
        }

        return null;
    }
}
