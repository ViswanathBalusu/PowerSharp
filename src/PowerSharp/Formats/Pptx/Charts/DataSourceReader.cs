// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Charts.Extensions;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// Reads the data sources of a series and of its error bars (<c>CT_AxDataSource</c> and <c>CT_NumDataSource</c>, table 5.5.1, SR-CHM-041, SR-CHM-042). What the file has in the elements of the reference and of its cache beside
/// the values is on the <see cref="ChartValues"/>, by the names of the elements.
/// </summary>
internal static class DataSourceReader
{
    /// <summary>Reads the element that the reader is on.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="values">The dimension.</param>
    public static void Read(ChartReadContext content, ChartValues values)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(values);
        bool isNumeric = values.Dimension is not (ChartDimension.Categories or ChartDimension.XValues);
        bool isRead = false;
        content.ReadElement(values, name =>
        {
            // The elements are a choice; a second one is kept.
            if (isRead)
            {
                return false;
            }

            if (isNumeric && name is ("strRef" or "strLit" or "multiLvlStrRef"))
            {
                content.Report(ChartDiagnostics.InvalidChartValue);
                if (name == "multiLvlStrRef")
                {
                    return false;
                }
            }

            ChartValueContent? source = name switch
            {
                "numRef" => ReadNumberReference(content, values),
                "numLit" => OfNumbers(null, NumberCacheReader.Read(content, values), ChartSourceElement.NumberLiteral),
                "strRef" => OfTexts(ReadReference(content, values, "strCache", hasLevels: false), ChartSourceElement.StringReference, isNumeric),
                "strLit" => OfTexts((null, StringCacheReader.Read(content, values)), ChartSourceElement.StringLiteral, isNumeric),
                "multiLvlStrRef" => OfTexts(ReadReference(content, values, "multiLvlStrCache", hasLevels: true), ChartSourceElement.MultiLevelReference, isNumeric: false),
                _ => null,
            };
            if (source is null)
            {
                return false;
            }

            values.LoadContent(source);
            isRead = true;
            return true;
        });
    }

    /// <summary>Reads a <c>c:strRef</c> or <c>c:multiLvlStrRef</c>.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="owner">The node that keeps what the values do not have.</param>
    /// <param name="cacheName">The name of the cache.</param>
    /// <param name="hasLevels">Whether the cache has levels.</param>
    /// <returns>The reference as written, and the cache.</returns>
    public static (string? Formula, StringCache Cache) ReadReference(ChartReadContext content, ChartElement owner, string cacheName, bool hasLevels)
    {
        ArgumentNullException.ThrowIfNull(content);
        string formula = string.Empty;
        var cache = new StringCache(0, hasLevels ? [] : [[]]);
        string element = content.Reader.LocalName;
        content.ReadInto(owner, name =>
        {
            if (name == "f")
            {
                formula = content.ReadString(owner);
                return true;
            }

            if (name == cacheName)
            {
                cache = StringCacheReader.Read(content, owner, hasLevels);
                return true;
            }

            return false;
        });
        return (GetFormula(owner, formula, element), cache);
    }

    /// <summary>Makes the content of a reference or literal of texts.</summary>
    /// <param name="source">The reference, and the texts.</param>
    /// <param name="element">The element that was read.</param>
    /// <param name="isNumeric">Whether the dimension has numbers, in which texts are blank points.</param>
    /// <returns>The content.</returns>
    public static ChartValueContent OfTexts((string? Formula, StringCache Cache) source, ChartSourceElement element, bool isNumeric = false)
    {
        (string? formula, StringCache cache) = source;
        if (!isNumeric)
        {
            return ChartValueContent.OfTexts(formula, cache.PointCount, cache.Levels).With(element, null);
        }

        var texts = new Dictionary<int, string>();
        for (int index = 0; index < cache.Levels[0].Length; index++)
        {
            if (cache.Levels[0][index] is { } text)
            {
                texts.Add(index, text);
            }
        }

        return ChartValueContent.OfNumbers(formula, null, cache.PointCount, new NumericValueStore()).With(element, texts);
    }

    private static ChartValueContent OfNumbers(string? formula, NumberCache cache, ChartSourceElement element)
    {
        return ChartValueContent.OfNumbers(formula, cache.FormatCode, cache.PointCount, cache.Numbers).With(element, cache.Texts);
    }

    private static ChartValueContent ReadNumberReference(ChartReadContext content, ChartValues values)
    {
        string formula = string.Empty;
        var cache = new NumberCache(null, 0, new NumericValueStore(), null);
        content.ReadInto(values, name =>
        {
            switch (name)
            {
                case "f":
                    formula = content.ReadString(values);
                    return true;
                case "numCache":
                    cache = NumberCacheReader.Read(content, values);
                    return true;
                default:
                    return false;
            }
        });
        return OfNumbers(GetFormula(values, formula, "numRef"), cache, ChartSourceElement.NumberReference);
    }

    // The formulas of a series that a filter hides stand only in the extensions of its references.
    private static string GetFormula(ChartElement owner, string formula, string element)
    {
        return formula.Length > 0 ? formula : C15SeriesExtensions.GetFormula(owner.KeptChildren.GetValueOrDefault(element)) ?? formula;
    }
}
