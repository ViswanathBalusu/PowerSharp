// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Conversion;

/// <summary>The order in which <see cref="PresentationText"/> emits the text of a slide's shapes (spec 34 section 3.2).</summary>
public enum TextArrangement
{
    /// <summary>Shape-tree (z) order, groups depth first (spec 34 section 6.5, FR-LOW-122).</summary>
    DocumentOrder = 0,

    /// <summary>
    /// Position on the page (spec 34 section 6.6, FR-LOW-123): titles first, then row by row, and in a presentation that is set to right-to-left from the
    /// right edge.
    /// </summary>
    ReadingOrder = 1,
}

/// <summary>
/// What <see cref="PresentationText.Extract(Presentation, TextExtractionOptions?)"/> extracts and how (spec 34 section 3.2,
/// FR-LOW-120 to FR-LOW-129).
/// </summary>
/// <remarks>
/// The text of a table, diagram or chart, and the alternative text, also apply to the master, layout and notes text.
/// </remarks>
/// <param name="Arrangement">The order of the text of a slide's shapes. The default is <see cref="TextArrangement.DocumentOrder"/>.</param>
/// <param name="IncludeNotes">Extract the notes text of each slide. The default is <see langword="true"/>.</param>
/// <param name="IncludeComments">Extract the comments text of each slide. The default is <see langword="true"/>.</param>
/// <param name="IncludeMasterText">Extract the master text of each slide. The default is <see langword="true"/>.</param>
/// <param name="IncludeLayoutText">Extract the layout text of each slide. The default is <see langword="true"/>.</param>
/// <param name="IncludeHidden">
/// Return hidden slides. With <see langword="false"/> a hidden slide has no <see cref="SlideText"/>; the others keep their
/// <see cref="SlideText.Index"/> and <see cref="SlideText.Number"/>. The default is <see langword="true"/>.
/// </param>
/// <param name="IncludeTables">Include the text of tables (rows by line feed, cells by tab; a line break inside a cell becomes a space). The default is <see langword="true"/>.</param>
/// <param name="IncludeSmartArt">Include the text of SmartArt nodes in node order. The default is <see langword="true"/>.</param>
/// <param name="IncludeChartText">Include chart titles, axis titles, series names and category labels. The default is <see langword="false"/>.</param>
/// <param name="IncludeAltText">Include the alternative text of shapes as <c>[alt: ...]</c>, on a line after their text; shapes that are marked as decorative have none. The default is <see langword="false"/>.</param>
/// <param name="NormalizeToNfc">Normalize the extracted text to Unicode NFC (UAX #15). The default is <see langword="false"/>.</param>
/// <param name="AllowFastPath">
/// Allow extraction from a PPTX stream or path without building the model when no option needs the model (FR-LOW-127). The default
/// is <see langword="true"/>.
/// </param>
public sealed record TextExtractionOptions(
    TextArrangement Arrangement = TextArrangement.DocumentOrder,
    bool IncludeNotes = true,
    bool IncludeComments = true,
    bool IncludeMasterText = true,
    bool IncludeLayoutText = true,
    bool IncludeHidden = true,
    bool IncludeTables = true,
    bool IncludeSmartArt = true,
    bool IncludeChartText = false,
    bool IncludeAltText = false,
    bool NormalizeToNfc = false,
    bool AllowFastPath = true)
{
    /// <summary>
    /// Gets a value indicating whether nodes that a diagram's layout does not show have lines too (spec 18 FR-SMA-240). The default is
    /// <see langword="false"/>; it has no effect when <see cref="IncludeSmartArt"/> is <see langword="false"/>.
    /// </summary>
    public bool IncludeHiddenSmartArtNodes { get; init; }
}
