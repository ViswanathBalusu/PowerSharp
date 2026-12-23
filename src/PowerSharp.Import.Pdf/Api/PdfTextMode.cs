// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Import.Pdf;

/// <summary>What the text of an imported page becomes in the editable mode (spec 31 FR-IMP-202, FR-IMP-321).</summary>
public enum PdfTextMode
{
    /// <summary>Text boxes.</summary>
    Editable = 0,

    /// <summary>Shapes with the outlines of the glyphs. They look the same everywhere, and their text cannot be edited.</summary>
    Outlines,

    /// <summary>Text boxes where the font that stands for the font of the page keeps the widths, else outlines.</summary>
    Hybrid,
}
