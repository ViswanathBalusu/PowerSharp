// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Pictures;

/// <summary>What kind of model content uses an image (spec 14 FR-IMG-047).</summary>
public enum ImageUsageKind
{
    /// <summary>The picture of a picture frame (<c>p:pic/p:blipFill</c>); <see cref="ImageUsage.Node"/> is the <see cref="PictureFrame"/>.</summary>
    Picture = 0,

    /// <summary>
    /// The picture fill of a shape's formatting (<c>p:spPr</c> or <c>p:grpSpPr</c> with <c>a:blipFill</c>); <see cref="ImageUsage.Node"/> is the shape, which
    /// for a picture frame is the fill behind its picture. For a table it is the background or the effects of the whole table (<c>a:tblPr</c>).
    /// </summary>
    ShapeFill = 1,

    /// <summary>The picture fill of a page background (<c>p:bg/p:bgPr</c>); <see cref="ImageUsage.Node"/> is the page.</summary>
    Background = 2,

    /// <summary>
    /// A relationship of preserved content that the model does not understand (for example VML <c>v:imagedata</c>, SR-IMG-043);
    /// <see cref="ImageUsage.Node"/> is the node that keeps the preserved content and <see cref="ImageUsage.RelationshipId"/> names the relationship.
    /// </summary>
    Preserved = 3,
}

/// <summary>Which image handle of a chapter 10 <c>Blip</c> refers to the image (spec 14 FR-IMG-070).</summary>
public enum ImageUsageRole
{
    /// <summary>The raster image, or the raster fallback of an SVG image (<c>a:blip@r:embed</c>, <c>Blip.Image</c>); also the role of a preserved relationship.</summary>
    Image = 0,

    /// <summary>The SVG image of the <c>asvg:svgBlip</c> extension (<c>Blip.SvgImage</c>).</summary>
    Svg = 1,

    /// <summary>The original image of the Office image layer (<c>a14:imgLayer@r:embed</c>, <c>ImageLayerInfo.Original</c>).</summary>
    LayerOriginal = 2,
}

/// <summary>
/// One use of an image of <see cref="ImageCollection"/>: a model node that references it through a chapter 10 <c>Blip</c>, or a relationship of preserved content
/// (spec 14 section 3.1 and FR-IMG-047). <see cref="PresentationImage.Usages"/> lists them in document order.
/// </summary>
/// <remarks>
/// A usage is a snapshot: it describes the model when <see cref="PresentationImage.Usages"/> was read and does not follow later edits. A node that holds an image in
/// several places (a picture frame whose blip has a raster image and an SVG image) has one usage per place.
/// </remarks>
/// <param name="Node">The node that references the image: the picture frame, the shape whose fill it is, the page whose background it is, or the node that keeps the preserved content.</param>
/// <param name="Kind">What kind of content uses the image.</param>
/// <param name="Role">Which handle of the blip refers to the image.</param>
/// <param name="RelationshipId">The relationship of preserved content (<see cref="ImageUsageKind.Preserved"/>), or <see langword="null"/> for a model usage.</param>
public sealed record ImageUsage(ModelNode Node, ImageUsageKind Kind, ImageUsageRole Role, string? RelationshipId = null);
