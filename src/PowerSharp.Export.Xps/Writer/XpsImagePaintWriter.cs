// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using PowerSharp.Export.Xps.Images;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Xps.Writer;

/// <summary>Writes image paints as tiled <c>ImageBrush</c> elements (spec 28 FR-XPS-046, SR-XPS-022).</summary>
internal static class XpsImagePaintWriter
{
    /// <summary>Makes the <c>ImageBrush</c> of an image paint over the bounds of the geometry that it paints (SR-SVG-012 for the grid); null when it paints nothing.</summary>
    public static IXpsBrush? Brush(XpsRendition rendition, ImagePaint paint, ImageResource image, RectangleF geometry, Matrix3x2 current)
    {
        if (image.IsVector || image.Format is PowerSharp.Graphics.Images.ImageFormat.Emf || !Matrix3x2.Invert(paint.Transform, out Matrix3x2 inverse))
        {
            return null;
        }

        (double naturalWidth, double naturalHeight) = XpsPatternWriter.NaturalSize(image);
        double width = naturalWidth * paint.ScaleX;
        double height = naturalHeight * paint.ScaleY;
        if (!(width > 0d && height > 0d && double.IsFinite(width) && double.IsFinite(height)))
        {
            return null;
        }

        Vector2 low = new(float.MaxValue);
        Vector2 high = new(float.MinValue);
        foreach (Vector2 corner in (ReadOnlySpan<Vector2>)[new(geometry.Left, geometry.Top), new(geometry.Right, geometry.Top), new(geometry.Right, geometry.Bottom), new(geometry.Left, geometry.Bottom)])
        {
            var p = Vector2.Transform(corner, inverse);
            low = Vector2.Min(low, p);
            high = Vector2.Max(high, p);
        }

        int alignment = (int)paint.Alignment;
        double x = low.X + ((high.X - low.X - width) * (alignment % 3) / 2d);
        double y = low.Y + ((high.Y - low.Y - height) * (alignment / 3) / 2d);
        int index = rendition.Images.Intern(XpsRenditionKind.Picture, image);
        Matrix3x2 placed = paint.Transform * current;
        rendition.Images.Place(index, new Vector2(placed.M11, placed.M12).Length() * width, new Vector2(placed.M21, placed.M22).Length() * height);
        rendition.UseImage(index);
        var attributes = new List<KeyValuePair<string, string>>
        {
            new("Viewbox", XpsImagePlacement.ViewboxToken(index, new RectangleF(0f, 0f, 1f, 1f))),
            new("ViewboxUnits", "Absolute"),
            new("Viewport", string.Create(CultureInfo.InvariantCulture, $"{XpsNumberFormat.Coordinate(x)},{XpsNumberFormat.Coordinate(y)},{XpsNumberFormat.Coordinate(width)},{XpsNumberFormat.Coordinate(height)}")),
            new("ViewportUnits", "Absolute"),
            new("TileMode", paint.TileMode switch
            {
                ImageTileMode.Tile => "Tile",
                ImageTileMode.FlipX => "FlipX",
                ImageTileMode.FlipY => "FlipY",
                ImageTileMode.FlipXY => "FlipXY",
                _ => "None",
            }),
        };
        Matrix3x2 m = paint.Transform;
        if (!m.IsIdentity)
        {
            attributes.Add(new("Transform", XpsNumberFormat.Matrix(m.M11, m.M12, m.M21, m.M22, m.M31, m.M32)));
        }

        attributes.Add(new("ImageSource", XpsImagePlacement.ImageToken(index)));
        return new XpsTileBrush("ImageBrush", [.. attributes], writeVisual: null);
    }
}
