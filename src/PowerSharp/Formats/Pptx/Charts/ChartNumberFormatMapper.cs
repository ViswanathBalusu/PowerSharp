// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads and writes <c>c:numFmt</c> of an axis, of data labels and of a trendline label (tables 5.6.2, 5.6.3 and 5.7.1).</summary>
internal static class ChartNumberFormatMapper
{
    /// <summary>Reads the element that the reader is on.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="owner">The node of the parent element.</param>
    /// <returns>The format, or <see langword="null"/> for an element without its required code, which says nothing and is kept.</returns>
    public static AxisNumberFormat? Read(ChartReadContext content, ChartElement owner)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Reader.GetAttribute("formatCode") is not { } code)
        {
            content.Report(ChartDiagnostics.InvalidChartValue);
            return null;
        }

        bool? isLinked = content.Reader.GetAttribute("sourceLinked") is { } text ? ChartSimpleTypes.ParseBoolean(text) : false;
        if (isLinked is null)
        {
            content.Report(ChartDiagnostics.InvalidChartValue);
        }

        content.ReadInto(owner, isKnownAttribute: static (namespaceUri, name) => namespaceUri.Length == 0 && name is "formatCode" or "sourceLinked");
        return new AxisNumberFormat(OoxmlValues.DecodeXstring(code).Value, isLinked ?? false);
    }

    /// <summary>Adds the element.</summary>
    /// <param name="children">The children of the element that has the format.</param>
    /// <param name="format">The format, or <see langword="null"/>.</param>
    public static void Add(ChartChildren children, AxisNumberFormat? format)
    {
        ArgumentNullException.ThrowIfNull(children);
        if (format is { } value)
        {
            children.Inline("numFmt", ChartSchema.Empty, null, xml =>
            {
                xml.WriteAttribute("formatCode", OoxmlValues.EncodeXstring(value.FormatCode));
                xml.WriteAttribute("sourceLinked", ChartValueFormatter.Format(value.SourceLinked));
            });
        }
    }
}
