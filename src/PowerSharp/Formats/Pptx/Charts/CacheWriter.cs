// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Charts;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Writes caches and literals: <c>c:numCache</c>, <c>c:numLit</c>, <c>c:strCache</c>, <c>c:strLit</c> and <c>c:multiLvlStrCache</c> (SR-CHM-044, SR-CHM-045, SR-CHM-047).</summary>
/// <remarks>The points go out in one action, because a cache can have a million of them.</remarks>
internal static class CacheWriter
{
    private const string GeneralFormat = "General";

    private static readonly ChartSchema s_numbers = new("formatCode", "ptCount", "pt");
    private static readonly ChartSchema s_texts = new("ptCount", "pt");
    private static readonly ChartSchema s_levels = new("ptCount", "lvl");
    private static readonly ChartSchema s_level = new("pt");
    private static readonly ChartSchema s_point = new("v");

    /// <summary>Gives the text and the format code of a point; a point without a text is blank and is left out.</summary>
    private delegate (string? Text, string? FormatCode) PointReader(int index);

    /// <summary>Adds a cache or literal of numbers.</summary>
    /// <param name="children">The children of the reference or the source.</param>
    /// <param name="name">The local name.</param>
    /// <param name="content">The numbers.</param>
    /// <param name="kept">The element that keeps the rest of the points, or <see langword="null"/>.</param>
    public static void AddNumbers(ChartChildren children, string name, ChartValueContent content, ChartElement? kept)
    {
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(content);
        string formatCode = content.FormatCode ?? GeneralFormat;
        children.Inline(name, s_numbers, own =>
        {
            own.Content("formatCode", OoxmlValues.EncodeXstring(formatCode));
            own.Integer("ptCount", content.PointCount);
            AddPoints(own, 0, content.PointCount, kept, index => content.Numbers!.Get(index) switch
            {
                { Kind: ChartValueKind.Number } value => (ChartValueFormatter.Format(value.Number), value.FormatCode == formatCode ? null : value.FormatCode),
                { Kind: ChartValueKind.Error } error => (error.Text, null),

                // A text in a cache of numbers has no value in the model; it goes back as it was.
                _ => (content.NonNumericTexts?.GetValueOrDefault(index), null),
            });
        });
    }

    /// <summary>Adds a cache or literal of texts with one level.</summary>
    /// <param name="children">The children of the reference or the source.</param>
    /// <param name="name">The local name.</param>
    /// <param name="content">The texts.</param>
    /// <param name="kept">The element that keeps the rest of the points, or <see langword="null"/>.</param>
    public static void AddTexts(ChartChildren children, string name, ChartValueContent content, ChartElement? kept)
    {
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(content);
        children.Inline(name, s_texts, own =>
        {
            own.Integer("ptCount", content.PointCount);
            AddPoints(own, 0, content.PointCount, kept, index => (Encode(content.Numbers is null ? GetText(content, index, 0) : content.NonNumericTexts?.GetValueOrDefault(index)), null));
        });
    }

    /// <summary>Adds the cache of categories with several levels.</summary>
    /// <param name="children">The children of <c>c:multiLvlStrRef</c>.</param>
    /// <param name="content">The texts.</param>
    /// <param name="kept">The element that keeps the rest of the points, or <see langword="null"/>.</param>
    public static void AddLevels(ChartChildren children, ChartValueContent content, ChartElement? kept)
    {
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(content);
        children.Inline("multiLvlStrCache", s_levels, own =>
        {
            own.Integer("ptCount", content.PointCount);
            for (int i = 0; i < content.LevelCount; i++)
            {
                int level = i;
                own.Element("lvl", kept?.KeptChildren.GetValueOrDefault(StringCacheReader.GetLevelKey(level)), s_level, points => AddPoints(points, level, content.PointCount, kept, index => (Encode(GetText(content, index, level)), null)));
            }
        });
    }

    private static string? GetText(ChartValueContent content, int index, int level)
    {
        return level < content.LevelCount ? content.GetText(index, level) : null;
    }

    private static string? Encode(string? text)
    {
        return text is null ? null : OoxmlValues.EncodeXstring(text);
    }

    private static void AddPoints(ChartChildren children, int level, int count, ChartElement? kept, PointReader getPoint)
    {
        ChartXmlWriter writer = children.Writer;
        bool hasKept = kept is { KeptChildren.Count: > 0 };
        children.Add("pt", () =>
        {
            // Only the points with kept content have something to plan.
            if (writer.IsPlanning && !hasKept)
            {
                return;
            }

            for (int i = 0; i < count; i++)
            {
                int index = i;
                KeptChartContent? rest = hasKept ? kept!.KeptChildren.GetValueOrDefault(ChartReadContext.GetPointKey(index, level)) : null;
                if (writer.IsPlanning && rest is null)
                {
                    continue;
                }

                (string? text, string? formatCode) = getPoint(index);
                if (rest is not null)
                {
                    writer.WriteElement("pt", rest, null, s_point, text is null ? null : own => own.Content("v", text), xml => WriteAttributes(xml, index, formatCode));
                }
                else if (text is not null)
                {
                    writer.Xml.StartElement(ChartXmlWriter.Prefix, "pt");
                    WriteAttributes(writer.Xml, index, formatCode);
                    writer.Xml.StartElement(ChartXmlWriter.Prefix, "v");
                    writer.Xml.WriteText(text);
                    writer.Xml.EndElement();
                    writer.Xml.EndElement();
                }
            }
        });
    }

    private static void WriteAttributes(PptxXmlWriter xml, int index, string? formatCode)
    {
        xml.WriteAttribute("idx", ChartValueFormatter.Format(index));
        if (formatCode is not null)
        {
            xml.WriteAttribute("formatCode", OoxmlValues.EncodeXstring(formatCode));
        }
    }
}
