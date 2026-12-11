// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Animation;

#pragma warning disable CA1711 // The name is the one of spec 20 sections 3.5 and 3.10 and FR-ANI-061; the type is an attribute of an animation, not a System.Attribute.

/// <summary>
/// The name of an attribute that a behavior animates (<c>p:attrNameLst/p:attrName</c>, spec 20 sections 3.5 and 3.10, FR-ANI-061,
/// SR-ANI-061): one of the well-known names of the schema vocabulary, which are static members of this type, or any other non-empty
/// string, which is kept as a custom attribute.
/// </summary>
/// <remarks>
/// <para>
/// A name is the exact text of the file. Two attributes are equal when their names are equal in an ordinal comparison: the names are
/// case-sensitive, as PowerPoint writes them (<c>ScaleX</c> is a well-known name, <c>scalex</c> is a custom one). The static member
/// of a well-known name has the name with the first letter of every part that is separated by <c>.</c> or <c>_</c> in upper case and
/// the separators removed: <c>ppt_x</c> is <see cref="PptX"/> and <c>style.fontSize</c> is <see cref="StyleFontSize"/>. The one
/// exception is <c>fillcolor</c>, which would differ from <c>fill.color</c> (<see cref="FillColor"/>) only in case and is
/// <see cref="FillColorShorthand"/>.
/// </para>
/// <para>
/// The default value has no name; it is not a valid attribute and a list of attribute names rejects it.
/// </para>
/// </remarks>
public readonly record struct AnimatedAttribute
{
    // The well-known names. The set is filled by the initializers of the members below, so it is declared before them, and it is not
    // changed after the type is initialized.
    private static readonly HashSet<string> s_wellKnown = new(StringComparer.Ordinal);

    // ---- Position and size ----
    /// <summary>The well-known attribute <c>ppt_x</c> (position and size).</summary>
    public static readonly AnimatedAttribute PptX = Define("ppt_x");

    /// <summary>The well-known attribute <c>ppt_y</c> (position and size).</summary>
    public static readonly AnimatedAttribute PptY = Define("ppt_y");

    /// <summary>The well-known attribute <c>ppt_w</c> (position and size).</summary>
    public static readonly AnimatedAttribute PptW = Define("ppt_w");

    /// <summary>The well-known attribute <c>ppt_h</c> (position and size).</summary>
    public static readonly AnimatedAttribute PptH = Define("ppt_h");

    /// <summary>The well-known attribute <c>ppt_c</c> (position and size).</summary>
    public static readonly AnimatedAttribute PptC = Define("ppt_c");

    /// <summary>The well-known attribute <c>ppt_r</c> (position and size).</summary>
    public static readonly AnimatedAttribute PptR = Define("ppt_r");

    /// <summary>The well-known attribute <c>xshear</c> (position and size).</summary>
    public static readonly AnimatedAttribute Xshear = Define("xshear");

    /// <summary>The well-known attribute <c>yshear</c> (position and size).</summary>
    public static readonly AnimatedAttribute Yshear = Define("yshear");

    /// <summary>The well-known attribute <c>image</c> (position and size).</summary>
    public static readonly AnimatedAttribute Image = Define("image");

    /// <summary>The well-known attribute <c>ScaleX</c> (position and size).</summary>
    public static readonly AnimatedAttribute ScaleX = Define("ScaleX");

    /// <summary>The well-known attribute <c>ScaleY</c> (position and size).</summary>
    public static readonly AnimatedAttribute ScaleY = Define("ScaleY");

    /// <summary>The well-known attribute <c>r</c> (position and size).</summary>
    public static readonly AnimatedAttribute R = Define("r");

    // ---- Style ----
    /// <summary>The well-known attribute <c>style.opacity</c> (style).</summary>
    public static readonly AnimatedAttribute StyleOpacity = Define("style.opacity");

    /// <summary>The well-known attribute <c>style.rotation</c> (style).</summary>
    public static readonly AnimatedAttribute StyleRotation = Define("style.rotation");

    /// <summary>The well-known attribute <c>style.visibility</c> (style).</summary>
    public static readonly AnimatedAttribute StyleVisibility = Define("style.visibility");

    /// <summary>The well-known attribute <c>style.color</c> (style).</summary>
    public static readonly AnimatedAttribute StyleColor = Define("style.color");

    /// <summary>The well-known attribute <c>style.fontSize</c> (style).</summary>
    public static readonly AnimatedAttribute StyleFontSize = Define("style.fontSize");

    /// <summary>The well-known attribute <c>style.fontWeight</c> (style).</summary>
    public static readonly AnimatedAttribute StyleFontWeight = Define("style.fontWeight");

    /// <summary>The well-known attribute <c>style.fontStyle</c> (style).</summary>
    public static readonly AnimatedAttribute StyleFontStyle = Define("style.fontStyle");

    /// <summary>The well-known attribute <c>style.fontFamily</c> (style).</summary>
    public static readonly AnimatedAttribute StyleFontFamily = Define("style.fontFamily");

    /// <summary>The well-known attribute <c>style.textEffectEmboss</c> (style).</summary>
    public static readonly AnimatedAttribute StyleTextEffectEmboss = Define("style.textEffectEmboss");

    /// <summary>The well-known attribute <c>style.textShadow</c> (style).</summary>
    public static readonly AnimatedAttribute StyleTextShadow = Define("style.textShadow");

    /// <summary>The well-known attribute <c>style.textTransform</c> (style).</summary>
    public static readonly AnimatedAttribute StyleTextTransform = Define("style.textTransform");

    /// <summary>The well-known attribute <c>style.textDecorationUnderline</c> (style).</summary>
    public static readonly AnimatedAttribute StyleTextDecorationUnderline = Define("style.textDecorationUnderline");

    /// <summary>The well-known attribute <c>style.textEffectOutline</c> (style).</summary>
    public static readonly AnimatedAttribute StyleTextEffectOutline = Define("style.textEffectOutline");

    /// <summary>The well-known attribute <c>style.textDecorationLineThrough</c> (style).</summary>
    public static readonly AnimatedAttribute StyleTextDecorationLineThrough = Define("style.textDecorationLineThrough");

    /// <summary>The well-known attribute <c>style.sRotation</c> (style).</summary>
    public static readonly AnimatedAttribute StyleSRotation = Define("style.sRotation");

    // ---- Image data ----
    /// <summary>The well-known attribute <c>imageData.cropTop</c> (image data).</summary>
    public static readonly AnimatedAttribute ImageDataCropTop = Define("imageData.cropTop");

    /// <summary>The well-known attribute <c>imageData.cropBottom</c> (image data).</summary>
    public static readonly AnimatedAttribute ImageDataCropBottom = Define("imageData.cropBottom");

    /// <summary>The well-known attribute <c>imageData.cropLeft</c> (image data).</summary>
    public static readonly AnimatedAttribute ImageDataCropLeft = Define("imageData.cropLeft");

    /// <summary>The well-known attribute <c>imageData.cropRight</c> (image data).</summary>
    public static readonly AnimatedAttribute ImageDataCropRight = Define("imageData.cropRight");

    /// <summary>The well-known attribute <c>imageData.gain</c> (image data).</summary>
    public static readonly AnimatedAttribute ImageDataGain = Define("imageData.gain");

    /// <summary>The well-known attribute <c>imageData.blacklevel</c> (image data).</summary>
    public static readonly AnimatedAttribute ImageDataBlacklevel = Define("imageData.blacklevel");

    /// <summary>The well-known attribute <c>imageData.gamma</c> (image data).</summary>
    public static readonly AnimatedAttribute ImageDataGamma = Define("imageData.gamma");

    /// <summary>The well-known attribute <c>imageData.grayscale</c> (image data).</summary>
    public static readonly AnimatedAttribute ImageDataGrayscale = Define("imageData.grayscale");

    /// <summary>The well-known attribute <c>imageData.chromakey</c> (image data).</summary>
    public static readonly AnimatedAttribute ImageDataChromakey = Define("imageData.chromakey");

    // ---- Fill ----
    /// <summary>The well-known attribute <c>fillcolor</c> (fill).</summary>
    public static readonly AnimatedAttribute FillColorShorthand = Define("fillcolor");

    /// <summary>The well-known attribute <c>fill.on</c> (fill).</summary>
    public static readonly AnimatedAttribute FillOn = Define("fill.on");

    /// <summary>The well-known attribute <c>fill.type</c> (fill).</summary>
    public static readonly AnimatedAttribute FillType = Define("fill.type");

    /// <summary>The well-known attribute <c>fill.color</c> (fill).</summary>
    public static readonly AnimatedAttribute FillColor = Define("fill.color");

    /// <summary>The well-known attribute <c>fill.opacity</c> (fill).</summary>
    public static readonly AnimatedAttribute FillOpacity = Define("fill.opacity");

    /// <summary>The well-known attribute <c>fill.color2</c> (fill).</summary>
    public static readonly AnimatedAttribute FillColor2 = Define("fill.color2");

    /// <summary>The well-known attribute <c>fill.method</c> (fill).</summary>
    public static readonly AnimatedAttribute FillMethod = Define("fill.method");

    /// <summary>The well-known attribute <c>fill.opacity2</c> (fill).</summary>
    public static readonly AnimatedAttribute FillOpacity2 = Define("fill.opacity2");

    /// <summary>The well-known attribute <c>fill.angle</c> (fill).</summary>
    public static readonly AnimatedAttribute FillAngle = Define("fill.angle");

    /// <summary>The well-known attribute <c>fill.focus</c> (fill).</summary>
    public static readonly AnimatedAttribute FillFocus = Define("fill.focus");

    /// <summary>The well-known attribute <c>fill.focusposition.x</c> (fill).</summary>
    public static readonly AnimatedAttribute FillFocuspositionX = Define("fill.focusposition.x");

    /// <summary>The well-known attribute <c>fill.focusposition.y</c> (fill).</summary>
    public static readonly AnimatedAttribute FillFocuspositionY = Define("fill.focusposition.y");

    /// <summary>The well-known attribute <c>fill.focussize.x</c> (fill).</summary>
    public static readonly AnimatedAttribute FillFocussizeX = Define("fill.focussize.x");

    /// <summary>The well-known attribute <c>fill.focussize.y</c> (fill).</summary>
    public static readonly AnimatedAttribute FillFocussizeY = Define("fill.focussize.y");

    // ---- Stroke ----
    /// <summary>The well-known attribute <c>stroke.on</c> (stroke).</summary>
    public static readonly AnimatedAttribute StrokeOn = Define("stroke.on");

    /// <summary>The well-known attribute <c>stroke.color</c> (stroke).</summary>
    public static readonly AnimatedAttribute StrokeColor = Define("stroke.color");

    /// <summary>The well-known attribute <c>stroke.weight</c> (stroke).</summary>
    public static readonly AnimatedAttribute StrokeWeight = Define("stroke.weight");

    /// <summary>The well-known attribute <c>stroke.opacity</c> (stroke).</summary>
    public static readonly AnimatedAttribute StrokeOpacity = Define("stroke.opacity");

    /// <summary>The well-known attribute <c>stroke.linestyle</c> (stroke).</summary>
    public static readonly AnimatedAttribute StrokeLinestyle = Define("stroke.linestyle");

    /// <summary>The well-known attribute <c>stroke.dashstyle</c> (stroke).</summary>
    public static readonly AnimatedAttribute StrokeDashstyle = Define("stroke.dashstyle");

    /// <summary>The well-known attribute <c>stroke.filltype</c> (stroke).</summary>
    public static readonly AnimatedAttribute StrokeFilltype = Define("stroke.filltype");

    /// <summary>The well-known attribute <c>stroke.src</c> (stroke).</summary>
    public static readonly AnimatedAttribute StrokeSrc = Define("stroke.src");

    /// <summary>The well-known attribute <c>stroke.color2</c> (stroke).</summary>
    public static readonly AnimatedAttribute StrokeColor2 = Define("stroke.color2");

    /// <summary>The well-known attribute <c>stroke.imagesize.x</c> (stroke).</summary>
    public static readonly AnimatedAttribute StrokeImagesizeX = Define("stroke.imagesize.x");

    /// <summary>The well-known attribute <c>stroke.imagesize.y</c> (stroke).</summary>
    public static readonly AnimatedAttribute StrokeImagesizeY = Define("stroke.imagesize.y");

    /// <summary>The well-known attribute <c>stroke.startArrow</c> (stroke).</summary>
    public static readonly AnimatedAttribute StrokeStartArrow = Define("stroke.startArrow");

    /// <summary>The well-known attribute <c>stroke.endArrow</c> (stroke).</summary>
    public static readonly AnimatedAttribute StrokeEndArrow = Define("stroke.endArrow");

    /// <summary>The well-known attribute <c>stroke.startArrowWidth</c> (stroke).</summary>
    public static readonly AnimatedAttribute StrokeStartArrowWidth = Define("stroke.startArrowWidth");

    /// <summary>The well-known attribute <c>stroke.startArrowLength</c> (stroke).</summary>
    public static readonly AnimatedAttribute StrokeStartArrowLength = Define("stroke.startArrowLength");

    /// <summary>The well-known attribute <c>stroke.endArrowWidth</c> (stroke).</summary>
    public static readonly AnimatedAttribute StrokeEndArrowWidth = Define("stroke.endArrowWidth");

    /// <summary>The well-known attribute <c>stroke.endArrowLength</c> (stroke).</summary>
    public static readonly AnimatedAttribute StrokeEndArrowLength = Define("stroke.endArrowLength");

    // ---- Shadow ----
    /// <summary>The well-known attribute <c>shadow.on</c> (shadow).</summary>
    public static readonly AnimatedAttribute ShadowOn = Define("shadow.on");

    /// <summary>The well-known attribute <c>shadow.type</c> (shadow).</summary>
    public static readonly AnimatedAttribute ShadowType = Define("shadow.type");

    /// <summary>The well-known attribute <c>shadow.color</c> (shadow).</summary>
    public static readonly AnimatedAttribute ShadowColor = Define("shadow.color");

    /// <summary>The well-known attribute <c>shadow.color2</c> (shadow).</summary>
    public static readonly AnimatedAttribute ShadowColor2 = Define("shadow.color2");

    /// <summary>The well-known attribute <c>shadow.opacity</c> (shadow).</summary>
    public static readonly AnimatedAttribute ShadowOpacity = Define("shadow.opacity");

    /// <summary>The well-known attribute <c>shadow.offset.x</c> (shadow).</summary>
    public static readonly AnimatedAttribute ShadowOffsetX = Define("shadow.offset.x");

    /// <summary>The well-known attribute <c>shadow.offset.y</c> (shadow).</summary>
    public static readonly AnimatedAttribute ShadowOffsetY = Define("shadow.offset.y");

    /// <summary>The well-known attribute <c>shadow.offset2.x</c> (shadow).</summary>
    public static readonly AnimatedAttribute ShadowOffset2X = Define("shadow.offset2.x");

    /// <summary>The well-known attribute <c>shadow.offset2.y</c> (shadow).</summary>
    public static readonly AnimatedAttribute ShadowOffset2Y = Define("shadow.offset2.y");

    /// <summary>The well-known attribute <c>shadow.origin.x</c> (shadow).</summary>
    public static readonly AnimatedAttribute ShadowOriginX = Define("shadow.origin.x");

    /// <summary>The well-known attribute <c>shadow.origin.y</c> (shadow).</summary>
    public static readonly AnimatedAttribute ShadowOriginY = Define("shadow.origin.y");

    /// <summary>The well-known attribute <c>shadow.matrix.xtox</c> (shadow).</summary>
    public static readonly AnimatedAttribute ShadowMatrixXtox = Define("shadow.matrix.xtox");

    /// <summary>The well-known attribute <c>shadow.matrix.xtoy</c> (shadow).</summary>
    public static readonly AnimatedAttribute ShadowMatrixXtoy = Define("shadow.matrix.xtoy");

    /// <summary>The well-known attribute <c>shadow.matrix.ytox</c> (shadow).</summary>
    public static readonly AnimatedAttribute ShadowMatrixYtox = Define("shadow.matrix.ytox");

    /// <summary>The well-known attribute <c>shadow.matrix.ytoy</c> (shadow).</summary>
    public static readonly AnimatedAttribute ShadowMatrixYtoy = Define("shadow.matrix.ytoy");

    /// <summary>The well-known attribute <c>shadow.matrix.perspectiveX</c> (shadow).</summary>
    public static readonly AnimatedAttribute ShadowMatrixPerspectiveX = Define("shadow.matrix.perspectiveX");

    /// <summary>The well-known attribute <c>shadow.matrix.perspectiveY</c> (shadow).</summary>
    public static readonly AnimatedAttribute ShadowMatrixPerspectiveY = Define("shadow.matrix.perspectiveY");

    // ---- Skew ----
    /// <summary>The well-known attribute <c>skew.on</c> (skew).</summary>
    public static readonly AnimatedAttribute SkewOn = Define("skew.on");

    /// <summary>The well-known attribute <c>skew.offset.x</c> (skew).</summary>
    public static readonly AnimatedAttribute SkewOffsetX = Define("skew.offset.x");

    /// <summary>The well-known attribute <c>skew.offset.y</c> (skew).</summary>
    public static readonly AnimatedAttribute SkewOffsetY = Define("skew.offset.y");

    /// <summary>The well-known attribute <c>skew.origin.x</c> (skew).</summary>
    public static readonly AnimatedAttribute SkewOriginX = Define("skew.origin.x");

    /// <summary>The well-known attribute <c>skew.origin.y</c> (skew).</summary>
    public static readonly AnimatedAttribute SkewOriginY = Define("skew.origin.y");

    /// <summary>The well-known attribute <c>skew.matrix.xtox</c> (skew).</summary>
    public static readonly AnimatedAttribute SkewMatrixXtox = Define("skew.matrix.xtox");

    /// <summary>The well-known attribute <c>skew.matrix.xtoy</c> (skew).</summary>
    public static readonly AnimatedAttribute SkewMatrixXtoy = Define("skew.matrix.xtoy");

    /// <summary>The well-known attribute <c>skew.matrix.ytox</c> (skew).</summary>
    public static readonly AnimatedAttribute SkewMatrixYtox = Define("skew.matrix.ytox");

    /// <summary>The well-known attribute <c>skew.matrix.ytoy</c> (skew).</summary>
    public static readonly AnimatedAttribute SkewMatrixYtoy = Define("skew.matrix.ytoy");

    /// <summary>The well-known attribute <c>skew.matrix.perspectiveX</c> (skew).</summary>
    public static readonly AnimatedAttribute SkewMatrixPerspectiveX = Define("skew.matrix.perspectiveX");

    /// <summary>The well-known attribute <c>skew.matrix.perspectiveY</c> (skew).</summary>
    public static readonly AnimatedAttribute SkewMatrixPerspectiveY = Define("skew.matrix.perspectiveY");

    // ---- Extrusion ----
    /// <summary>The well-known attribute <c>extrusion.on</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionOn = Define("extrusion.on");

    /// <summary>The well-known attribute <c>extrusion.type</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionType = Define("extrusion.type");

    /// <summary>The well-known attribute <c>extrusion.render</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionRender = Define("extrusion.render");

    /// <summary>The well-known attribute <c>extrusion.viewpointorigin.x</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionViewpointoriginX = Define("extrusion.viewpointorigin.x");

    /// <summary>The well-known attribute <c>extrusion.viewpointorigin.y</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionViewpointoriginY = Define("extrusion.viewpointorigin.y");

    /// <summary>The well-known attribute <c>extrusion.viewpoint.x</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionViewpointX = Define("extrusion.viewpoint.x");

    /// <summary>The well-known attribute <c>extrusion.viewpoint.y</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionViewpointY = Define("extrusion.viewpoint.y");

    /// <summary>The well-known attribute <c>extrusion.viewpoint.z</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionViewpointZ = Define("extrusion.viewpoint.z");

    /// <summary>The well-known attribute <c>extrusion.plane</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionPlane = Define("extrusion.plane");

    /// <summary>The well-known attribute <c>extrusion.skewangle</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionSkewangle = Define("extrusion.skewangle");

    /// <summary>The well-known attribute <c>extrusion.skewamt</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionSkewamt = Define("extrusion.skewamt");

    /// <summary>The well-known attribute <c>extrusion.backdepth</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionBackdepth = Define("extrusion.backdepth");

    /// <summary>The well-known attribute <c>extrusion.foredepth</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionForedepth = Define("extrusion.foredepth");

    /// <summary>The well-known attribute <c>extrusion.orientation.x</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionOrientationX = Define("extrusion.orientation.x");

    /// <summary>The well-known attribute <c>extrusion.orientation.y</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionOrientationY = Define("extrusion.orientation.y");

    /// <summary>The well-known attribute <c>extrusion.orientation.z</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionOrientationZ = Define("extrusion.orientation.z");

    /// <summary>The well-known attribute <c>extrusion.orientationangle</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionOrientationangle = Define("extrusion.orientationangle");

    /// <summary>The well-known attribute <c>extrusion.color</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionColor = Define("extrusion.color");

    /// <summary>The well-known attribute <c>extrusion.rotationangle.x</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionRotationangleX = Define("extrusion.rotationangle.x");

    /// <summary>The well-known attribute <c>extrusion.rotationangle.y</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionRotationangleY = Define("extrusion.rotationangle.y");

    /// <summary>The well-known attribute <c>extrusion.lockrotationcenter</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionLockrotationcenter = Define("extrusion.lockrotationcenter");

    /// <summary>The well-known attribute <c>extrusion.autorotationcenter</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionAutorotationcenter = Define("extrusion.autorotationcenter");

    /// <summary>The well-known attribute <c>extrusion.rotationcenter.x</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionRotationcenterX = Define("extrusion.rotationcenter.x");

    /// <summary>The well-known attribute <c>extrusion.rotationcenter.y</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionRotationcenterY = Define("extrusion.rotationcenter.y");

    /// <summary>The well-known attribute <c>extrusion.rotationcenter.z</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionRotationcenterZ = Define("extrusion.rotationcenter.z");

    /// <summary>The well-known attribute <c>extrusion.colormode</c> (extrusion).</summary>
    public static readonly AnimatedAttribute ExtrusionColormode = Define("extrusion.colormode");

    private readonly string? _name;

    /// <summary>Initializes an attribute from its name, which may be a well-known name or a custom one.</summary>
    /// <param name="name">The exact text of the name, which is kept as given (it is not trimmed or changed in case).</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty.</exception>
    public AnimatedAttribute(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        _name = name;
    }

    /// <summary>Gets the name as the file has it, or an empty string for the default value.</summary>
    public string Name => _name ?? string.Empty;

    /// <summary>
    /// Gets a value indicating whether the name is one of the well-known names of the schema vocabulary. A custom attribute, and the
    /// default value, are not well known.
    /// </summary>
    public bool IsWellKnown => _name is not null && s_wellKnown.Contains(_name);

    /// <summary>Returns the name, which is the text that is written to the file.</summary>
    /// <returns>The name, or an empty string for the default value.</returns>
    public override string ToString()
    {
        return Name;
    }

    private static AnimatedAttribute Define(string name)
    {
        s_wellKnown.Add(name);
        return new AnimatedAttribute(name);
    }
}
