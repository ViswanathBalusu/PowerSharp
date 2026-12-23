// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads and writes <c>c:title</c> of the chart and its axes, and <c>c:dispUnitsLbl</c>, which has the same children but <c>c:overlay</c> (table 5.8.1, SR-CHM-070).</summary>
internal static class ChartTitleMapper
{
    private static readonly ChartSchema s_title = new("tx", "layout", "overlay", "spPr", "txPr");
    private static readonly ChartSchema s_unitLabel = new("layout", "tx", "spPr", "txPr");

    /// <summary>Reads a title.</summary>
    /// <param name="content">The context of the part, on the start tag.</param>
    /// <param name="hasOverlay">Whether the element can have <c>c:overlay</c>.</param>
    /// <returns>The title.</returns>
    public static ChartTitle Read(ChartReadContext content, bool hasOverlay = true)
    {
        ArgumentNullException.ThrowIfNull(content);
        var title = new ChartTitle { Overlay = hasOverlay && content.AbsentBoolean };
        content.ReadElement(title, name =>
        {
            switch (name)
            {
                case "tx":
                    ChartTextSourceReader.Read(content, title.EnsureText());
                    return true;
                case "layout":
                    title.Layout = ManualLayoutMapper.Read(content, title);
                    return true;
                case "overlay" when hasOverlay:
                    title.Overlay = content.ReadBoolean(title);
                    return true;
                case "spPr":
                    return content.ReadFormat(title.Format);
                case "txPr":
                    return ChartTextMapper.ReadFormat(content, title.TextFormat);
                default:
                    return false;
            }
        });
        return title;
    }

    /// <summary>Adds a title.</summary>
    /// <param name="children">The children of the owner.</param>
    /// <param name="name">The local name of the element.</param>
    /// <param name="title">The title, or <see langword="null"/>.</param>
    /// <param name="hasOverlay">Whether the element has <c>c:overlay</c>, which is always written then.</param>
    public static void Add(ChartChildren children, string name, ChartTitle? title, bool hasOverlay = true)
    {
        ArgumentNullException.ThrowIfNull(children);
        if (title is null)
        {
            return;
        }

        children.Element(name, title, hasOverlay ? s_title : s_unitLabel, own =>
        {
            ChartTextMapper.AddText(own, title.Text);
            ManualLayoutMapper.Add(own, title.Layout);
            if (hasOverlay)
            {
                own.Boolean("overlay", title.Overlay);
            }

            own.Format(title.Format);
            ChartTextMapper.AddFormat(own, title.TextFormat);
        });
    }
}
