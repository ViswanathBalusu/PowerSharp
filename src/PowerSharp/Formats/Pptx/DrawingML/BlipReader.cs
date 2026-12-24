// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.DrawingML;

/// <summary>
/// What the reader of a blip needs from the part that holds it: its relationships and the image handles that they lead to (spec 10 SR-FMT-031, SR-FMT-033, spec 14
/// FR-IMG-070). The part reader implements it over the relationships of the part and the image collection or binary-part registrar of the load.
/// </summary>
internal interface IBlipReadHost
{
    /// <summary>Gets a relationship of the part that is being read.</summary>
    /// <param name="id">The <c>r:embed</c> or <c>r:link</c> value, as written.</param>
    /// <returns>The relationship, or <see langword="null"/> when the part has none with that identifier, which includes a relationship that the load dropped (PS2104).</returns>
    Relationship? GetRelationship(string id);

    /// <summary>Gets the handle of the image that an internal relationship leads to.</summary>
    /// <param name="relationship">The relationship of an <c>r:embed</c>.</param>
    /// <param name="image">The handle when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the relationship leads to an image part of the package.</returns>
    bool TryGetImage(Relationship relationship, out ImageReference image);

    /// <summary>Gets the diagnostic for an <c>r:embed</c> or <c>r:link</c> that leads nowhere: PS1003 of chapter 10 unless the host reports the code of its own chapter.</summary>
    DiagnosticDescriptor MissingImageDescriptor => DiagnosticDescriptors.MissingOrBrokenImageRelationship;

    /// <summary>
    /// Records that preserved content of a node refers to an image, so that the image counts as used (spec 14 FR-IMG-047, SR-IMG-043). A host without an image collection does nothing.
    /// </summary>
    /// <param name="image">The handle of the image.</param>
    /// <param name="owner">The node that keeps the preserved content.</param>
    /// <param name="relationshipId">The relationship identifier in the preserved content.</param>
    void RecordPreservedImage(ImageReference image, ModelNode owner, string relationshipId)
    {
    }

    /// <summary>Gets a value indicating whether the host stands for a part. The kept content of a read without one keeps its identifiers as they are, because nobody knows what they led to.</summary>
    bool HasRelationships => true;

    /// <summary>Takes notice of an image that only the kept content being read refers to (<see cref="KeptImageReadHost"/>).</summary>
    /// <param name="image">The handle of the image.</param>
    /// <param name="relationshipId">The relationship identifier in the kept content.</param>
    void OnKeptImage(ImageReference image, string relationshipId)
    {
    }
}

/// <summary>
/// The blip host of one part, over the relationships of that part and a function that gives the image handle of a part of the package (for example through the
/// binary-part registrar or the image collection of chapter 14). A host belongs to one part and one thread.
/// </summary>
internal sealed class RelationshipBlipHost : IBlipReadHost
{
    private readonly RelationshipCollection _relationships;
    private readonly Func<PartName, ImageReference?> _resolveImage;
    private readonly Action<ImageReference, ModelNode, string>? _recordPreserved;

    /// <summary>Initializes the host of one part.</summary>
    /// <param name="relationships">The relationships of the part that holds the blips.</param>
    /// <param name="resolveImage">Gives the handle of the image that a part holds, or <see langword="null"/> when the part is not an image part of the package.</param>
    /// <param name="missingImage">The diagnostic for a relationship that leads nowhere, or <see langword="null"/> for PS1003.</param>
    /// <param name="recordPreserved">Takes the images that preserved content refers to (<see cref="IBlipReadHost.RecordPreservedImage"/>), or <see langword="null"/> when nobody counts them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="relationships"/> or <paramref name="resolveImage"/> is <see langword="null"/>.</exception>
    public RelationshipBlipHost(
        RelationshipCollection relationships,
        Func<PartName, ImageReference?> resolveImage,
        DiagnosticDescriptor? missingImage = null,
        Action<ImageReference, ModelNode, string>? recordPreserved = null)
    {
        ArgumentNullException.ThrowIfNull(relationships);
        ArgumentNullException.ThrowIfNull(resolveImage);
        _relationships = relationships;
        _resolveImage = resolveImage;
        _recordPreserved = recordPreserved;
        MissingImageDescriptor = missingImage ?? DiagnosticDescriptors.MissingOrBrokenImageRelationship;
    }

    /// <inheritdoc/>
    public DiagnosticDescriptor MissingImageDescriptor { get; }

    /// <summary>Gets what gives a relationship its present target, or <see langword="null"/> when it is the one of the package (<see cref="Presentation.WithReplacedTarget"/>).</summary>
    public Func<Relationship, Relationship>? ReplaceTarget { get; init; }

    /// <inheritdoc/>
    public Relationship? GetRelationship(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return _relationships.GetById(id) is not { } relationship ? null : ReplaceTarget is null ? relationship : ReplaceTarget(relationship);
    }

    /// <inheritdoc/>
    public bool TryGetImage(Relationship relationship, out ImageReference image)
    {
        ArgumentNullException.ThrowIfNull(relationship);
        image = default;
        if (relationship.TargetMode != TargetMode.Internal || relationship.ResolvedTarget is not { } part || _resolveImage(part) is not { IsDefault: false } found)
        {
            return false;
        }

        image = found;
        return true;
    }

    /// <inheritdoc/>
    public void RecordPreservedImage(ImageReference image, ModelNode owner, string relationshipId)
    {
        _recordPreserved?.Invoke(image, owner, relationshipId);
    }
}

/// <summary>What an <c>ext</c> element of <c>a:blip/a:extLst</c> was mapped to (SR-FMT-033).</summary>
internal enum BlipExtensionKind
{
    /// <summary>An extension that no member of <see cref="Blip"/> holds; the writer writes <see cref="BlipExtension.RawXml"/> with its relationships remapped (spec 14 SR-IMG-017).</summary>
    Preserved = 0,

    /// <summary><c>a14:useLocalDpi</c>, mapped to <see cref="Blip.UseLocalDpi"/>.</summary>
    UseLocalDpi,

    /// <summary>
    /// <c>a14:imgProps</c>, mapped to <see cref="Blip.ImageLayer"/> by <see cref="ImageLayerMapping"/>: the original image and the picture corrections and artistic effects. The layer holds the
    /// extension verbatim, which the writer gives back with the relationship of <c>a14:imgLayer@r:embed</c> remapped while the effects are the ones that were read.
    /// </summary>
    ImageLayer,

    /// <summary><c>asvg:svgBlip</c>, mapped to <see cref="Blip.SvgImage"/>.</summary>
    SvgBlip,
}

/// <summary>One <c>ext</c> element of <c>a:blip/a:extLst</c> in file order.</summary>
/// <param name="Kind">What the extension was mapped to.</param>
/// <param name="Uri">The <c>uri</c> attribute as written, or <see langword="null"/> when the element has none.</param>
/// <param name="RawXml">The <c>ext</c> element as the raw XML of the file.</param>
internal readonly record struct BlipExtension(BlipExtensionKind Kind, string? Uri, string RawXml)
{
    /// <summary>
    /// Gets what the relationship identifiers inside <see cref="RawXml"/> led to, in document order, so that the writer can replace them (spec 14 SR-IMG-017). It is filled for a preserved
    /// extension, and for <c>asvg:svgBlip</c> only when that element has an <c>r:link</c>, which no member of <see cref="Blip"/> holds (SR-IMG-014).
    /// </summary>
    public ImmutableArray<RawRelationship> Relationships { get; init; } = [];
}

/// <summary>
/// What a <see cref="Blip"/> cannot hold of an <c>a:blip</c> (SR-FMT-032, SR-FMT-033, SR-FMT-111): the children that no member maps yet, the extensions in file order
/// with what each was mapped to, and the relationship identifiers that did not resolve, so that the writer keeps the attribute (spec 14 T14.01.05).
/// </summary>
internal sealed class BlipReadDetails
{
    /// <summary>Initializes the details.</summary>
    /// <param name="children">The children of <c>a:blip</c> that no member maps, as raw XML in document order, each with the number of image effects that preceded it.</param>
    /// <param name="extensions">The <c>ext</c> elements of <c>a:extLst</c> in file order.</param>
    /// <param name="danglingEmbedId">The <c>r:embed</c> value when it did not lead to an image, or <see langword="null"/>.</param>
    /// <param name="danglingLinkId">The <c>r:link</c> value when it did not lead to a link, or <see langword="null"/>.</param>
    /// <param name="effectDetails">What the image effects of <see cref="Blip.Effects"/> cannot hold, one entry for each effect that has something to keep.</param>
    public BlipReadDetails(
        ImmutableArray<BlipPreservedChild> children,
        ImmutableArray<BlipExtension> extensions,
        string? danglingEmbedId,
        string? danglingLinkId,
        ImmutableArray<BlipEffectDetails> effectDetails = default)
    {
        Children = children.IsDefault ? [] : children;
        Extensions = extensions.IsDefault ? [] : extensions;
        DanglingEmbedId = danglingEmbedId;
        DanglingLinkId = danglingLinkId;
        EffectDetails = effectDetails.IsDefault ? [] : effectDetails;
    }

    /// <summary>
    /// Gets the children of <c>a:blip</c> that no member of <see cref="Blip"/> maps, as raw XML in document order with the number of image effects that preceded each: an
    /// <c>a:extLst</c> after the first, an unknown element, and the image effects beyond <c>ResourceLimits.MaxImageEffectsPerBlip</c> (SR-FMT-032). The writer puts them among the image effects where
    /// they stood, before <c>a:extLst</c>, where the schema has the effects.
    /// </summary>
    public ImmutableArray<BlipPreservedChild> Children { get; }

    /// <summary>Gets what the image effects of <see cref="Blip.Effects"/> cannot hold, found by the reference of the effect record (<see cref="BlipEffectDetails.Effect"/>).</summary>
    public ImmutableArray<BlipEffectDetails> EffectDetails { get; }

    /// <summary>Gets the <c>ext</c> elements of <c>a:blip/a:extLst</c> in file order, mapped and preserved ones together (FR-PPTX-104).</summary>
    public ImmutableArray<BlipExtension> Extensions { get; }

    /// <summary>Gets the <c>r:embed</c> value as written when it did not lead to an image (PS1003), empty included, or <see langword="null"/>.</summary>
    public string? DanglingEmbedId { get; }

    /// <summary>Gets the <c>r:link</c> value as written when it did not lead to a link (PS1003), empty included, or <see langword="null"/>.</summary>
    public string? DanglingLinkId { get; }

    /// <summary>Lists the images that only the preserved content of the blip refers to, with the identifier that names each there (spec 14 FR-IMG-047).</summary>
    /// <returns>The images in document order.</returns>
    public IEnumerable<(ImageReference Image, string RelationshipId)> ListPreservedImages()
    {
        foreach (BlipPreservedChild child in Children)
        {
            foreach (RawRelationship relationship in child.Relationships)
            {
                if (relationship.Image is { } image)
                {
                    yield return (image, relationship.Id);
                }
            }
        }

        foreach (BlipExtension extension in Extensions)
        {
            if (extension.Kind != BlipExtensionKind.Preserved)
            {
                continue;
            }

            foreach (RawRelationship relationship in extension.Relationships)
            {
                if (relationship.Image is { } image)
                {
                    yield return (image, relationship.Id);
                }
            }
        }
    }

    /// <summary>Gives the details with other images behind the relationships of the preserved content, after the images of the presentation were replaced (spec 14 FR-IMG-049).</summary>
    /// <param name="map">Gives the image to write for a relationship identifier and the image that it led to.</param>
    /// <returns>The details; this object when <see cref="ListPreservedImages"/> gives nothing or no image changes.</returns>
    public BlipReadDetails WithPreservedImages(Func<string, ImageReference, ImageReference> map)
    {
        bool changed = false;
        var children = Children.ToBuilder();
        for (int i = 0; i < children.Count; i++)
        {
            children[i] = children[i] with { Relationships = Map(children[i].Relationships, map, ref changed) };
        }

        var extensions = Extensions.ToBuilder();
        for (int i = 0; i < extensions.Count; i++)
        {
            if (extensions[i].Kind == BlipExtensionKind.Preserved)
            {
                extensions[i] = extensions[i] with { Relationships = Map(extensions[i].Relationships, map, ref changed) };
            }
        }

        return changed ? new BlipReadDetails(children.ToImmutable(), extensions.ToImmutable(), DanglingEmbedId, DanglingLinkId, EffectDetails) : this;
    }

    private static ImmutableArray<RawRelationship> Map(ImmutableArray<RawRelationship> relationships, Func<string, ImageReference, ImageReference> map, ref bool changed)
    {
        ImmutableArray<RawRelationship>.Builder? mapped = null;
        for (int i = 0; i < relationships.Length; i++)
        {
            if (relationships[i].Image is { } image && map(relationships[i].Id, image) is var current && current != image)
            {
                mapped ??= relationships.ToBuilder();
                mapped[i] = relationships[i] with { Image = current };
                changed = true;
            }
        }

        return mapped?.ToImmutable() ?? relationships;
    }

    /// <summary>Gets a value indicating whether the <see cref="Blip"/> holds the element completely.</summary>
    public bool IsEmpty => Children.IsEmpty && Extensions.IsEmpty && DanglingEmbedId is null && DanglingLinkId is null && EffectDetails.IsEmpty;
}

/// <summary>
/// Reads <c>CT_BlipFillProperties</c> (<c>a:blipFill</c> of a fill choice and <c>p:blipFill</c> of a picture) into a <see cref="PictureFill"/>, and <c>a:blip</c> into a
/// <see cref="Blip"/> whose relationships resolve to image handles (spec 10 section 5.4, SR-FMT-030, SR-FMT-031, SR-FMT-033 to SR-FMT-037, IR-FMT-008).
/// </summary>
/// <remarks>
/// <para>
/// <b>Picture fill.</b> <c>dpi</c> (<c>xsd:unsignedInt</c>, clamped into 0 to <see cref="int.MaxValue"/> with PS1007) and <c>rotWithShape</c> map with absent kept as
/// <see langword="null"/>; then <c>a:blip</c> (absent: a blip without an image), <c>a:srcRect</c> (absent <see langword="null"/>, members 0 when absent), and the first
/// of <c>a:tile</c> or <c>a:stretch</c> (SR-FMT-030, SR-FMT-034). <c>a:stretch</c> maps to <see cref="StretchMode"/> with its <c>a:fillRect</c> or
/// <see langword="null"/> (SR-FMT-035). <c>a:tile</c> maps <c>tx</c>, <c>ty</c> (<c>ST_Coordinate</c>, default 0), <c>sx</c>, <c>sy</c> (<c>ST_Percentage</c>, default
/// 100,000), <c>flip</c> (default <c>none</c>) and <c>algn</c> (default <c>tl</c>) to <see cref="TileMode"/> (SR-FMT-036); the written ones are recorded in
/// <see cref="FillReadDetails.DeclaredAttributes"/>, and a flip or alignment token outside its type reads as the default with PS1002 and is kept. Neither element keeps
/// <see cref="PictureFill.Mode"/> <see langword="null"/> (SR-FMT-037).
/// </para>
/// <para>
/// <b>Blip.</b> <c>r:embed</c> resolves through <see cref="IBlipReadHost"/> to the <see cref="ImageReference"/> of an image part and <c>r:link</c> to the target of its
/// relationship as a <see cref="Uri"/> (SR-FMT-031); an identifier that leads nowhere is reported with <see cref="IBlipReadHost.MissingImageDescriptor"/> (PS1003 by default) and kept in <see cref="BlipReadDetails"/>. <c>cstate</c>
/// maps to <see cref="BlipCompression"/>; absent stays <see langword="null"/>, and a token outside the type reads as <see langword="null"/> with PS1002 and is kept in
/// <see cref="FillReadDetails.UnknownTokens"/> under <c>blip@cstate</c> (spec 10 section 13 question 15). The image effect children map to <see cref="Blip.Effects"/> in document order
/// through <see cref="BlipEffectMapping"/> (SR-FMT-032, SR-FMT-080 to SR-FMT-088); more than <c>ResourceLimits.MaxImageEffectsPerBlip</c> are kept as raw XML in
/// <see cref="BlipReadDetails.Children"/> with PS1011, and so is every other child that is not <c>a:extLst</c>, where it stood among the effects.
/// </para>
/// <para>
/// <b>Extensions.</b> Each <c>ext</c> of <c>a:extLst</c> is read as the raw XML of the file, so that the processed view never moves into the Office namespaces, and is
/// identified by its URI through the extension table of chapter 21 (<see cref="PptxExtensions.Default"/>, ignoring case and braces): <c>asvg:svgBlip@r:embed</c> maps to
/// <see cref="Blip.SvgImage"/>, <c>a14:imgProps</c> to <see cref="Blip.ImageLayer"/> through <see cref="ImageLayerMapping"/> (the original image of <c>a14:imgLayer@r:embed</c>, the corrections and artistic effects, and the extension verbatim), and <c>a14:useLocalDpi@val</c>
/// (<c>xsd:boolean</c>, absent true) to <see cref="Blip.UseLocalDpi"/> (SR-FMT-033). The first extension of each kind is mapped; an extension whose content cannot be
/// mapped (its relationship leads nowhere, with PS1003, or its value is not a boolean), a repeated one and every other extension is preserved, with what the relationship identifiers
/// inside it lead to (<see cref="BlipExtension.Relationships"/>, spec 14 SR-IMG-017), so that the writer can replace them. More than
/// <c>MaxExtensionsPerList</c> extensions are dropped, and so is a child of the list that is not an <c>a:ext</c>.
/// </para>
/// </remarks>
internal static class BlipReader
{
    private const string BlipFillName = "blipFill";
    private const string BlipName = "blip";
    private const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";
    private const string Asvg = "http://schemas.microsoft.com/office/drawing/2016/SVG/main";
    private const string UseLocalDpiElement = "a14:useLocalDpi";
    private const string ImagePropertiesElement = "a14:imgProps";
    private const string SvgBlipElement = "asvg:svgBlip";

    // Wide enough that the value reader clamps nothing and the clamp of this reader reports PS1007.
    private const long WideRange = 1L << 40;

    // The raw XML of an extension is well-formed, was read under the limits of the part and has no document type declaration.
    private static readonly XmlReaderSettings s_rawSettings = new()
    {
        ConformanceLevel = ConformanceLevel.Fragment,
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        IgnoreWhitespace = true,
    };

    /// <summary>Reads the <c>a:blipFill</c> or <c>p:blipFill</c> element that the reader is on (SR-FMT-030).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the element. On return it is on the end tag of the element, or on its start tag when the element is empty.</param>
    /// <param name="host">The part that holds the element, for its image relationships.</param>
    /// <returns>The picture fill and what its records cannot hold.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="reader"/> or <paramref name="host"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of a <c>blipFill</c> element of DrawingML or PresentationML.</exception>
    public static FillReadResult ReadBlipFill(PptxReadContext context, PptxPartReader reader, IBlipReadHost host)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(host);
        _ = reader.MoveToElement();
        if (reader.NodeType != XmlNodeType.Element
            || !string.Equals(reader.LocalName, BlipFillName, StringComparison.Ordinal)
            || !(string.Equals(reader.NamespaceURI, PptxNames.DrawingMl, StringComparison.Ordinal) || string.Equals(reader.NamespaceURI, PptxNames.PresentationMl, StringComparison.Ordinal)))
        {
            throw new ArgumentException("The reader must be on the start tag of an a:blipFill or p:blipFill element.", nameof(reader));
        }

        var details = new FillReadDetails.Builder { Host = host };
        PictureFill fill = ReadBlipFillCore(context, reader, new PptxValueReader(context, reader), host, details);
        return new FillReadResult(fill, details.Build());
    }

    /// <summary>Reads the <c>CT_BlipFillProperties</c> element that the reader is on; see <see cref="ReadBlipFill"/>.</summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader, on the start tag of the element.</param>
    /// <param name="values">The value reader of <paramref name="reader"/>.</param>
    /// <param name="host">The part that holds the element.</param>
    /// <param name="details">The details of the fill.</param>
    /// <returns>The picture fill.</returns>
    internal static PictureFill ReadBlipFillCore(PptxReadContext context, PptxPartReader reader, PptxValueReader values, IBlipReadHost host, FillReadDetails.Builder details)
    {
        int? dpi = ReadDpi(context, reader, values);
        bool? rotateWithShape = values.TryReadBoolean("rotWithShape", out bool rotate) ? rotate : null;

        Blip? blip = null;
        RelativeRect? sourceRect = null;
        PictureFillMode? mode = null;
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (FillReader.NextChild(reader, depth))
            {
                if (TextReadSupport.IsDrawingMl(reader))
                {
                    switch (reader.LocalName)
                    {
                        case BlipName when blip is null:
                            blip = ReadBlip(context, reader, values, host, details);
                            continue;
                        case "srcRect" when sourceRect is null:
                            sourceRect = FillReader.ReadRelativeRect(reader, values, details);
                            continue;
                        case "stretch" when mode is null:
                            mode = ReadStretch(reader, values, details);
                            continue;
                        case "tile" when mode is null:
                            mode = ReadTile(context, reader, values, details);
                            continue;
                        default:
                            break;
                    }
                }

                FillReader.Preserve(reader, details, BlipFillName);
            }
        }

        return new PictureFill(blip ?? new Blip(), sourceRect, mode, dpi, rotateWithShape);
    }

    // dpi is xsd:unsignedInt; the model holds an int, so a value outside 0 to int.MaxValue is clamped with PS1007.
    private static int? ReadDpi(PptxReadContext context, PptxPartReader reader, PptxValueReader values)
    {
        if (!values.TryReadInteger("dpi", -WideRange, WideRange, out long dpi))
        {
            return null;
        }

        if (dpi is < 0 or > int.MaxValue)
        {
            FillReader.ReportClamped(context, reader, "dpi");
            return (int)Math.Clamp(dpi, 0, int.MaxValue);
        }

        return (int)dpi;
    }

    private static StretchMode ReadStretch(PptxPartReader reader, PptxValueReader values, FillReadDetails.Builder details)
    {
        RelativeRect? fillRect = null;
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (FillReader.NextChild(reader, depth))
            {
                if (fillRect is null && TextReadSupport.IsDrawingMl(reader, "fillRect"))
                {
                    fillRect = FillReader.ReadRelativeRect(reader, values, details);
                }
                else
                {
                    FillReader.Preserve(reader, details, "stretch");
                }
            }
        }

        return new StretchMode(fillRect);
    }

    private static TileMode ReadTile(PptxReadContext context, PptxPartReader reader, PptxValueReader values, FillReadDetails.Builder details)
    {
        Length offsetX = ReadOffset(reader, values, details, "tx");
        Length offsetY = ReadOffset(reader, values, details, "ty");
        Ratio scaleX = ReadScale(reader, values, details, "sx");
        Ratio scaleY = ReadScale(reader, values, details, "sy");
        TileFlip flip = FillReader.ReadTileFlip(context, reader, details);
        RectAlignment alignment = ReadAlignment(context, reader, details);
        FillReader.PreserveChildren(reader, details);
        return new TileMode(offsetX, offsetY, scaleX, scaleY, flip, alignment);
    }

    private static Length ReadOffset(PptxPartReader reader, PptxValueReader values, FillReadDetails.Builder details, string attribute)
    {
        if (reader.GetAttribute(attribute) is null)
        {
            return Length.Zero;
        }

        details.AddDeclared(string.Concat("tile@", attribute));
        return values.TryReadCoordinate(attribute, CoordinateType.Coordinate, out Length value) ? value : Length.Zero;
    }

    private static Ratio ReadScale(PptxPartReader reader, PptxValueReader values, FillReadDetails.Builder details, string attribute)
    {
        if (reader.GetAttribute(attribute) is null)
        {
            return Ratio.One;
        }

        details.AddDeclared(string.Concat("tile@", attribute));
        return values.TryReadPercentage(attribute, PercentageType.Percentage, out Ratio value) ? value : Ratio.One;
    }

    // ST_RectAlignment: absent is tl; a token outside the type is tl with PS1002, and kept.
    private static RectAlignment ReadAlignment(PptxReadContext context, PptxPartReader reader, FillReadDetails.Builder details)
    {
        string? token = reader.GetAttribute("algn");
        if (token is null)
        {
            return RectAlignment.TopLeft;
        }

        details.AddDeclared("tile@algn");
        RectAlignment? alignment = token switch
        {
            "tl" => RectAlignment.TopLeft,
            "t" => RectAlignment.Top,
            "tr" => RectAlignment.TopRight,
            "l" => RectAlignment.Left,
            "ctr" => RectAlignment.Center,
            "r" => RectAlignment.Right,
            "bl" => RectAlignment.BottomLeft,
            "b" => RectAlignment.Bottom,
            "br" => RectAlignment.BottomRight,
            _ => null,
        };

        if (alignment is { } known)
        {
            return known;
        }

        FillReader.ReportUnknownToken(context, reader, "algn");
        details.AddUnknownToken("tile@algn", token);
        return RectAlignment.TopLeft;
    }

    // ---- a:blip ----------------------------------------------------------------------------------------------------------------------------

    internal static Blip ReadBlip(PptxReadContext context, PptxPartReader reader, PptxValueReader values, IBlipReadHost host, FillReadDetails.Builder details)
    {
        string? embedId = reader.GetAttribute("embed", PptxNames.Relationships);
        string? linkId = reader.GetAttribute("link", PptxNames.Relationships);
        BlipCompression? compression = ReadCompression(context, reader, details);
        ImageReference? image = ResolveImage(reader, host, embedId);
        Uri? link = ResolveLink(reader, host, linkId);
        var content = new BlipContent();

        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            bool hasExtensions = false;
            while (FillReader.NextChild(reader, depth))
            {
                if (!hasExtensions && TextReadSupport.IsDrawingMl(reader, PptxNames.ExtLst))
                {
                    hasExtensions = true;
                    ReadExtensions(context, reader, values, host, content);
                    continue;
                }

                if (BlipEffectMapping.IsEffect(reader))
                {
                    if (content.Effects.Count < context.Scope.Limits.MaxImageEffectsPerBlip)
                    {
                        content.Effects.Add(BlipEffectMapping.Read(context, reader, values, host, out BlipEffectDetails? effectDetails));
                        if (effectDetails is not null)
                        {
                            (content.EffectDetails ??= ImmutableArray.CreateBuilder<BlipEffectDetails>()).Add(effectDetails);
                        }

                        continue;
                    }

                    // The extra effects are preserved, not applied (spec 10 section 8).
                    context.Scope.Diagnostics.Report(
                        DiagnosticDescriptors.ImageEffectCombinationApproximatedOrSkipped,
                        reader.CurrentLocation(),
                        default,
                        "blip-effects");
                }

                // An element that no member maps, kept where it stood among the image effects (SR-FMT-032).
                string child = reader.ReadRawElement(out _);
                (content.Children ??= ImmutableArray.CreateBuilder<BlipPreservedChild>()).Add(
                    new BlipPreservedChild(content.Effects.Count, child) { Relationships = RawXmlRelationships.Capture(child, host) });
            }
        }

        details.Blip = new BlipReadDetails(
            content.Children?.ToImmutable() ?? [],
            content.Extensions?.ToImmutable() ?? [],
            image is null && embedId is not null ? embedId : null,
            link is null && linkId is not null ? linkId : null,
            content.EffectDetails?.ToImmutable() ?? []);

        return new Blip(image, link, compression, content.Effects, content.SvgImage, content.ImageLayer, content.UseLocalDpi);
    }

    private static BlipCompression? ReadCompression(PptxReadContext context, PptxPartReader reader, FillReadDetails.Builder details)
    {
        string? token = reader.GetAttribute("cstate");
        if (token is null)
        {
            return null;
        }

        BlipCompression? compression = token switch
        {
            "none" => BlipCompression.None,
            "email" => BlipCompression.Email,
            "screen" => BlipCompression.Screen,
            "print" => BlipCompression.Print,
            "hqprint" => BlipCompression.HighQualityPrint,
            _ => null,
        };

        if (compression is null)
        {
            FillReader.ReportUnknownToken(context, reader, "cstate");
            details.AddUnknownToken("blip@cstate", token);
        }

        return compression;
    }

    // An r:embed: the handle of the image part its internal relationship leads to; an identifier that leads nowhere, empty included, is PS1003.
    private static ImageReference? ResolveImage(PptxPartReader reader, IBlipReadHost host, string? id)
    {
        if (id is null)
        {
            return null;
        }

        if (id.Length > 0 && host.GetRelationship(id) is { } relationship && host.TryGetImage(relationship, out ImageReference image))
        {
            return image;
        }

        reader.Report(host.MissingImageDescriptor, default, "blip-embed:" + id);
        return null;
    }

    // An r:link: the target of its relationship as written, as a URI reference; a linked image is never fetched here (FR-FMT-058).
    private static Uri? ResolveLink(PptxPartReader reader, IBlipReadHost host, string? id)
    {
        if (id is null)
        {
            return null;
        }

        if (id.Length > 0
            && host.GetRelationship(id) is { } relationship
            && Uri.TryCreate(relationship.Target, UriKind.RelativeOrAbsolute, out Uri? link))
        {
            return link;
        }

        reader.Report(host.MissingImageDescriptor, default, "blip-link:" + id);
        return null;
    }

    private static void ReadExtensions(PptxReadContext context, PptxPartReader reader, PptxValueReader values, IBlipReadHost host, BlipContent content)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        long limit = context.Scope.Limits.MaxExtensionsPerList;
        int count = 0;
        int depth = reader.Depth;
        while (FillReader.NextChild(reader, depth))
        {
            bool isExtension = TextReadSupport.IsDrawingMl(reader, PptxNames.Ext);
            string? uri = isExtension ? reader.GetAttribute("uri") : null;

            // The raw XML of the input: the processed view does not move into the Office namespaces, which the reader may not understand (PS0653).
            string xml = reader.ReadRawElement(out _);
            if (!isExtension || count >= limit)
            {
                continue;
            }

            count++;
            BlipExtensionKind kind = MapExtension(reader, values, host, content, uri, xml, out string? svgId);
            ImmutableArray<RawRelationship> relationships = kind == BlipExtensionKind.Preserved || svgId is not null ? RawXmlRelationships.Capture(xml, host, svgId) : [];
            (content.Extensions ??= ImmutableArray.CreateBuilder<BlipExtension>()).Add(new BlipExtension(kind, uri, xml) { Relationships = relationships });

            // The link of a linked SVG picture stays in the text, and no list of links has it (FR-DIA-244).
            if (context.UnlistedLinkKept is { } unlisted && relationships.Any(static relationship => relationship.Link is not null || relationship.Other is { TargetMode: TargetMode.External }))
            {
                unlisted();
            }
        }
    }

    // Maps one extension to the member its URI names, when that member is not taken yet and the content can be mapped; otherwise the extension is preserved. The identifier of an SVG image is given
    // when the extension has a link too, which keeps its text.
    private static BlipExtensionKind MapExtension(
        PptxPartReader reader,
        PptxValueReader values,
        IBlipReadHost host,
        BlipContent content,
        string? uri,
        string xml,
        out string? svgId)
    {
        svgId = null;
        if (uri is null || !PptxExtensions.Default.TryGet(PptxNames.DrawingMl, BlipName, uri, out PptxExtensionRow? row))
        {
            return BlipExtensionKind.Preserved;
        }

        switch (row.Element)
        {
            case UseLocalDpiElement when content.UseLocalDpi is null:
                if (FindElement(xml, A14, "useLocalDpi") is { } dpiElement)
                {
                    // CT_UseLocalDpi: val is an xsd:boolean whose default is true ([MS-ODRAWXML] 2.3.1.13).
                    if (dpiElement.Value is null)
                    {
                        content.UseLocalDpi = true;
                        return BlipExtensionKind.UseLocalDpi;
                    }

                    if (values.TryParseBoolean(dpiElement.Value, "val", out bool useLocalDpi))
                    {
                        content.UseLocalDpi = useLocalDpi;
                        return BlipExtensionKind.UseLocalDpi;
                    }
                }

                break;
            case ImagePropertiesElement when content.ImageLayer is null:
                string? original = null;
                if (ImageLayerMapping.Read(reader, values, xml, embed => ResolveImage(reader, host, original = embed)) is { } layer)
                {
                    content.ImageLayer = layer.Payload is { } payload
                        ? layer with { Payload = payload with { Relationships = RawXmlRelationships.Capture(xml, host, original) } }
                        : layer;
                    return BlipExtensionKind.ImageLayer;
                }

                break;
            case SvgBlipElement when content.SvgImage is null:
                if (FindElement(xml, Asvg, "svgBlip") is { } svg)
                {
                    if (svg.Embed is null && svg.Link is not null)
                    {
                        // A linked SVG image: no member holds the link, and no embedded image is missing (SR-IMG-014).
                        return BlipExtensionKind.Preserved;
                    }

                    if (ResolveImage(reader, host, svg.Embed ?? string.Empty) is { } svgImage)
                    {
                        content.SvgImage = svgImage;
                        svgId = svg.Link is not null ? svg.Embed : null;
                        return BlipExtensionKind.SvgBlip;
                    }
                }

                break;
            default:
                break;
        }

        return BlipExtensionKind.Preserved;
    }

    // The first element of a name in the raw XML of an extension, with its r:embed, r:link and val attributes; null when there is none or the XML cannot be read.
    private static FoundElement? FindElement(string xml, string namespaceUri, string localName)
    {
        try
        {
            using var text = new StringReader(xml);
            using var parsed = XmlReader.Create(text, s_rawSettings);
            while (parsed.Read())
            {
                if (parsed.NodeType == XmlNodeType.Element
                    && string.Equals(parsed.LocalName, localName, StringComparison.Ordinal)
                    && string.Equals(parsed.NamespaceURI, namespaceUri, StringComparison.Ordinal))
                {
                    string? embed = parsed.GetAttribute("embed", OoxmlNamespaces.RelationshipsTransitional)
                        ?? parsed.GetAttribute("embed", OoxmlNamespaces.RelationshipsStrict);
                    string? link = parsed.GetAttribute("link", OoxmlNamespaces.RelationshipsTransitional)
                        ?? parsed.GetAttribute("link", OoxmlNamespaces.RelationshipsStrict);
                    return new FoundElement(embed, link, parsed.GetAttribute("val"));
                }
            }
        }
        catch (XmlException)
        {
            // Raw XML whose prefixes are not declared in it cannot be looked into; the extension is preserved as it is.
        }

        return null;
    }

    // The attributes of an element found in the raw XML of an extension.
    private readonly record struct FoundElement(string? Embed, string? Link, string? Value);

    // What the children of one a:blip gave.
    private sealed class BlipContent
    {
        public ImmutableArray<BlipPreservedChild>.Builder? Children { get; set; }

        public List<ImageEffect> Effects { get; } = [];

        public ImmutableArray<BlipEffectDetails>.Builder? EffectDetails { get; set; }

        public ImmutableArray<BlipExtension>.Builder? Extensions { get; set; }

        public ImageReference? SvgImage { get; set; }

        public ImageLayerInfo? ImageLayer { get; set; }

        public bool? UseLocalDpi { get; set; }
    }
}
