// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text;
using PowerSharp.RichText;

namespace PowerSharp.Export.Web.Text;

// What a paragraph shows of its properties at a scope. A property that the scope does not declare is null.
internal sealed record ParagraphValues
{
    public TextAlignment? Alignment { get; init; }

    public double? MarginLeft { get; init; }

    public double? MarginRight { get; init; }

    public double? Indent { get; init; }

    public TextSpacing? SpaceBefore { get; init; }

    public TextSpacing? SpaceAfter { get; init; }

    public TextSpacing? LineSpacing { get; init; }

    public bool? RightToLeft { get; init; }
}

// FR-WEB-133.
internal static class ParagraphStyleMapper
{
    public static ParagraphValues Effective(EffectiveParagraphProperties values)
    {
        return new ParagraphValues
        {
            Alignment = values.Alignment,
            MarginLeft = values.MarginLeft.ToPoints(),
            MarginRight = values.MarginRight.ToPoints(),
            Indent = values.Indent.ToPoints(),
            SpaceBefore = values.SpaceBefore,
            SpaceAfter = values.SpaceAfter,
            LineSpacing = values.LineSpacing,
            RightToLeft = values.RightToLeft,
        };
    }

    public static ParagraphValues Declared(IReadOnlyList<ParagraphProperties> chain)
    {
        var values = new ParagraphValues();
        foreach (ParagraphProperties properties in chain)
        {
            values = values with
            {
                Alignment = values.Alignment ?? properties.Alignment,
                MarginLeft = values.MarginLeft ?? properties.MarginLeft?.ToPoints(),
                MarginRight = values.MarginRight ?? properties.MarginRight?.ToPoints(),
                Indent = values.Indent ?? properties.Indent?.ToPoints(),
                SpaceBefore = values.SpaceBefore ?? properties.SpaceBefore,
                SpaceAfter = values.SpaceAfter ?? properties.SpaceAfter,
                LineSpacing = values.LineSpacing ?? properties.LineSpacing,
                RightToLeft = values.RightToLeft ?? properties.RightToLeft,
            };
        }

        return values;
    }

    // In a list the list indents its items, so the margin and the indent of the paragraph would add to it.
    public static string Map(ParagraphValues values, bool isItem)
    {
        var style = new StringBuilder();
        bool isRightToLeft = values.RightToLeft == true;
        if (values.Alignment is { } alignment)
        {
            string? name = alignment switch
            {
                TextAlignment.Left => "left",
                TextAlignment.Center => "center",
                TextAlignment.Right => "right",
                TextAlignment.Justify or TextAlignment.JustifyLow or TextAlignment.Distributed or TextAlignment.ThaiDistributed => "justify",
                _ => null,
            };
            if (name is not null)
            {
                RunStyleMapper.Add(style, "text-align", name);
            }

            if (alignment is TextAlignment.Distributed or TextAlignment.ThaiDistributed)
            {
                RunStyleMapper.Add(style, "text-align-last", "justify");
            }
        }

        if (!isItem)
        {
            // The margins of DrawingML are of the side where the text starts.
            AddPoints(style, isRightToLeft ? "margin-right" : "margin-left", values.MarginLeft);
            AddPoints(style, isRightToLeft ? "margin-left" : "margin-right", values.MarginRight);
            AddPoints(style, "text-indent", values.Indent);
        }

        AddSpacing(style, "margin-top", values.SpaceBefore);
        AddSpacing(style, "margin-bottom", values.SpaceAfter);
        if (values.LineSpacing is { } line)
        {
            if (line.Unit == TextSpacingUnit.Points)
            {
                RunStyleMapper.Add(style, "line-height", RunStyleMapper.Number(line.Points.ToPoints()) + "pt");
            }
            else if (line.Percent.ToFraction() != 1d)
            {
                RunStyleMapper.Add(style, "line-height", RunStyleMapper.Number(line.Percent.ToFraction() * 100d) + "%");
            }
        }

        return style.ToString();
    }

    private static void AddPoints(StringBuilder style, string name, double? points)
    {
        if (points is { } value && value != 0d)
        {
            RunStyleMapper.Add(style, name, RunStyleMapper.Number(value) + "pt");
        }
    }

    // A percentage of a space is of one line of the text.
    private static void AddSpacing(StringBuilder style, string name, TextSpacing? spacing)
    {
        if (spacing is { } value)
        {
            RunStyleMapper.Add(style, name, value.Unit == TextSpacingUnit.Points
                ? RunStyleMapper.Number(value.Points.ToPoints()) + "pt"
                : RunStyleMapper.Number(value.Percent.ToFraction() * 1.2) + "em");
        }
    }
}
