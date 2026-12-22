// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Charts;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads the content of <c>c:strCache</c>, <c>c:strLit</c> (<c>CT_StrData</c>) and <c>c:multiLvlStrCache</c> (<c>CT_MultiLvlStrData</c>) (SR-CHM-044 to SR-CHM-046).</summary>
internal static class StringCacheReader
{
    /// <summary>Reads the element that the reader is on.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="owner">The node that keeps what the values do not have.</param>
    /// <param name="hasLevels">Whether the points are in <c>c:lvl</c> elements, the labels next to the axis first.</param>
    /// <returns>The texts.</returns>
    public static StringCache Read(ChartReadContext content, ChartElement owner, bool hasLevels = false)
    {
        ArgumentNullException.ThrowIfNull(content);
        var points = new CacheIndex(content);
        List<string?[]> levels = [];
        content.ReadInto(owner, name =>
        {
            switch (name)
            {
                case "ptCount":
                    points.SetCount(content.ReadIndex(owner));
                    return true;
                case "pt" when !hasLevels:
                    if (levels.Count == 0)
                    {
                        levels.Add([]);
                    }

                    ReadPoint(0);
                    return true;
                case "lvl" when hasLevels:
                    int level = levels.Count;
                    if (level > 0 && !points.AddLevel())
                    {
                        // The model is dropped, so nothing is lost here.
                        return true;
                    }

                    levels.Add([]);
                    content.ReadInto(owner, child =>
                    {
                        if (child != "pt")
                        {
                            return false;
                        }

                        ReadPoint(level);
                        return true;
                    }, key: GetLevelKey(level));
                    return true;
                default:
                    return false;
            }
        });
        for (int index = 0; index < levels.Count; index++)
        {
            string?[] texts = levels[index];
            Array.Resize(ref texts, Array.FindLastIndex(texts, static text => text is not null) + 1);
            levels[index] = texts;
        }

        if (levels.Count == 0 && !hasLevels)
        {
            levels.Add([]);
        }

        return new StringCache(points.Complete(), [.. levels]);

        void ReadPoint(int level)
        {
            CachePoint point = content.ReadPoint(owner, level);
            if (points.Take(point.Index) is not { } index || point.Text is null)
            {
                return;
            }

            string?[] texts = levels[level];
            if (index >= texts.Length)
            {
                Array.Resize(ref texts, (int)Math.Min(Array.MaxLength, Math.Max(index + 1L, Math.Max(4L, texts.Length * 2L))));
                levels[level] = texts;
            }
            else if (texts[index] is not null)
            {
                points.ReportIgnored();
                return;
            }

            texts[index] = OoxmlValues.DecodeXstring(point.Text).Value;
        }
    }

    /// <summary>Gets the name that <see cref="ChartElement.KeptChildren"/> has the rest of a <c>c:lvl</c> by.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The name.</returns>
    public static string GetLevelKey(int level)
    {
        return "lvl:" + level.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}

/// <summary>What a cache or a literal of texts has.</summary>
/// <param name="PointCount">The number of points.</param>
/// <param name="Levels">The texts of each level, from the axis outwards.</param>
internal sealed record StringCache(int PointCount, string?[][] Levels);
