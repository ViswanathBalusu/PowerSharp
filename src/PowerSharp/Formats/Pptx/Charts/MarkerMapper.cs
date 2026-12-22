// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads and writes the <c>c:marker</c> of a series and of a point, a <c>CT_Marker</c> (table 5.6.1, SR-CHM-051). The <c>c:marker</c> of a line group is a <c>CT_Boolean</c>, which <see cref="ChartGroupReader"/> reads.</summary>
internal static class MarkerMapper
{
    private static readonly ChartSchema s_marker = new("symbol", "size", "spPr");

    /// <summary>Reads the element that the reader is on.</summary>
    /// <param name="content">The context of the part.</param>
    /// <returns>The detached marker.</returns>
    public static Marker Read(ChartReadContext content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var marker = new Marker();
        content.ReadElement(marker, name =>
        {
            switch (name)
            {
                case "symbol":
                    marker.Symbol = content.ReadToken(marker, ChartSimpleTypes.MarkerSymbols, MarkerSymbol.Auto);
                    return true;
                case "size":
                    marker.Size = content.ReadInteger(marker, 5, 2, 72);
                    return true;
                case "spPr":
                    return content.ReadFormat(marker.Format);
                default:
                    return false;
            }
        });
        return marker;
    }

    /// <summary>Adds the element.</summary>
    /// <param name="children">The children of the series or the point.</param>
    /// <param name="marker">The marker, or <see langword="null"/>.</param>
    public static void Add(ChartChildren children, Marker? marker)
    {
        ArgumentNullException.ThrowIfNull(children);
        if (marker is null)
        {
            return;
        }

        children.Element("marker", marker, s_marker, own =>
        {
            if (marker.Symbol != MarkerSymbol.Auto || own.WasRead("symbol"))
            {
                own.Token("symbol", marker.Symbol, ChartSimpleTypes.MarkerSymbols);
            }

            if (marker.Size is { } size)
            {
                own.Integer("size", size);
            }

            own.Format(marker.Format);
        });
    }
}
