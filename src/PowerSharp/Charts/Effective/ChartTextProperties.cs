// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;

namespace PowerSharp.Charts;

/// <summary>Changes the text of a whole chart (FR-CHM-195).</summary>
internal static class ChartTextProperties
{
    /// <summary>Gives the declared properties to the chart space, and takes them from the elements when <paramref name="clearOverrides"/> is set.</summary>
    internal static void Set(Chart chart, RunProperties properties, bool clearOverrides)
    {
        HashSet<RunProperty> declared = [];

        // Everything is tried on a detached set first, so that a value that is refused changes nothing.
        Copy(properties, new RunProperties(), declared);
        if (declared.Count == 0)
        {
            return;
        }

        using var batch = ChangeBatch.Begin(chart);
        Copy(properties, chart.TextFormat.DefaultRun, declared);
        if (clearOverrides)
        {
            foreach (ChartElement element in TextElements(chart))
            {
                Clear(element, declared);
            }
        }
    }

    private static void Copy(RunProperties source, RunProperties target, HashSet<RunProperty> declared)
    {
        Copy(RunProperty.Size, source.Size is not null, () => target.Size = source.Size);
        Copy(RunProperty.Bold, source.Bold is not null, () => target.Bold = source.Bold);
        Copy(RunProperty.Italic, source.Italic is not null, () => target.Italic = source.Italic);
        Copy(RunProperty.Underline, source.Underline is not null and not TextUnderline.Unknown, () => target.Underline = source.Underline);
        Copy(RunProperty.Strike, source.Strike is not null and not TextStrike.Unknown, () => target.Strike = source.Strike);
        Copy(RunProperty.Caps, source.Caps is not null and not TextCaps.Unknown, () => target.Caps = source.Caps);
        Copy(RunProperty.Spacing, source.Spacing is not null, () => target.Spacing = source.Spacing);
        Copy(RunProperty.KerningMinSize, source.KerningMinSize is not null, () => target.KerningMinSize = source.KerningMinSize);
        Copy(RunProperty.Baseline, source.Baseline is not null, () => target.Baseline = source.Baseline);
        Copy(RunProperty.Language, source.Language is not null, () => target.Language = source.Language);
        Copy(RunProperty.AlternateLanguage, source.AlternateLanguage is not null, () => target.AlternateLanguage = source.AlternateLanguage);
        Copy(RunProperty.Latin, source.Latin is not null, () => target.Latin = source.Latin);
        Copy(RunProperty.EastAsian, source.EastAsian is not null, () => target.EastAsian = source.EastAsian);
        Copy(RunProperty.ComplexScript, source.ComplexScript is not null, () => target.ComplexScript = source.ComplexScript);
        Copy(RunProperty.Symbol, source.Symbol is not null, () => target.Symbol = source.Symbol);
        Copy(RunProperty.Fill, source.Fill is not null, () => target.Fill = source.Fill);
        Copy(RunProperty.Outline, source.Outline is not null, () => target.Outline = source.Outline);
        Copy(RunProperty.Effects, source.Effects is not null, () => target.Effects = source.Effects);
        Copy(RunProperty.Highlight, source.Highlight is not null, () => target.Highlight = source.Highlight);
        Copy(RunProperty.UnderlineLine, source.UnderlineLine is not null, () => target.UnderlineLine = source.UnderlineLine);
        Copy(RunProperty.UnderlineFill, source.UnderlineFill is not null, () => target.UnderlineFill = source.UnderlineFill);
        Copy(RunProperty.RightToLeft, source.RightToLeft is not null, () => target.RightToLeft = source.RightToLeft);
        Copy(RunProperty.Kumimoji, source.Kumimoji is not null, () => target.Kumimoji = source.Kumimoji);
        Copy(RunProperty.NormalizeHeight, source.NormalizeHeight is not null, () => target.NormalizeHeight = source.NormalizeHeight);
        Copy(RunProperty.NoProof, source.NoProof is not null, () => target.NoProof = source.NoProof);

        void Copy(RunProperty property, bool isDeclared, Action copy)
        {
            if (isDeclared)
            {
                copy();
                _ = declared.Add(property);
            }
        }
    }

    // A format that declares nothing is left alone, so that no empty element appears in the file.
    private static void Clear(ChartElement element, HashSet<RunProperty> properties)
    {
        if (ChartInheritanceChains.TextFormatsOf(element).Own is { IsPresent: true } format)
        {
            TextRange.Clear(format.DefaultRun, properties);
        }

        TextBody? rich = element switch
        {
            ChartTitle title => title.Text?.Rich,
            DataLabel label => label.Text?.Rich,
            TrendlineLabel label => label.Text?.Rich,
            _ => null,
        };
        if (rich is null)
        {
            return;
        }

        foreach (Paragraph paragraph in rich.Paragraphs)
        {
            if (paragraph.Properties.DefaultRunPropertiesOrNull is { } defaults)
            {
                TextRange.Clear(defaults, properties);
            }

            TextRange.Clear(paragraph.EndProperties, properties);
            foreach (InlineItem item in paragraph.Items)
            {
                RunProperties? own = item switch
                {
                    Run run => run.Properties,
                    TextField field => field.Properties,
                    LineBreak lineBreak => lineBreak.Properties,
                    _ => null,
                };
                if (own is not null)
                {
                    TextRange.Clear(own, properties);
                }
            }
        }
    }

    private static List<ChartElement> TextElements(Chart chart)
    {
        List<ChartElement> elements = [];
        Add(chart.Title);
        Add(chart.Legend);
        elements.AddRange(chart.Legend?.OverrideList.ToList() ?? []);
        Add(chart.PlotArea.DataTable);
        foreach (ChartAxis axis in chart.PlotArea.AxisList)
        {
            Add(axis);
            Add(axis.Title);
            Add(axis.DisplayUnits?.Label);
        }

        foreach (ChartGroup group in chart.PlotArea.GroupList)
        {
            Add(group.DataLabels);
            foreach (ChartSeries series in group.SeriesList)
            {
                Add(series.DataLabels);
                elements.AddRange(series.DataLabels?.LabelList.All ?? []);
                foreach (Trendline trendline in series.TrendlineList)
                {
                    Add(trendline.Label);
                }
            }
        }

        return elements;

        void Add(ChartElement? element)
        {
            if (element is not null)
            {
                elements.Add(element);
            }
        }
    }
}
