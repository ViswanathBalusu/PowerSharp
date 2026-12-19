// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Pictures;

/// <summary>
/// What a picture shows and where, after inheritance (spec 14 section 6.3, FR-IMG-150): the image, the crop, the fill mode, the geometry that masks the
/// image, the frame, the outline and the effects, each with the level that supplied it (FR-IMG-153). <see cref="PictureFrame.GetEffective"/> returns it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Two kinds of groups.</b> <see cref="Geometry"/> and <see cref="Transform"/> are common shape properties: a picture that is a placeholder takes one
/// that it does not declare from its layout placeholder, then from its master placeholder (FR-IMG-151). <see cref="Image"/>, <see cref="Link"/>,
/// <see cref="Crop"/> and <see cref="FillMode"/> belong to the picture (<c>p:blipFill</c>, ECMA-376 Part 1 §19.3.1.4) and never inherit
/// (FR-IMG-152): their level is <see cref="SourceLevel.Declared"/>, or <see cref="SourceLevel.BuiltInDefault"/> when the picture declares none.
/// </para>
/// <para>
/// <b>Outline and effects are the declared ones.</b> <see cref="Outline"/> and <see cref="Effects"/> are those of <see cref="PictureFrame.Format"/> as
/// the picture declares them. What a placeholder would inherit, the style of the picture (<c>p:style</c>) and the theme do not count yet; the resolution
/// of chapter 10 adds them (S10.05). Until then <see langword="null"/> at <see cref="SourceLevel.BuiltInDefault"/> means that the picture itself declares
/// none, not that it shows none.
/// </para>
/// <para>The object is an immutable snapshot of one version of the presentation and may be shared between threads.</para>
/// </remarks>
public sealed record EffectivePicture
{
    /// <summary>Initializes a snapshot.</summary>
    internal EffectivePicture()
    {
    }

    /// <summary>
    /// Gets the raster image of the picture, or the raster fallback of its SVG image (<c>a:blip@r:embed</c>), as in <see cref="PictureFrame.Image"/>;
    /// <see langword="null"/>, at <see cref="SourceLevel.BuiltInDefault"/>, when the picture has none.
    /// </summary>
    public EffectiveValue<ImageReference?> Image { get; internal init; }

    /// <summary>
    /// Gets the address of the linked image (<c>a:blip@r:link</c>); <see langword="null"/>, at <see cref="SourceLevel.BuiltInDefault"/>, when the picture is
    /// not linked. It is never fetched.
    /// </summary>
    public EffectiveValue<Uri?> Link { get; internal init; }

    /// <summary>
    /// Gets the crop (<c>a:srcRect</c>): the ratios of the image that are cut from each side, negative ones extending it. An image without a crop has
    /// <see cref="RelativeRect.None"/> at <see cref="SourceLevel.BuiltInDefault"/>.
    /// </summary>
    public EffectiveValue<RelativeRect> Crop { get; internal init; }

    /// <summary>
    /// Gets how the cropped image fills the frame (<c>a:stretch</c> or <c>a:tile</c>). A picture that declares neither stretches the image over the whole
    /// frame: a <see cref="StretchMode"/> with <see cref="RelativeRect.None"/>, at <see cref="SourceLevel.BuiltInDefault"/>.
    /// </summary>
    public EffectiveValue<PictureFillMode> FillMode { get; internal init; }

    /// <summary>
    /// Gets the geometry that masks the image (<c>a:prstGeom</c> or <c>a:custGeom</c>), as one unit with its adjust values: that of the picture, its layout
    /// placeholder or its master placeholder, else the preset <c>rect</c>.
    /// </summary>
    public EffectiveValue<ShapeGeometry> Geometry { get; internal init; }

    /// <summary>
    /// Gets the frame (<c>a:xfrm</c>), as <see cref="Shape.GetEffectiveFrame"/> returns it: each component from the picture, its layout placeholder or its
    /// master placeholder. When none of them declares an extent the frame has no size, which is reported as PS1415.
    /// </summary>
    public EffectiveValue<ShapeFrame> Transform { get; internal init; }

    /// <summary>
    /// Gets the outline that the picture declares (<c>a:ln</c>, ECMA-376 Part 1 §20.1.2.2.24), as one unit; <see langword="null"/>, at
    /// <see cref="SourceLevel.BuiltInDefault"/>, when it declares none. A member of the line that is <see langword="null"/> is not declared. A line whose
    /// fill is <see cref="Formatting.Fill.None"/> is an explicit "no line". See the remarks of the type for what is not resolved yet.
    /// </summary>
    public EffectiveValue<LineProperties?> Outline { get; internal init; }

    /// <summary>
    /// Gets the effects that the picture declares (<c>a:effectLst</c> or <c>a:effectDag</c>, ECMA-376 Part 1 §20.1.8.26 and §20.1.8.25), as one unit;
    /// <see langword="null"/>, at <see cref="SourceLevel.BuiltInDefault"/>, when it declares none. <see cref="EffectList.Empty"/> is an explicit "no
    /// effects". See the remarks of the type for what is not resolved yet.
    /// </summary>
    public EffectiveValue<EffectProperties?> Effects { get; internal init; }
}
