// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Formats;
using PowerSharp.Graphics.Backends;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Picture;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Images;
using PowerSharp.Import.Pdf.Security;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Import.Pdf.Conversion;

/// <summary>A picture that stands for marks.</summary>
/// <param name="Picture">A PNG file with alpha.</param>
/// <param name="Bounds">Its place on the slide in points.</param>
internal sealed record ApproximatedMarks(PagePicture Picture, PdfRectangle Bounds);

/// <summary>Draws the marks that a slide cannot show otherwise as pictures (spec 31 RR-IMP-014, FR-IMP-279).</summary>
internal sealed class RasterApproximation
{
    private readonly PageRenderer? _renderer;

    /// <summary>Initializes a new instance of the <see cref="RasterApproximation"/> class.</summary>
    /// <param name="rasterizer">The rasterizer of the options, or <see langword="null"/>.</param>
    /// <param name="images">The images of the document.</param>
    /// <param name="guard">Receives diagnostics and cancels.</param>
    /// <param name="options">The options.</param>
    public RasterApproximation(IRasterIslandRenderer? rasterizer, ImageStore images, LimitGuard guard, PagePictureOptions options)
    {
        _renderer = rasterizer is null ? null : new PageRenderer(rasterizer, images, guard, options);
    }

    /// <summary>Gets a value indicating whether there is a rasterizer. Without one the caller draws an approximation with vectors.</summary>
    [MemberNotNullWhen(true, nameof(_renderer))]
    public bool IsAvailable => _renderer is not null;

    /// <summary>Fails when the options need a rasterizer and have none. It is called before the target changes.</summary>
    /// <param name="options">The options.</param>
    /// <param name="reporter">The reporter of the operation.</param>
    /// <exception cref="FeatureNotSupportedException">The options ask for pictures of pages, for the slide, a recognizer or a probe, and there is no rasterizer.</exception>
    public static void Require(PdfImportOptions options, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(reporter);
        string? what = options.Mode is PdfImportMode.Picture or PdfImportMode.PictureWithText ? "The mode " + options.Mode
            : options.TextRecognizer is not null ? "The text recognizer"
            : options.FidelityProbe is not null ? "The fidelity probe"
            : null;
        if (options.Rasterizer is null && what is not null)
        {
            string message = what + " of the PDF import draws pages and needs a rasterizer in its options.";
            reporter.ReportAndThrow(
                new Diagnostic { Code = FormatErrorCodes.Read, Severity = DiagnosticSeverity.Error, Category = DiagnosticCategory.NotImplemented, Message = message },
                new FeatureNotSupportedException(FormatErrorCodes.Read, message));
        }
    }

    /// <summary>Draws marks alone.</summary>
    /// <param name="marks">The marks.</param>
    /// <param name="toSlide">The matrix from the page to the slide in points.</param>
    /// <param name="slide">The size of the slide in points.</param>
    /// <returns>The picture, or <see langword="null"/> when there is no rasterizer or the marks show nothing.</returns>
    public ApproximatedMarks? Render(IReadOnlyList<PageMark> marks, in PdfMatrix toSlide, SizeF slide)
    {
        return IsAvailable && _renderer.RenderCropped(marks, toSlide, slide) is var (picture, bounds) ? new ApproximatedMarks(picture, bounds) : null;
    }

    /// <summary>Draws marks alone in a rectangle that is not cropped.</summary>
    /// <param name="marks">The marks.</param>
    /// <param name="toSlide">The matrix from the page to the slide in points.</param>
    /// <param name="area">The rectangle on the slide in points; it is not empty.</param>
    /// <param name="dpi">The resolution when that of the options is lower.</param>
    /// <returns>A PNG file with alpha.</returns>
    /// <exception cref="InvalidOperationException">There is no rasterizer.</exception>
    public PagePicture RenderArea(IReadOnlyList<PageMark> marks, in PdfMatrix toSlide, in PdfRectangle area, double dpi = 0)
    {
        return IsAvailable ? _renderer.RenderArea(marks, toSlide, area, dpi) : throw new InvalidOperationException("There is no rasterizer.");
    }
}
