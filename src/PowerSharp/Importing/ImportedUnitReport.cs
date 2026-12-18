// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;

namespace PowerSharp.Formats;

/// <summary>
/// What an import created for one unit: one page of a PDF, one range of a workbook, one chart, or one run of HTML (spec 31 section 3.3.1,
/// FR-IMP-006).
/// </summary>
/// <remarks>
/// The counts are the number of elements that the import created for the unit, as the typed model API sees them, so a report is checked
/// against the presentation. A unit holds no file path or user name (FR-IMP-504). Record equality compares <paramref name="Created"/> by value
/// and the other members by their values.
/// </remarks>
/// <param name="Unit">The name of the unit, for example <c>page:3</c>, <c>range:Sheet1!A1:D20</c> or <c>chart:2</c>; never empty.</param>
/// <param name="Created">The element that the import created for the unit (the slide, the table or the chart), or <see langword="null"/> when it created none.</param>
/// <param name="ModeUsed">
/// The lower-case token of the <c>PdfImportMode</c> that converted the page (<c>editable</c>, <c>picture</c> or <c>pictureWithText</c>); a core type cannot
/// name that enumeration. <see langword="null"/> for a unit that has no mode.
/// </param>
/// <param name="FallbackReason">
/// Why the importer used another mode than the one that was asked for (<c>shapeLimit</c>, <c>rasterArea</c> or <c>imageOnly</c>), or
/// <see langword="null"/> when there was no fallback.
/// </param>
/// <param name="Shapes">The number of shapes that are not text boxes, pictures or tables.</param>
/// <param name="TextBoxes">The number of text boxes.</param>
/// <param name="Pictures">The number of pictures.</param>
/// <param name="Tables">The number of tables.</param>
/// <param name="UnmappedGlyphs">The number of glyphs without a Unicode mapping (PS3109).</param>
/// <param name="FidelityScore">
/// The similarity between the render of the created slide and the render of the source page, from an <c>IImportFidelityProbe</c>; <see langword="null"/>
/// when no probe was supplied.
/// </param>
public sealed record ImportedUnitReport(
    string Unit,
    ElementRef? Created,
    string? ModeUsed,
    string? FallbackReason,
    int Shapes,
    int TextBoxes,
    int Pictures,
    int Tables,
    int UnmappedGlyphs,
    double? FidelityScore);
