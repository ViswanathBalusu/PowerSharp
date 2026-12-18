// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Pictures;

namespace PowerSharp.Formatting;

/// <summary>
/// The image of a picture fill or picture frame (<c>a:blip</c>, spec 10 section 3.3, FR-FMT-051 to FR-FMT-054, IR-FMT-008): the embedded
/// raster image and its SVG companion as <see cref="ImageReference"/> handles, the external link, the compression state, the ordered
/// image-effect chain, the preserved Office image layer and the <c>a14:useLocalDpi</c> flag. A blip holds handles only; it never
/// loads or decodes pixels.
/// </summary>
/// <remarks>
/// <para>
/// A blip with both <see cref="Image"/> and <see cref="Link"/> renders the embedded image and preserves the link (FR-FMT-059).
/// <see cref="Image"/> is the raster image, or the fallback of <see cref="SvgImage"/> when an SVG is present. Blips are immutable
/// records with value equality; the effect list is copied on construction and compared by element.
/// </para>
/// </remarks>
public sealed record Blip
{
    private readonly IReadOnlyList<ImageEffect> _effects;

    /// <summary>Initializes a blip.</summary>
    /// <param name="image">The embedded raster image (<c>r:embed</c>), or <see langword="null"/>.</param>
    /// <param name="link">The external image (<c>r:link</c>), or <see langword="null"/>.</param>
    /// <param name="compression">The compression state (<c>cstate</c>), or <see langword="null"/> when not declared.</param>
    /// <param name="effects">The ordered image-effect chain, or <see langword="null"/> for none. The list is copied.</param>
    /// <param name="svgImage">The SVG image of the <c>asvg:svgBlip</c> extension, or <see langword="null"/>.</param>
    /// <param name="imageLayer">The preserved Office image layer (<c>a14:imgProps</c>), or <see langword="null"/>.</param>
    /// <param name="useLocalDpi"><c>a14:useLocalDpi</c>, or <see langword="null"/> when not declared.</param>
    /// <exception cref="ArgumentException"><paramref name="effects"/> has a <see langword="null"/> element.</exception>
    public Blip(
        ImageReference? image = null,
        Uri? link = null,
        BlipCompression? compression = null,
        IReadOnlyList<ImageEffect>? effects = null,
        ImageReference? svgImage = null,
        ImageLayerInfo? imageLayer = null,
        bool? useLocalDpi = null)
    {
        Image = image;
        Link = link;
        Compression = compression;
        _effects = ValueLists.Copy(effects, nameof(effects));
        SvgImage = svgImage;
        ImageLayer = imageLayer;
        UseLocalDpi = useLocalDpi;
    }

    /// <summary>Gets the embedded raster image (<c>r:embed</c>) or the raster fallback of an SVG blip; <see langword="null"/> when there is none.</summary>
    public ImageReference? Image { get; init; }

    /// <summary>Gets the external image link (<c>r:link</c>); <see langword="null"/> when there is none. Linked images are resolved only through the resource resolver (FR-FMT-058).</summary>
    public Uri? Link { get; init; }

    /// <summary>Gets the compression state (<c>cstate</c>); <see langword="null"/> when not declared, which means <see cref="BlipCompression.None"/>.</summary>
    public BlipCompression? Compression { get; init; }

    /// <summary>Gets the ordered image-effect chain, applied to the image before it is painted (FR-FMT-052); empty when there are none.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value assigned has a <see langword="null"/> element.</exception>
    public IReadOnlyList<ImageEffect> Effects
    {
        get => _effects;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _effects = ValueLists.Copy(value, nameof(value));
        }
    }

    /// <summary>Gets the SVG image of the <c>asvg:svgBlip</c> extension (FR-FMT-053); the raster <see cref="Image"/> remains the fallback.</summary>
    public ImageReference? SvgImage { get; init; }

    /// <summary>Gets the preserved Office image layer of <c>a14:imgProps</c>, exposed read-only (FR-FMT-054); <see langword="null"/> when there is none.</summary>
    public ImageLayerInfo? ImageLayer { get; init; }

    /// <summary>Gets the <c>a14:useLocalDpi</c> flag; <see langword="null"/> when not declared.</summary>
    public bool? UseLocalDpi { get; init; }

    /// <summary>Deconstructs the blip into its seven members.</summary>
    /// <param name="image">The embedded raster image.</param>
    /// <param name="link">The external link.</param>
    /// <param name="compression">The compression state.</param>
    /// <param name="effects">The image-effect chain.</param>
    /// <param name="svgImage">The SVG image.</param>
    /// <param name="imageLayer">The preserved image layer.</param>
    /// <param name="useLocalDpi">The local-DPI flag.</param>
    public void Deconstruct(
        out ImageReference? image,
        out Uri? link,
        out BlipCompression? compression,
        out IReadOnlyList<ImageEffect> effects,
        out ImageReference? svgImage,
        out ImageLayerInfo? imageLayer,
        out bool? useLocalDpi)
    {
        image = Image;
        link = Link;
        compression = Compression;
        effects = _effects;
        svgImage = SvgImage;
        imageLayer = ImageLayer;
        useLocalDpi = UseLocalDpi;
    }

    /// <summary>Tells whether another blip has equal members; the effect chains are compared element by element.</summary>
    /// <param name="other">The blip to compare with.</param>
    /// <returns><see langword="true"/> when all members are equal.</returns>
    public bool Equals(Blip? other)
    {
        return other is not null
            && Image.Equals(other.Image)
            && EqualityComparer<Uri?>.Default.Equals(Link, other.Link)
            && Compression == other.Compression
            && ValueLists.SequenceEqual(_effects, other._effects)
            && SvgImage.Equals(other.SvgImage)
            && EqualityComparer<ImageLayerInfo?>.Default.Equals(ImageLayer, other.ImageLayer)
            && UseLocalDpi == other.UseLocalDpi;
    }

    /// <summary>Gets a hash code over the members that <see cref="Equals(Blip)"/> compares.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Image);
        hash.Add(Link);
        hash.Add(Compression);
        hash.Add(ValueLists.GetHashCode(_effects));
        hash.Add(SvgImage);
        hash.Add(ImageLayer);
        hash.Add(UseLocalDpi);
        return hash.ToHashCode();
    }

    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Image = ").Append(Image?.ToString() ?? "null")
            .Append(", Link = ").Append(Link?.ToString() ?? "null")
            .Append(", Compression = ").Append(Compression?.ToString() ?? "null")
            .Append(", Effects = ").Append(_effects.Count)
            .Append(", SvgImage = ").Append(SvgImage?.ToString() ?? "null")
            .Append(", ImageLayer = ").Append(ImageLayer is null ? "null" : "present")
            .Append(", UseLocalDpi = ").Append(UseLocalDpi?.ToString() ?? "null");
        return true;
    }
}
