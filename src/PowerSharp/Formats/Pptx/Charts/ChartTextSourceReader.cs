// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads <c>c:tx</c>: that of a series (<c>CT_SerTx</c>), and that of titles and labels (<c>CT_Tx</c>) (SR-CHM-040).</summary>
internal static class ChartTextSourceReader
{
    /// <summary>Reads the element that the reader is on.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="text">The text of the owner, which is empty.</param>
    public static void Read(ChartReadContext content, ChartText text)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(text);
        bool isSeriesName = text.Parent is ChartSeries;
        content.ReadElement(text, name =>
        {
            // The elements are a choice; a second one is kept.
            if (text.Kind != ChartTextKind.None)
            {
                return false;
            }

            switch (name)
            {
                case "strRef":
                    text.LoadReference(DataSourceReader.OfTexts(DataSourceReader.ReadReference(content, text, "strCache", hasLevels: false), ChartSourceElement.StringReference));
                    return true;
                case "rich" when !isSeriesName:
                    return ChartTextMapper.ReadRich(content, text);
                case "v" when isSeriesName:
                    text.SetLiteral(OoxmlValues.DecodeXstring(content.ReadString(text)).Value);
                    return true;
                default:
                    return false;
            }
        });
    }
}
