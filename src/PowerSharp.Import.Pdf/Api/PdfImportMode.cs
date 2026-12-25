// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Import.Pdf;

/// <summary>What the pages of a PDF file become (spec 31 section 3.4).</summary>
public enum PdfImportMode
{
    /// <summary>Shapes, text and pictures that can be edited.</summary>
    Editable = 0,

    /// <summary>A picture of each page. It needs a rasterizer.</summary>
    Picture,

    /// <summary>A picture of each page with its text over it, which is transparent unless <see cref="PdfImportOptions.TextLayer"/> says otherwise. It needs a rasterizer.</summary>
    PictureWithText,

    /// <summary>
    /// The mode that suits each page: <see cref="PictureWithText"/> for a scan, for a page with more shapes than <see cref="PdfImportOptions.MaxShapesPerSlide"/>, and for one of which
    /// shapes cannot show a quarter or more; <see cref="Editable"/> for the others. The report says for each page what was chosen and why. Without a rasterizer all pages are editable.
    /// </summary>
    Auto,
}
