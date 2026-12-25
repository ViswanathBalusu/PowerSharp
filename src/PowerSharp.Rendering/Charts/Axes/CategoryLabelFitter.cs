// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>The labels that have to fit along an axis.</summary>
/// <param name="Labels">The labels of all categories.</param>
/// <param name="Style">Their formatting. A rotation in it is used as it is.</param>
/// <param name="Slot">The distance of two categories in points.</param>
/// <param name="IsHorizontal">Whether the axis runs from left to right.</param>
/// <param name="MaxExtent">The most space across the axis.</param>
/// <param name="Skip">Which labels are shown, when the file says it.</param>
/// <param name="CanSlant">Whether labels may stand at 45 degrees; below them must not be other levels.</param>
/// <param name="CanWrap">Whether labels may have several lines, which dates have not.</param>
internal sealed record CategoryLabelRequest(IReadOnlyList<string> Labels, ChartTextStyle Style, double Slot, bool IsHorizontal, double MaxExtent, int? Skip = null, bool CanSlant = true, bool CanWrap = true);

/// <summary>How labels got their form. The numbers 1 to 3 are the steps of spec 17 section 6.5.2.</summary>
internal enum CategoryLabelStrategy
{
    /// <summary>The labels were not fitted.</summary>
    None = 0,

    Lying = 1,

    Slanted = 2,

    Upright = 3,

    /// <summary>The file has a rotation.</summary>
    Declared = 4,

    /// <summary>The axis is vertical.</summary>
    Beside = 5,

    /// <summary>The rules of extended charts (<see cref="CategoryLabelFitter.FitExtended"/>).</summary>
    Extended = 6,
}

/// <summary>How labels are shown.</summary>
/// <param name="Rotation">The clockwise rotation in degrees.</param>
/// <param name="Skip">Every how many categories have a label.</param>
/// <param name="Extent">The space that the labels take across the axis.</param>
/// <param name="MaxWidth">The longest line of a label.</param>
/// <param name="MaxLines">The most lines of a label.</param>
internal sealed record CategoryLabelFit(double Rotation, int Skip, double Extent, double MaxWidth, int MaxLines)
{
    /// <summary>Gets how much farther from the axis the first label and every second one after it are, or 0 when all are in one row.</summary>
    internal double RowOffset { get; init; }

    /// <summary>Gets how the form was chosen.</summary>
    internal CategoryLabelStrategy Strategy { get; init; }

    /// <summary>Gets the distance of two categories.</summary>
    internal double Slot { get; init; }

    /// <summary>Gets the width that decided: of the widest word of labels that can break, else of the widest label.</summary>
    internal double Widest { get; init; }

    /// <summary>Gets the height of a line.</summary>
    internal double LineHeight { get; init; }

    /// <summary>Gets a value indicating whether a label that is too long is cut after a whole word.</summary>
    internal bool CutsAtWords { get; init; }
}

/// <summary>
/// Fits the labels of categories to their axis (T17.08.02, spec 17 section 6.5.2), as measured in PowerPoint: with every label, then with every second one and so
/// on, it tries to break lines between words, to turn the labels by 45 and by 90 degrees, and takes the first that fits.
/// </summary>
internal sealed class CategoryLabelFitter
{
    // Of more labels than this only the longest are measured.
    private const int MaxMeasuredLabels = 256;

    // How many lengths of labels are looked at before all labels are sorted.
    private const int MaxLengthPasses = 16;

    private const string Ellipsis = "\u2026";

    // The space may be this share of a line too small for the last line.
    private const double LineTolerance = 0.05;

    // The least distance of two labels in a row, between the 1.5 and 6.4 points measured at 12 points.
    private const double RowGapLineHeights = 0.3;

    private readonly ChartTextMeasurer _text;

    internal CategoryLabelFitter(ChartTextMeasurer text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _text = text;
    }

    /// <summary>Gets the labels that decide the size of all: each text once, and of very many the longest.</summary>
    internal static IEnumerable<string> GetLongest(IReadOnlyList<string> labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        return labels.Count <= MaxMeasuredLabels ? labels.Distinct(StringComparer.Ordinal) : GetLongestOfMany(labels);
    }

    // Goes through the labels once for each length, from the greatest one, so that only the labels that are taken are in a table. Labels of very many lengths are sorted instead.
    private static IEnumerable<string> GetLongestOfMany(IReadOnlyList<string> labels)
    {
        var taken = new HashSet<string>(MaxMeasuredLabels, StringComparer.Ordinal);
        var longest = new List<string>(MaxMeasuredLabels);
        int above = int.MaxValue;
        for (int pass = 0; pass < MaxLengthPasses; pass++)
        {
            int length = -1;
            for (int i = 0; i < labels.Count; i++)
            {
                length = labels[i].Length < above ? Math.Max(length, labels[i].Length) : length;
            }

            for (int i = 0; i < labels.Count && length >= 0; i++)
            {
                if (labels[i].Length == length && taken.Add(labels[i]))
                {
                    longest.Add(labels[i]);
                    if (longest.Count == MaxMeasuredLabels)
                    {
                        return longest;
                    }
                }
            }

            if (length < 0)
            {
                return longest;
            }

            above = length;
        }

        return labels.Distinct(StringComparer.Ordinal).OrderByDescending(static label => label.Length).Take(MaxMeasuredLabels);
    }

    /// <summary>Chooses how the labels are shown.</summary>
    internal CategoryLabelFit Fit(CategoryLabelRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        string[] labels = [.. GetLongest(request.Labels)];
        double line = _text.MeasureLabel("0", request.Style).TextHeight;
        double slot = Math.Max(request.Slot, 1e-6);
        var probe = new ChartTextInput(string.Empty, request.Style);
        double? rotation = probe.HasRotation ? probe.RotationDegrees : null;
        if (rotation is { } declared && Math.Abs(DeterministicMath.Sin(ToRadians(declared))) > 1e-3)
        {
            return FitTurned(request, labels, line, slot, declared, request.Skip) with { Strategy = CategoryLabelStrategy.Declared };
        }

        if (!request.IsHorizontal)
        {
            int step = request.Skip ?? GetSkip(line, slot);
            int most = Math.Max(1, (int)((step * slot / line) + 1e-9));
            double width = labels.Select(label => GetBlock(label, request.Style, 0, request.MaxExtent, most).TextWidth).DefaultIfEmpty(0).Max();
            return new CategoryLabelFit(0, step, Math.Min(width, request.MaxExtent), request.MaxExtent, most) { Strategy = CategoryLabelStrategy.Beside, Slot = slot, Widest = width, LineHeight = line };
        }

        double word = labels.Select(label => request.CanWrap ? GetWidestWord(label, request.Style) : _text.MeasureLabel(label, request.Style).TextWidth).DefaultIfEmpty(0).Max();
        int lines = request.CanWrap ? Math.Max(1, (int)((request.MaxExtent / line) + LineTolerance)) : 1;
        if (rotation is not null)
        {
            return FitLines(request.Skip ?? GetSkip(word, slot)) with { Strategy = CategoryLabelStrategy.Declared };
        }

        for (int skip = request.Skip ?? 1; ; skip++)
        {
            double pitch = skip * slot * (1 + 1e-9);
            if (word <= pitch)
            {
                return FitLines(skip);
            }

            if (request.CanSlant && pitch >= line * Math.Sqrt(2))
            {
                return FitTurned(request, labels, line, slot, -45, skip) with { Strategy = CategoryLabelStrategy.Slanted, Widest = word };
            }

            if (pitch >= line || request.Skip is not null || skip >= request.Labels.Count)
            {
                return FitTurned(request, labels, line, slot, -90, skip) with { Strategy = CategoryLabelStrategy.Upright, Widest = word };
            }
        }

        CategoryLabelFit FitLines(int skip)
        {
            double width = skip * slot;
            double height = labels.Select(label => GetBlock(label, request.Style, 0, width, lines).TextHeight).DefaultIfEmpty(line).Max();
            return new CategoryLabelFit(0, skip, height, width, lines) { Strategy = CategoryLabelStrategy.Lying, Slot = slot, Widest = word, LineHeight = line };
        }
    }

    /// <summary>Chooses how the labels below an extended chart are shown, as measured in PowerPoint. The limits are estimates between two measured cases.</summary>
    internal CategoryLabelFit FitExtended(CategoryLabelRequest request, ChartLayoutParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(parameters);
        string[] labels = [.. GetLongest(request.Labels)];
        double line = GetLineHeight(request.Style);
        double slot = Math.Max(request.Slot, 1e-6);
        double lying = Math.Max(slot, request.MaxExtent);
        double width = GetWidest(lying);
        if (width <= slot * parameters.StaggeredLabelFraction)
        {
            bool isOneRow = width + (line * RowGapLineHeights) <= slot;
            double offset = isOneRow ? 0 : line * parameters.StaggeredRowLineHeights;
            return new CategoryLabelFit(0, 1, line + offset, lying, 1) { RowOffset = offset, CutsAtWords = true, Strategy = CategoryLabelStrategy.Extended, Slot = slot, Widest = width, LineHeight = line };
        }

        width = GetWidest(request.MaxExtent);
        foreach (int angle in (ReadOnlySpan<int>)[30, 60])
        {
            (double sine, double cosine) = DeterministicMath.SinCos(ToRadians(angle));
            if ((width * cosine) + (line * sine) <= slot * parameters.TurnedLabelFraction)
            {
                return new CategoryLabelFit(-angle, 1, (width * sine) + (line * cosine), request.MaxExtent, 1) { CutsAtWords = true, Strategy = CategoryLabelStrategy.Extended, Slot = slot, Widest = width, LineHeight = line };
            }
        }

        return new CategoryLabelFit(-90, GetSkip(line, slot), width, request.MaxExtent, 1) { CutsAtWords = true, Strategy = CategoryLabelStrategy.Extended, Slot = slot, Widest = width, LineHeight = line };

        double GetWidest(double most)
        {
            return labels.Select(label => GetBlock(label, request.Style, 0, most, 1, cutsAtWords: true).TextWidth).DefaultIfEmpty(0).Max();
        }
    }

    /// <summary>Gets the ascent and the descent of the font of labels.</summary>
    internal (double Ascent, double Descent) GetFont(ChartTextStyle style)
    {
        return _text.GetFont(style);
    }

    /// <summary>Gets the height of a line of labels.</summary>
    internal double GetLineHeight(ChartTextStyle style)
    {
        return _text.MeasureLabel("0", style).TextHeight;
    }

    /// <summary>Lays out a label as it was fitted. A text that is too long ends with an ellipsis.</summary>
    internal ChartTextBlock GetBlock(string label, ChartTextStyle style, CategoryLabelFit fit, LabelAlignment alignment = LabelAlignment.Center)
    {
        ArgumentNullException.ThrowIfNull(fit);
        return GetBlock(label, style, fit.Rotation, fit.MaxWidth, fit.MaxLines, alignment, fit.CutsAtWords);
    }

    /// <summary>Lays out a label in a number of lines.</summary>
    internal ChartTextBlock GetBlock(string label, ChartTextStyle style, double rotation, double maxWidth, int maxLines, LabelAlignment alignment = LabelAlignment.Center, bool cutsAtWords = false)
    {
        TextAlignment text = alignment switch
        {
            LabelAlignment.Left => TextAlignment.Left,
            LabelAlignment.Right => TextAlignment.Right,
            _ => TextAlignment.Center,
        };
        ChartTextBlock block = Measure(label);
        if (Fits(block))
        {
            return block;
        }

        // The longest beginning that fits together with the ellipsis.
        int low = 0;
        int high = label.Length;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (Fits(Measure(Cut(middle))))
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return Measure(Cut(low));

        ChartTextBlock Measure(string value)
        {
            ChartTextBlock single = _text.MeasureLabel(value, style, rotation, text);
            return maxLines > 1 && single.TextWidth > maxWidth ? _text.Measure(single.Input, maxWidth, rotation) : single;
        }

        bool Fits(ChartTextBlock candidate)
        {
            return candidate.LineCount <= Math.Max(maxLines, label.AsSpan().Count('\n') + 1) && (candidate.TextWidth <= maxWidth * (1 + 1e-6) || maxLines > 1);
        }

        string Cut(int length)
        {
            length = length > 0 && char.IsHighSurrogate(label[length - 1]) ? length - 1 : length;
            if (cutsAtWords && length > 0 && length < label.Length && !char.IsWhiteSpace(label[length]) && label.LastIndexOf(' ', length - 1) is > 0 and var space)
            {
                length = space;
            }

            return string.Concat(label.AsSpan(0, length).TrimEnd(), Ellipsis);
        }
    }

    private CategoryLabelFit FitTurned(CategoryLabelRequest request, string[] labels, double line, double slot, double rotation, int? skip)
    {
        double sine = Math.Abs(DeterministicMath.Sin(ToRadians(rotation)));
        double cosine = Math.Abs(DeterministicMath.Cos(ToRadians(rotation)));
        (double across, double along) = request.IsHorizontal ? (sine, cosine) : (cosine, sine);

        // Across the axis a label takes its width times the one, and its height times the other.
        double most = across < 1e-3 ? double.PositiveInfinity : Math.Max((request.MaxExtent - (line * along)) / across, line / 2);
        double width = labels.Select(label => GetBlock(label, request.Style, rotation, most, 1).TextWidth).DefaultIfEmpty(0).Max();
        // Flat turned labels need more than their height, as measured at 30 degrees.
        double beside = across < 1e-3 ? double.PositiveInfinity : line / across * Math.Max(1, along / across);
        double need = Math.Min((width * along) + (line * across), beside);
        return new CategoryLabelFit(rotation, skip ?? GetSkip(need, slot), (width * across) + (line * along), most, 1) { Slot = slot, Widest = width, LineHeight = line };
    }

    private static int GetSkip(double need, double slot)
    {
        return (int)Math.Clamp(Math.Ceiling((need / slot) - 1e-9), 1, int.MaxValue);
    }

    // Lines break at spaces, after hyphens, and between any two East Asian characters.
    private double GetWidestWord(string label, ChartTextStyle style)
    {
        double widest = 0;
        int start = 0;
        for (int i = 0; i <= label.Length; i++)
        {
            bool isEnd = i == label.Length || char.IsWhiteSpace(label[i]);
            bool isBreak = !isEnd && (label[i] is '-' or '\u2013' or '\u2014' || (label[i] >= '\u2E80' && !char.IsSurrogate(label[i])));
            if (!isEnd && !isBreak)
            {
                continue;
            }

            int end = isBreak ? i + 1 : i;
            if (end > start)
            {
                widest = Math.Max(widest, _text.MeasureLabel(label[start..end], style).TextWidth);
            }

            start = i + 1;
        }

        return widest;
    }

    private static double ToRadians(double degrees)
    {
        return degrees * Math.PI / 180;
    }
}
