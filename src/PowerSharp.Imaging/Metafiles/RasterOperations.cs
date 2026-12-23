// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Imaging.Metafiles.Emf;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>Where a bitmap goes and which part of it.</summary>
/// <param name="ToDevice">The matrix from the unit square to the destination in device space.</param>
/// <param name="Source">The part of the bitmap in pixels, from its top left corner.</param>
internal readonly record struct BlitPlacement(Matrix3x2 ToDevice, RectangleF Source);

/// <summary>Draws the ternary raster operations of the bitmap records with the blend modes of the display list (spec 14 section 6.7.7).</summary>
internal static class RasterOperations
{
    // The operations by the byte of their truth table ([MS-WMF] section 2.1.1.31).
    internal const byte Blackness = 0x00;
    internal const byte NotSourceCopy = 0x33;
    internal const byte DestinationInvert = 0x55;
    internal const byte PatternInvert = 0x5A;
    internal const byte SourceInvert = 0x66;
    internal const byte SourceAnd = 0x88;
    internal const byte Destination = 0xAA;
    internal const byte MergeCopy = 0xC0;
    internal const byte SourceCopy = 0xCC;
    internal const byte SourcePaint = 0xEE;
    internal const byte PatternCopy = 0xF0;
    internal const byte Whiteness = 0xFF;

    /// <summary>Tells whether the result of an operation depends on the source bitmap.</summary>
    internal static bool UsesSource(byte operation)
    {
        // The source is the third factor of the truth table: bits 2, 3, 6 and 7 against 0, 1, 4 and 5.
        return ((operation >> 2) & 0x33) != (operation & 0x33);
    }

    /// <summary>Draws one operation. The clip is set already.</summary>
    internal static void Draw(GdiPlayer player, byte operation, in DibSource source, in BlitPlacement placement, long offset)
    {
        MetafileCanvas canvas = player.Canvas;
        DeviceContext dc = player.Dc;
        if (operation == Destination || (player.Idioms is { } idioms && DrawIdiom(player, idioms, operation, source, placement, offset)))
        {
            return;
        }

        if (!UsesSource(operation))
        {
            DrawPattern(player, operation, placement.ToDevice);
            return;
        }

        if (source.IsEmpty)
        {
            canvas.Session.Malformed(offset);
            return;
        }

        PixelTreatment treatment = operation switch
        {
            NotSourceCopy => PixelTreatment.Invert,
            MergeCopy => PixelTreatment.Multiply,
            _ => PixelTreatment.None,
        };
        uint color = operation == MergeCopy ? dc.Brush.RepresentativeColor(dc) : 0;
        if (canvas.Images.Get(source, dc.Palette, treatment, offset, color) is not { } image)
        {
            return;
        }

        BlendMode blend = operation switch
        {
            SourceAnd => BlendMode.Multiply,
            SourcePaint => BlendMode.Lighten,
            SourceInvert => BlendMode.Difference,
            _ => BlendMode.Normal,
        };
        if (blend == BlendMode.Normal)
        {
            if (operation is not (SourceCopy or NotSourceCopy or MergeCopy))
            {
                canvas.Session.Approximated("raster operation");
            }

            DrawImage(canvas, dc, image, placement);
            return;
        }

        canvas.BeginBlend(blend);
        DrawImage(canvas, dc, image, placement);
        canvas.EndBlend();
    }

    // The three records of a transparency idiom: nothing, the mask is kept, and the masked bitmap.
    private static bool DrawIdiom(
        GdiPlayer player, RopIdiomDetector idioms, byte operation, in DibSource source, in BlitPlacement placement, long offset)
    {
        if (operation is not (SourceInvert or SourceAnd) || !idioms.TryGetRole(offset, out RopIdiomRole role))
        {
            return false;
        }

        if (role == RopIdiomRole.Mask)
        {
            idioms.Mask = source.IsEmpty ? null : (source.Info.ToArray(), source.Bits.ToArray(), source.Usage, placement);
        }
        else if (role == RopIdiomRole.Last)
        {
            if (idioms.Mask is not { } mask)
            {
                return false;
            }

            idioms.Mask = null;
            var shape = new DibSource(mask.Info, mask.Bits, mask.Usage);
            EmfBitmaps.DrawMasked(player, SourceCopy, source, placement, shape, mask.Placement, true, (int)offset);
        }

        return true;
    }

    internal static void DrawImage(MetafileCanvas canvas, DeviceContext dc, MetafileImage image, in BlitPlacement placement, float opacity = 1f)
    {
        RectangleF s = placement.Source;
        var normalized = new RectangleF(s.X / image.Width, s.Y / image.Height, s.Width / image.Width, s.Height / image.Height);

        // HALFTONE averages the pixels; the other stretch modes drop or repeat rows and columns.
        canvas.DrawImage(image, normalized, placement.ToDevice, dc.StretchMode == 4 ? ImageInterpolation.Bilinear : ImageInterpolation.Nearest, opacity);
    }

    private static void DrawPattern(GdiPlayer player, byte operation, in Matrix3x2 toDevice)
    {
        MetafileCanvas canvas = player.Canvas;
        DeviceContext dc = player.Dc;
        Paint? paint = operation switch
        {
            Blackness => MetafileCanvas.Solid(0),
            Whiteness or DestinationInvert => MetafileCanvas.Solid(0xFFFFFF),
            PatternCopy or PatternInvert => dc.Brush.CreatePaint(canvas, dc),
            _ => null,
        };
        if (paint is null)
        {
            if (operation is not (PatternCopy or PatternInvert))
            {
                canvas.Session.Approximated("raster operation");
            }

            return;
        }

        Path path = PathTransform.Transform(GdiArcs.Rectangle(new GdiBox(0, 0, 1, 1)), toDevice);
        bool inverts = operation is DestinationInvert or PatternInvert;
        if (inverts)
        {
            canvas.BeginBlend(BlendMode.Difference);
        }

        canvas.Fill(path, FillRule.NonZero, paint);
        if (inverts)
        {
            canvas.EndBlend();
        }
    }
}
