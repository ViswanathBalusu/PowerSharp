// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Reuse;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Pdf.Images;

/// <summary>The pictures of a document: draws them where the pages ask for them and registers the images to write.</summary>
internal sealed class PdfPictureWriter
{
    public PdfPictureWriter(PdfImageRegistry registry, ExtGStateRegistry states, VectorImageWriter vectors, ImagePaintWriter paints)
    {
        Registry = registry;
        States = states;
        Vectors = vectors;
        Paints = paints;
    }

    public PdfImageRegistry Registry { get; }

    /// <summary>Gets the number of image XObjects of pictures, without soft masks.</summary>
    public int ImageCount => Registry.ImageCount;

    /// <summary>Gets how many of them have fewer pixels than their source, once they are written.</summary>
    public int DownsampledCount => Registry.DownsampledCount;

    public ExtGStateRegistry States { get; }

    public VectorImageWriter Vectors { get; }

    public ImagePaintWriter Paints { get; }

    /// <summary>Gets or sets the size of one unit of the current page in points (FR-PDF-013).</summary>
    public double UserUnit { get; set; } = 1;

    /// <summary>Gets or sets the index of the current page, for diagnostics.</summary>
    public int PageIndex { get; set; }

    /// <summary>Draws a raster picture.</summary>
    /// <param name="content">The content stream.</param>
    /// <param name="image">The picture.</param>
    /// <param name="transform">The matrix from the unit square, with its origin at the top left of the picture, to the current space.</param>
    /// <param name="source">The part of the picture that fills the unit square.</param>
    /// <param name="interpolation">How the picture is to be sampled.</param>
    /// <param name="opacity">The opacity, above 0.</param>
    /// <param name="resources">The resources of the content stream.</param>
    /// <returns><see langword="false"/> when the graphics states nest too deeply for the profile.</returns>
    public bool TryDraw(PdfContentWriter content, ImageResource image, Matrix3x2 transform, RectangleF source, ImageInterpolation interpolation, float opacity, PdfResourceScope resources)
    {
        if (!(source.Width > 0f && source.Height > 0f) || transform.GetDeterminant() == 0f
            || !TryUse(content.CurrentTransform, image, transform, source, interpolation, out int number))
        {
            return true;
        }

        return ImagePlacementWriter.TryDraw(content, number, transform, source, opacity, resources, States);
    }

    /// <summary>Registers one use of a raster picture.</summary>
    /// <param name="outer">The matrix from the current space to the space of the page.</param>
    /// <param name="image">The picture.</param>
    /// <param name="transform">The matrix from the unit square to the current space.</param>
    /// <param name="source">The part of the picture that fills the unit square.</param>
    /// <param name="interpolation">How the picture is to be sampled.</param>
    /// <param name="number">The object number of the image.</param>
    /// <returns><see langword="false"/> when the picture is too small to be seen and is left out (<c>PS2715</c>).</returns>
    public bool TryUse(in PdfMatrix outer, ImageResource image, Matrix3x2 transform, RectangleF source, ImageInterpolation interpolation, out int number)
    {
        number = 0;
        float? resolution = Registry.Settings.Resolution;
        (double Width, double Height) inches = ResolutionPolicy.PlacedInches(PdfMatrix.From(transform).Then(outer), UserUnit);
        if (resolution is { } dpi && ResolutionPolicy.IsBelowOnePixel(inches, dpi))
        {
            ReportTooSmall();
            return false;
        }

        // Without a resolution the source size is kept; the needed size then only serves the enlargement rule of PDF/A.
        number = Registry.Use(image, ResolutionPolicy.Needed(inches, source, resolution ?? 300f), interpolation, PageIndex);
        return true;
    }

    private void ReportTooSmall()
    {
        DiagnosticsReporter? reporter = Registry.Settings.Diagnostics;
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.ImageBelowOnePixelAtTarget;
        if (reporter is null || !reporter.IsEnabled(descriptor))
        {
            return;
        }

        string page = PageIndex.ToString(CultureInfo.InvariantCulture);
        KeyValuePair<string, string>[] arguments = [new("page", page)];
        reporter.Report(descriptor, new DiagnosticLocation(PageIndex: PageIndex), arguments, "PS2715|" + page);
    }
}
