// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Svg.Writer;

/// <summary>
/// Writes the element that draws an image over a placement (the seam of the image writer, T29.07.01, FR-SVG-050): one closed element, normally the unit-square
/// <c>&lt;image x="0" y="0" width="1" height="1" preserveAspectRatio="none" transform="matrix(…)"&gt;</c>, or a <c>&lt;use&gt;</c> of a defined image (FR-SVG-055).
/// </summary>
/// <param name="buffer">The buffer that receives the element.</param>
/// <param name="page">The page whose resources hold <paramref name="image"/>.</param>
/// <param name="image">The image, with its crop and effects: the <em>cropped</em> image is what fills the unit square.</param>
/// <param name="placement">The matrix that maps the unit square of the image to the space of the element: the image covers <c>(0, 0)</c> to <c>(1, 1)</c> before it.</param>
internal delegate void SvgImagePlacementWriter(SvgPageBuffer buffer, DisplayList page, ImageId image, Matrix3x2 placement);

/// <summary>The grid of tiles of a pattern or tiled image in tiling space: where tile (0, 0) starts and how large a tile is.</summary>
/// <param name="OriginX">The x coordinate of the left edge of the tile in column 0.</param>
/// <param name="OriginY">The y coordinate of the top edge of the tile in row 0.</param>
/// <param name="TileWidth">The width of a tile; greater than zero.</param>
/// <param name="TileHeight">The height of a tile; greater than zero.</param>
internal readonly record struct SvgTileGrid(double OriginX, double OriginY, double TileWidth, double TileHeight);

/// <summary>A tile pattern whose content is being written (<see cref="SvgPatternWriter.BeginTilePattern"/>).</summary>
/// <param name="Buffer">The buffer of the pattern.</param>
/// <param name="Shifted">Whether the content is inside the group that moves it to the origin of the tile.</param>
/// <param name="ContentStart">The number of operations in the buffer before the content.</param>
internal readonly record struct SvgOpenTilePattern(SvgPageBuffer Buffer, bool Shifted, int ContentStart);

/// <summary>
/// Writes <see cref="PatternPaint"/> and tiled <see cref="ImagePaint"/> as user-space patterns (spec 29 FR-SVG-031, SR-SVG-012): <c>&lt;pattern patternUnits="userSpaceOnUse"&gt;</c> with <c>x</c>, <c>y</c>,
/// <c>width</c>, <c>height</c> and <c>patternTransform</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Space.</b> The paint transform maps tile space to the space of the command, which is the user space of the element that refers to the pattern (the groups write the transforms of the display list
/// first, as for gradients, <see cref="SvgGradientWriter"/>). The pattern has its tile at <c>x="0" y="0"</c> and the content of the tile starts at the tile's own origin, so that the output means the same
/// whether a consumer puts the origin of the tile content at the corner of the tile or leaves it at the origin of the pattern coordinate system (both read SVG 1.1 section 13.3); the origin of the tile
/// in tiling space is part of <c>patternTransform</c>, <c>translate(origin) × paint transform</c> (six fractional digits, left out for the identity), and the content of a sub-list tile, which is drawn in tiling space,
/// is wrapped in <c>&lt;g transform="matrix(1 0 0 1 -x -y)"&gt;</c> when the tile rectangle does not start at the origin. The tile repeats at its own width and height, as the display list says.
/// </para>
/// <para>
/// <b>Sub-list tiles</b> (<see cref="PatternPaint.TileSubList"/>) are drawn into the pattern by the page emitter (<see cref="BeginTilePattern"/> and <see cref="EndTilePattern"/> frame its content); a tile that draws nothing
/// is no pattern. <b>Image tiles</b> are one <c>&lt;image&gt;</c> over the tile, which <see cref="SvgImagePlacementWriter"/> writes (the image encoding of T29.07.01; the pattern holds its structure only).
/// </para>
/// <para>
/// <b>Image paints (SR-SVG-012).</b> The tile of an <see cref="ImagePaint"/> is the natural size of its image (<see cref="NaturalSize"/>) times the scale, and the first tile is placed by the alignment
/// against the bounds of the painted area, as the reference evaluator does (<see cref="TryCreateGrid"/>). <see cref="ImageTileMode.Tile"/> is a pattern of one image. <see cref="ImageTileMode.FlipX"/>,
/// <see cref="ImageTileMode.FlipY"/> and <see cref="ImageTileMode.FlipXY"/> are patterns of <em>two or four</em> copies in a tile twice as wide, as high, or both, the odd columns and rows mirrored about the
/// center of their own tile (so tile (1, 0) of FlipXY is mirrored horizontally only), which makes the repeat of the display list. <see cref="ImageTileMode.None"/> paints only tile (0, 0): it is no pattern but
/// a single image, <see cref="ImagePlacement"/> over the unit square, which the page emitter clips to the painted area.
/// </para>
/// <para>
/// <b>Too small.</b> A tile whose width or height is written as 0 at the coordinate precision turns the pattern off in every consumer, and the display list means a repeat of very fine detail
/// (<see cref="IsWritable"/>): the page emitter writes such a paint as a picture, and this writer refuses it with <see cref="NotSupportedException"/>.
/// </para>
/// <para>Equal patterns are written once (<see cref="SvgDefinitions"/>, FR-SVG-032).</para>
/// </remarks>
internal static class SvgPatternWriter
{
    private const double PointsPerInch = 72.0;
    private const double DefaultDpi = 96.0;
    private const string IdentityMatrix = "matrix(1 0 0 1 0 0)";

    /// <summary>Gets the natural size of an image in points: its size at its own resolution, after the crop (spec 03 section 4.3; the sizing rule of the reference evaluator).</summary>
    /// <param name="image">The image resource.</param>
    /// <returns>
    /// For a raster image the pixel size times the size of the crop times 72 over the resolution in dots per inch of each axis, where a resolution that the source does not state (0) counts as 96;
    /// for a vector image the intrinsic size in points times the size of the crop.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    public static SizeF NaturalSize(ImageResource image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.VectorSize is { } vector)
        {
            return new SizeF((float)((double)vector.Width * image.Crop.Width), (float)((double)vector.Height * image.Crop.Height));
        }

        double dpiX = image.DpiX > 0f ? image.DpiX : DefaultDpi;
        double dpiY = image.DpiY > 0f ? image.DpiY : DefaultDpi;
        double width = image.PixelSize.Width * (double)image.Crop.Width * PointsPerInch / dpiX;
        double height = image.PixelSize.Height * (double)image.Crop.Height * PointsPerInch / dpiY;
        return new SizeF((float)width, (float)height);
    }

    /// <summary>Gets the grid of a sub-list or image pattern: the tile rectangle.</summary>
    /// <param name="paint">The pattern.</param>
    /// <returns>The origin and size of the tile rectangle.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    public static SvgTileGrid GridOf(PatternPaint paint)
    {
        ArgumentNullException.ThrowIfNull(paint);
        return new SvgTileGrid(paint.TileRect.X, paint.TileRect.Y, paint.TileRect.Width, paint.TileRect.Height);
    }

    /// <summary>Gets the grid of an image paint in the area it paints (SR-SVG-012).</summary>
    /// <param name="paint">The paint.</param>
    /// <param name="image">The image resource of the paint.</param>
    /// <param name="fillBox">The bounds of the painted area in tiling space (the bounds of the shape mapped by the inverse of the paint transform).</param>
    /// <param name="grid">The grid: tile (0, 0) is placed so that its alignment point is the alignment point of the fill box.</param>
    /// <returns><see langword="false"/> when the natural size of the image or the box is not finite and positive: the paint draws nothing.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> or <paramref name="image"/> is <see langword="null"/>.</exception>
    public static bool TryCreateGrid(ImagePaint paint, ImageResource image, RectangleF fillBox, out SvgTileGrid grid)
    {
        ArgumentNullException.ThrowIfNull(paint);
        ArgumentNullException.ThrowIfNull(image);
        grid = default;
        SizeF natural = NaturalSize(image);
        if (!natural.IsFinite || natural.IsEmpty || !fillBox.IsFinite)
        {
            return false;
        }

        double width = (double)natural.Width * paint.ScaleX;
        double height = (double)natural.Height * paint.ScaleY;
        (double anchorX, double anchorY) = Anchor(paint.Alignment);
        double originX = fillBox.X + (((double)fillBox.Width - width) * anchorX);
        double originY = fillBox.Y + (((double)fillBox.Height - height) * anchorY);
        if (!(width > 0d && height > 0d && double.IsFinite(width) && double.IsFinite(height) && double.IsFinite(originX) && double.IsFinite(originY)))
        {
            return false;
        }

        grid = new SvgTileGrid(originX, originY, width, height);
        return true;
    }

    /// <summary>Gets the placement of the image of <see cref="ImageTileMode.None"/> in the space of the command: the unit square mapped to tile (0, 0), then by the paint transform.</summary>
    /// <param name="grid">The grid of the paint.</param>
    /// <param name="transform">The paint transform.</param>
    /// <returns>The matrix for <see cref="SvgImagePlacementWriter"/>.</returns>
    public static Matrix3x2 ImagePlacement(SvgTileGrid grid, Matrix3x2 transform)
    {
        return Then(grid.TileWidth, 0d, 0d, grid.TileHeight, grid.OriginX, grid.OriginY, transform);
    }

    /// <summary>
    /// Opens the pattern of a tile whose content is drawn by someone else (the page emitter, for the sub-list of a <see cref="PatternPaint"/>, which is drawn in tiling space): writes the
    /// <c>&lt;pattern&gt;</c> start tag with its attributes, and the group that moves the content to the origin of the tile when the tile does not start there. The content follows, then <see cref="EndTilePattern"/>.
    /// </summary>
    /// <param name="buffer">The buffer of the pattern, an open buffer that has had no element written to it.</param>
    /// <param name="grid">The tile rectangle.</param>
    /// <param name="transform">The paint transform.</param>
    /// <returns>The open pattern.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="buffer"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The tile is written with no width or no height.</exception>
    public static SvgOpenTilePattern BeginTilePattern(SvgPageBuffer buffer, SvgTileGrid grid, Matrix3x2 transform)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        StartPattern(buffer, grid.TileWidth, grid.TileHeight, grid, transform);
        string shift = SvgNumberFormat.FormatMatrix(1d, 0d, 0d, 1d, -grid.OriginX, -grid.OriginY);
        bool shifted = shift != IdentityMatrix;
        if (shifted)
        {
            _ = buffer.StartElement("g").Attribute(SvgGroupWriter.TransformAttribute, shift);
        }

        return new SvgOpenTilePattern(buffer, shifted, buffer.OperationCount);
    }

    /// <summary>Ends the pattern that <see cref="BeginTilePattern"/> opened and defines it.</summary>
    /// <param name="definitions">The definitions of the document, which intern it.</param>
    /// <param name="pattern">The open pattern, after its content was written.</param>
    /// <returns><c>{prefix}pt{n}</c>, to refer to as <c>url(#id)</c>; <see langword="null"/> when the content wrote nothing, so that the pattern paints nothing.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="definitions"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">An element of the content is still open.</exception>
    public static string? EndTilePattern(SvgDefinitions definitions, SvgOpenTilePattern pattern)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        SvgPageBuffer buffer = pattern.Buffer;
        if (buffer.OperationCount == pattern.ContentStart)
        {
            return null;
        }

        if (pattern.Shifted)
        {
            _ = buffer.EndElement();
        }

        return definitions.GetOrAdd(SvgDefinitionKind.Pattern, buffer.EndElement());
    }
    /// <summary>Defines the pattern of an image tile, and returns its ID: one image (<see cref="ImageTileMode.Tile"/>), or two or four mirrored copies for the flip modes (SR-SVG-012).</summary>
    /// <param name="definitions">The definitions of the document, which intern it.</param>
    /// <param name="coordinateDecimals">The number of fractional digits of coordinates (FR-SVG-018), 0 to 6.</param>
    /// <param name="page">The page whose resources hold the image.</param>
    /// <param name="image">The image.</param>
    /// <param name="grid">The size of one tile and where tile (0, 0) starts, in tiling space.</param>
    /// <param name="mode">Not <see cref="ImageTileMode.None"/>, which is no pattern.</param>
    /// <param name="transform">The paint transform.</param>
    /// <param name="writeImage">The image writer that draws one copy.</param>
    /// <returns><c>{prefix}pt{n}</c>, to refer to as <c>url(#id)</c>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="coordinateDecimals"/> is outside 0 to 6, or <paramref name="mode"/> is not a repeating mode.</exception>
    /// <exception cref="NotSupportedException">The tile is written with no width or no height.</exception>
    public static string DefineImagePattern(
        SvgDefinitions definitions,
        int coordinateDecimals,
        DisplayList page,
        ImageId image,
        SvgTileGrid grid,
        ImageTileMode mode,
        Matrix3x2 transform,
        SvgImagePlacementWriter writeImage)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(writeImage);
        if (mode is not (ImageTileMode.Tile or ImageTileMode.FlipX or ImageTileMode.FlipY or ImageTileMode.FlipXY))
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "Only the repeating modes are patterns; ImageTileMode.None is a single image.");
        }

        bool flipX = mode is ImageTileMode.FlipX or ImageTileMode.FlipXY;
        bool flipY = mode is ImageTileMode.FlipY or ImageTileMode.FlipXY;
        int columns = flipX ? 2 : 1;
        int rows = flipY ? 2 : 1;
        double width = grid.TileWidth;
        double height = grid.TileHeight;
        var buffer = new SvgPageBuffer(coordinateDecimals);
        StartPattern(buffer, columns * width, rows * height, grid, transform);
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                // Tile (1, j) is mirrored horizontally about its own center, tile (i, 1) vertically: x = (column + (1 - u)) × width when mirrored.
                bool mirrorX = column == 1;
                bool mirrorY = row == 1;
                var placement = new Matrix3x2(
                    (float)(mirrorX ? -width : width),
                    0f,
                    0f,
                    (float)(mirrorY ? -height : height),
                    (float)((column + (mirrorX ? 1 : 0)) * width),
                    (float)((row + (mirrorY ? 1 : 0)) * height));
                writeImage(buffer, page, image, placement);
            }
        }

        return definitions.GetOrAdd(SvgDefinitionKind.Pattern, buffer.EndElement());
    }

    /// <summary>Gets a value that tells whether the size of a tile is more than zero as it is written; a smaller one switches the pattern off in a browser.</summary>
    /// <param name="grid">The tiles.</param>
    /// <param name="coordinateDecimals">The number of decimals of coordinates.</param>
    /// <returns><see langword="false"/> when the pattern cannot be written.</returns>
    public static bool IsWritable(SvgTileGrid grid, int coordinateDecimals)
    {
        return !IsZero(grid.TileWidth, coordinateDecimals) && !IsZero(grid.TileHeight, coordinateDecimals);
    }

    /// <summary>Writes <c>fill="url(#id)"</c> on the open start tag.</summary>
    /// <param name="buffer">The buffer; a start tag is open.</param>
    /// <param name="id">The ID of the pattern.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void WriteFill(SvgPageBuffer buffer, string id)
    {
        SvgGradientWriter.WriteFill(buffer, id);
    }

    /// <summary>Writes <c>stroke="url(#id)"</c> on the open start tag.</summary>
    /// <param name="buffer">The buffer; a start tag is open.</param>
    /// <param name="id">The ID of the pattern.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void WriteStroke(SvgPageBuffer buffer, string id)
    {
        SvgGradientWriter.WriteStroke(buffer, id);
    }

    // The open <pattern> element: units, tile at the origin with the size of the repeat, and the transform that puts the tile where it belongs.
    private static void StartPattern(SvgPageBuffer buffer, double repeatWidth, double repeatHeight, SvgTileGrid grid, Matrix3x2 transform)
    {
        if (IsZero(repeatWidth, buffer.CoordinateDecimals) || IsZero(repeatHeight, buffer.CoordinateDecimals))
        {
            throw new NotSupportedException(
                "A pattern tile that is too small to write to SVG (its width or height is written as 0 at the coordinate precision) needs a raster island (FR-SVG-031, FR-SVG-047).");
        }

        _ = buffer.StartElement("pattern")
            .Attribute("patternUnits", "userSpaceOnUse")
            .Attribute("x", 0d)
            .Attribute("y", 0d)
            .Attribute("width", repeatWidth)
            .Attribute("height", repeatHeight);
        Matrix3x2 placed = Then(1d, 0d, 0d, 1d, grid.OriginX, grid.OriginY, transform);
        string matrix = SvgNumberFormat.FormatMatrix(placed.M11, placed.M12, placed.M21, placed.M22, placed.M31, placed.M32);
        if (matrix != IdentityMatrix)
        {
            _ = buffer.Attribute("patternTransform", matrix);
        }
    }

    private static bool IsZero(double value, int decimals)
    {
        string text = SvgNumberFormat.Format(value, decimals);
        return text is "0" or "-0";
    }

    // (a b c d e f) followed by `then`, in the row-vector convention of the display list, computed in double and rounded once.
    private static Matrix3x2 Then(double a, double b, double c, double d, double e, double f, Matrix3x2 then)
    {
        return new Matrix3x2(
            (float)((a * then.M11) + (b * then.M21)),
            (float)((a * then.M12) + (b * then.M22)),
            (float)((c * then.M11) + (d * then.M21)),
            (float)((c * then.M12) + (d * then.M22)),
            (float)((e * then.M11) + (f * then.M21) + then.M31),
            (float)((e * then.M12) + (f * then.M22) + then.M32));
    }

    // The point of the tile and of the fill box that coincide, as the fraction of the free room that the origin moves (spec 03 section 4.3).
    private static (double X, double Y) Anchor(ImageAlignment alignment)
    {
        return alignment switch
        {
            ImageAlignment.TopLeft => (0d, 0d),
            ImageAlignment.Top => (0.5d, 0d),
            ImageAlignment.TopRight => (1d, 0d),
            ImageAlignment.Left => (0d, 0.5d),
            ImageAlignment.Center => (0.5d, 0.5d),
            ImageAlignment.Right => (1d, 0.5d),
            ImageAlignment.BottomLeft => (0d, 1d),
            ImageAlignment.Bottom => (0.5d, 1d),
            _ => (1d, 1d),
        };
    }
}
