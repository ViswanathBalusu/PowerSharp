// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Export.Pdf;

/// <summary>The accessibility settings of a PDF export (spec 27 section 3.4).</summary>
public sealed record PdfAccessibilityOptions
{
    /// <summary>
    /// Gets a value that tells whether the document has a structure that assistive technology reads. The default is <see langword="true"/>.
    /// PDF/UA, WTPDF and PDF/A level a force it.
    /// </summary>
    public bool Tagged { get; init; } = true;

    /// <summary>Gets a value that tells whether right-to-left text carries its text in reading order. The default is <see langword="true"/>.</summary>
    public bool ActualTextForRtl { get; init; } = true;

    /// <summary>Gets a value that tells whether speaker notes are set apart from the slide in the structure. The default is <see langword="true"/>.</summary>
    public bool TagNotesAsAside { get; init; } = true;

    /// <summary>Gets a value that tells whether formulas carry MathML, in PDF 2.0. The default is <see langword="true"/>.</summary>
    public bool MathMLForFormulas { get; init; } = true;

    /// <summary>Gets a value that tells whether figures, formulas and tables carry their position. The default is <see langword="true"/>.</summary>
    public bool LayoutAttributes { get; init; } = true;
}
