// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Pictures;
using PowerSharp.Primitives;

namespace PowerSharp.Formatting;

/// <summary>
/// The preserved Office image layer of a blip (<c>a14:imgProps</c>, FR-FMT-054): the original image (<c>a14:imgLayer@r:embed</c>) and the
/// ordered picture corrections and artistic effects of [MS-ODRAWXML] (<c>a14:imgEffect</c>). It is exposed read-only and is only ever kept,
/// removed or replaced as a whole (spec 10 section 3 invariant 5): the effects tell what the authoring application did to the original to
/// make the main image of the blip, they do not change how the blip renders (FR-FMT-169).
/// </summary>
/// <remarks>
/// A layer that a reader created also holds the <c>a14:imgProps</c> extension as the file wrote it, which the writer gives back while
/// <see cref="Effects"/> are still the ones that were read, with the relationship of <see cref="Original"/> in the part that is written; a
/// layer whose effects were replaced is written from the records.
/// </remarks>
public sealed record ImageLayerInfo
{
    private readonly IReadOnlyList<ImageLayerEffect> _effects;

    /// <summary>Initializes an image layer.</summary>
    /// <param name="original">The original image the corrections apply to, or <see langword="null"/> when the file names none.</param>
    /// <param name="effects">The corrections and artistic effects in document order, or <see langword="null"/> for none. The list is copied.</param>
    /// <exception cref="ArgumentException"><paramref name="effects"/> has a <see langword="null"/> element.</exception>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public ImageLayerInfo(ImageReference? original, IReadOnlyList<ImageLayerEffect>? effects = null)
    {
        Original = original;
        _effects = ValueLists.Copy(effects, nameof(effects));
    }

    /// <summary>Gets the original image of <c>a14:imgLayer@r:embed</c>, or <see langword="null"/>.</summary>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public ImageReference? Original { get; init; }

    /// <summary>Gets the corrections and artistic effects in document order; empty when there are none.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value assigned has a <see langword="null"/> element.</exception>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public IReadOnlyList<ImageLayerEffect> Effects
    {
        get => _effects;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _effects = ValueLists.Copy(value, nameof(value));
        }
    }

    // The a:ext element of a14:imgProps as the file wrote it, with the effects that were read from it; not part of the value of the layer.
    internal ImageLayerPayload? Payload { get; init; }

    /// <summary>Tells whether another image layer has the same original image and the same effects in the same order.</summary>
    /// <param name="other">The layer to compare with.</param>
    /// <returns><see langword="true"/> when the layers are equal.</returns>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public bool Equals(ImageLayerInfo? other)
    {
        return other is not null && Original.Equals(other.Original) && ValueLists.SequenceEqual(_effects, other._effects);
    }

    /// <summary>Gets a hash code over the members that <see cref="Equals(ImageLayerInfo)"/> compares.</summary>
    /// <returns>The hash code.</returns>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public override int GetHashCode()
    {
        return HashCode.Combine(Original, ValueLists.GetHashCode(_effects));
    }

    // The verbatim extension while the effects are the ones that were read from it; otherwise null, and the writer writes the records.
    internal string? GetVerbatimXml()
    {
        return Payload is { } payload && ValueLists.SequenceEqual(_effects, payload.Effects) ? payload.ExtensionXml : null;
    }

    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Original = ").Append(Original?.ToString() ?? "null").Append(", Effects = ").Append(_effects.Count);
        return true;
    }
}

/// <summary>The <c>a14:imgProps</c> extension of a blip as a file wrote it, and the effects that were read from it.</summary>
/// <param name="ExtensionXml">The <c>a:ext</c> element as raw XML.</param>
/// <param name="Effects">The effects that the reader mapped from it, which the writer compares with the effects of the layer.</param>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
internal sealed record ImageLayerPayload(string ExtensionXml, IReadOnlyList<ImageLayerEffect> Effects)
{
    /// <summary>Gets what the relationship identifiers in the extension led to, the one of the original image included.</summary>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public ImmutableArray<RawRelationship> Relationships { get; init; } = [];
}

/// <summary>
/// One picture correction or artistic effect of an <see cref="ImageLayerInfo"/> (<c>a14:imgEffect</c>, [MS-ODRAWXML] <c>CT_PictureEffect</c>). The sealed
/// records that derive from this closed base are <see cref="ArtisticEffect"/> (the 22 artistic effects), <see cref="BrightnessContrastCorrection"/>,
/// <see cref="SaturationCorrection"/>, <see cref="ColorTemperatureCorrection"/>, <see cref="SharpenSoftenCorrection"/> and <see cref="BackgroundRemoval"/>.
/// </summary>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
[ModelHierarchy]
public abstract record ImageLayerEffect
{
    private protected ImageLayerEffect()
    {
    }

    /// <summary>Gets whether the authoring application applied the effect (<c>a14:imgEffect@visible</c>); <see langword="true"/> when the attribute is absent.</summary>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public bool Visible { get; init; } = true;
}

/// <summary>The 22 artistic effects of <c>a14:imgEffect</c> (<c>a14:artisticBlur</c> and its siblings).</summary>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public enum ArtisticEffectKind
{
    /// <summary><c>a14:artisticBlur</c>; the level is the <c>radius</c>.</summary>
    /// <remarks>A value of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    Blur = 0,

    /// <summary><c>a14:artisticCement</c>; the level is the <c>crackSpacing</c>.</summary>
    /// <remarks>A value of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    Cement = 1,

    /// <summary><c>a14:artisticChalkSketch</c>; the level is the <c>pressure</c>.</summary>
    /// <remarks>A value of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    ChalkSketch = 2,

    /// <summary><c>a14:artisticCrisscrossEtching</c>; the level is the <c>pressure</c>.</summary>
    /// <remarks>A value of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    CrisscrossEtching = 3,

    /// <summary><c>a14:artisticCutout</c>; the level is the <c>numberOfShades</c>.</summary>
    /// <remarks>A value of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    Cutout = 4,

    /// <summary><c>a14:artisticFilmGrain</c>; the level is the <c>grainSize</c>.</summary>
    /// <remarks>A value of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    FilmGrain = 5,

    /// <summary><c>a14:artisticGlass</c>; the level is the <c>scaling</c>.</summary>
    /// <remarks>A value of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    Glass = 6,

    /// <summary><c>a14:artisticGlowDiffused</c>; the level is the <c>intensity</c>.</summary>
    /// <remarks>A value of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    GlowDiffused = 7,

    /// <summary><c>a14:artisticGlowEdges</c>; the level is the <c>smoothness</c>.</summary>
    /// <remarks>A value of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    GlowEdges = 8,

    /// <summary><c>a14:artisticLightScreen</c>; the level is the <c>gridSize</c>.</summary>
    /// <remarks>A value of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    LightScreen = 9,

    /// <summary><c>a14:artisticLineDrawing</c>; the level is the <c>pencilSize</c>.</summary>
    /// <remarks>A value of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    LineDrawing = 10,

    /// <summary><c>a14:artisticMarker</c>; the level is the <c>size</c>.</summary>
    /// <remarks>A value of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    Marker = 11,

    /// <summary><c>a14:artisticMosiaicBubbles</c> (the schema spells it so); the level is the <c>pressure</c>.</summary>
    /// <remarks>A value of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    MosaicBubbles = 12,

    /// <summary><c>a14:artisticPaintStrokes</c>; the level is the <c>intensity</c>.</summary>
    /// <remarks>A value of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    PaintStrokes = 13,

    /// <summary><c>a14:artisticPaintBrush</c>; the level is the <c>brushSize</c>.</summary>
    /// <remarks>A value of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    PaintBrush = 14,

    /// <summary><c>a14:artisticPastelsSmooth</c>; the level is the <c>scaling</c>.</summary>
    /// <remarks>A value of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    PastelsSmooth = 15,

    /// <summary><c>a14:artisticPencilGrayscale</c>; the level is the <c>pencilSize</c>.</summary>
    /// <remarks>A value of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    PencilGrayscale = 16,

    /// <summary><c>a14:artisticPencilSketch</c>; the level is the <c>pressure</c>.</summary>
    /// <remarks>A value of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    PencilSketch = 17,

    /// <summary><c>a14:artisticPhotocopy</c>; the level is the <c>detail</c>.</summary>
    /// <remarks>A value of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    Photocopy = 18,

    /// <summary><c>a14:artisticPlasticWrap</c>; the level is the <c>smoothness</c>.</summary>
    /// <remarks>A value of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    PlasticWrap = 19,

    /// <summary><c>a14:artisticTexturizer</c>; the level is the <c>scaling</c>.</summary>
    /// <remarks>A value of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    Texturizer = 20,

    /// <summary><c>a14:artisticWatercolorSponge</c>; the level is the <c>brushSize</c>.</summary>
    /// <remarks>A value of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    WatercolorSponge = 21,
}

/// <summary>
/// An artistic effect of an image layer ([MS-ODRAWXML] <c>CT_PictureEffectBlur</c> and the 21 types like it): its <see cref="Kind"/>, the transparency of
/// the effect and one integer parameter, the <see cref="Level"/>, whose schema name and largest value follow from the kind (<see cref="ParameterName"/>,
/// <see cref="MaxLevel"/>). The authoring application has applied the effect to the main image already; PowerSharp preserves it and reports it.
/// </summary>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record ArtisticEffect : ImageLayerEffect
{
    /// <summary>Initializes an artistic effect with the defaults of the schema for what is not given.</summary>
    /// <param name="kind">The kind of the effect.</param>
    /// <param name="transparency">
    /// The transparency of the effect (<c>trans</c>, <c>ST_PositiveFixedPercentage</c>): 0 percent applies the effect fully and 100 percent not at all. <see langword="null"/>
    /// takes the default of the kind (0 percent, and 75, 15, 25 and 30 percent for <see cref="ArtisticEffectKind.CrisscrossEtching"/>, <see cref="ArtisticEffectKind.GlowEdges"/>,
    /// <see cref="ArtisticEffectKind.LineDrawing"/> and <see cref="ArtisticEffectKind.Photocopy"/>); <see cref="ArtisticEffectKind.Blur"/> has no transparency and keeps <see langword="null"/>.
    /// </param>
    /// <param name="level">The parameter of the effect, or <see langword="null"/> for the default of the kind. The value is kept as given; the writer clamps it to 0 to <see cref="MaxLevel"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="ArtisticEffectKind"/>.</exception>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public ArtisticEffect(ArtisticEffectKind kind, Ratio? transparency = null, int? level = null)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind is not a member of ArtisticEffectKind.");
        }

        ArtisticEffectTable.Entry entry = ArtisticEffectTable.Get(kind);
        Kind = kind;
        Transparency = entry.DefaultTransparency is null ? null : transparency ?? entry.DefaultTransparency;
        Level = level ?? entry.DefaultLevel;
    }

    /// <summary>Gets the kind of the effect.</summary>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public ArtisticEffectKind Kind { get; init; }

    /// <summary>Gets the transparency of the effect (<c>trans</c>); <see langword="null"/> for <see cref="ArtisticEffectKind.Blur"/>, which has none.</summary>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public Ratio? Transparency { get; init; }

    /// <summary>Gets the parameter of the effect, in 0 to <see cref="MaxLevel"/> for a valid file.</summary>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public int Level { get; init; }

    /// <summary>Gets the name of the schema attribute that holds <see cref="Level"/> (<c>radius</c>, <c>pressure</c>, <c>scaling</c> and so on).</summary>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public string ParameterName => ArtisticEffectTable.Get(Kind).Parameter;

    /// <summary>Gets the largest value of the parameter that the schema allows (<c>ST_ArtisticEffectParam4</c>, <c>6</c>, <c>10</c> or <c>100</c>).</summary>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public int MaxLevel => ArtisticEffectTable.Get(Kind).Max;

    /// <summary>Gets the default value of the parameter when the attribute is absent.</summary>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public int DefaultLevel => ArtisticEffectTable.Get(Kind).DefaultLevel;

    /// <summary>Deconstructs the effect.</summary>
    /// <param name="kind">The kind of the effect.</param>
    /// <param name="transparency">The transparency.</param>
    /// <param name="level">The parameter.</param>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public void Deconstruct(out ArtisticEffectKind kind, out Ratio? transparency, out int level)
    {
        kind = Kind;
        transparency = Transparency;
        level = Level;
    }
}

/// <summary>The brightness and contrast correction (<c>a14:brightnessContrast</c>): both are 0 for no change.</summary>
/// <param name="Brightness">The change of brightness (<c>bright</c>, <c>ST_FixedPercentage</c>, -100 to 100 percent).</param>
/// <param name="Contrast">The change of contrast (<c>contrast</c>, <c>ST_FixedPercentage</c>, -100 to 100 percent).</param>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record BrightnessContrastCorrection(Ratio Brightness = default, Ratio Contrast = default) : ImageLayerEffect;

/// <summary>The color saturation correction (<c>a14:saturation</c>): 100 percent leaves the saturation as it is.</summary>
/// <param name="Saturation">The saturation (<c>sat</c>, 0 to 400 percent); 100 percent when the attribute is absent.</param>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record SaturationCorrection(Ratio Saturation) : ImageLayerEffect;

/// <summary>The color temperature correction (<c>a14:colorTemperature</c>).</summary>
/// <param name="Kelvin">The color temperature of the light source (<c>colorTemp</c>, 1,500 to 11,500); 6,500 when the attribute is absent.</param>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record ColorTemperatureCorrection(int Kelvin) : ImageLayerEffect;

/// <summary>The sharpen and soften correction (<c>a14:sharpenSoften</c>).</summary>
/// <param name="Amount">The amount (<c>amount</c>, <c>ST_FixedPercentage</c>): positive values sharpen the picture, negative values soften it; 0 when the attribute is absent.</param>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record SharpenSoftenCorrection(Ratio Amount = default) : ImageLayerEffect;

/// <summary>A line of the background removal tool (<c>a14:foregroundMark</c> or <c>a14:backgroundMark</c>), in fractions of the picture.</summary>
/// <param name="X1">The horizontal position of the first point (<c>ST_PositiveFixedPercentage</c>).</param>
/// <param name="Y1">The vertical position of the first point.</param>
/// <param name="X2">The horizontal position of the second point.</param>
/// <param name="Y2">The vertical position of the second point.</param>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record BackgroundRemovalMark(Ratio X1, Ratio Y1, Ratio X2, Ratio Y2);

/// <summary>
/// The background removal correction (<c>a14:backgroundRemoval</c>): the rectangle that the removal works in, as fractions of the picture, and the lines that the
/// user drew to mark what to keep and what to remove.
/// </summary>
/// <remarks>Maps to the image effects of <c>a:blip</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record BackgroundRemoval : ImageLayerEffect
{
    private readonly IReadOnlyList<BackgroundRemovalMark> _foregroundMarks;
    private readonly IReadOnlyList<BackgroundRemovalMark> _backgroundMarks;

    /// <summary>Initializes a background removal.</summary>
    /// <param name="top">The top edge of the rectangle (<c>t</c>).</param>
    /// <param name="bottom">The bottom edge of the rectangle (<c>b</c>).</param>
    /// <param name="left">The left edge of the rectangle (<c>l</c>).</param>
    /// <param name="right">The right edge of the rectangle (<c>r</c>).</param>
    /// <param name="foregroundMarks">The lines that mark what to keep, or <see langword="null"/> for none. The list is copied.</param>
    /// <param name="backgroundMarks">The lines that mark what to remove, or <see langword="null"/> for none. The list is copied.</param>
    /// <exception cref="ArgumentException">A list has a <see langword="null"/> element.</exception>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public BackgroundRemoval(
        Ratio top,
        Ratio bottom,
        Ratio left,
        Ratio right,
        IReadOnlyList<BackgroundRemovalMark>? foregroundMarks = null,
        IReadOnlyList<BackgroundRemovalMark>? backgroundMarks = null)
    {
        Top = top;
        Bottom = bottom;
        Left = left;
        Right = right;
        _foregroundMarks = ValueLists.Copy(foregroundMarks, nameof(foregroundMarks));
        _backgroundMarks = ValueLists.Copy(backgroundMarks, nameof(backgroundMarks));
    }

    /// <summary>Gets the top edge of the rectangle (<c>t</c>, <c>ST_PositiveFixedPercentage</c>).</summary>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public Ratio Top { get; init; }

    /// <summary>Gets the bottom edge of the rectangle (<c>b</c>).</summary>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public Ratio Bottom { get; init; }

    /// <summary>Gets the left edge of the rectangle (<c>l</c>).</summary>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public Ratio Left { get; init; }

    /// <summary>Gets the right edge of the rectangle (<c>r</c>).</summary>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public Ratio Right { get; init; }

    /// <summary>Gets the lines that mark what to keep, in document order.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value assigned has a <see langword="null"/> element.</exception>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public IReadOnlyList<BackgroundRemovalMark> ForegroundMarks
    {
        get => _foregroundMarks;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _foregroundMarks = ValueLists.Copy(value, nameof(value));
        }
    }

    /// <summary>Gets the lines that mark what to remove, in document order.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value assigned has a <see langword="null"/> element.</exception>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public IReadOnlyList<BackgroundRemovalMark> BackgroundMarks
    {
        get => _backgroundMarks;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _backgroundMarks = ValueLists.Copy(value, nameof(value));
        }
    }

    /// <summary>Tells whether another background removal has the same rectangle, marks and visibility.</summary>
    /// <param name="other">The effect to compare with.</param>
    /// <returns><see langword="true"/> when the effects are equal.</returns>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public bool Equals(BackgroundRemoval? other)
    {
        return other is not null
            && Visible == other.Visible
            && Top == other.Top
            && Bottom == other.Bottom
            && Left == other.Left
            && Right == other.Right
            && ValueLists.SequenceEqual(_foregroundMarks, other._foregroundMarks)
            && ValueLists.SequenceEqual(_backgroundMarks, other._backgroundMarks);
    }

    /// <summary>Gets a hash code over the members that <see cref="Equals(BackgroundRemoval)"/> compares.</summary>
    /// <returns>The hash code.</returns>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Visible);
        hash.Add(Top);
        hash.Add(Bottom);
        hash.Add(Left);
        hash.Add(Right);
        hash.Add(ValueLists.GetHashCode(_foregroundMarks));
        hash.Add(ValueLists.GetHashCode(_backgroundMarks));
        return hash.ToHashCode();
    }

    /// <inheritdoc/>
    protected override bool PrintMembers(System.Text.StringBuilder builder)
    {
        _ = base.PrintMembers(builder);
        builder.Append(", Top = ").Append(Top).Append(", Bottom = ").Append(Bottom).Append(", Left = ").Append(Left).Append(", Right = ").Append(Right)
            .Append(", ForegroundMarks = ").Append(_foregroundMarks.Count).Append(", BackgroundMarks = ").Append(_backgroundMarks.Count);
        return true;
    }
}

// What the schema says about each artistic effect: the element, the one integer parameter with its largest value and default, and the default transparency, as 1/100,000.
internal static class ArtisticEffectTable
{
    private static readonly Entry[] s_entries =
    [
        new("artisticBlur", "radius", 100, 10, null),
        new("artisticCement", "crackSpacing", 100, 24, new Ratio(0)),
        new("artisticChalkSketch", "pressure", 4, 0, new Ratio(0)),
        new("artisticCrisscrossEtching", "pressure", 100, 30, new Ratio(75_000)),
        new("artisticCutout", "numberOfShades", 6, 2, new Ratio(0)),
        new("artisticFilmGrain", "grainSize", 100, 40, new Ratio(0)),
        new("artisticGlass", "scaling", 100, 34, new Ratio(0)),
        new("artisticGlowDiffused", "intensity", 10, 5, new Ratio(0)),
        new("artisticGlowEdges", "smoothness", 10, 3, new Ratio(15_000)),
        new("artisticLightScreen", "gridSize", 10, 4, new Ratio(0)),
        new("artisticLineDrawing", "pencilSize", 100, 0, new Ratio(25_000)),
        new("artisticMarker", "size", 100, 97, new Ratio(0)),
        new("artisticMosiaicBubbles", "pressure", 100, 14, new Ratio(0)),
        new("artisticPaintStrokes", "intensity", 10, 5, new Ratio(0)),
        new("artisticPaintBrush", "brushSize", 10, 2, new Ratio(0)),
        new("artisticPastelsSmooth", "scaling", 100, 34, new Ratio(0)),
        new("artisticPencilGrayscale", "pencilSize", 100, 27, new Ratio(0)),
        new("artisticPencilSketch", "pressure", 100, 22, new Ratio(0)),
        new("artisticPhotocopy", "detail", 10, 3, new Ratio(30_000)),
        new("artisticPlasticWrap", "smoothness", 10, 5, new Ratio(0)),
        new("artisticTexturizer", "scaling", 100, 34, new Ratio(0)),
        new("artisticWatercolorSponge", "brushSize", 10, 2, new Ratio(0)),
    ];

    public static int Count => s_entries.Length;

    public static Entry Get(ArtisticEffectKind kind)
    {
        return s_entries[(int)kind];
    }

    public static bool TryGetKind(string element, out ArtisticEffectKind kind)
    {
        for (int i = 0; i < s_entries.Length; i++)
        {
            if (string.Equals(s_entries[i].Element, element, StringComparison.Ordinal))
            {
                kind = (ArtisticEffectKind)i;
                return true;
            }
        }

        kind = default;
        return false;
    }

    internal readonly record struct Entry(string Element, string Parameter, int Max, int DefaultLevel, Ratio? DefaultTransparency);
}
