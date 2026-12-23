// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Privacy;

internal sealed partial class TextSourceEnumerator
{
    private void AddChart(Chart chart, ElementRef? reference)
    {
        foreach (ChartElement holder in ChartReferences.GetAll(chart))
        {
            AddHolder(holder, reference);
        }

        foreach (ChartAxis axis in chart.PlotArea.AxisList)
        {
            if (axis.DisplayUnits?.Label?.Text is { } label)
            {
                AddHolder(label, reference);
            }
        }

        foreach (ChartSeries series in chart.PlotArea.GroupList.SelectMany(static group => group.SeriesList))
        {
            foreach (Trendline trendline in series.TrendlineList)
            {
                Add(PiiPlace.ChartText, reference, trendline.Name, text => trendline.Name = text);
            }
        }

        if (chart.UserShapes is { } shapes)
        {
            AddShapes(shapes.Shapes, PiiPlace.ChartText, reference);
        }

        AddWorkbook(chart.Data, reference);
    }

    private void AddHolder(ChartElement holder, ElementRef? reference)
    {
        if (holder is ChartValues values)
        {
            AddValues(values, reference);
        }
        else if (holder is ChartText { Rich: { } rich })
        {
            AddBody(rich, PiiPlace.ChartText, reference, null);
        }
        else if (holder is ChartText text)
        {
            Add(PiiPlace.ChartText, reference, text.PlainText, value =>
            {
                if (text.Formula is { } formula)
                {
                    text.SetReference(formula, value);
                }
                else
                {
                    text.SetLiteral(value);
                }
            });
        }
    }

    // The content of a dimension does not change, so its masked texts go into a new one.
    private void AddValues(ChartValues values, ElementRef? reference)
    {
        ChartValueContent content = values.Content;
        var unit = new ValuesUnit(values);
        for (int level = 0; level < content.Levels.Length; level++)
        {
            string?[] texts = content.Levels[level];
            for (int i = 0; i < texts.Length; i++)
            {
                (int at, int index) = (level, i);
                Add(PiiPlace.ChartData, reference, texts[i], text => unit.Texts[(at, index)] = text, unit);
            }
        }

        foreach ((int point, string token) in content.NonNumericTexts ?? new Dictionary<int, string>())
        {
            Add(PiiPlace.ChartData, reference, token, text => unit.Tokens[point] = text, unit);
        }

        if (content.Numbers is not { } numbers)
        {
            return;
        }

        for (int i = 0; i < content.PointCount; i++)
        {
            // Shorter numbers are no phone, card or account number.
            if (numbers.Get(i).Number is { } number && Math.Abs(number) >= 1e7)
            {
                AddBlocked(PiiPlace.ChartData, reference, number.ToString("R", CultureInfo.InvariantCulture) is var text && text.Contains('E', StringComparison.Ordinal) ? number.ToString("F0", CultureInfo.InvariantCulture) : text, PiiNotCoveredReason.Number);
            }
        }
    }

    private void AddWorkbook(ChartData data, ElementRef? reference)
    {
        if (data.SourceKind == ChartDataSourceKind.ExternalWorkbook)
        {
            AddBlocked(PiiPlace.ChartWorkbook, reference, data.ExternalWorkbook?.OriginalString, PiiNotCoveredReason.NotWritable);
            return;
        }

        if (!data.HasWorkbook)
        {
            return;
        }

        byte[]? bytes;
        try
        {
            bytes = data.ReadCurrentWorkbookBytes();
        }
        catch (Exception exception) when (exception is PowerSharpException or IOException && exception is not OperationCanceledException)
        {
            bytes = null;
        }

        if (bytes is null || !NestedPackage.IsPackage(bytes))
        {
            Uncovered.Add(new UncoveredPlace(PiiPlace.ChartWorkbook, PiiNotCoveredReason.NotExamined, reference, null));
            return;
        }

        _ = NestedPackage.Read(
            bytes,
            PiiPlace.ChartWorkbook,
            reference,
            null,
            changed =>
            {
                try
                {
                    data.ReplaceWorkbook(new MemoryStream(changed, writable: false), refreshCaches: false);
                    return true;
                }
                catch (UnsupportedFormatException)
                {
                    return false;
                }
            },
            Sources,
            Uncovered,
            _cancellation);
    }

    private sealed class ValuesUnit(ChartValues values) : RedactionUnit
    {
        public Dictionary<(int Level, int Index), string> Texts { get; } = [];

        public Dictionary<int, string> Tokens { get; } = [];

        public override bool Commit()
        {
            ChartValueContent content = values.Content;
            string?[][] levels = [.. content.Levels.Select(static level => (string?[])level.Clone())];
            foreach (((int level, int index), string text) in Texts)
            {
                levels[level][index] = text;
            }

            Dictionary<int, string>? tokens = content.NonNumericTexts is { } old ? new Dictionary<int, string>(old) : null;
            foreach ((int point, string token) in Tokens)
            {
                tokens![point] = token;
            }

            ChartValueContent changed = content.Numbers is null ? ChartValueContent.OfTexts(content.Formula, content.PointCount, levels) : content;
            values.SetContent(changed.With(content.Element, tokens));
            return true;
        }
    }
}
