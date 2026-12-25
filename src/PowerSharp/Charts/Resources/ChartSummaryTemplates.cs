// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Charts;

/// <summary>
/// The sentences of a chart description in one language. The place holders are <c>{type}</c>, <c>{series}</c>, <c>{axis}</c> (the title of the category axis), <c>{title}</c>,
/// <c>{name}</c>, <c>{value}</c> and <c>{category}</c>.
/// </summary>
public sealed record ChartSummaryTemplate
{
    /// <summary>Gets the language, a BCP 47 tag such as <c>en</c> or <c>de-DE</c>.</summary>
    public required string Language { get; init; }

    /// <summary>Gets the first sentence.</summary>
    public string Subject { get; init; } = "{type} of {series} by {axis}";

    /// <summary>Gets the first sentence of a chart without a category axis title.</summary>
    public string SubjectWithoutAxis { get; init; } = "{type} of {series}";

    /// <summary>Gets what stands before the first sentence of a chart with a title.</summary>
    public string Title { get; init; } = "{title}. ";

    /// <summary>Gets the largest value.</summary>
    public string Highest { get; init; } = "highest {value} ({name}, {category})";

    /// <summary>Gets the smallest value.</summary>
    public string Lowest { get; init; } = "lowest {value} ({name}, {category})";

    /// <summary>Gets the text of a rising series.</summary>
    public string Increasing { get; init; } = "{name} rises";

    /// <summary>Gets the text of a falling series.</summary>
    public string Decreasing { get; init; } = "{name} falls";

    /// <summary>Gets the text of a series that does not change.</summary>
    public string Flat { get; init; } = "{name} is flat";

    /// <summary>Gets the text of a series without one direction.</summary>
    public string Mixed { get; init; } = "{name} varies";

    /// <summary>Gets what joins the last two of a list.</summary>
    public string And { get; init; } = " and ";

    /// <summary>Gets the names of the chart types; a type that is missing has its English name.</summary>
    public IReadOnlyDictionary<ChartType, string>? TypeNames { get; init; }
}

/// <summary>The templates that are built in, versioned so that a change of a sentence is visible.</summary>
internal static class ChartSummaryTemplates
{
    public const int Version = 1;

    public static ChartSummaryTemplate English { get; } = new() { Language = "en" };
}
