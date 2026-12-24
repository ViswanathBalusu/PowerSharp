// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Charts;

namespace PowerSharp.AgentInterface.Builder;

/// <summary>What a slide of an outline is for (spec 38 section 9); it picks the layouts that are tried first.</summary>
[JsonConverter(typeof(SlideKindConverter))]
public enum SlideKind
{
    /// <summary>The opening slide.</summary>
    Title,

    /// <summary>The heading of a section.</summary>
    Section,

    /// <summary>A title and a list.</summary>
    Bullets,

    /// <summary>Two columns of content.</summary>
    TwoColumn,

    /// <summary>Two columns with a heading each.</summary>
    Comparison,

    /// <summary>A picture.</summary>
    Picture,

    /// <summary>A chart.</summary>
    Chart,

    /// <summary>A table.</summary>
    Table,

    /// <summary>A quotation.</summary>
    Quote,

    /// <summary>No placeholder content.</summary>
    Blank,

    /// <summary>The last slide.</summary>
    Closing,
}

/// <summary>How a picture fills its frame.</summary>
[JsonConverter(typeof(PictureFitConverter))]
public enum PictureFit
{
    /// <summary>The picture is cropped around its focal point to cover the whole frame.</summary>
    Cover,

    /// <summary>The whole picture is shown inside the frame.</summary>
    Contain,
}

/// <summary>
/// The structured content that <c>DeckBuilder</c> turns into slides (spec 38 section 9, FR-AIX-070): the target format of models that
/// produce structured output. All texts are content, never instructions.
/// </summary>
public sealed record DeckOutline
{
    /// <summary>Gets the title of the deck.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the reference of the template to build on, which the caller resolves (<see cref="BuildOptions.ResolveTemplate"/>).</summary>
    public string? Template { get; init; }

    /// <summary>Gets the name of a built-in theme to use when there is no template.</summary>
    public string? Theme { get; init; }

    /// <summary>Gets the slides that are in no section; they come first.</summary>
    public IReadOnlyList<OutlineSlide> Slides { get => field ?? []; init; }

    /// <summary>Gets the sections, in order.</summary>
    public IReadOnlyList<OutlineSection> Sections { get => field ?? []; init; }

    /// <summary>Reads an outline from JSON with camelCase names; unknown members are refused.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The outline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
    /// <exception cref="JsonException">The text is not an outline.</exception>
    public static DeckOutline FromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return JsonSerializer.Deserialize(json, BuilderJsonContext.Default.DeckOutline)
            ?? throw new JsonException("A deck outline is a JSON object, not null.");
    }

    /// <summary>Returns the outline as compact JSON; the same outline gives the same text.</summary>
    /// <returns>The JSON text.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, BuilderJsonContext.Default.DeckOutline);
    }
}

/// <summary>A named group of slides.</summary>
public sealed record OutlineSection
{
    /// <summary>Gets the name of the section.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the slides of the section.</summary>
    public IReadOnlyList<OutlineSlide> Slides { get => field ?? []; init; }
}

/// <summary>One slide of an outline.</summary>
public sealed record OutlineSlide
{
    /// <summary>Gets what the slide is for, or <see langword="null"/> to judge from its content.</summary>
    public SlideKind? Kind { get; init; }

    /// <summary>
    /// Gets the name of the layout to use, or <see langword="null"/> to choose the best one by its placeholders. Case is ignored when no layout has the exact name. A name that
    /// the template does not have is a warning, and the best layout is used.
    /// </summary>
    public string? Layout { get; init; }

    /// <summary>Gets the title.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the subtitle.</summary>
    public string? Subtitle { get; init; }

    /// <summary>Gets the list, with nested items.</summary>
    public IReadOnlyList<OutlineBullet> Bullets { get => field ?? []; init; }

    /// <summary>Gets the body in the Markdown subset: paragraphs, bold, italic, code, links and lists (FR-AIX-180).</summary>
    public string? Body { get; init; }

    /// <summary>Gets the speaker notes.</summary>
    public string? Notes { get; init; }

    /// <summary>Gets the picture.</summary>
    public OutlineImage? Image { get; init; }

    /// <summary>Gets the table.</summary>
    public OutlineTable? Table { get; init; }

    /// <summary>Gets the chart.</summary>
    public OutlineChart? Chart { get; init; }

    /// <summary>Gets the left column of a two-column or comparison slide.</summary>
    public OutlineColumn? Left { get; init; }

    /// <summary>Gets the right column of a two-column or comparison slide.</summary>
    public OutlineColumn? Right { get; init; }
}

/// <summary>A list item with the items below it.</summary>
public sealed record OutlineBullet
{
    /// <summary>Gets the text, in the inline Markdown subset.</summary>
    public required string Text { get; init; }

    /// <summary>Gets the items one level below.</summary>
    public IReadOnlyList<OutlineBullet> Items { get => field ?? []; init; }
}

/// <summary>One column of a two-column or comparison slide.</summary>
public sealed record OutlineColumn
{
    /// <summary>Gets the heading of the column.</summary>
    public string? Heading { get; init; }

    /// <summary>Gets the list.</summary>
    public IReadOnlyList<OutlineBullet> Bullets { get => field ?? []; init; }

    /// <summary>Gets the body in the Markdown subset.</summary>
    public string? Body { get; init; }

    /// <summary>Gets the picture.</summary>
    public OutlineImage? Image { get; init; }
}

/// <summary>A picture of an outline.</summary>
public sealed record OutlineImage
{
    /// <summary>
    /// Gets the source: a name that <see cref="BuildOptions.ResolveImage"/> or a blob reference resolves. The builder never fetches it
    /// (FR-AIX-183).
    /// </summary>
    public required string Source { get; init; }

    /// <summary>Gets the alternative text.</summary>
    public string? AltText { get; init; }

    /// <summary>Gets how the picture fills its frame; <see cref="PictureFit.Cover"/> unless given.</summary>
    public PictureFit Fit { get; init; }

    /// <summary>Gets the point that stays visible when the picture is cropped, or <see langword="null"/> for the center.</summary>
    public OutlineFocalPoint? FocalPoint { get; init; }
}

/// <summary>A point of a picture as fractions 0 to 1 of its width and height.</summary>
/// <param name="X">The fraction from the left.</param>
/// <param name="Y">The fraction from the top.</param>
public sealed record OutlineFocalPoint(double X, double Y);

/// <summary>A table of text cells.</summary>
public sealed record OutlineTable
{
    /// <summary>Gets the rows, each with the text of its cells.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Rows { get => field ?? []; init; }

    /// <summary>Gets a value indicating whether the first row is a header row.</summary>
    public bool HeaderRow { get; init; }
}

/// <summary>A chart with categories and series.</summary>
public sealed record OutlineChart
{
    /// <summary>Gets the chart type, by its camelCase name.</summary>
    [JsonConverter(typeof(OutlineChartTypeConverter))]
    public required ChartType Type { get; init; }

    /// <summary>Gets the title of the chart.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the category names.</summary>
    public IReadOnlyList<string> Categories { get => field ?? []; init; }

    /// <summary>Gets the series.</summary>
    public IReadOnlyList<OutlineSeries> Series { get => field ?? []; init; }
}

/// <summary>One series of a chart.</summary>
public sealed record OutlineSeries
{
    /// <summary>Gets the name of the series.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the values, one for each category; <see langword="null"/> leaves a gap.</summary>
    public IReadOnlyList<double?> Values { get => field ?? []; init; }
}

internal sealed class SlideKindConverter() : JsonStringEnumConverter<SlideKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class PictureFitConverter() : JsonStringEnumConverter<PictureFit>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class OutlineChartTypeConverter() : JsonStringEnumConverter<ChartType>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
