// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Import.Pdf;

/// <summary>The boxes of a page (ISO 32000-2 section 14.11.2). A box that a page does not have is replaced by the crop box, and that by the media box.</summary>
public enum PdfPageBox
{
    /// <summary>The sheet that the page is printed on.</summary>
    MediaBox = 0,

    /// <summary>The part that viewers show.</summary>
    CropBox,

    /// <summary>The part to print including the bleed.</summary>
    BleedBox,

    /// <summary>The finished page after trimming.</summary>
    TrimBox,

    /// <summary>The meaningful content.</summary>
    ArtBox,
}
