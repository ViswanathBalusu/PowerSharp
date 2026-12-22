// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// What the four axis elements have besides the shared children (table 5.7.2). A category axis and a date axis can change into each other (SR-CHM-064): the model keeps the members of both, the reader takes only those of
/// the element that it reads, and the writer writes only those of the kind that the axis has now, so that a switch back gives the same XML again.
/// </summary>
internal static class AxisKindSwitch
{
    /// <summary>Gets the local name of the element of a kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The name.</returns>
    public static string GetElementName(AxisKind kind)
    {
        return kind switch
        {
            AxisKind.Category => "catAx",
            AxisKind.Date => "dateAx",
            AxisKind.Series => "serAx",
            _ => "valAx",
        };
    }

    /// <summary>Tells whether the element of a kind has a child that not all the kinds have.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="name">The local name of the child.</param>
    /// <returns><see langword="true"/> when the child belongs to the kind.</returns>
    public static bool Has(AxisKind kind, string name)
    {
        return kind switch
        {
            AxisKind.Category => name is "auto" or "lblAlgn" or "lblOffset" or "tickLblSkip" or "tickMarkSkip" or "noMultiLvlLbl",
            AxisKind.Date => name is "auto" or "lblOffset" or "baseTimeUnit" or "majorUnit" or "majorTimeUnit" or "minorUnit" or "minorTimeUnit",
            AxisKind.Series => name is "tickLblSkip" or "tickMarkSkip",
            _ => name is "crossBetween" or "majorUnit" or "minorUnit" or "dispUnits",
        };
    }
}
