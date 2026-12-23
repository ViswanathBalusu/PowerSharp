// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Import.Pdf.Annotations;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Fonts;

namespace PowerSharp.Import.Pdf.Conversion.Text;

/// <summary>What one text box holds (spec 31 FR-IMP-310). It becomes public with <c>PdfImportOptions</c>.</summary>
internal enum TextGrouping
{
    /// <summary>One line.</summary>
    Lines = 0,

    /// <summary>One paragraph.</summary>
    Paragraphs,

    /// <summary>One block, such as a column.</summary>
    Blocks,
}

/// <summary>What happens with text that a page does not show, such as the text layer of a scan (FR-IMP-320). It becomes public with <c>PdfImportOptions</c>.</summary>
internal enum InvisibleTextPolicy
{
    /// <summary>It is left out.</summary>
    Drop = 0,

    /// <summary>It is imported and stays invisible.</summary>
    KeepTransparent,

    /// <summary>It is imported in black.</summary>
    MakeVisible,
}

/// <summary>What text becomes (FR-IMP-202, FR-IMP-321). It becomes public with <c>PdfImportOptions</c>.</summary>
internal enum PdfTextMode
{
    /// <summary>Text boxes.</summary>
    Editable = 0,

    /// <summary>Freeforms with the outlines of the glyphs.</summary>
    Outlines,

    /// <summary>Text boxes where a substitute font keeps the widths, else outlines.</summary>
    Hybrid,
}

/// <summary>Makes a fill of a pattern for text.</summary>
/// <param name="paint">The paint; its pattern was read.</param>
/// <param name="bounds">The box around the text on the slide, in points.</param>
/// <param name="alpha">The opacity.</param>
/// <returns>A solid fill or a gradient; anything else gives the default.</returns>
internal delegate Fill? TextFillFactory(PdfPaint paint, in PdfRectangle bounds, double alpha);

/// <summary>How the text of a page is converted.</summary>
internal sealed record TextConversionOptions
{
    /// <summary>Gets what one text box holds.</summary>
    public TextGrouping Grouping { get; init; } = TextGrouping.Blocks;

    /// <summary>Gets a value that tells whether bullets and numbers become the format of their paragraphs.</summary>
    public bool DetectBullets { get; init; } = true;

    /// <summary>Gets what happens with invisible text.</summary>
    public InvisibleTextPolicy InvisibleText { get; init; } = InvisibleTextPolicy.KeepTransparent;

    /// <summary>Gets what text becomes.</summary>
    public PdfTextMode TextMode { get; init; }

    /// <summary>Gets a value that tells whether ruled tables become tables.</summary>
    public bool DetectTables { get; init; }

    /// <summary>Gets the limits: the cells of tables, and the steps that glyphs take whose parts lie over each other.</summary>
    public PdfImportLimits Limits { get; init; } = new();

    /// <summary>Gets the language of text whose content names none, or <see langword="null"/>.</summary>
    public string? Language { get; init; }

    /// <summary>Gets the function that finds the font of editable text; <see langword="null"/> for the family that the file names.</summary>
    public Func<PdfFont, SubstituteFont>? FindFont { get; init; }

    /// <summary>Gets the function that makes the hyperlink of a link, or <see langword="null"/> to leave links out.</summary>
    public Func<PdfLink, Hyperlink?>? CreateLink { get; init; }

    /// <summary>Gets the function that makes the fills of patterns; <see langword="null"/> for a gradient along the axis of the pattern or its average color.</summary>
    public TextFillFactory? CreateFill { get; init; }
}
