// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Rendering.Charts;

/// <summary>A part of the label of a trendline.</summary>
internal readonly record struct TrendlineTextRun(string Text, bool IsRaised = false);

/// <summary>Writes the equation and R² of a trendline (T17.18.03, FR-CHR-107), character for character as PowerPoint does.</summary>
/// <param name="formatCode">The number format of the label, or <see langword="null"/> for the general one.</param>
/// <param name="length">The number of characters without the sign that a number of the general format has at most.</param>
internal sealed class TrendlineLabelFormatter(string? formatCode, int length = 6)
{
    private const int MaxDecimals = 4;
    private const double LeastFixed = 1e-4;

    private readonly NumberFormatCode? _format = formatCode is null || formatCode.Equals("General", StringComparison.OrdinalIgnoreCase) ? null : NumberFormatCode.Parse(formatCode);

    /// <summary>Gets the parts of the equation; none for a moving average.</summary>
    internal IReadOnlyList<TrendlineTextRun> GetEquation(FittedTrendline fit)
    {
        ArgumentNullException.ThrowIfNull(fit);
        IReadOnlyList<double> numbers = fit.Coefficients;
        var equation = new Builder();
        switch (fit.Type)
        {
            case TrendlineType.Linear or TrendlineType.Polynomial:
                for (int power = numbers.Count - 1; power >= 0; power--)
                {
                    AddTerm(equation, numbers[power], power == 0 ? null : "x", power < 2 ? null : power.ToString(CultureInfo.InvariantCulture));
                }

                break;
            case TrendlineType.Logarithmic:
                AddTerm(equation, numbers[1], "ln(x)", null);
                AddTerm(equation, numbers[0], null, null);
                break;
            case TrendlineType.Exponential when numbers[1] == 0:
                AddTerm(equation, numbers[0], null, null);
                break;
            case TrendlineType.Exponential:
                equation.Add((IsOne(numbers[0]) ? string.Empty : FormatSigned(numbers[0])) + "e");
                equation.Add((IsOne(numbers[1]) ? string.Empty : IsOne(-numbers[1]) ? "-" : FormatSigned(numbers[1])) + "x", true);
                break;
            case TrendlineType.Power when numbers[0] == 0 && numbers[1] != 0:
                equation.Add("0x");
                equation.Add(FormatSigned(numbers[1]), true);
                break;
            case TrendlineType.Power:
                AddTerm(equation, numbers[0], numbers[1] == 0 ? null : "x", numbers[1] == 0 || IsOne(numbers[1]) ? null : FormatSigned(numbers[1]));
                break;
            default:
                return [];
        }

        if (equation.IsEmpty)
        {
            equation.Add("0");
        }

        return equation.ToRuns("y = ");
    }

    /// <summary>Gets the line with R².</summary>
    internal IReadOnlyList<TrendlineTextRun> GetRSquared(FittedTrendline fit)
    {
        ArgumentNullException.ThrowIfNull(fit);
        return [new TrendlineTextRun("R\u00B2 = " + (fit.RSquared is { } value ? FormatSigned(value) : "#N/A"))];
    }

    /// <summary>Joins parts, with ^ before a raised one.</summary>
    internal static string ToText(IEnumerable<TrendlineTextRun> runs)
    {
        return string.Concat(runs.Select(static run => run.IsRaised ? "^" + run.Text : run.Text));
    }

    /// <summary>Makes the text of a label, a paragraph for each line.</summary>
    internal static TextBody CreateBody(IEnumerable<IReadOnlyList<TrendlineTextRun>> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var body = new TextBody();
        int count = 0;
        foreach (IReadOnlyList<TrendlineTextRun> line in lines)
        {
            Paragraph paragraph = count < body.Paragraphs.Count ? body.Paragraphs[count] : body.AddParagraph((string?)null);
            count++;
            foreach (TrendlineTextRun part in line)
            {
                Run run = paragraph.AppendRun(part.Text);
                if (part.IsRaised)
                {
                    run.Properties.Baseline = Ratio.FromPercent(30);
                }
            }
        }

        return body;
    }

    /// <summary>Writes a number without its sign.</summary>
    internal string Format(double value)
    {
        value = Math.Abs(value);
        if (_format is not null)
        {
            return NumberFormatter.Format(value, _format, NumberFormatContext.Default).Text;
        }

        if (value == 0)
        {
            return "0";
        }

        if (value >= LeastFixed)
        {
            // As many decimals as fit beside the point.
            for (int decimals = Math.Min(MaxDecimals, Math.Max(0, length - 2)); decimals >= 0; decimals--)
            {
                string text = Write(value, "0." + new string('0', decimals)).TrimEnd('.');
                if (text.Length <= length)
                {
                    return decimals > 0 ? text.TrimEnd('0').TrimEnd('.') : text;
                }
            }
        }

        return Write(value, "0E+00");

        static string Write(double number, string code)
        {
            return NumberFormatter.Format(number, NumberFormatCode.Parse(code), NumberFormatContext.Default).Text;
        }
    }

    private string FormatSigned(double value)
    {
        return (value < 0 ? "-" : string.Empty) + Format(value);
    }

    private static bool IsOne(double value)
    {
        return Math.Abs(value - 1) < 1e-12;
    }

    // A factor of 1 is not written, and a term of 0 not at all.
    private void AddTerm(Builder equation, double factor, string? variable, string? exponent)
    {
        if (factor == 0)
        {
            return;
        }

        string sign = equation.IsEmpty ? (factor < 0 ? "-" : string.Empty) : factor < 0 ? " - " : " + ";
        equation.Add(sign + (variable is not null && IsOne(Math.Abs(factor)) ? string.Empty : Format(factor)) + variable);
        if (exponent is not null)
        {
            equation.Add(exponent, true);
        }
    }

    private sealed class Builder
    {
        private readonly List<TrendlineTextRun> _runs = [];

        internal bool IsEmpty => _runs.Count == 0;

        internal void Add(string text, bool isRaised = false)
        {
            _runs.Add(new TrendlineTextRun(text, isRaised));
        }

        // Neighbors of one kind are one run.
        internal List<TrendlineTextRun> ToRuns(string start)
        {
            var result = new List<TrendlineTextRun> { new(start) };
            foreach (TrendlineTextRun run in _runs)
            {
                if (run.IsRaised == result[^1].IsRaised)
                {
                    result[^1] = run with { Text = result[^1].Text + run.Text };
                }
                else
                {
                    result.Add(run);
                }
            }

            return result;
        }
    }
}
