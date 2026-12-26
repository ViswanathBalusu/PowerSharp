// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Writes caches and literals: <c>c:numCache</c>, <c>c:numLit</c>, <c>c:strCache</c>, <c>c:strLit</c> and <c>c:multiLvlStrCache</c> (SR-CHM-044, SR-CHM-045, SR-CHM-047).</summary>
/// <remarks>The points go out in one action, because a cache can have a million of them.</remarks>
internal static class CacheWriter
{
    private const string GeneralFormat = "General";

    // The points are collected in a buffer of this many bytes. A point needs no more than these beside its text: the tags, an index and a number.
    private const int BufferLength = 16 * 1024;
    private const int PointLength = 128;

    // What stands in a text exactly as it is: the printable characters of ASCII without those that XML gives a meaning.
    private static readonly SearchValues<char> s_plain = SearchValues.Create(" !#$%()*+,-./0123456789:;=?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~");

    private static readonly ChartSchema s_numbers = new("formatCode", "ptCount", "pt");
    private static readonly ChartSchema s_texts = new("ptCount", "pt");
    private static readonly ChartSchema s_levels = new("ptCount", "lvl");
    private static readonly ChartSchema s_level = new("pt");
    private static readonly ChartSchema s_point = new("v");

    /// <summary>Gives a point; one without a number and a text is blank and is left out.</summary>
    private delegate CachedPoint PointReader(int index);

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
                { Kind: ChartValueKind.Number } value => new CachedPoint(value.Number, null, value.FormatCode == formatCode ? null : value.FormatCode),
                { Kind: ChartValueKind.Error } error => new CachedPoint(null, error.Text, null),

                // A text in a cache of numbers has no value in the model; it goes back as it was.
                _ => new CachedPoint(null, content.NonNumericTexts?.GetValueOrDefault(index), null),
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
            AddPoints(own, 0, content.PointCount, kept, index => new CachedPoint(null, Encode(content.Numbers is null ? GetText(content, index, 0) : content.NonNumericTexts?.GetValueOrDefault(index)), null));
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
                own.Element("lvl", kept?.KeptChildren.GetValueOrDefault(StringCacheReader.GetLevelKey(level)), s_level, points => AddPoints(points, level, content.PointCount, kept, index => new CachedPoint(null, Encode(GetText(content, index, level)), null)));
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

            if (!hasKept)
            {
                WritePoints(writer.Xml, count, getPoint);
                return;
            }

            for (int i = 0; i < count; i++)
            {
                int index = i;
                KeptChartContent? rest = kept!.KeptChildren.GetValueOrDefault(ChartReadContext.GetPointKey(index, level));
                if (writer.IsPlanning && rest is null)
                {
                    continue;
                }

                CachedPoint point = getPoint(index);
                string? text = point.GetText();
                if (rest is not null)
                {
                    writer.WriteElement("pt", rest, null, s_point, text is null ? null : own => own.Content("v", text), xml => WriteAttributes(xml, index, point.FormatCode));
                }
                else if (text is not null)
                {
                    WritePoint(writer.Xml, index, text, point.FormatCode);
                }
            }
        });
    }

    private static void WritePoint(PptxXmlWriter xml, int index, string text, string? formatCode)
    {
        xml.StartElement(ChartXmlWriter.Prefix, "pt");
        WriteAttributes(xml, index, formatCode);
        xml.StartElement(ChartXmlWriter.Prefix, "v");
        xml.WriteText(text);
        xml.EndElement();
        xml.EndElement();
    }

    // The bytes are the ones of WritePoint, which takes over for a point that has more than an index and a plain value.
    private static void WritePoints(PptxXmlWriter xml, int count, PointReader getPoint)
    {
        var output = (BranchTrackingXmlWriter)xml.Writer;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferLength);
        try
        {
            int length = 0;
            for (int index = 0; index < count; index++)
            {
                CachedPoint point = getPoint(index);
                if (point is { Number: null, Text: null })
                {
                    continue;
                }

                int needed = PointLength + (point.Text?.Length ?? 0);
                bool isPlain = point.FormatCode is null && needed <= buffer.Length && (point.Text is null || (point.Text.Length > 0 && !point.Text.AsSpan().ContainsAnyExcept(s_plain)));
                if (length > 0 && (!isPlain || needed > buffer.Length - length))
                {
                    output.WriteRawAscii(buffer.AsSpan(0, length));
                    length = 0;
                }

                if (isPlain)
                {
                    length += Write(buffer.AsSpan(length), index, in point);
                }
                else
                {
                    WritePoint(xml, index, point.GetText()!, point.FormatCode);
                }
            }

            if (length > 0)
            {
                output.WriteRawAscii(buffer.AsSpan(0, length));
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static int Write(Span<byte> output, int index, in CachedPoint point)
    {
        int length = Append(output, "<c:pt idx=\""u8);
        _ = index.TryFormat(output[length..], out int written, default, CultureInfo.InvariantCulture);
        length += written;
        length += Append(output[length..], "\"><c:v>"u8);
        if (point.Number is { } number)
        {
            length += ChartValueFormatter.Format(number, output[length..]);
        }
        else
        {
            _ = Encoding.ASCII.TryGetBytes(point.Text, output[length..], out written);
            length += written;
        }

        return length + Append(output[length..], "</c:v></c:pt>"u8);
    }

    private static int Append(Span<byte> output, ReadOnlySpan<byte> text)
    {
        text.CopyTo(output);
        return text.Length;
    }

    private static void WriteAttributes(PptxXmlWriter xml, int index, string? formatCode)
    {
        xml.WriteAttribute("idx", ChartValueFormatter.Format(index));
        if (formatCode is not null)
        {
            xml.WriteAttribute("formatCode", OoxmlValues.EncodeXstring(formatCode));
        }
    }

    private readonly record struct CachedPoint(double? Number, string? Text, string? FormatCode)
    {
        public string? GetText()
        {
            return Number is { } number ? ChartValueFormatter.Format(number) : Text;
        }
    }
}
