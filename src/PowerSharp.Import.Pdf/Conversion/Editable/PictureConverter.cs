// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Picture;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Images;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Import.Pdf.Conversion.Editable;

/// <summary>
/// Makes pictures of images (spec 31 sections 6.6.3 and 6.6.4, FR-IMP-298, SR-IMP-009, SR-IMP-010). A clip that is an upright rectangle crops the picture; any other
/// clip gives a freeform that is filled with the image.
/// </summary>
/// <param name="store">The images of the document. Its blob store is that of the presentation.</param>
/// <param name="images">The images of the presentation.</param>
/// <param name="raster">Draws pictures when there is a rasterizer.</param>
/// <param name="clips">The clips of the page.</param>
/// <param name="guard">Receives PS3110 and PS3111.</param>
internal sealed class PictureConverter(ImageStore store, ImageCollection images, RasterApproximation raster, ClipApproximator clips, LimitGuard guard)
{
    /// <summary>The first part of the name of a picture.</summary>
    public const string PictureKind = "Picture";

    private const double QuarterTurn = 90;

    /// <summary>Tells whether an image is the mask that its paint shows through.</summary>
    /// <param name="mark">The image.</param>
    /// <returns><see langword="true"/> for a stencil mask.</returns>
    public bool IsStencil(ImageMark mark)
    {
        return store.IsStencil(mark);
    }

    /// <summary>Makes the shape of an image.</summary>
    /// <param name="mark">The image.</param>
    /// <param name="toSlide">The matrix from the page to the slide in points.</param>
    /// <param name="slide">The size of the slide in points.</param>
    /// <param name="frame">A rectangle that cuts every image, or <see langword="null"/>.</param>
    /// <returns>The shape, or <see langword="null"/> when nothing is visible.</returns>
    public NamedShape? Convert(ImageMark mark, in PdfMatrix toSlide, SizeF slide, PdfRectangle? frame = null)
    {
        ArgumentNullException.ThrowIfNull(mark);
        PdfMatrix unit = mark.Matrix * toSlide;
        ClipRegion region = clips.GetRegion(mark.Clip);
        if (frame is { } edge)
        {
            region = region.Outline is null ? new ClipRegion(region.Bounds.Intersect(edge)) : region;
        }

        ClipFit fit = clips.Classify(region, unit.TransformBounds(new PdfRectangle(0, 0, 1, 1)));
        if (fit == ClipFit.Outside || !unit.IsInvertible || store.Place(mark, toSlide) is not { } placed)
        {
            return null;
        }

        if (placed.Image.Pattern is not null)
        {
            // The image is the mask of a pattern.
            if (raster.Render([mark], toSlide, slide) is { } drawn)
            {
                return CreatePicture(drawn);
            }

            if (raster.IsAvailable)
            {
                return null;
            }

            guard.Aggregator?.Report(DiagnosticDescriptors.PdfPaintApproximated);
        }

        Blip blip = images.CreateBlip(images.RegisterLoaded(placed.Image.Blob));
        if (mark.Alpha < 1)
        {
            blip = blip.WithEffect(new AlphaModulateFixedEffect(Ratio.FromFraction(Math.Max(0, mark.Alpha))));
        }

        ImagePlacement place = placed.Placement;
        if (place.IsSheared)
        {
            // It was drawn again to fill its bounds.
            unit = new PdfMatrix(place.Width, 0, 0, -place.Height, place.X, place.Y + place.Height);
        }

        if (fit == ClipFit.Inside)
        {
            return CreatePicture(blip, place, RelativeRect.None, placed.Image.AlternateText);
        }

        if (region.Outline is null && place.Rotation % QuarterTurn == 0 && unit.TryInvert(out PdfMatrix toUnit))
        {
            PdfRectangle part = toUnit.TransformBounds(region.Bounds).Intersect(new PdfRectangle(0, 0, 1, 1));
            return part.IsEmpty
                ? null
                : CreatePicture(blip, ImagePlacement.Create(new PdfMatrix(part.Width, 0, 0, part.Height, part.X0, part.Y0) * unit), ToCrop(part), placed.Image.AlternateText);
        }

        if (clips.Cut(region, PdfPath.FromRectangle(new PdfRectangle(0, 0, 1, 1), unit), PdfFillRule.NonZero) is not { } outline)
        {
            guard.Aggregator?.Report(DiagnosticDescriptors.PdfClipApproximated);
            return CreatePicture(blip, place, RelativeRect.None, placed.Image.AlternateText);
        }

        return outline.Points.IsEmpty ? null : CreateFreeform(blip, place, outline, placed.Image.AlternateText);
    }

    /// <summary>Makes the shape of marks that were drawn.</summary>
    /// <param name="drawn">The drawn marks.</param>
    /// <returns>The picture.</returns>
    public NamedShape CreatePicture(ApproximatedMarks drawn)
    {
        ArgumentNullException.ThrowIfNull(drawn);
        PdfRectangle bounds = drawn.Bounds;
        var place = new ImagePlacement(bounds.X0, bounds.Y0, bounds.Width, bounds.Height, 0, false, false, PdfMatrix.Identity);
        return CreatePicture(images.CreateBlip(images.Add(drawn.Picture.Data)), place, RelativeRect.None, null);
    }

    // The part of the unit square, whose y-axis points up, that is cut off at each side of the image.
    private static RelativeRect ToCrop(in PdfRectangle part)
    {
        return new RelativeRect(Ratio.FromFraction(part.X0), Ratio.FromFraction(1 - part.Y1), Ratio.FromFraction(1 - part.X1), Ratio.FromFraction(part.Y0));
    }

    private static DeclaredTransform ToTransform(double x, double y, double width, double height, double rotation, bool flip)
    {
        Length left = PageToSlideTransform.ToEmu(x);
        Length top = PageToSlideTransform.ToEmu(y);
        return new DeclaredTransform(
            new Point2D(left, top),
            new Size2D(new Length(Math.Max(1, (PageToSlideTransform.ToEmu(x + width) - left).Emu)), new Length(Math.Max(1, (PageToSlideTransform.ToEmu(y + height) - top).Emu))),
            rotation == 0 ? null : Angle.FromDegrees(rotation),
            flip ? true : null,
            null);
    }

    private static NamedShape CreatePicture(Blip blip, in ImagePlacement place, in RelativeRect crop, string? text)
    {
        var frame = PictureFrame.CreateNew(blip);
        frame.DeclaredTransform = ToTransform(place.X, place.Y, place.Width, place.Height, place.Rotation, place.FlipHorizontal);
        if (!crop.IsNone)
        {
            frame.Fill = frame.Fill with { SourceRect = crop };
        }

        if (text is not null)
        {
            frame.AltText = text;
        }

        return new NamedShape(frame, PictureKind);
    }

    // The outline is taken back to where the image is upright, and the shape is turned as the image is.
    private static NamedShape CreateFreeform(Blip blip, in ImagePlacement place, PdfPath outline, string? text)
    {
        double centerX = place.X + (place.Width / 2);
        double centerY = place.Y + (place.Height / 2);
        (double sin, double cos) = DeterministicMath.SinCos(place.Rotation * Math.PI / 180);
        double flip = place.FlipHorizontal ? -1 : 1;
        PdfMatrix turn = new PdfMatrix(1, 0, 0, 1, -centerX, -centerY) * new PdfMatrix(flip * cos, flip * sin, -sin, cos, centerX, centerY);
        if (place.Rotation != 0 || place.FlipHorizontal)
        {
            _ = turn.TryInvert(out PdfMatrix back);
            outline = PathConverter.Transform(outline, back);
        }

        PdfRectangle bounds = outline.Bounds;
        var crop = new RelativeRect(
            ToRatio((bounds.X0 - place.X) / place.Width),
            ToRatio((bounds.Y0 - place.Y) / place.Height),
            ToRatio((place.X + place.Width - bounds.X1) / place.Width),
            ToRatio((place.Y + place.Height - bounds.Y1) / place.Height));
        var fill = new PictureFill(blip, crop, new StretchMode(RelativeRect.None), null, rotateWithShape: true);
        NamedShape shape = PathConverter.Convert(outline, fill, null);
        if (place.Rotation != 0 || place.FlipHorizontal)
        {
            // A shape turns around its own center.
            PdfPoint center = turn.Transform((bounds.X0 + bounds.X1) / 2, (bounds.Y0 + bounds.Y1) / 2);
            shape.Shape.DeclaredTransform = ToTransform(
                center.X - (bounds.Width / 2), center.Y - (bounds.Height / 2), bounds.Width, bounds.Height, place.Rotation, place.FlipHorizontal);
        }

        if (text is not null)
        {
            shape.Shape.AltText = text;
        }

        return shape;

        static Ratio ToRatio(double part)
        {
            return Ratio.FromFraction(Math.Clamp(part, 0, 1));
        }
    }
}
