// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Tables;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads and writes the texts of a chart: <c>c:txPr</c>, and <c>c:tx</c> with its choice of <c>c:rich</c>, <c>c:strRef</c> and <c>c:v</c> (table 5.8.4, SR-CHM-073).</summary>
/// <remarks>Both <c>c:txPr</c> and <c>c:rich</c> are text bodies of chapter 11, so the list style, the end of the paragraph, runs, fields and more paragraphs go through without a rule of their own.</remarks>
internal static class ChartTextMapper
{
    private static readonly ChartSchema s_text = new("strRef|rich|v");

    /// <summary>Reads <c>c:txPr</c>.</summary>
    /// <param name="content">The context of the part, on the start tag.</param>
    /// <param name="format">The format.</param>
    /// <returns><see langword="true"/>, for the switch of a child reader.</returns>
    public static bool ReadFormat(ChartReadContext content, ChartTextFormat format)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(format);
        format.Load(content.ReadBody());
        return true;
    }

    /// <summary>Reads <c>c:rich</c>.</summary>
    /// <param name="content">The context of the part, on the start tag.</param>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/>, for the switch of a child reader.</returns>
    public static bool ReadRich(ChartReadContext content, ChartText text)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(text);
        text.SetRich(content.ReadBody());
        return true;
    }

    /// <summary>Adds <c>c:txPr</c>, when the file had it or a member of it was set.</summary>
    /// <param name="children">The children of the element that has the text format.</param>
    /// <param name="format">The format, or <see langword="null"/>.</param>
    public static void AddFormat(ChartChildren children, ChartTextFormat? format)
    {
        ArgumentNullException.ThrowIfNull(children);
        if (format is { IsPresent: true })
        {
            children.RichText("txPr", format.Text, CellTextBodyMapping.GetDetails(format.Text));
        }
    }

    /// <summary>Adds <c>c:tx</c>.</summary>
    /// <param name="children">The children of the element that has the text.</param>
    /// <param name="text">The text, or <see langword="null"/> for an automatic one.</param>
    public static void AddText(ChartChildren children, ChartText? text)
    {
        ArgumentNullException.ThrowIfNull(children);
        if (text is null || (text.Kind == ChartTextKind.None && !children.WasRead("tx")))
        {
            return;
        }

        children.Element("tx", text, s_text, own =>
        {
            switch (text.Kind)
            {
                case ChartTextKind.Rich:
                        KeepDefaults(text.Rich!);
                    own.RichText("rich", text.Rich!, CellTextBodyMapping.GetDetails(text.Rich!));
                    break;
                case ChartTextKind.Literal:
                    own.Content("v", OoxmlValues.EncodeXstring(text.PlainText));
                    break;
                case ChartTextKind.Reference:
                    DataSourceWriter.AddTextReference(own, text);
                    break;
                default:
                    break;
            }
        });
    }

    // PowerPoint gives a text without a:defRPr 18 points and no format of the chart, so an empty one has a meaning here.
    private static void KeepDefaults(TextBody rich)
    {
        foreach (Paragraph paragraph in rich.Paragraphs)
        {
            if (paragraph.Properties.DefaultRunPropertiesOrNull is { } defaults && !ListStyleMapper.WasRead(defaults))
            {
                ListStyleMapper.MarkRead(defaults);
            }
        }
    }
}
