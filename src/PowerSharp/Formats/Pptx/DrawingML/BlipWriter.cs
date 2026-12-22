// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.DrawingML;

/// <summary>What an image of a blip is used for, which decides the type of the relationship that leads to it.</summary>
internal enum BlipImageRole
{
    /// <summary>The raster image of <c>a:blip@r:embed</c>.</summary>
    Image = 0,

    /// <summary>The SVG image of <c>asvg:svgBlip@r:embed</c>.</summary>
    Svg,

    /// <summary>The original image of <c>a14:imgLayer@r:embed</c>, which Office stores as HD Photo.</summary>
    ImageLayer,
}

/// <summary>
/// What the writer of a blip needs from the part that it writes: the relationships to the images and links of the blip (spec 10 SR-FMT-038, SR-FMT-114). It is the
/// write side of <see cref="IBlipReadHost"/>: the part writer implements it over the relationships of the part being written and the image parts of the save, so that
/// relationship identifiers are created for the part that is written and never copied from the part that was read (remapping on clone and import).
/// </summary>
internal interface IBlipWriteHost
{
    /// <summary>Adds, or finds, the internal relationship to the part that holds an image.</summary>
    /// <param name="image">The handle of the image.</param>
    /// <param name="role">What the image is used for.</param>
    /// <returns>The identifier of the relationship, or <see langword="null"/> when the save does not write the image, which then leaves the attribute out.</returns>
    string? AddImageRelationship(ImageReference image, BlipImageRole role);

    /// <summary>Adds, or finds, the external image relationship (<c>TargetMode="External"</c>) of a linked image.</summary>
    /// <param name="link">The link as the model holds it.</param>
    /// <returns>The identifier of the relationship.</returns>
    string AddLinkRelationship(Uri link);

    /// <summary>
    /// Gets the identifier to write for an <c>r:embed</c> or <c>r:link</c> that did not lead to an image or a link when the blip was read
    /// (<see cref="BlipReadDetails.DanglingEmbedId"/>): the identifier as read when the part that is written keeps a relationship with it (a relationship whose target is
    /// missing, kept by FR-PKG-154 and spec 14 T14.01.05) or when it is empty, which no relationship can take; otherwise <see langword="null"/>, because a new relationship of
    /// the part could take the identifier and give the blip an image it never had.
    /// </summary>
    /// <param name="id">The identifier as read.</param>
    /// <returns>The identifier to write, or <see langword="null"/> to leave the attribute out.</returns>
    string? KeepUnresolvedRelationship(string id);

    /// <summary>
    /// Gets the identifier to write inside preserved content for a relationship that is neither an image nor a linked image (spec 14 SR-IMG-017): a hyperlink, or an image whose part is missing.
    /// </summary>
    /// <param name="relationship">The relationship of the part that was read.</param>
    /// <returns>The identifier of a relationship with the same type and target, or <see langword="null"/> to leave the attribute out.</returns>
    string? KeepOtherRelationship(Relationship relationship)
    {
        return KeepUnresolvedRelationship(relationship.Id);
    }

    /// <summary>
    /// Adds, or finds, the relationship for preserved content of a shape that was read from another part: a clone or a shape that was moved. Unlike <see cref="KeepOtherRelationship"/> it also adds an internal one,
    /// because the part that is written never had it; both parts then share the target.
    /// </summary>
    /// <param name="relationship">The relationship of the part that was read, which is not one to an image.</param>
    /// <returns>The identifier, or <see langword="null"/> when the relationship leads to no part.</returns>
    string? CarryRelationship(Relationship relationship)
    {
        return KeepOtherRelationship(relationship);
    }

    /// <summary>
    /// Gets a value indicating whether the save writes the image layers of blips, the original image and the effects that undo picture edits (<c>a14:imgProps</c>). It is
    /// <see langword="false"/> when the save discards editing data (spec 14 SR-IMG-016).
    /// </summary>
    bool WritesImageLayers => true;

    /// <summary>Gets the compression state to write for an image that the save recompressed (spec 14 FR-IMG-077).</summary>
    /// <param name="image">The handle of the image.</param>
    /// <returns>The state, or <see langword="null"/> when the save writes the image as it is, and the blip keeps its own.</returns>
    BlipCompression? GetCompression(ImageReference image)
    {
        return null;
    }

    /// <summary>Gets the fill to write for a picture that the save writes with another image than its own (spec 14 FR-IMG-132).</summary>
    /// <param name="frame">The picture.</param>
    /// <returns>The fill, or <see langword="null"/> to write that of the picture.</returns>
    PictureFill? GetReplacement(PictureFrame frame)
    {
        return null;
    }

    /// <summary>Gets the image that a relationship of kept content refers to now (<see cref="KeptImageWriteHost"/>).</summary>
    /// <param name="relationshipId">The identifier in the kept content.</param>
    /// <param name="read">The image that it led to when the content was read.</param>
    /// <returns>The image.</returns>
    ImageReference GetKeptImage(string relationshipId, ImageReference read)
    {
        return read;
    }
}

/// <summary>
/// The blip write host of one part, over the relationships of the part that is written and a function that gives the part of an image in the save (spec 14 T14.01.05). An
/// image relationship that two blips of the part share is added once: the function gives one part for each image content (<see cref="ImageReference"/> equality is the
/// SHA-256 of the bytes, SR-FMT-038), and the host finds the relationship that an earlier blip added to that part.
/// </summary>
/// <remarks>
/// A raster or SVG image is an internal relationship of the image type of ECMA-376 Part 1 section 15.2.14; the original image of an image layer whose content type in the save is
/// <c>image/vnd.ms-photo</c> is an internal relationship of the HD Photo type of [MS-ODRAWXML], as Office writes it, and any other is of the image type. A link is an external
/// relationship of the image type whose target is the link as written. The types are the Transitional ones; the layer that writes a Strict package translates them
/// (SR-PPTX-004). A host belongs to one part and one thread.
/// </remarks>
internal sealed class RelationshipBlipWriteHost : IBlipWriteHost
{
    /// <summary>The relationship type of an image part (Transitional form).</summary>
    public const string ImageRelationshipType = OoxmlNamespaces.TransitionalRelationshipTypePrefix + "image";

    /// <summary>The relationship type of an HD Photo part that holds the original of an image layer ([MS-ODRAWXML]).</summary>
    public const string HdPhotoRelationshipType = "http://schemas.microsoft.com/office/2007/relationships/hdphoto";

    private const string HdPhotoContentType = "image/vnd.ms-photo";

    private readonly RelationshipCollection _relationships;
    private readonly Func<ImageReference, PartName?> _partOfImage;
    private readonly Func<PartName, string?>? _contentTypeOfPart;
    private readonly Func<ImageReference, BlipCompression?>? _compressionOfImage;
    private readonly Func<PictureFrame, PictureFill?>? _replacementOfFrame;

    /// <summary>Initializes the host of one part.</summary>
    /// <param name="relationships">The relationships of the part that is written.</param>
    /// <param name="partOfImage">Gives the part that the save writes an image to, or <see langword="null"/> when it does not write the image.</param>
    /// <param name="contentTypeOfPart">Gives the content type that the save writes for a part of <paramref name="partOfImage"/>, or <see langword="null"/> to take the one that the handle of the image names.</param>
    /// <param name="writesImageLayers">Whether the save writes image layers (<see cref="IBlipWriteHost.WritesImageLayers"/>).</param>
    /// <param name="compressionOfImage">Gives the compression state of an image that the save recompressed (<see cref="IBlipWriteHost.GetCompression"/>), or <see langword="null"/> when it recompresses none.</param>
    /// <param name="replacementOfFrame">Gives the fill that the save writes for a picture in place of its own (<see cref="IBlipWriteHost.GetReplacement"/>), or <see langword="null"/> when it replaces none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="relationships"/> or <paramref name="partOfImage"/> is <see langword="null"/>.</exception>
    public RelationshipBlipWriteHost(
        RelationshipCollection relationships,
        Func<ImageReference, PartName?> partOfImage,
        Func<PartName, string?>? contentTypeOfPart = null,
        bool writesImageLayers = true,
        Func<ImageReference, BlipCompression?>? compressionOfImage = null,
        Func<PictureFrame, PictureFill?>? replacementOfFrame = null)
    {
        ArgumentNullException.ThrowIfNull(relationships);
        ArgumentNullException.ThrowIfNull(partOfImage);
        _relationships = relationships;
        _partOfImage = partOfImage;
        _contentTypeOfPart = contentTypeOfPart;
        WritesImageLayers = writesImageLayers;
        _compressionOfImage = compressionOfImage;
        _replacementOfFrame = replacementOfFrame;
    }

    /// <inheritdoc/>
    public PictureFill? GetReplacement(PictureFrame frame)
    {
        return _replacementOfFrame?.Invoke(frame);
    }

    /// <inheritdoc/>
    public bool WritesImageLayers { get; }

    /// <inheritdoc/>
    public BlipCompression? GetCompression(ImageReference image)
    {
        return _compressionOfImage?.Invoke(image);
    }

    /// <inheritdoc/>
    public string? AddImageRelationship(ImageReference image, BlipImageRole role)
    {
        if (image.IsDefault || _partOfImage(image) is not { } part)
        {
            return null;
        }

        string type = role == BlipImageRole.ImageLayer && string.Equals(_contentTypeOfPart?.Invoke(part) ?? image.ContentType, HdPhotoContentType, StringComparison.OrdinalIgnoreCase)
            ? HdPhotoRelationshipType
            : ImageRelationshipType;
        foreach (Relationship existing in _relationships.GetByType(type))
        {
            if (existing.TargetMode == TargetMode.Internal && existing.ResolvedTarget == part)
            {
                return existing.Id;
            }
        }

        return _relationships.AddInternal(type, part).Id;
    }

    /// <inheritdoc/>
    public string AddLinkRelationship(Uri link)
    {
        ArgumentNullException.ThrowIfNull(link);
        string target = link.OriginalString;
        foreach (Relationship existing in _relationships.GetByType(ImageRelationshipType))
        {
            if (existing.TargetMode == TargetMode.External && string.Equals(existing.Target, target, StringComparison.Ordinal))
            {
                return existing.Id;
            }
        }

        return _relationships.Add(ImageRelationshipType, target, TargetMode.External).Id;
    }

    /// <inheritdoc/>
    public string? KeepUnresolvedRelationship(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return id.Length == 0 || _relationships.GetById(id) is not null ? id : null;
    }

    /// <inheritdoc/>
    /// <remarks>An external relationship needs no part, so it is added where the part that is written does not have it.</remarks>
    public string? KeepOtherRelationship(Relationship relationship)
    {
        ArgumentNullException.ThrowIfNull(relationship);
        if (_relationships.GetById(relationship.Id) is { } same && LeadsToTheSame(same, relationship))
        {
            return same.Id;
        }

        foreach (Relationship existing in _relationships.GetByType(relationship.Type))
        {
            if (LeadsToTheSame(existing, relationship))
            {
                return existing.Id;
            }
        }

        return relationship.TargetMode == TargetMode.External ? _relationships.Add(relationship.Type, relationship.Target, TargetMode.External).Id : null;
    }

    /// <inheritdoc/>
    public string? CarryRelationship(Relationship relationship)
    {
        ArgumentNullException.ThrowIfNull(relationship);
        return KeepOtherRelationship(relationship)
            ?? (relationship.ResolvedTarget is { } target ? _relationships.AddInternal(relationship.Type, target).Id : null);
    }

    private static bool LeadsToTheSame(Relationship left, Relationship right)
    {
        return left.TargetMode == right.TargetMode
            && string.Equals(left.Type, right.Type, StringComparison.Ordinal)
            && (left.TargetMode == TargetMode.Internal && left.ResolvedTarget is { } part ? part == right.ResolvedTarget : string.Equals(left.Target, right.Target, StringComparison.Ordinal));
    }
}

/// <summary>
/// Writes a <see cref="PictureFill"/> as <c>CT_BlipFillProperties</c> (<c>a:blipFill</c> of a fill choice and <c>p:blipFill</c> of a picture) and its <see cref="Blip"/> as
/// <c>a:blip</c>, the inverse of <see cref="BlipReader"/> (spec 10 section 5.4, SR-FMT-030 to SR-FMT-038, SR-FMT-114).
/// </summary>
/// <remarks>
/// <para>
/// <b>Picture fill.</b> The attributes <c>dpi</c> and <c>rotWithShape</c> are written when the record declares them; the children follow the schema order <c>a:blip</c>,
/// <c>a:srcRect</c>, then <c>a:tile</c> or <c>a:stretch</c> (SR-FMT-030), and the elements that the reader kept under <c>blipFill</c> close the element. <c>a:blip</c> is written
/// when the blip declares something or the fill was read with one. <c>a:tile</c> writes <c>tx</c>, <c>ty</c>, <c>sx</c>, <c>sy</c>, <c>flip</c> and <c>algn</c> in this order,
/// each left out when it holds its schema default unless the file wrote it (<see cref="FillReadDetails.DeclaredAttributes"/>); a flip or alignment token that the reader kept is
/// written back while the record still holds the default it read the token as.
/// </para>
/// <para>
/// <b>Relationships.</b> Relationship identifiers are never copied from the part that was read: <see cref="IBlipWriteHost"/> creates them in the part that is written, so a blip
/// that moved to another part or deck refers to its images there (SR-FMT-038). An embedded image is written as <c>r:embed</c> and a link as <c>r:link</c>; a blip that has
/// only a link keeps only <c>r:link</c> (SR-FMT-114). An identifier that led nowhere on read (<see cref="BlipReadDetails.DanglingEmbedId"/>) is written back unchanged while the
/// blip still has no image and <see cref="IBlipWriteHost.KeepUnresolvedRelationship"/> allows it. <c>cstate</c> is written when declared, or as the unknown token that the reader kept.
/// </para>
/// <para>
/// <b>Image effects.</b> <see cref="Blip.Effects"/> is written in model order before <c>a:extLst</c> by <see cref="BlipEffectMapping"/> (SR-FMT-032, SR-FMT-089), with the children that the
/// reader kept as raw XML in the place where they stood among the effects.
/// </para>
/// <para>
/// <b>Content and extensions.</b> The extensions are
/// written in the order of the file: <c>a14:imgProps</c> as the raw XML that the <see cref="ImageLayerInfo"/> holds from the read, with the <c>r:embed</c> of <c>a14:imgLayer</c> replaced by
/// the relationship of <see cref="ImageLayerInfo.Original"/> in the part that is written, or from the records of the layer (<see cref="ImageLayerMapping"/>) once its effects
/// differ from the ones that were read; <c>a14:useLocalDpi</c> and <c>asvg:svgBlip</c> from the model (an <c>asvg:svgBlip</c> that also has an <c>r:link</c> as it was read), and the others
/// as they were read, with every relationship identifier inside them replaced by the one of the part that is written (<see cref="RawXmlRelationships"/>, spec 14 SR-IMG-017). A save that
/// discards editing data (<see cref="IBlipWriteHost.WritesImageLayers"/>) writes no <c>a14:imgProps</c>. An
/// extension whose member the model no longer has is left out. Members that the file did not have are added after them in the order that Office writes them: image layer,
/// local DPI, SVG. The elements of the Office namespaces are written with the prefixes <c>a14</c> and <c>asvg</c>, declared on the element when the root does not declare them,
/// as Office writes them; <see cref="RegisterNamespaces"/> puts them on the root.
/// </para>
/// </remarks>
internal static class BlipWriter
{
    private const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";
    private const string Asvg = "http://schemas.microsoft.com/office/drawing/2016/SVG/main";
    private const string R = PptxNames.Relationships;
    private const string BlipFillName = "blipFill";
    private const string BlipName = "blip";
    private const string UseLocalDpiElement = "a14:useLocalDpi";
    private const string ImagePropertiesElement = "a14:imgProps";
    private const string SvgBlipElement = "asvg:svgBlip";

    private static readonly PptxAttributeOrder s_blipFillOrder = new("dpi", "rotWithShape");
    private static readonly PptxAttributeOrder s_blipOrder = new("r:embed", "r:link", "cstate");
    private static readonly PptxAttributeOrder s_tileOrder = new("tx", "ty", "sx", "sy", "flip", "algn");
    private static readonly PptxAttributeOrder s_extensionOrder = new("uri");

    // The raw XML of an extension is well-formed, was read under the limits of the part and has no document type declaration.
    private static readonly XmlReaderSettings s_rawSettings = new()
    {
        ConformanceLevel = ConformanceLevel.Fragment,
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = false,
        IgnoreProcessingInstructions = false,
        IgnoreWhitespace = false,
    };

    private static readonly XmlWriterSettings s_rawWriterSettings = new()
    {
        ConformanceLevel = ConformanceLevel.Fragment,
        OmitXmlDeclaration = true,
        Indent = false,
        NewLineHandling = NewLineHandling.Entitize,
        CheckCharacters = false,
    };

    /// <summary>Registers on the root of the part the namespaces that <see cref="WriteBlipFill"/> uses for a picture fill (FR-PPTX-061).</summary>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <param name="fill">The picture fill.</param>
    /// <param name="details">What the reader kept beside the fill, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="namespaces"/> or <paramref name="fill"/> is <see langword="null"/>.</exception>
    public static void RegisterNamespaces(NamespaceOrder namespaces, PictureFill fill, FillReadDetails? details = null)
    {
        ArgumentNullException.ThrowIfNull(namespaces);
        ArgumentNullException.ThrowIfNull(fill);
        _ = namespaces.UseKnown("a");
        Blip blip = fill.Blip;
        BlipReadDetails? read = details?.Blip;
        if (blip.Image is not null || blip.Link is not null || read?.DanglingEmbedId is not null || read?.DanglingLinkId is not null)
        {
            _ = namespaces.UseKnown("r");
        }

        if (blip.UseLocalDpi is not null || blip.ImageLayer is not null)
        {
            _ = namespaces.UseKnown("a14");
        }

        if (blip.ImageLayer?.Original is not null)
        {
            _ = namespaces.UseKnown("r");
        }

        if (blip.SvgImage is not null)
        {
            _ = namespaces.UseKnown("r");
            _ = namespaces.UseKnown("asvg");
        }

        BlipEffectMapping.RegisterNamespaces(namespaces, blip.Effects, read);
    }

    /// <summary>Writes a picture fill as <c>a:blipFill</c> or <c>p:blipFill</c> (SR-FMT-030).</summary>
    /// <param name="writer">The part writer, with the parent element open.</param>
    /// <param name="fill">The picture fill.</param>
    /// <param name="host">The part that is written, where the image relationships are created.</param>
    /// <param name="details">What the reader kept beside the fill (<see cref="FillReadResult.Details"/>), or <see langword="null"/> for a fill that was not read.</param>
    /// <param name="elementPrefix">The prefix of the <c>blipFill</c> element: <c>a</c> for a fill choice, <c>p</c> for the picture of a picture frame.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace, which the root of the part declares.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>, except <paramref name="details"/>.</exception>
    public static void WriteBlipFill(
        PptxXmlWriter writer,
        PictureFill fill,
        IBlipWriteHost host,
        FillReadDetails? details = null,
        string elementPrefix = DrawingColorWriter.DefaultPrefix,
        string prefix = DrawingColorWriter.DefaultPrefix)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(fill);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(elementPrefix);
        ArgumentNullException.ThrowIfNull(prefix);
        WriteBlipFillCore(writer, fill, host, (details ?? FillReadDetails.Empty).Bind(host), elementPrefix, prefix);
    }

    /// <summary>Writes the <c>CT_BlipFillProperties</c> element of a picture fill; see <see cref="WriteBlipFill"/>.</summary>
    /// <param name="writer">The part writer.</param>
    /// <param name="fill">The picture fill.</param>
    /// <param name="host">The part that is written.</param>
    /// <param name="details">The details of the fill, <see cref="FillReadDetails.Empty"/> for none.</param>
    /// <param name="elementPrefix">The prefix of the <c>blipFill</c> element.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace.</param>
    internal static void WriteBlipFillCore(PptxXmlWriter writer, PictureFill fill, IBlipWriteHost host, FillReadDetails details, string elementPrefix, string prefix)
    {
        writer.StartElement(elementPrefix, BlipFillName, s_blipFillOrder);
        if (fill.Dpi is { } dpi)
        {
            writer.WriteInt64("dpi", dpi);
        }

        if (fill.RotateWithShape is { } rotate)
        {
            writer.WriteBoolean("rotWithShape", rotate);
        }

        if (HasBlipContent(fill.Blip) || details.Blip is not null)
        {
            WriteBlip(writer, fill.Blip, host, details, prefix);
        }

        if (fill.SourceRect is { } sourceRect)
        {
            FillWriter.WriteRelativeRect(writer, prefix, "srcRect", sourceRect, details);
        }

        switch (fill.Mode)
        {
            case StretchMode stretch:
                writer.StartElement(prefix, "stretch");
                if (stretch.FillRect is { } fillRect)
                {
                    FillWriter.WriteRelativeRect(writer, prefix, "fillRect", fillRect, details);
                }

                FillWriter.WritePreserved(writer, details, "stretch");
                writer.EndElement();
                break;
            case TileMode tile:
                WriteTile(writer, tile, details, prefix);
                break;
            default:
                break;
        }

        FillWriter.WritePreserved(writer, details, BlipFillName);
        writer.EndElement();
    }

    // CT_TileInfoProperties: each attribute is left out at its schema default unless the file wrote it (SR-FMT-036).
    private static void WriteTile(PptxXmlWriter writer, TileMode tile, FillReadDetails details, string prefix)
    {
        writer.StartElement(prefix, "tile", s_tileOrder);
        WriteOffset(writer, "tx", tile.OffsetX, details);
        WriteOffset(writer, "ty", tile.OffsetY, details);
        WriteScale(writer, "sx", tile.ScaleX, details);
        WriteScale(writer, "sy", tile.ScaleY, details);
        FillWriter.WriteTileFlip(writer, "tile", tile.Flip, details);
        WriteAlignment(writer, tile.Alignment, details);
        FillWriter.WritePreserved(writer, details, "tile");
        writer.EndElement();
    }

    private static void WriteOffset(PptxXmlWriter writer, string attribute, Length value, FillReadDetails details)
    {
        bool declared = details.IsDeclared(string.Concat("tile@", attribute));
        writer.WriteCoordinate(attribute, value, CoordinateType.Coordinate, declared ? null : Length.Zero);
    }

    private static void WriteScale(PptxXmlWriter writer, string attribute, Ratio value, FillReadDetails details)
    {
        bool declared = details.IsDeclared(string.Concat("tile@", attribute));
        writer.WritePercentage(attribute, value, PercentageType.Percentage, declared ? null : Ratio.One);
    }

    // ST_RectAlignment, default tl; the token that the reader kept is written while the record still holds tl, which it read the token as.
    private static void WriteAlignment(PptxXmlWriter writer, RectAlignment alignment, FillReadDetails details)
    {
        if (alignment == RectAlignment.TopLeft && details.GetUnknownToken("tile@algn") is { } token)
        {
            writer.WriteAttribute("algn", token);
            return;
        }

        string value = alignment switch
        {
            RectAlignment.Top => "t",
            RectAlignment.TopRight => "tr",
            RectAlignment.Left => "l",
            RectAlignment.Center => "ctr",
            RectAlignment.Right => "r",
            RectAlignment.BottomLeft => "bl",
            RectAlignment.Bottom => "b",
            RectAlignment.BottomRight => "br",
            _ => "tl",
        };

        writer.WriteAttribute("algn", value, details.IsDeclared("tile@algn") ? null : "tl");
    }

    // ---- a:blip ----------------------------------------------------------------------------------------------------------------------------

    private static bool HasBlipContent(Blip blip)
    {
        return blip.Image is not null
            || blip.Link is not null
            || blip.Compression is not null
            || blip.SvgImage is not null
            || blip.ImageLayer is not null
            || blip.UseLocalDpi is not null
            || blip.Effects.Count > 0;
    }

    private static void WriteBlip(PptxXmlWriter writer, Blip blip, IBlipWriteHost host, FillReadDetails details, string prefix)
    {
        BlipReadDetails? read = details.Blip;
        writer.StartElement(prefix, BlipName, s_blipOrder);

        // SR-FMT-114: an embedded image is r:embed; a linked-only image keeps r:link alone. An identifier that led nowhere is kept, while the blip has no image, when the host
        // says that it is safe.
        string? embedId = blip.Image is { } image
            ? host.AddImageRelationship(image, BlipImageRole.Image)
            : read?.DanglingEmbedId is { } danglingEmbed ? host.KeepUnresolvedRelationship(danglingEmbed) : null;
        if (embedId is not null)
        {
            writer.WriteAttribute("r:embed", embedId);
        }

        string? linkId = blip.Link is { } link
            ? host.AddLinkRelationship(link)
            : read?.DanglingLinkId is { } danglingLink ? host.KeepUnresolvedRelationship(danglingLink) : null;
        if (linkId is not null)
        {
            writer.WriteAttribute("r:link", linkId);
        }

        BlipCompression? compressed = blip.Image is { } written ? host.GetCompression(written) : null;
        if ((compressed ?? blip.Compression) is { } compression)
        {
            writer.WriteAttribute("cstate", GetCompressionToken(compression));
        }
        else if (details.GetUnknownToken("blip@cstate") is { } token)
        {
            writer.WriteAttribute("cstate", token);
        }

        BlipEffectMapping.WriteEffects(writer, blip.Effects, read, host, prefix);
        WriteExtensions(writer, blip, host, read, prefix);
        writer.EndElement();
    }

    private static string GetCompressionToken(BlipCompression compression)
    {
        return compression switch
        {
            BlipCompression.Email => "email",
            BlipCompression.Screen => "screen",
            BlipCompression.Print => "print",
            BlipCompression.HighQualityPrint => "hqprint",
            _ => "none",
        };
    }

    private static void WriteExtensions(PptxXmlWriter writer, Blip blip, IBlipWriteHost host, BlipReadDetails? read, string prefix)
    {
        ImmutableArray<BlipExtension> extensions = read?.Extensions ?? [];
        bool wroteLayer = false;
        bool wroteLocalDpi = false;
        bool wroteSvg = false;
        bool started = false;

        // SR-IMG-016: a save that discards editing data writes no image layer, also not one that is only preserved.
        ImageLayerInfo? layer = host.WritesImageLayers ? blip.ImageLayer : null;

        foreach (BlipExtension extension in extensions)
        {
            switch (extension.Kind)
            {
                case BlipExtensionKind.ImageLayer when layer is not null && !wroteLayer:
                    WriteImageLayer(writer, prefix, extension.Uri ?? GetUri(ImagePropertiesElement), layer, host, ref started);
                    wroteLayer = true;
                    break;
                case BlipExtensionKind.UseLocalDpi when blip.UseLocalDpi is { } useLocalDpi && !wroteLocalDpi:
                    StartList(writer, prefix, ref started);
                    WriteUseLocalDpi(writer, prefix, extension.Uri ?? GetUri(UseLocalDpiElement), useLocalDpi);
                    wroteLocalDpi = true;
                    break;
                case BlipExtensionKind.SvgBlip when blip.SvgImage is { } svg && !wroteSvg:
                    WriteLoadedSvg(writer, prefix, extension, svg, host, ref started);
                    wroteSvg = true;
                    break;
                case BlipExtensionKind.Preserved when host.WritesImageLayers || !IsImageProperties(extension.Uri):
                    StartList(writer, prefix, ref started);
                    writer.Writer.WriteRaw(RawXmlRelationships.Remap(extension.RawXml, extension.Relationships, host));
                    break;
                default:
                    // A mapped extension whose member the model no longer has, a second one of its kind, or an image layer that the save discards.
                    break;
            }
        }

        // What the model has and the file did not, in the order that Office writes the three extensions.
        if (!wroteLayer && layer is not null)
        {
            WriteImageLayer(writer, prefix, GetUri(ImagePropertiesElement), layer, host, ref started);
        }

        if (!wroteLocalDpi && blip.UseLocalDpi is { } newLocalDpi)
        {
            StartList(writer, prefix, ref started);
            WriteUseLocalDpi(writer, prefix, GetUri(UseLocalDpiElement), newLocalDpi);
        }

        if (!wroteSvg && blip.SvgImage is { } newSvg)
        {
            WriteSvg(writer, prefix, GetUri(SvgBlipElement), newSvg, host, ref started);
        }

        if (started)
        {
            writer.EndElement();
        }
    }

    private static void StartList(PptxXmlWriter writer, string prefix, ref bool started)
    {
        if (!started)
        {
            writer.StartElement(prefix, PptxNames.ExtLst);
            started = true;
        }
    }

    // <a:ext uri><a14:useLocalDpi val/></a:ext>; val is always written, as Office does.
    private static void WriteUseLocalDpi(PptxXmlWriter writer, string prefix, string uri, bool value)
    {
        StartExtension(writer, prefix, uri);
        XmlWriter xml = writer.Writer;
        xml.WriteStartElement("a14", "useLocalDpi", A14);
        xml.WriteAttributeString("val", value ? "1" : "0");
        xml.WriteEndElement();
        writer.EndElement();
    }

    private static bool IsImageProperties(string? uri)
    {
        return uri is not null
            && PptxExtensions.Default.TryGet(PptxNames.DrawingMl, BlipName, uri, out PptxExtensionRow? row)
            && string.Equals(row.Element, ImagePropertiesElement, StringComparison.Ordinal);
    }

    // The asvg:svgBlip that the file had: one with an r:link is written as it was read, with both relationships of the part that is written, while the blip still has the SVG image that
    // the link belongs to (SR-IMG-014); every other one is written from the model.
    private static void WriteLoadedSvg(PptxXmlWriter writer, string prefix, BlipExtension extension, ImageReference svg, IBlipWriteHost host, ref bool started)
    {
        bool isLoaded = false;
        foreach (RawRelationship relationship in extension.Relationships)
        {
            isLoaded |= relationship.Image == svg;
        }

        if (!isLoaded)
        {
            WriteSvg(writer, prefix, extension.Uri ?? GetUri(SvgBlipElement), svg, host, ref started);
        }
        else if (host.AddImageRelationship(svg, BlipImageRole.Svg) is not null)
        {
            StartList(writer, prefix, ref started);
            writer.Writer.WriteRaw(RawXmlRelationships.Remap(extension.RawXml, extension.Relationships, host));
        }
    }

    // <a:ext uri><asvg:svgBlip r:embed/></a:ext>; an SVG image that the save does not write leaves the extension out.
    private static void WriteSvg(PptxXmlWriter writer, string prefix, string uri, ImageReference svg, IBlipWriteHost host, ref bool started)
    {
        if (host.AddImageRelationship(svg, BlipImageRole.Svg) is not { } id)
        {
            return;
        }

        StartList(writer, prefix, ref started);
        StartExtension(writer, prefix, uri);
        XmlWriter xml = writer.Writer;
        xml.WriteStartElement("asvg", "svgBlip", Asvg);
        xml.WriteAttributeString("r", "embed", R, id);
        xml.WriteEndElement();
        writer.EndElement();
    }

    // The a14:imgProps extension of a layer (FR-FMT-054): the extension as the file wrote it while the effects are the ones that were read, with the relationship of the original
    // image in the part that is written; otherwise the records of the layer (ImageLayerMapping), whose original image the save must write, because a layer without one has
    // nothing to write.
    private static void WriteImageLayer(PptxXmlWriter writer, string prefix, string uri, ImageLayerInfo layer, IBlipWriteHost host, ref bool started)
    {
        if (layer.GetVerbatimXml() is { } verbatim)
        {
            StartList(writer, prefix, ref started);
            WriteImageLayerRaw(writer, verbatim, layer, host);
            return;
        }

        if (layer.Original is not { } original || host.AddImageRelationship(original, BlipImageRole.ImageLayer) is not { } id)
        {
            return;
        }

        StartList(writer, prefix, ref started);
        StartExtension(writer, prefix, uri);
        ImageLayerMapping.Write(writer, layer, id);
        writer.EndElement();
    }

    private static void StartExtension(PptxXmlWriter writer, string prefix, string uri)
    {
        writer.StartElement(prefix, PptxNames.Ext, s_extensionOrder);
        writer.WriteAttribute("uri", uri);
    }

    private static string GetUri(string element)
    {
        foreach (PptxExtensionRow row in PptxExtensions.Default.GetRows(PptxNames.DrawingMl, BlipName))
        {
            if (string.Equals(row.Element, element, StringComparison.Ordinal))
            {
                return row.Uri;
            }
        }

        throw new InvalidOperationException("The extension table of chapter 21 has no row for " + element + " under a:blip.");
    }

    // The a14:imgProps extension as read, with the r:embed of the first a14:imgLayer replaced by the relationship of the original image in the part that is written (SR-FMT-038,
    // spec 14 SR-IMG-016); every other identifier, as that of a further layer, names what it named when the extension was read (SR-IMG-017). A layer whose original did not resolve on read keeps the
    // identifier as read when the part that is written has it; an original that the save does not write loses the attribute.
    private static void WriteImageLayerRaw(PptxXmlWriter writer, string rawXml, ImageLayerInfo layer, IBlipWriteHost host)
    {
        ImmutableArray<RawRelationship> relationships = layer.Payload?.Relationships ?? [];
        bool isFirst = true;
        string text = rawXml;
        try
        {
            text = RawXmlRelationships.Rewrite(rawXml, attribute =>
            {
                if (isFirst && layer.Original is not null && attribute is { Attribute: "embed", Element: "imgLayer", ElementNamespace: A14 })
                {
                    isFirst = false;
                    return attribute.Id;
                }

                return RawXmlRelationships.GetNewId(attribute, relationships, host);
            });
        }
        catch (XmlException)
        {
            // Raw XML whose prefixes are not declared in it keeps its identifiers.
        }

        if (layer.Original is { } original)
        {
            text = RewriteLayerEmbed(text, host.AddImageRelationship(original, BlipImageRole.ImageLayer)) ?? text;
        }

        writer.Writer.WriteRaw(text);
    }

    /// <summary>Copies the raw XML of an <c>a14:imgProps</c> extension with the relationship of the first <c>a14:imgLayer@r:embed</c> replaced.</summary>
    /// <param name="rawXml">The extension as read.</param>
    /// <param name="id">The new identifier, or <see langword="null"/> to remove the attribute.</param>
    /// <returns>The rewritten XML, or <see langword="null"/> when the raw XML cannot be read on its own (a prefix that only an ancestor declared).</returns>
    internal static string? RewriteLayerEmbed(string rawXml, string? id)
    {
        try
        {
            var output = new StringBuilder(rawXml.Length + 16);
            using (var text = new StringReader(rawXml))
            using (var reader = XmlReader.Create(text, s_rawSettings))
            using (var copy = XmlWriter.Create(output, s_rawWriterSettings))
            {
                bool replaced = false;
                while (reader.Read())
                {
                    switch (reader.NodeType)
                    {
                        case XmlNodeType.Element:
                            bool isLayer = !replaced
                                && string.Equals(reader.LocalName, "imgLayer", StringComparison.Ordinal)
                                && string.Equals(reader.NamespaceURI, A14, StringComparison.Ordinal);
                            replaced |= isLayer;
                            CopyElement(reader, copy, isLayer, id);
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

            return output.ToString();
        }
        catch (XmlException)
        {
            return null;
        }
    }

    // Copies the start tag of an element with its attributes, the namespace declarations as written; on the layer element, r:embed takes the new identifier.
    private static void CopyElement(XmlReader reader, XmlWriter copy, bool isLayer, string? id)
    {
        bool isEmpty = reader.IsEmptyElement;
        copy.WriteStartElement(reader.Prefix, reader.LocalName, reader.NamespaceURI);
        bool wroteEmbed = false;
        if (reader.MoveToFirstAttribute())
        {
            do
            {
                if (isLayer && IsEmbed(reader))
                {
                    if (id is not null)
                    {
                        copy.WriteAttributeString(reader.Prefix, reader.LocalName, reader.NamespaceURI, id);
                    }

                    wroteEmbed = true;
                    continue;
                }

                copy.WriteAttributeString(reader.Prefix, reader.LocalName, reader.NamespaceURI, reader.Value);
            }
            while (reader.MoveToNextAttribute());

            _ = reader.MoveToElement();
        }

        if (isLayer && !wroteEmbed && id is not null)
        {
            copy.WriteAttributeString("r", "embed", R, id);
        }

        if (isEmpty)
        {
            copy.WriteEndElement();
        }
    }

    private static bool IsEmbed(XmlReader reader)
    {
        return string.Equals(reader.LocalName, "embed", StringComparison.Ordinal)
            && (string.Equals(reader.NamespaceURI, OoxmlNamespaces.RelationshipsTransitional, StringComparison.Ordinal)
                || string.Equals(reader.NamespaceURI, OoxmlNamespaces.RelationshipsStrict, StringComparison.Ordinal));
    }
}
