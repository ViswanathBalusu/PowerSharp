// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Charts;
using PowerSharp.RichText;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>The text of the elements of a chart, as the operations read and write it.</summary>
internal static class ChartTextSupport
{
    /// <summary>Checks a font size in points.</summary>
    public static bool CheckSize(double? size, string pointer, ChartFault fault)
    {
        if (size is { } points && !(points >= 1 && points <= 400))
        {
            fault(ChartErrorCodes.OutOfRange, pointer, "A font size is from 1 to 400 points.", "1 to 400", Say($"{points}"));
            return false;
        }

        return true;
    }

    /// <summary>Applies a format to the text of an element: its default and, for a title with rich text, every run.</summary>
    public static bool Format(object element, RunFormatJson format)
    {
        switch (element)
        {
            case ChartTitle title:
                format.ApplyTo(title.TextFormat.DefaultRun);
                if (title.Text?.Rich is { } body)
                {
                    foreach (Run run in body.Paragraphs.SelectMany(static paragraph => paragraph.Runs))
                    {
                        format.ApplyTo(run.Properties);
                    }
                }

                return true;
            case ChartAxis axis:
                format.ApplyTo(axis.TextFormat.DefaultRun);
                return true;
            case Legend legend:
                format.ApplyTo(legend.TextFormat.DefaultRun);
                return true;
            case DataLabelProperties labels:
                format.ApplyTo(labels.TextFormat.DefaultRun);
                return true;
            case ChartDataTable table:
                format.ApplyTo(table.TextFormat.DefaultRun);
                return true;
            default:
                return false;
        }
    }

    /// <summary>Reads a text given as a string or as a list of runs.</summary>
    public static bool TryRead(JsonElement value, out string text, out IReadOnlyList<TextRunJson>? runs)
    {
        text = string.Empty;
        runs = null;
        if (value.ValueKind == JsonValueKind.String)
        {
            text = value.GetString()!;
            return true;
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        List<TextRunJson> read = [];
        foreach (JsonElement item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("text", out JsonElement part) || part.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            double? size = item.TryGetProperty("size", out JsonElement points) && points.ValueKind == JsonValueKind.Number ? points.GetDouble() : null;
            bool? bold = item.TryGetProperty("bold", out JsonElement heavy) && heavy.ValueKind is JsonValueKind.True or JsonValueKind.False ? heavy.GetBoolean() : null;
            bool? italic = item.TryGetProperty("italic", out JsonElement slanted) && slanted.ValueKind is JsonValueKind.True or JsonValueKind.False ? slanted.GetBoolean() : null;
            ColorValueJson? color = null;
            if (item.TryGetProperty("color", out JsonElement paint) && (paint.ValueKind != JsonValueKind.String || !ColorValueJson.TryParse(paint.GetString(), out color)))
            {
                return false;
            }

            read.Add(new TextRunJson { Text = part.GetString()!, Size = size, Bold = bold, Italic = italic, Color = color });
        }

        runs = read;
        text = string.Concat(read.Select(static run => run.Text));
        return read.Count > 0;
    }

    /// <summary>Formats the runs that <see cref="TryRead"/> gave in the rich text that was just written as one run.</summary>
    public static void WriteRuns(TextBody body, IReadOnlyList<TextRunJson> runs)
    {
        Paragraph paragraph = body.Paragraphs[0];
        while (paragraph.Items.Count > 0)
        {
            paragraph.RemoveItemAt(0);
        }

        foreach (TextRunJson run in runs)
        {
            var written = new Run(run.Text);
            paragraph.InsertItem(paragraph.Items.Count, written);
            new RunFormatJson { Size = run.Size, Bold = run.Bold, Italic = run.Italic, Color = run.Color }.ApplyTo(written.Properties);
        }
    }
}
