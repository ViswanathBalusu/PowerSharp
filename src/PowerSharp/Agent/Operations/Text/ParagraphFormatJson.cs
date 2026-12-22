// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#pragma warning disable PSR003 // Spacing is a percent or points, as the agent writes it (spec 11 section 12.3).

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Primitives;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>A spacing of lines or paragraphs: exactly one of <see cref="Percent"/> and <see cref="Points"/>.</summary>
public sealed record TextSpacingJson
{
    /// <summary>Gets the spacing in percent of the line height, 0 to 13200.</summary>
    public double? Percent { get; init; }

    /// <summary>Gets the spacing in points, 0 to 1584.</summary>
    public double? Points { get; init; }

    internal TextSpacing ToSpacing()
    {
        return Percent is { } percent ? TextSpacing.FromPercent(Ratio.FromPercent(percent)) : TextSpacing.FromPoints(Length.FromPoints(Points!.Value));
    }

    internal void Validate(ValidationContext context, string pointer)
    {
        if ((Percent is null) == (Points is null))
        {
            context.Report(PsaCodes.SchemaViolation, pointer, "A spacing has exactly one of percent and points.", null, ["percent", "points"], Percent is null ? "neither" : "both", "Give { \"percent\": 100 } for a multiple of the line height, or { \"points\": 12 }.");
        }
        else if (Percent is { } percent)
        {
            _ = context.CheckRange<double>(percent, 0, 13_200, pointer + "/percent");
        }
        else
        {
            _ = context.CheckRange<double>(Points!.Value, 0, 1584, pointer + "/points");
        }
    }
}

/// <summary>A tab stop.</summary>
public sealed record TabStopJson
{
    /// <summary>Gets the position from the left edge of the text.</summary>
    public required LengthJson Position { get; init; }

    /// <summary>Gets the alignment of text at the tab stop; left when left out.</summary>
    [JsonConverter(typeof(TabAlignmentConverter))]
    public TabAlignment Alignment { get; init; }
}

/// <summary>Paragraph formatting to declare (spec 11 section 12.3, <c>ParagraphFormat</c>): a member that is left out keeps what is declared, and <see cref="Clear"/> removes it.</summary>
public sealed record ParagraphFormatJson
{
    private const long MaxMargin = 51_206_400;

    /// <summary>Gets the alignment.</summary>
    [JsonConverter(typeof(ParagraphAlignmentConverter))]
    public TextAlignment? Alignment { get; init; }

    /// <summary>Gets the level, 0 to 8.</summary>
    public int? Level { get; init; }

    /// <summary>Gets the left margin, 0 to 51206400 EMU.</summary>
    public LengthJson? MarginLeft { get; init; }

    /// <summary>Gets the right margin.</summary>
    public LengthJson? MarginRight { get; init; }

    /// <summary>Gets the indent of the first line from the left margin; negative for a hanging indent.</summary>
    public LengthJson? Indent { get; init; }

    /// <summary>Gets the line spacing.</summary>
    public TextSpacingJson? LineSpacing { get; init; }

    /// <summary>Gets the space before the paragraph.</summary>
    public TextSpacingJson? SpaceBefore { get; init; }

    /// <summary>Gets the space after the paragraph.</summary>
    public TextSpacingJson? SpaceAfter { get; init; }

    /// <summary>Gets whether the paragraph runs from right to left.</summary>
    public bool? Rtl { get; init; }

    /// <summary>Gets whether East Asian words are broken by the East Asian rules.</summary>
    public bool? EastAsianLineBreak { get; init; }

    /// <summary>Gets whether Latin words can be broken inside.</summary>
    public bool? LatinLineBreak { get; init; }

    /// <summary>Gets whether punctuation can hang over the edge of the text.</summary>
    public bool? HangingPunctuation { get; init; }

    /// <summary>Gets how fonts of different sizes line up in a line.</summary>
    [JsonConverter(typeof(FontAlignmentConverter))]
    public FontAlignment? FontAlignment { get; init; }

    /// <summary>Gets the distance of the default tab stops.</summary>
    public LengthJson? DefaultTabSize { get; init; }

    /// <summary>Gets the tab stops, at most 32; they replace the declared ones.</summary>
    public IReadOnlyList<TabStopJson>? TabStops { get; init; }

    /// <summary>Gets the names of the members whose declared value is removed, so that the inherited value shows.</summary>
    public IReadOnlyList<string>? Clear { get; init; }

    internal static readonly ImmutableSortedDictionary<string, ParagraphProperty> Clearable = new Dictionary<string, ParagraphProperty>
    {
        ["alignment"] = ParagraphProperty.Alignment,
        ["marginLeft"] = ParagraphProperty.MarginLeft,
        ["marginRight"] = ParagraphProperty.MarginRight,
        ["indent"] = ParagraphProperty.Indent,
        ["lineSpacing"] = ParagraphProperty.LineSpacing,
        ["spaceBefore"] = ParagraphProperty.SpaceBefore,
        ["spaceAfter"] = ParagraphProperty.SpaceAfter,
        ["rtl"] = ParagraphProperty.RightToLeft,
        ["eastAsianLineBreak"] = ParagraphProperty.EastAsianLineBreak,
        ["latinLineBreak"] = ParagraphProperty.LatinLineBreak,
        ["hangingPunctuation"] = ParagraphProperty.HangingPunctuation,
        ["fontAlignment"] = ParagraphProperty.FontAlignment,
        ["defaultTabSize"] = ParagraphProperty.DefaultTabSize,
        ["tabStops"] = ParagraphProperty.TabStops,
        ["bullet"] = ParagraphProperty.Bullet,
        ["bulletColor"] = ParagraphProperty.BulletColor,
        ["bulletSize"] = ParagraphProperty.BulletSize,
        ["bulletFont"] = ParagraphProperty.BulletFont,
    }.ToImmutableSortedDictionary(StringComparer.Ordinal);

    internal void Validate(ValidationContext context, string pointer)
    {
        if (this == new ParagraphFormatJson { Clear = Clear } && Clear is null or { Count: 0 })
        {
            context.Report(PsaCodes.SchemaViolation, pointer, "The paragraph format has no member.", null, ["alignment", "level", "lineSpacing", "clear"], "an empty object", "Give at least one property to set.");
        }

        TextFormatChecks.Known(context, Alignment is TextAlignment.Unknown, pointer + "/alignment", "alignment", "center");
        TextFormatChecks.Known(context, FontAlignment is RichText.FontAlignment.Unknown, pointer + "/fontAlignment", "font alignment", "baseline");
        if (Level is { } level)
        {
            _ = context.CheckRange<int>(level, 0, 8, pointer + "/level");
        }

        _ = TextFormatChecks.Length(context, MarginLeft, 0, MaxMargin, pointer + "/marginLeft");
        _ = TextFormatChecks.Length(context, MarginRight, 0, MaxMargin, pointer + "/marginRight");
        _ = TextFormatChecks.Length(context, Indent, -MaxMargin, MaxMargin, pointer + "/indent");
        _ = TextFormatChecks.Length(context, DefaultTabSize, 0, int.MaxValue, pointer + "/defaultTabSize");
        LineSpacing?.Validate(context, pointer + "/lineSpacing");
        SpaceBefore?.Validate(context, pointer + "/spaceBefore");
        SpaceAfter?.Validate(context, pointer + "/spaceAfter");
        if (TabStops is { } stops)
        {
            if (stops.Count > TabStopList.MaxCount)
            {
                TextOperationErrors.TabStops(context, pointer + "/tabStops", stops.Count);
            }
            else
            {
                for (int i = 0; i < stops.Count; i++)
                {
                    string at = pointer + "/tabStops/" + i.ToString(CultureInfo.InvariantCulture);
                    _ = TextFormatChecks.Length(context, stops[i].Position, int.MinValue, int.MaxValue, at + "/position");
                    TextFormatChecks.Known(context, stops[i].Alignment is TabAlignment.Unknown, at + "/alignment", "tab alignment", "decimal");
                }
            }
        }

        TextFormatChecks.Names(context, Clear, Clearable.Keys, pointer + "/clear");
    }

    internal ParagraphFormatPatch ToPatch()
    {
        return new ParagraphFormatPatch
        {
            Alignment = Alignment,
            Level = Level,
            MarginLeft = MarginLeft?.AbsoluteLength,
            MarginRight = MarginRight?.AbsoluteLength,
            Indent = Indent?.AbsoluteLength,
            LineSpacing = LineSpacing?.ToSpacing(),
            SpaceBefore = SpaceBefore?.ToSpacing(),
            SpaceAfter = SpaceAfter?.ToSpacing(),
            RightToLeft = Rtl,
            EastAsianLineBreak = EastAsianLineBreak,
            LatinLineBreak = LatinLineBreak,
            HangingPunctuation = HangingPunctuation,
            FontAlignment = FontAlignment,
            DefaultTabSize = DefaultTabSize?.AbsoluteLength,
            TabStops = TabStops?.Select(static stop => new TabStop(stop.Position.AbsoluteLength!.Value, stop.Alignment)).ToArray(),
            Clear = Clear is null ? ImmutableHashSet<ParagraphProperty>.Empty : Clear.Select(static name => Clearable[name]).ToImmutableHashSet(),
        };
    }
}

internal sealed class TabAlignmentConverter() : JsonStringEnumConverter<TabAlignment>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class FontAlignmentConverter() : JsonStringEnumConverter<FontAlignment>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
