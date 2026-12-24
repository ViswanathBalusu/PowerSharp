// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Xml;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Xps.Writer;

/// <summary>An image part that a tile brush refers to, and the size of the image in it.</summary>
/// <param name="PartName">The part name of the image, for example <c>/Documents/1/Resources/Images/&lt;hash&gt;.png</c> (<see cref="XpsPartNames"/>).</param>
/// <param name="NaturalWidth">The width of the image in XPS units (1/96 inch) at the resolution it is stored with (spec 28 section 6.5); above zero.</param>
/// <param name="NaturalHeight">The height of the image in XPS units at the resolution it is stored with; above zero.</param>
internal readonly record struct XpsImageSource(string PartName, double NaturalWidth, double NaturalHeight);

/// <summary>
/// Hands out the image part of an image resource, the seam of the image registry (T28.08.01): it interns the image (encoding, pass-through, resolution reduction), records that the page
/// refers to the part (FR-XPS-016, <see cref="XpsRelationships.ForPage"/>) and says how large the stored image is.
/// </summary>
/// <param name="page">The page whose resources hold the image.</param>
/// <param name="image">The image.</param>
/// <returns>The part and the natural size of the image in it.</returns>
internal delegate XpsImageSource XpsImageSourceResolver(DisplayList page, ImageId image);

/// <summary>
/// A <c>VisualBrush</c> (the tile is a sub-list) or <c>ImageBrush</c> (the tile is an image) with every attribute formatted (<see cref="XpsPatternWriter"/>), so that writing it cannot fail on a number.
/// </summary>
internal sealed class XpsTileBrush : IXpsBrush
{
    private readonly KeyValuePair<string, string>[] _attributes;
    private readonly Action<XmlWriter, string>? _writeVisual;

    internal XpsTileBrush(string element, KeyValuePair<string, string>[] attributes, Action<XmlWriter, string>? writeVisual)
    {
        Element = element;
        _attributes = attributes;
        _writeVisual = writeVisual;
    }

    /// <summary>Gets the name of the brush element, <c>VisualBrush</c> or <c>ImageBrush</c>.</summary>
    public string Element { get; }

    /// <summary>Gets the attributes of the brush element in the order they are written.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Attributes => _attributes;

    /// <inheritdoc/>
    public string? ReferenceValue => null;

    /// <summary>
    /// Writes the brush element; a <c>VisualBrush</c> has the property element <c>VisualBrush.Visual</c> after its attributes, whose content the writer of the visual puts there (the tile as a canvas).
    /// </summary>
    /// <param name="xml">The writer.</param>
    /// <param name="ns">The namespace of the markup.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void Write(XmlWriter xml, string ns)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(ns);
        WriteCore(xml, ns, null, null);
    }

    /// <inheritdoc/>
    public void WriteResource(XmlWriter xml, string ns, string keyNamespace, string key)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(ns);
        ArgumentNullException.ThrowIfNull(keyNamespace);
        ArgumentNullException.ThrowIfNull(key);
        WriteCore(xml, ns, keyNamespace, key);
    }

    private void WriteCore(XmlWriter xml, string ns, string? keyNamespace, string? key)
    {
        xml.WriteStartElement(Element, ns);
        if (key is not null)
        {
            xml.WriteAttributeString("x", "Key", keyNamespace, key);
        }

        foreach (KeyValuePair<string, string> attribute in _attributes)
        {
            xml.WriteAttributeString(attribute.Key, attribute.Value);
        }

        if (_writeVisual is not null)
        {
            xml.WriteStartElement(Element + ".Visual", ns);
            _writeVisual(xml, ns);
            xml.WriteEndElement();
        }

        xml.WriteEndElement();
    }

    /// <inheritdoc/>
    public void WriteProperty(XmlWriter xml, string ns, string property)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(ns);
        ArgumentNullException.ThrowIfNull(property);
        xml.WriteStartElement(property, ns);
        Write(xml, ns);
        xml.WriteEndElement();
    }
}

/// <summary>
/// Writes <see cref="PatternPaint"/> as a tiled brush (spec 28 FR-XPS-045; ECMA-388, <c>VisualBrush</c> and <c>ImageBrush</c>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Tile.</b> The paint repeats its tile rectangle at the width and height of the rectangle from its origin, in tile space, and the paint transform maps tile space to the space of the command. A tiled XPS
/// brush does exactly that: <c>Viewport</c> is the tile rectangle with <c>ViewportUnits="Absolute"</c> in the coordinate space of the brush, <c>TileMode="Tile"</c> repeats it, and <c>Transform</c> is the paint transform
/// as it is (SR-XPS-023; left out for the identity). For a sub-list tile the visual is drawn in tile space, so its <c>Viewbox</c> is the same rectangle (<c>ViewboxUnits="Absolute"</c>) and the viewbox maps onto the
/// viewport without scaling; the viewbox also clips what the sub-list draws outside the tile. Attributes are written in the order <c>Viewbox</c>, <c>Viewport</c>, <c>ViewboxUnits</c>, <c>ViewportUnits</c>, <c>TileMode</c>,
/// <c>Transform</c> and, for an image, <c>ImageSource</c>.
/// </para>
/// <para>
/// <b>Sub-list tiles</b> (<see cref="PatternPaint.TileSubList"/>) are a <c>VisualBrush</c> whose <c>VisualBrush.Visual</c> holds a canvas with the commands of the sub-list; the page emitter writes the canvas through the delegate
/// of <see cref="PrepareVisual"/>, because only it knows how a command becomes markup. <b>Image tiles</b> (<see cref="PatternPaint.TileImage"/>) are an <c>ImageBrush</c> whose <c>ImageSource</c> is the part of the image
/// (<see cref="XpsImageSourceResolver"/>, the seam of T28.08.01) and whose <c>Viewbox</c> is the cropped part of the image in its natural size (spec 28 section 6.5: the normalized crop times the natural size in
/// XPS units); the image is stretched over the tile as the display list says. A vector image or one with effects is not an <c>ImageBrush</c> and is refused with <see cref="NotSupportedException"/> (T28.08.03, T28.05.02).
/// </para>
/// <para>
/// <b>Nothing.</b> A paint transform that cannot be inverted draws nothing (FR-DLS-037). <b>Too small.</b> A tile that is written with no width or height at the coordinate precision (1/10,000) would turn the brush
/// off in a consumer, while the display list repeats very fine detail; spec 28 has no limit for it, so <see cref="NotSupportedException"/> says so instead of drawing nothing.
/// </para>
/// </remarks>
internal static class XpsPatternWriter
{
    private const double UnitsPerInch = 96.0;
    private const string IdentityMatrix = "1,0,0,1,0,0";

    /// <summary>Tells whether a pattern draws anything at all: a paint transform that cannot be inverted draws nothing (FR-DLS-037).</summary>
    /// <param name="paint">The pattern.</param>
    /// <returns><see langword="false"/> when the pattern draws nothing.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    public static bool IsVisible(PatternPaint paint)
    {
        ArgumentNullException.ThrowIfNull(paint);
        return Affine.TryInvert(paint.Transform, out _);
    }

    /// <summary>Gets the natural size of an image in XPS units: its pixels at its own resolution, where a resolution that the source does not state (0) counts as 96 dpi (spec 28 section 6.5).</summary>
    /// <param name="image">A raster image resource.</param>
    /// <returns>The width and height before the crop.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    public static (double Width, double Height) NaturalSize(ImageResource image)
    {
        ArgumentNullException.ThrowIfNull(image);
        double dpiX = image.DpiX > 0f ? image.DpiX : UnitsPerInch;
        double dpiY = image.DpiY > 0f ? image.DpiY : UnitsPerInch;
        return (image.PixelSize.Width * UnitsPerInch / dpiX, image.PixelSize.Height * UnitsPerInch / dpiY);
    }

    /// <summary>Formats the <c>VisualBrush</c> of a pattern whose tile is a sub-list.</summary>
    /// <param name="paint">A visible pattern with a sub-list tile.</param>
    /// <param name="writeVisual">
    /// Writes the visual, the canvas that holds the commands of the sub-list in tile space, between <c>VisualBrush.Visual</c> and its end; called when the brush is written, with the XML writer and the
    /// namespace of the markup.
    /// </param>
    /// <returns>The brush.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="paint"/> is not a sub-list pattern, or a coordinate is larger than 1e9 in magnitude.</exception>
    /// <exception cref="NotSupportedException">The tile is written with no width or no height.</exception>
    public static XpsTileBrush PrepareVisual(PatternPaint paint, Action<XmlWriter, string> writeVisual)
    {
        ArgumentNullException.ThrowIfNull(paint);
        ArgumentNullException.ThrowIfNull(writeVisual);
        if (paint.TileSubList is null)
        {
            throw new ArgumentException("The pattern has no sub-list tile.", nameof(paint));
        }

        string tile = TileRectangle(paint);
        return new XpsTileBrush("VisualBrush", [.. Attributes(tile, tile), .. Transform(paint)], writeVisual);
    }

    /// <summary>Formats the <c>ImageBrush</c> of a pattern whose tile is an image.</summary>
    /// <param name="paint">A visible pattern with an image tile.</param>
    /// <param name="image">The image resource of the tile.</param>
    /// <param name="source">The image part and the natural size of the stored image (<see cref="XpsImageSourceResolver"/>).</param>
    /// <returns>The brush.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="paint"/> is not an image pattern, the natural size is not above zero, or a coordinate is larger than 1e9 in magnitude.</exception>
    /// <exception cref="NotSupportedException">The tile is written with no width or no height, or the image is a vector image or has effects.</exception>
    public static XpsTileBrush PrepareImage(PatternPaint paint, ImageResource image, XpsImageSource source)
    {
        ArgumentNullException.ThrowIfNull(paint);
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(source.PartName);
        if (paint.TileImage is null)
        {
            throw new ArgumentException("The pattern has no image tile.", nameof(paint));
        }

        RequireBrushImage(image);
        if (!(source.NaturalWidth > 0d && source.NaturalHeight > 0d && double.IsFinite(source.NaturalWidth) && double.IsFinite(source.NaturalHeight)))
        {
            throw new ArgumentException("The natural size of the image is above zero.", nameof(source));
        }

        RectangleF crop = image.Crop;
        string viewbox = Rectangle(crop.X * source.NaturalWidth, crop.Y * source.NaturalHeight, crop.Width * source.NaturalWidth, crop.Height * source.NaturalHeight);
        return new XpsTileBrush("ImageBrush", [.. Attributes(viewbox, TileRectangle(paint)), .. Transform(paint), new("ImageSource", source.PartName)], writeVisual: null);
    }

    /// <summary>Refuses an image that an <c>ImageBrush</c> cannot show: a vector image or one with effects.</summary>
    /// <param name="image">The image resource of the tile.</param>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The image is a vector image or has effects.</exception>
    public static void RequireBrushImage(ImageResource image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.IsVector)
        {
            throw new NotSupportedException("A pattern whose tile is a vector image cannot be an ImageBrush; it needs the vector image writer of T28.08.03 (FR-XPS-045).");
        }

        if (!image.Effects.IsEmpty)
        {
            throw new NotSupportedException("A pattern whose tile image has effects cannot be an ImageBrush; it needs the effect islands of T28.05.02 (FR-XPS-045).");
        }
    }

    /// <summary>Tells whether the tile of a pattern has a width and a height at the precision of the coordinates of XPS; a smaller one is drawn as pixels.</summary>
    /// <param name="paint">The pattern.</param>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    public static bool HasWritableTile(PatternPaint paint)
    {
        ArgumentNullException.ThrowIfNull(paint);
        return XpsNumberFormat.Coordinate(paint.TileRect.Width) != "0" && XpsNumberFormat.Coordinate(paint.TileRect.Height) != "0";
    }

    private static KeyValuePair<string, string>[] Attributes(string viewbox, string viewport)
    {
        return
        [
            new("Viewbox", viewbox),
            new("Viewport", viewport),
            new("ViewboxUnits", "Absolute"),
            new("ViewportUnits", "Absolute"),
            new("TileMode", "Tile"),
        ];
    }

    private static KeyValuePair<string, string>[] Transform(PatternPaint paint)
    {
        Matrix3x2 transform = paint.Transform;
        string text = XpsNumberFormat.Matrix(transform.M11, transform.M12, transform.M21, transform.M22, transform.M31, transform.M32);
        return string.Equals(text, IdentityMatrix, StringComparison.Ordinal) ? [] : [new("Transform", text)];
    }

    // The tile rectangle as "x,y,width,height", refused when the size is written as zero.
    private static string TileRectangle(PatternPaint paint)
    {
        RectangleF tile = paint.TileRect;
        string width = XpsNumberFormat.Coordinate(tile.Width);
        string height = XpsNumberFormat.Coordinate(tile.Height);
        if (!HasWritableTile(paint))
        {
            throw new NotSupportedException(
                "A pattern tile that is too small to write to XPS (its width or height is written as 0 at the coordinate precision) needs pattern limits that spec 28 does not define yet (FR-XPS-045).");
        }

        return XpsNumberFormat.Coordinate(tile.X) + "," + XpsNumberFormat.Coordinate(tile.Y) + "," + width + "," + height;
    }

    private static string Rectangle(double x, double y, double width, double height)
    {
        return XpsNumberFormat.Coordinate(x) + "," + XpsNumberFormat.Coordinate(y) + "," + XpsNumberFormat.Coordinate(width) + "," + XpsNumberFormat.Coordinate(height);
    }
}
