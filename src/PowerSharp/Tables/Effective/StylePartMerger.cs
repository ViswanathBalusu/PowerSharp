// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Tables.Effective;

/// <summary>
/// The merge of the region parts of a style (spec 13 section 6.3, FR-TBL-081): each property takes its value from the highest region that
/// defines it. The regions are given from the lowest to the highest precedence, as <see cref="RegionClassifier"/> returns them. Direct cell
/// formatting is on top of every part; the resolvers of the properties look at it first.
/// </summary>
internal static class StylePartMerger
{
    // Levels of section 6.3 by region. Regions within one numbered level that cannot meet share a rank.
    internal static int Rank(TableRegion region)
    {
        return region switch
        {
            TableRegion.WholeTable => 1,
            TableRegion.Band1Vertical or TableRegion.Band2Vertical => 2,
            TableRegion.Band1Horizontal or TableRegion.Band2Horizontal => 3,
            TableRegion.LastColumn => 4,
            TableRegion.FirstColumn => 5,
            TableRegion.LastRow => 6,
            TableRegion.FirstRow => 7,
            TableRegion.SouthEastCell => 8,
            TableRegion.SouthWestCell => 9,
            TableRegion.NorthEastCell => 10,
            _ => 11,
        };
    }

    internal static (T Value, TableRegion Region)? Find<T>(TableStyle? style, IReadOnlyList<TableRegion> regions, Func<TableStylePart, T?> read)
        where T : class
    {
        if (style is null)
        {
            return null;
        }

        for (int i = regions.Count - 1; i >= 0; i--)
        {
            if (style[regions[i]] is { } part && read(part) is { } value)
            {
                return (value, regions[i]);
            }
        }

        return null;
    }

    // Bold or italic: "def" contributes nothing, so a lower part still decides.
    internal static (bool Value, TableRegion Region)? FindFlag(TableStyle? style, IReadOnlyList<TableRegion> regions, Func<TableCellTextStyle, OnOffStyle?> read)
    {
        if (style is null)
        {
            return null;
        }

        for (int i = regions.Count - 1; i >= 0; i--)
        {
            if (style[regions[i]]?.Text is { } text && read(text) is OnOffStyle.On or OnOffStyle.Off)
            {
                return (read(text) == OnOffStyle.On, regions[i]);
            }
        }

        return null;
    }
}
