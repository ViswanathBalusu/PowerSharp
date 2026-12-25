// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace PowerSharp.Charts;

/// <summary>Writes the alternative text of a chart from its summary and a template (spec 16 section 6.16, step 6).</summary>
internal static class ChartAltTextComposer
{
    private const int NamedSeries = 4;

    /// <summary>Gets the template of the language of the chart: one of the caller before the built in English one.</summary>
    public static ChartSummaryTemplate Select(string? language, IReadOnlyList<ChartSummaryTemplate> templates)
    {
        if (language is not null)
        {
            string primary = language.Split('-')[0];
            if ((templates.FirstOrDefault(item => string.Equals(item.Language, language, StringComparison.OrdinalIgnoreCase))
                ?? templates.FirstOrDefault(item => string.Equals(item.Language.Split('-')[0], primary, StringComparison.OrdinalIgnoreCase))) is { } found)
            {
                return found;
            }

            if (string.Equals(primary, "en", StringComparison.OrdinalIgnoreCase))
            {
                return ChartSummaryTemplates.English;
            }
        }

        return templates.FirstOrDefault(static item => item.Language.StartsWith("en", StringComparison.OrdinalIgnoreCase)) ?? ChartSummaryTemplates.English;
    }

    /// <summary>Composes the text. <paramref name="format"/> writes a value of the series at an index.</summary>
    public static string Compose(
        ChartSummaryTemplate template,
        string type,
        string? title,
        string? categoryAxis,
        IReadOnlyList<SeriesSummary> series,
        Func<int, double, string> format,
        int maxLength)
    {
        var text = new StringBuilder();
        if (title is not null)
        {
            _ = text.Append(template.Title.Replace("{title}", title.TrimEnd('.'), StringComparison.Ordinal));
        }

        string subject = Join(template, [.. series.Take(NamedSeries).Select(static item => item.Name)], series.Count > NamedSeries);
        string sentence = (categoryAxis is null ? template.SubjectWithoutAxis : template.Subject)
            .Replace("{type}", type, StringComparison.Ordinal)
            .Replace("{axis}", categoryAxis, StringComparison.Ordinal)
            .Replace("{series}", subject, StringComparison.Ordinal);
        _ = text.Append(Capitalize(series.Count == 0 ? type : sentence));

        int highest = -1;
        int lowest = -1;
        for (int i = 0; i < series.Count; i++)
        {
            if (series[i].Maximum is { } max && (highest < 0 || max > series[highest].Maximum))
            {
                highest = i;
            }

            if (series[i].Minimum is { } min && (lowest < 0 || min < series[lowest].Minimum))
            {
                lowest = i;
            }
        }

        if (highest >= 0)
        {
            _ = text.Append(": ").Append(Fill(template.Highest, series[highest].Name, format(highest, series[highest].Maximum!.Value), series[highest].MaximumCategory));
            _ = text.Append(", ").Append(Fill(template.Lowest, series[lowest].Name, format(lowest, series[lowest].Minimum!.Value), series[lowest].MinimumCategory));
        }

        List<string> trends = [.. series.Where(static item => item.Trend != TrendDirection.None).Take(NamedSeries).Select(item => Fill(
            item.Trend switch
            {
                TrendDirection.Increasing => template.Increasing,
                TrendDirection.Decreasing => template.Decreasing,
                TrendDirection.Flat => template.Flat,
                _ => template.Mixed,
            },
            item.Name,
            string.Empty,
            null))];
        if (trends.Count > 0)
        {
            _ = text.Append("; ").Append(string.Join(", ", trends));
        }

        _ = text.Append('.');
        return Cut(text.ToString(), maxLength);
    }

    /// <summary>Cuts a text at a word boundary and marks the cut.</summary>
    public static string Cut(string text, int maxLength)
    {
        if (text.Length <= maxLength)
        {
            return text;
        }

        int end = text.LastIndexOf(' ', Math.Max(maxLength - 1, 0));
        if (end <= 0)
        {
            end = maxLength - 1;
            if (end > 0 && char.IsHighSurrogate(text[end - 1]))
            {
                end--;
            }
        }

        return string.Concat(text.AsSpan(0, end).TrimEnd(" ,;:."), "\u2026");
    }

    private static string Capitalize(string text)
    {
        return text.Length > 0 && char.IsLower(text[0]) ? string.Concat(char.ToUpperInvariant(text[0]).ToString(), text.AsSpan(1)) : text;
    }

    private static string Fill(string pattern, string name, string value, string? category)
    {
        return pattern.Replace("{name}", name, StringComparison.Ordinal)
            .Replace("{value}", value, StringComparison.Ordinal)
            .Replace("{category}", category, StringComparison.Ordinal);
    }

    private static string Join(ChartSummaryTemplate template, List<string> names, bool more)
    {
        if (more)
        {
            return string.Join(", ", names) + ", \u2026";
        }

        return names.Count < 2 ? string.Concat(names) : string.Join(", ", names.Take(names.Count - 1)) + template.And + names[^1];
    }
}
