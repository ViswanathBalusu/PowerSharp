// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;

namespace PowerSharp.RichText;

/// <summary>
/// The table-style text level of the run chain (spec 11 section 6.1.1 level 4, FR-TXT-137; spec 13 section 6.5, FR-TBL-085). The owner of a text body implements it
/// (<c>TableCell</c>, T13.04.06); the chain of the text in the body then asks it between the list style of the body and the presentation-wide text styles.
/// </summary>
internal interface ITableTextLevelProvider
{
    /// <summary>
    /// Returns what the style of the table gives the text of this cell. It is called once for each version of the presentation and body, may be called from several threads
    /// at once, and must read the model only and never the effective text of the cell.
    /// </summary>
    /// <returns>The contribution, or <see langword="null"/> when the table has no style or the style has no text properties for the regions of the cell.</returns>
    TableTextLevel? GetTableTextLevel();
}

/// <summary>What a table style declares for the text of one cell, merged over the regions of the cell; <see langword="null"/> members are not declared and inherit.</summary>
/// <param name="Bold"><c>a:tcTxStyle@b</c>: <see langword="null"/> for <c>def</c>.</param>
/// <param name="Italic"><c>a:tcTxStyle@i</c>: <see langword="null"/> for <c>def</c>.</param>
/// <param name="Latin">The Latin typeface, for <c>a:fontRef</c> the theme reference (<see cref="TextFont.FromTheme"/>).</param>
/// <param name="EastAsian">The East Asian typeface.</param>
/// <param name="ComplexScript">The complex-script typeface.</param>
/// <param name="Color">The text color, unresolved.</param>
/// <param name="Source">The node that explanations name, for example the table style; <see langword="null"/> when there is none.</param>
internal sealed record TableTextLevel(
    bool? Bold,
    bool? Italic,
    TextFont? Latin,
    TextFont? EastAsian,
    TextFont? ComplexScript,
    ColorSpec? Color,
    ModelNode? Source);
