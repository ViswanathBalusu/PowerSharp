// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Import.Pdf;

/// <summary>How the text of a page lies over its picture in the mode <see cref="PdfImportMode.PictureWithText"/> (spec 31 FR-IMP-276).</summary>
public enum PdfTextLayer
{
    /// <summary>The picture shows the whole page, and transparent text over it can be found, selected and edited.</summary>
    Transparent = 0,

    /// <summary>The picture shows the page without its text, and the text boxes over it are visible.</summary>
    Visible,
}
