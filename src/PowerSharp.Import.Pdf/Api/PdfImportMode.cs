// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Import.Pdf;

/// <summary>What the pages of a PDF file become (spec 31 section 3.4).</summary>
public enum PdfImportMode
{
    /// <summary>Shapes, text and pictures that can be edited.</summary>
    Editable = 0,

    /// <summary>A picture of each page. It needs a rasterizer.</summary>
    Picture,

    /// <summary>A picture of each page with its text, fully transparent, over it. It needs a rasterizer.</summary>
    PictureWithText,

    /// <summary>The mode that suits each page. It is not supported yet.</summary>
    Auto,
}
