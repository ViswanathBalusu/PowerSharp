// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Enhancements;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Binding;

/// <summary>Ends a binding that generates too much (FR-ENH-400).</summary>
/// <param name="limitName">The name of the limit.</param>
/// <param name="limit">Its value.</param>
/// <param name="observed">What was needed.</param>
internal sealed class BindingLimitException(string limitName, long limit, long observed)
    : Exception(string.Create(CultureInfo.InvariantCulture, $"The binding exceeds the limit {limitName} of {limit}: at least {observed}."))
{
    /// <summary>Gets the name of the limit.</summary>
    public string LimitName => limitName;

    /// <summary>Gets the value of the limit.</summary>
    public long Limit => limit;

    /// <summary>Gets the first number that is too much.</summary>
    public long Observed => observed;
}

/// <summary>Counts what one binding generates (FR-ENH-400, FR-ENH-047). The counts are checked before anything is made.</summary>
/// <param name="limits">The limits.</param>
internal sealed class BindingLimits(EnhancementLimits limits)
{
    /// <summary>The most UTF-16 units of data that one binding inserts. The paragraphs are bounded by <see cref="EnhancementLimits"/>, but not how long each value is.</summary>
    internal const long MaxInsertedCharacters = 64L * 1024 * 1024;

    /// <summary>The name of the limit of <see cref="MaxInsertedCharacters"/> in errors.</summary>
    internal const string InsertedCharactersName = "MaxInsertedCharacters";

    /// <summary>Gets the paragraphs that were generated, the repetitions inside of paragraphs included.</summary>
    public long Paragraphs { get; private set; }

    /// <summary>Gets the slides that were generated.</summary>
    public long Slides { get; private set; }

    /// <summary>Gets the characters that were inserted.</summary>
    public long Characters { get; private set; }

    /// <summary>Gets the cells of the tables that charts were given: categories times series, whether they hold a value or not.</summary>
    public long ChartCells { get; private set; }

    /// <summary>Gets the deepest nesting that is allowed.</summary>
    public int MaxDepth => limits.MaxBindingNestingDepth;

    /// <summary>Counts paragraphs, before they are made.</summary>
    /// <param name="count">How many.</param>
    public void AddParagraphs(long count)
    {
        Paragraphs = Add(Paragraphs, count, limits.MaxGeneratedParagraphs, nameof(EnhancementLimits.MaxGeneratedParagraphs));
    }

    /// <summary>Counts slides, before they are made.</summary>
    /// <param name="count">How many.</param>
    public void AddSlides(long count)
    {
        Slides = Add(Slides, count, limits.MaxGeneratedSlides, nameof(EnhancementLimits.MaxGeneratedSlides));
    }

    /// <summary>Counts inserted text.</summary>
    /// <param name="count">The UTF-16 units.</param>
    public void AddCharacters(long count)
    {
        Characters = Add(Characters, count, MaxInsertedCharacters, InsertedCharactersName);
    }

    /// <summary>
    /// Counts the table of a chart, before it is made. Its size is the product of two arrays of the data, so a short JSON text can ask for a table that no memory holds.
    /// </summary>
    /// <param name="categories">The categories.</param>
    /// <param name="series">The series.</param>
    public void AddChart(long categories, long series)
    {
        ResourceLimits resources = limits.Resources;
        if (series > resources.MaxChartSeries)
        {
            throw new BindingLimitException(nameof(ResourceLimits.MaxChartSeries), resources.MaxChartSeries, series);
        }

        ChartCells = Add(ChartCells, categories * series, resources.MaxChartDataPoints, nameof(ResourceLimits.MaxChartDataPoints));
    }

    /// <summary>Checks how deep a block is.</summary>
    /// <param name="depth">The number of open blocks: the repeated slide, the repeated row and those of the text.</param>
    public void RequireDepth(int depth)
    {
        if (depth > MaxDepth)
        {
            throw new BindingLimitException(nameof(EnhancementLimits.MaxBindingNestingDepth), MaxDepth, depth);
        }
    }

    private static long Add(long current, long count, long limit, string name)
    {
        return count > limit - current ? throw new BindingLimitException(name, limit, current + count) : current + count;
    }
}
