// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Images;

/// <summary>
/// An image of a display list: the content-addressed encoded source, what is known about it without decoding, the crop
/// and the chain of image effects that every backend applies (spec 03 section 4.6, FR-DLS-050, FR-DLS-051).
/// </summary>
/// <remarks>
/// <para>
/// The resource never holds pixels. <see cref="Source"/> names the encoded bytes in a blob store, so the same picture used on many
/// slides is stored once; the pixel size, the resolution and the color space come from the header of the source (the document core sniffs
/// them without decoding) and are what layout and pass-through decisions use. Pixels are produced by an image materializer
/// (FR-DLS-053), which decodes, crops, applies <see cref="Effects"/> and caches.
/// </para>
/// <para>
/// <see cref="Crop"/> is a rectangle in the unit square of the image: <c>(0, 0, 1, 1)</c> shows the whole image. A source rectangle of
/// DrawingML (<c>srcRect</c>) with insets <c>l</c>, <c>t</c>, <c>r</c>, <c>b</c> is the crop <c>(l, t, 1 - l - r, 1 - t - b)</c>. The crop
/// may extend beyond [0, 1] (a negative inset): the part outside the image is transparent padding.
/// </para>
/// <para>
/// A vector image (<see cref="ImageFormat.Emf"/>, <see cref="ImageFormat.Wmf"/> or <see cref="ImageFormat.Svg"/>) carries the sub-list that
/// draws it, <see cref="VectorContent"/>, and its intrinsic size in points, <see cref="VectorSize"/>; its crop and effects apply to
/// the rendering of that sub-list. The sub-list ID is valid for the display list the resource belongs to, like every resource ID.
/// </para>
/// <para>
/// A resource is immutable and compares by value; floating-point fields compare by their exact bit pattern, so <c>0</c> and <c>-0</c> differ, which is
/// what interning needs (FR-DLS-011). Equal resources have equal hash codes. Create resources with <see cref="CreateRaster"/> and
/// <see cref="CreateVector"/>.
/// </para>
/// </remarks>
public sealed class ImageResource : IEquatable<ImageResource>
{
    private static readonly RectangleF s_fullCrop = new(0f, 0f, 1f, 1f);

    private ImageResource(
        BlobId source,
        ImageFormat format,
        Size2I pixelSize,
        float dpiX,
        float dpiY,
        ImageColorSpace colorSpace,
        BlobId? iccProfile,
        RectangleF crop,
        ImageEffectChain effects,
        SubListId? vectorContent,
        SizeF? vectorSize)
    {
        Source = source;
        Format = format;
        PixelSize = pixelSize;
        DpiX = dpiX;
        DpiY = dpiY;
        ColorSpace = colorSpace;
        IccProfile = iccProfile;
        Crop = crop;
        Effects = effects;
        VectorContent = vectorContent;
        VectorSize = vectorSize;
    }

    /// <summary>Gets the identity of the encoded source bytes.</summary>
    public BlobId Source { get; }

    /// <summary>Gets the container format of the source.</summary>
    public ImageFormat Format { get; }

    /// <summary>
    /// Gets the intrinsic size of the source in pixels. For a raster image both components are greater than zero; for a vector image
    /// it is the zero size unless the source states a pixel size.
    /// </summary>
    public Size2I PixelSize { get; }

    /// <summary>Gets the horizontal resolution of the source in dots per inch, or 0 when the source does not state one.</summary>
    public float DpiX { get; }

    /// <summary>Gets the vertical resolution of the source in dots per inch, or 0 when the source does not state one.</summary>
    public float DpiY { get; }

    /// <summary>Gets the color space of the source pixels.</summary>
    public ImageColorSpace ColorSpace { get; }

    /// <summary>Gets the identity of the ICC profile of the source, or <see langword="null"/> when it has none.</summary>
    public BlobId? IccProfile { get; }

    /// <summary>
    /// Gets the crop rectangle in the unit square of the image: <c>(0, 0, 1, 1)</c> for the whole image. The rectangle has a positive
    /// size and may extend beyond [0, 1], in which case the part outside the image is transparent.
    /// </summary>
    public RectangleF Crop { get; }

    /// <summary>Gets the effects that apply after the crop, in document order; <see cref="ImageEffectChain.Empty"/> when there are none.</summary>
    public ImageEffectChain Effects { get; }

    /// <summary>Gets the sub-list that draws a vector image, or <see langword="null"/> for a raster image.</summary>
    public SubListId? VectorContent { get; }

    /// <summary>Gets the intrinsic size of a vector image in points, or <see langword="null"/> for a raster image.</summary>
    public SizeF? VectorSize { get; }

    /// <summary>Gets a value that tells whether the image is a vector image that carries a sub-list instead of pixels.</summary>
    public bool IsVector => VectorContent is not null;

    /// <summary>
    /// Gets a value that tells whether a backend may copy the encoded source into its output unchanged, as far as the image itself is
    /// concerned (FR-DLS-054): the image has no effects, its crop is the whole image, it is a raster image, and its pixels need no
    /// color conversion to sRGB. Whether the backend can embed the codec is a question for <see cref="IsPassThroughEligibleFor"/>.
    /// </summary>
    /// <remarks>
    /// A color conversion is needed for <see cref="ImageColorSpace.Cmyk"/>, <see cref="ImageColorSpace.Lab"/> and
    /// <see cref="ImageColorSpace.ProfiledRgb"/>; the color space of the resource decides, so an <see cref="ImageColorSpace.Srgb"/> or
    /// <see cref="ImageColorSpace.Gray"/> image needs none even when <see cref="IccProfile"/> names a profile. A crop counts as the whole
    /// image when it equals <c>(0, 0, 1, 1)</c> as a number, so a crop with a negative zero is the whole image. Every other crop, including one that
    /// only adds padding, and every effect, including one that changes nothing, make the image ineligible.
    /// </remarks>
    public bool IsPassThroughEligible =>
        !IsVector
        && Effects.IsEmpty
        && HasFullCrop
        && !RequiresColorConversion;

    /// <summary>
    /// Tells whether a backend that embeds the given codecs unchanged may embed the encoded source: <see cref="IsPassThroughEligible"/>
    /// is true and the format of the image is in the set (FR-DLS-054).
    /// </summary>
    /// <param name="formats">The codecs that the backend embeds unchanged.</param>
    /// <returns>
    /// <see langword="true"/> when the image is eligible and <paramref name="formats"/> holds <see cref="Format"/>; never for
    /// <see cref="ImageFormat.Other"/> or a vector format, which no set holds.
    /// </returns>
    public bool IsPassThroughEligibleFor(PassThroughFormats formats)
    {
        return IsPassThroughEligible && formats.Contains(Format);
    }

    private bool HasFullCrop => Crop.X == 0f && Crop.Y == 0f && Crop.Width == 1f && Crop.Height == 1f;

    private bool RequiresColorConversion => ColorSpace is ImageColorSpace.Cmyk or ImageColorSpace.Lab or ImageColorSpace.ProfiledRgb;

    /// <summary>Creates the resource of a raster image.</summary>
    /// <param name="source">The identity of the encoded bytes; not the default (all-zero) ID.</param>
    /// <param name="format">The container format; not <see cref="ImageFormat.Emf"/>, <see cref="ImageFormat.Wmf"/> or <see cref="ImageFormat.Svg"/>.</param>
    /// <param name="pixelSize">The intrinsic size in pixels; both components greater than zero.</param>
    /// <param name="dpiX">The horizontal resolution in dots per inch, finite and not negative; 0 when unknown.</param>
    /// <param name="dpiY">The vertical resolution in dots per inch, finite and not negative; 0 when unknown.</param>
    /// <param name="colorSpace">The color space of the pixels.</param>
    /// <param name="iccProfile">The identity of the ICC profile, or <see langword="null"/>. Required for <see cref="ImageColorSpace.ProfiledRgb"/>.</param>
    /// <param name="crop">The crop rectangle in the unit square of the image, finite with a positive size, or <see langword="null"/> for the whole image.</param>
    /// <param name="effects">The effect chain, or <see langword="null"/> for none.</param>
    /// <returns>The resource.</returns>
    /// <exception cref="ArgumentException"><paramref name="source"/> or <paramref name="iccProfile"/> is the default ID, or <paramref name="colorSpace"/> is <see cref="ImageColorSpace.ProfiledRgb"/> without a profile.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="format"/> is a vector format or undefined, <paramref name="pixelSize"/> is empty, a resolution is negative or not finite,
    /// <paramref name="colorSpace"/> is undefined, or <paramref name="crop"/> is not finite or has no positive size.
    /// </exception>
    public static ImageResource CreateRaster(
        BlobId source,
        ImageFormat format,
        Size2I pixelSize,
        float dpiX = 0f,
        float dpiY = 0f,
        ImageColorSpace colorSpace = ImageColorSpace.Srgb,
        BlobId? iccProfile = null,
        RectangleF? crop = null,
        ImageEffectChain? effects = null)
    {
        RequireDefined(format, nameof(format));
        if (IsVectorFormat(format))
        {
            throw new ArgumentOutOfRangeException(nameof(format), format, "A vector format needs CreateVector.");
        }

        if (pixelSize.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(nameof(pixelSize), pixelSize, "The pixel size of a raster image must be greater than zero in both directions.");
        }

        PaintChecks.RequireNonNegative(dpiX, nameof(dpiX));
        PaintChecks.RequireNonNegative(dpiY, nameof(dpiY));
        RequireDefined(colorSpace, nameof(colorSpace));
        RequireBlob(source, nameof(source));
        if (iccProfile is { } profile)
        {
            RequireBlob(profile, nameof(iccProfile));
        }
        else if (colorSpace == ImageColorSpace.ProfiledRgb)
        {
            throw new ArgumentException("An image in the color space ProfiledRgb must carry its ICC profile.", nameof(iccProfile));
        }

        return new ImageResource(source, format, pixelSize, dpiX, dpiY, colorSpace, iccProfile, ResolveCrop(crop), effects ?? ImageEffectChain.Empty, null, null);
    }

    /// <summary>Creates the resource of a vector image that is drawn by a sub-list.</summary>
    /// <param name="source">The identity of the encoded bytes; not the default (all-zero) ID.</param>
    /// <param name="format">The format: <see cref="ImageFormat.Emf"/>, <see cref="ImageFormat.Wmf"/> or <see cref="ImageFormat.Svg"/>.</param>
    /// <param name="content">The sub-list that draws the image in a coordinate system of <paramref name="intrinsicSize"/> points.</param>
    /// <param name="intrinsicSize">The intrinsic size in points; both components finite and greater than zero.</param>
    /// <param name="crop">The crop rectangle in the unit square of the image, finite with a positive size, or <see langword="null"/> for the whole image.</param>
    /// <param name="effects">The effect chain, or <see langword="null"/> for none.</param>
    /// <param name="pixelSize">The pixel size the source states, or the default (zero size) when it states none; components not negative.</param>
    /// <returns>The resource.</returns>
    /// <exception cref="ArgumentException"><paramref name="source"/> is the default ID.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="format"/> is not a vector format, <paramref name="content"/> has a negative index, <paramref name="intrinsicSize"/> is not finite and
    /// positive, <paramref name="pixelSize"/> has a negative component, or <paramref name="crop"/> is not finite or has no positive size.
    /// </exception>
    public static ImageResource CreateVector(
        BlobId source,
        ImageFormat format,
        SubListId content,
        SizeF intrinsicSize,
        RectangleF? crop = null,
        ImageEffectChain? effects = null,
        Size2I pixelSize = default)
    {
        RequireDefined(format, nameof(format));
        if (!IsVectorFormat(format))
        {
            throw new ArgumentOutOfRangeException(nameof(format), format, "A raster format needs CreateRaster.");
        }

        RequireBlob(source, nameof(source));
        PaintChecks.RequireResourceIndex(content.Index, nameof(content));
        if (!intrinsicSize.IsFinite || intrinsicSize.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(nameof(intrinsicSize), intrinsicSize, "The intrinsic size of a vector image must be finite and greater than zero in both directions.");
        }

        if (pixelSize.Width < 0 || pixelSize.Height < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pixelSize), pixelSize, "The pixel size must not have a negative component.");
        }

        return new ImageResource(source, format, pixelSize, 0f, 0f, ImageColorSpace.Srgb, null, ResolveCrop(crop), effects ?? ImageEffectChain.Empty, content, intrinsicSize);
    }

    /// <summary>Tells whether two resources are equal.</summary>
    /// <param name="left">The first resource, or <see langword="null"/>.</param>
    /// <param name="right">The second resource, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when both are <see langword="null"/> or equal.</returns>
    public static bool operator ==(ImageResource? left, ImageResource? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>Tells whether two resources differ.</summary>
    /// <param name="left">The first resource, or <see langword="null"/>.</param>
    /// <param name="right">The second resource, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the resources are not equal.</returns>
    public static bool operator !=(ImageResource? left, ImageResource? right)
    {
        return !(left == right);
    }

    /// <summary>Tells whether another resource has the same source, description, crop, effects and vector content, comparing floating-point values bit by bit.</summary>
    /// <param name="other">The other resource, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the resources are equal.</returns>
    public bool Equals(ImageResource? other)
    {
        if (other is null)
        {
            return false;
        }

        return ReferenceEquals(this, other)
            || (Source.Equals(other.Source)
                && Format == other.Format
                && PixelSize.Equals(other.PixelSize)
                && Same(DpiX, other.DpiX)
                && Same(DpiY, other.DpiY)
                && ColorSpace == other.ColorSpace
                && Nullable.Equals(IccProfile, other.IccProfile)
                && Same(Crop.X, other.Crop.X)
                && Same(Crop.Y, other.Crop.Y)
                && Same(Crop.Width, other.Crop.Width)
                && Same(Crop.Height, other.Crop.Height)
                && Effects.Equals(other.Effects)
                && Nullable.Equals(VectorContent, other.VectorContent)
                && SameSize(VectorSize, other.VectorSize));
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return obj is ImageResource other && Equals(other);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Source);
        hash.Add(Format);
        hash.Add(PixelSize);
        hash.Add(BitConverter.SingleToInt32Bits(DpiX));
        hash.Add(BitConverter.SingleToInt32Bits(DpiY));
        hash.Add(ColorSpace);
        hash.Add(IccProfile);
        hash.Add(BitConverter.SingleToInt32Bits(Crop.X));
        hash.Add(BitConverter.SingleToInt32Bits(Crop.Y));
        hash.Add(BitConverter.SingleToInt32Bits(Crop.Width));
        hash.Add(BitConverter.SingleToInt32Bits(Crop.Height));
        hash.Add(Effects);
        hash.Add(VectorContent);
        hash.Add(VectorSize is { } vectorSize
            ? HashCode.Combine(BitConverter.SingleToInt32Bits(vectorSize.Width), BitConverter.SingleToInt32Bits(vectorSize.Height))
            : 0);
        return hash.ToHashCode();
    }

    /// <summary>Formats the resource with the invariant culture, for debugging.</summary>
    /// <returns>For example <c>ImageResource Png e3b0c442 1920 x 1080, crop (0, 0, 1, 1)</c>.</returns>
    public override string ToString()
    {
        string vector = VectorContent is { } content && VectorSize is { } size
            ? string.Create(CultureInfo.InvariantCulture, $", vector sub-list {content.Index} ({size.Width} x {size.Height} pt)")
            : string.Empty;
        string effects = Effects.IsEmpty ? string.Empty : string.Create(CultureInfo.InvariantCulture, $", {Effects.Count} effects");
        return string.Create(
            CultureInfo.InvariantCulture,
            $"ImageResource {Format} {Source.ToShortString()} {PixelSize}, crop ({Crop.X}, {Crop.Y}, {Crop.Width}, {Crop.Height}){effects}{vector}");
    }

    private static bool IsVectorFormat(ImageFormat format)
    {
        return format is ImageFormat.Emf or ImageFormat.Wmf or ImageFormat.Svg;
    }

    private static void RequireDefined(ImageFormat format, string paramName)
    {
        if ((uint)format > (uint)ImageFormat.Other)
        {
            throw new ArgumentOutOfRangeException(paramName, (int)format, "The value is not a defined ImageFormat.");
        }
    }

    private static void RequireDefined(ImageColorSpace colorSpace, string paramName)
    {
        if ((uint)colorSpace > (uint)ImageColorSpace.ProfiledRgb)
        {
            throw new ArgumentOutOfRangeException(paramName, (int)colorSpace, "The value is not a defined ImageColorSpace.");
        }
    }

    private static void RequireBlob(BlobId id, string paramName)
    {
        if (id.IsDefault)
        {
            throw new ArgumentException("The blob ID must not be the default (all-zero) ID, which no content has.", paramName);
        }
    }

    private static RectangleF ResolveCrop(RectangleF? crop)
    {
        if (crop is not { } rectangle)
        {
            return s_fullCrop;
        }

        PaintChecks.RequireRectangle(rectangle, nameof(crop), positiveSize: true);
        return rectangle;
    }

    private static bool Same(float left, float right)
    {
        return BitConverter.SingleToInt32Bits(left) == BitConverter.SingleToInt32Bits(right);
    }

    private static bool SameSize(SizeF? left, SizeF? right)
    {
        if (left is not { } a)
        {
            return right is null;
        }

        return right is { } b && Same(a.Width, b.Width) && Same(a.Height, b.Height);
    }
}
