// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Pdf.Reuse;

/// <summary>What <see cref="PatternLimits"/> found about a pattern fill (spec 27 FR-PDF-134).</summary>
internal enum PatternLimitVerdict
{
    /// <summary>The tile is at least 0.5 pt in both directions and the fill needs at most 1,000,000 tiles: the pattern stays vector.</summary>
    Within = 0,

    /// <summary>A side of the tile is shorter than 0.5 pt on the page: the fill is a raster island.</summary>
    TileTooSmall = 1,

    /// <summary>The fill needs more than 1,000,000 tiles to cover it: the fill is a raster island.</summary>
    TooManyTiles = 2,
}

/// <summary>The result of one check of a pattern fill against the limits.</summary>
/// <param name="Verdict">What was found.</param>
/// <param name="TileWidth">The length on the page, in points, of the side of the tile that is its width.</param>
/// <param name="TileHeight">The length on the page, in points, of the side of the tile that is its height.</param>
/// <param name="TileCount">The number of tiles that cover the fill, saturating at <see cref="long.MaxValue"/>; 0 when nothing is painted or the count was not needed.</param>
internal readonly record struct PatternLimitCheck(PatternLimitVerdict Verdict, double TileWidth, double TileHeight, long TileCount)
{
    /// <summary>Gets a value that tells whether the pattern stays vector.</summary>
    public bool IsWithin => Verdict == PatternLimitVerdict.Within;
}

/// <summary>
/// The limits of pattern fills in PDF (spec 27 FR-PDF-134, section 8.2): a tiling pattern whose tile is smaller than 0.5 pt, or
/// that would need more than 1,000,000 tiles to cover the fill, is not written as a pattern but as a raster island of the fill, and the
/// replacement is reported as <c>PS2712</c> (info). Viewers cut such patterns down to a pixel or take minutes to paint them, so both limits
/// protect the reader of the file; neither is a limit of the format.
/// </summary>
/// <remarks>
/// <para>
/// <b>The tile.</b> The size of the tile is measured on the page, in points: the two sides of the tile rectangle, mapped by the paint transform
/// and by the matrix from the space of the command to the page, give the vectors whose lengths are the width and height of the tile. A tile
/// is too small when either length is below 0.5 pt (exactly 0.5 is allowed). Lengths along the sides do not depend on rotation or the flip
/// of the page; a shear shortens neither side and is not measured separately. The matrix to the page must give points: a pattern that is
/// painted inside a Form XObject which a <c>cm</c> scales is measured by the caller in the scaled space.
/// </para>
/// <para>
/// <b>The count.</b> The bounds of the fill in the space of the command are mapped to tile space by the inverse of the paint transform, and the
/// tiles are the cells of the tile grid, anchored at the tile rectangle, that the box touches: <c>(ceil((right - x) / w) - floor((left - x) / w))</c>
/// columns and the same for rows. A fill needs more than 1,000,000 tiles when their product is above that number (exactly 1,000,000 is
/// allowed), and a count that is not a finite number is too many. This is the same grid that the shared tile expansion of spec 03 section 5.2 uses.
/// A fill with no area needs no tile, and a paint transform that cannot be inverted paints nothing (FR-DLS-037), so both are within the limits.
/// </para>
/// <para>
/// <b>Order.</b> A tile that is too small is reported as such, even though the count is high as a result. The check never allocates, and an
/// instance, which only counts and reports, is not thread-safe.
/// </para>
/// <para>
/// <b>Reporting.</b> <see cref="Check(PatternPaint, in Matrix3x2, RectangleF)"/> reports <c>PS2712</c> with the arguments <c>page</c>, <c>reason</c> (<c>TileTooSmall</c> or
/// <c>TooManyTiles</c>), <c>tileWidth</c> and <c>tileHeight</c> in points and <c>tiles</c>, and lets the reporter abort the export when the
/// caller asked for it. Repeats of one reason on one page are folded into one report. <see cref="PatternIslandWriter"/> draws the island.
/// </para>
/// </remarks>
internal sealed class PatternLimits
{
    /// <summary>The shortest side of a tile that stays a tiling pattern, in points (FR-PDF-134).</summary>
    public const double MinimumTileSize = 0.5;

    /// <summary>The most tiles that a fill may need to stay a tiling pattern (FR-PDF-134).</summary>
    public const long MaximumTileCount = 1_000_000;

    private readonly DiagnosticsReporter? _diagnostics;

    /// <summary>Creates the limits of a document.</summary>
    /// <param name="diagnostics">The reporter of <c>PS2712</c>, or <see langword="null"/> to report nothing.</param>
    public PatternLimits(DiagnosticsReporter? diagnostics = null)
    {
        _diagnostics = diagnostics;
    }

    /// <summary>Gets or sets the index of the page being written, for the location and the <c>page</c> argument of <c>PS2712</c>.</summary>
    public int PageIndex { get; set; }

    /// <summary>Gets the number of fills that <see cref="Check(PatternPaint, in Matrix3x2, RectangleF)"/> found over a limit so far.</summary>
    public int RasterizedCount { get; private set; }

    /// <summary>Checks a tile and the fill that it covers against the limits, without reporting anything.</summary>
    /// <param name="tile">The tile rectangle in paint space.</param>
    /// <param name="tileToCommand">The matrix from paint space to the space of the command (the transform of the paint).</param>
    /// <param name="commandToPage">The matrix from the space of the command to the page, in points.</param>
    /// <param name="cover">The bounds, in the space of the command, of what the fill paints: the path, or the outline of the stroke.</param>
    /// <returns>The result of the check.</returns>
    public static PatternLimitCheck Evaluate(RectangleF tile, in Matrix3x2 tileToCommand, in Matrix3x2 commandToPage, RectangleF cover)
    {
        Matrix3x2 tileToPage = tileToCommand * commandToPage;
        double width = Length(tile.Width, tileToPage.M11, tileToPage.M12);
        double height = Length(tile.Height, tileToPage.M21, tileToPage.M22);

        if (!Affine.TryInvert(tileToPage, out _) || !Affine.TryInvert(tileToCommand, out Matrix3x2 commandToTile))
        {
            // The pattern cannot be inverted, so it paints nothing (FR-DLS-037) and there is nothing to rasterize.
            return new PatternLimitCheck(PatternLimitVerdict.Within, width, height, 0);
        }

        if (!(width >= MinimumTileSize) || !(height >= MinimumTileSize) || !(tile.Width > 0f) || !(tile.Height > 0f))
        {
            return new PatternLimitCheck(PatternLimitVerdict.TileTooSmall, width, height, 0);
        }

        if (cover.IsEmpty)
        {
            return new PatternLimitCheck(PatternLimitVerdict.Within, width, height, 0);
        }

        RectangleF box = Affine.TransformBounds(cover, commandToTile);
        double columns = Math.Ceiling(((double)box.Right - tile.X) / tile.Width) - Math.Floor(((double)box.Left - tile.X) / tile.Width);
        double rows = Math.Ceiling(((double)box.Bottom - tile.Y) / tile.Height) - Math.Floor(((double)box.Top - tile.Y) / tile.Height);
        double count = columns * rows;
        if (!(count <= MaximumTileCount))
        {
            long saturated = double.IsNaN(count) || count >= long.MaxValue ? long.MaxValue : (long)count;
            return new PatternLimitCheck(PatternLimitVerdict.TooManyTiles, width, height, saturated);
        }

        return new PatternLimitCheck(PatternLimitVerdict.Within, width, height, (long)count);
    }

    /// <summary>Checks a pattern paint and the fill that it covers against the limits, without reporting anything.</summary>
    /// <param name="paint">The pattern paint.</param>
    /// <param name="commandToPage">The matrix from the space of the command to the page, in points.</param>
    /// <param name="cover">The bounds, in the space of the command, of what the fill paints: the path, or the outline of the stroke.</param>
    /// <returns>The result of the check.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    public static PatternLimitCheck Evaluate(PatternPaint paint, in Matrix3x2 commandToPage, RectangleF cover)
    {
        ArgumentNullException.ThrowIfNull(paint);
        return Evaluate(paint.TileRect, paint.Transform, commandToPage, cover);
    }

    /// <summary>
    /// Checks a pattern paint against the limits and, when a limit is passed, counts the fill and reports <c>PS2712</c>: the caller then draws
    /// the fill as a raster island instead of a pattern (FR-PDF-134).
    /// </summary>
    /// <param name="paint">The pattern paint.</param>
    /// <param name="commandToPage">The matrix from the space of the command to the page, in points.</param>
    /// <param name="cover">The bounds, in the space of the command, of what the fill paints: the path, or the outline of the stroke.</param>
    /// <returns>The result of the check; <see cref="PatternLimitCheck.IsWithin"/> when the pattern stays vector.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    /// <exception cref="DiagnosticAbortedException">The <c>PS2712</c> diagnostic aborted the export.</exception>
    public PatternLimitCheck Check(PatternPaint paint, in Matrix3x2 commandToPage, RectangleF cover)
    {
        ArgumentNullException.ThrowIfNull(paint);
        return Check(paint.TileRect, paint.Transform, commandToPage, cover);
    }

    /// <summary>Checks a tile and the fill that it covers, as <see cref="Check(PatternPaint, in Matrix3x2, RectangleF)"/> does for a pattern paint.</summary>
    /// <param name="tile">The tile rectangle in paint space.</param>
    /// <param name="tileToCommand">The matrix from paint space to the space of the command.</param>
    /// <param name="commandToPage">The matrix from the space of the command to the page, in points.</param>
    /// <param name="cover">The bounds, in the space of the command, of what the fill paints.</param>
    /// <returns>The result of the check.</returns>
    /// <exception cref="DiagnosticAbortedException">The <c>PS2712</c> diagnostic aborted the export.</exception>
    public PatternLimitCheck Check(RectangleF tile, in Matrix3x2 tileToCommand, in Matrix3x2 commandToPage, RectangleF cover)
    {
        PatternLimitCheck result = Evaluate(tile, tileToCommand, commandToPage, cover);
        if (!result.IsWithin)
        {
            RasterizedCount++;
            Report(result);
        }

        return result;
    }

    // The length of the side that has a given length in tile space and ends at the point (x, y) of the matrix.
    private static double Length(float side, float x, float y)
    {
        return Math.Abs((double)side) * Math.Sqrt(((double)x * x) + ((double)y * y));
    }

    private void Report(PatternLimitCheck result)
    {
        DiagnosticsReporter? reporter = _diagnostics;
        if (reporter is null)
        {
            return;
        }

        DiagnosticDescriptor descriptor = DiagnosticDescriptors.PatternTileTooSmallOrToo;
        if (reporter.IsEnabled(descriptor))
        {
            ReadOnlySpan<KeyValuePair<string, string>> arguments =
            [
                new KeyValuePair<string, string>("page", PageIndex.ToString(CultureInfo.InvariantCulture)),
                new KeyValuePair<string, string>("reason", result.Verdict.ToString()),
                new KeyValuePair<string, string>("tileWidth", result.TileWidth.ToString("R", CultureInfo.InvariantCulture)),
                new KeyValuePair<string, string>("tileHeight", result.TileHeight.ToString("R", CultureInfo.InvariantCulture)),
                new KeyValuePair<string, string>("tiles", result.TileCount.ToString(CultureInfo.InvariantCulture)),
            ];
            // One report for each reason on each page keeps its arguments; further fills of the same page and reason are folded into it (FR-DIA-042).
            string key = string.Create(CultureInfo.InvariantCulture, $"{PageIndex}:{result.Verdict}");
            reporter.Report(descriptor, new DiagnosticLocation(PageIndex: PageIndex), arguments, key);
        }

        reporter.ThrowIfAborted();
    }
}
