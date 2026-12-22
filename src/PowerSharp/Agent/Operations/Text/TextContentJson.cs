// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>
/// The text of an operation (spec 11 section 12.3, the <c>setText</c> forms): a string, whose <c>\n</c> starts a paragraph and <c>\v</c>
/// breaks a line, or a list of paragraphs.
/// </summary>
[JsonConverter(typeof(TextContentJsonConverter))]
public sealed record TextContentJson
{
    /// <summary>Gets the text of the string form, or <see langword="null"/> for the list form.</summary>
    public string? Text { get; init; }

    /// <summary>Gets the paragraphs of the list form, or <see langword="null"/> for the string form.</summary>
    public IReadOnlyList<TextParagraphJson>? Paragraphs { get; init; }
}

/// <summary>One paragraph of <see cref="TextContentJson"/>: exactly one of <see cref="Text"/> and <see cref="Runs"/>.</summary>
public sealed record TextParagraphJson
{
    /// <summary>Gets the text; <c>\v</c> breaks a line.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Text { get; init; }

    /// <summary>Gets the runs.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<TextRunJson>? Runs { get; init; }

    /// <summary>Gets the level, 0 to 8.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Level { get; init; }

    /// <summary>Gets the bullet.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BulletJson? Bullet { get; init; }

    /// <summary>Gets the alignment.</summary>
    [JsonConverter(typeof(ParagraphAlignmentConverter))]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TextAlignment? Alignment { get; init; }
}

/// <summary>One run of a paragraph and the formatting it declares.</summary>
public sealed record TextRunJson
{
    /// <summary>Gets the text.</summary>
    public required string Text { get; init; }

    /// <summary>Gets whether the run is bold.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Bold { get; init; }

    /// <summary>Gets whether the run is italic.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Italic { get; init; }

    /// <summary>Gets whether the run has a single underline.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Underline { get; init; }

    /// <summary>Gets whether the run is struck through once.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Strike { get; init; }

    /// <summary>Gets the font size in points, 1 to 4000.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Size { get; init; }

    /// <summary>Gets the color of the text.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ColorValueJson? Color { get; init; }

    /// <summary>Gets the Latin typeface.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Font { get; init; }

    /// <summary>Gets the link of a click on the run.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TextLinkJson? Link { get; init; }
}

/// <summary>What a click on a run does: exactly one of <see cref="Url"/>, <see cref="Slide"/> and <see cref="Action"/>.</summary>
public sealed record TextLinkJson
{
    /// <summary>Gets the address.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Url { get; init; }

    /// <summary>Gets the ref of the slide to go to.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Slide { get; init; }

    /// <summary>Gets the slide show action: <c>nextSlide</c>, <c>previousSlide</c>, <c>firstSlide</c>, <c>lastSlide</c>, <c>lastViewed</c> or <c>endShow</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Action { get; init; }

    /// <summary>Gets the tooltip.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Tooltip { get; init; }
}

internal sealed class ParagraphAlignmentConverter() : JsonStringEnumConverter<TextAlignment>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class TextContentJsonConverter : JsonConverter<TextContentJson>
{
    public override TextContentJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType switch
        {
            JsonTokenType.String => new TextContentJson { Text = reader.GetString() },
            JsonTokenType.StartArray => new TextContentJson { Paragraphs = JsonSerializer.Deserialize(ref reader, TextContentJsonContext.Default.IReadOnlyListTextParagraphJson) },
            _ => throw new JsonException("Text is a string or a list of paragraphs."),
        };
    }

    public override void Write(Utf8JsonWriter writer, TextContentJson value, JsonSerializerOptions options)
    {
        if (value.Paragraphs is { } paragraphs)
        {
            JsonSerializer.Serialize(writer, paragraphs, TextContentJsonContext.Default.IReadOnlyListTextParagraphJson);
        }
        else
        {
            writer.WriteStringValue(value.Text);
        }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(IReadOnlyList<TextParagraphJson>))]
internal sealed partial class TextContentJsonContext : JsonSerializerContext;

/// <summary>Checks and applies a <see cref="TextContentJson"/>.</summary>
internal static class TextContent
{
    public const int MaxParagraphs = 10_000;

    public static void Validate(TextContentJson content, ValidationContext context, string pointer)
    {
        if (content.Paragraphs is not { } paragraphs)
        {
            _ = TextOperationErrors.CheckCharacters(context, content.Text ?? string.Empty, pointer, oneParagraph: false);
            return;
        }

        if (paragraphs.Count is 0 or > MaxParagraphs)
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer, "A paragraph list has 1 to 10,000 paragraphs.", null, ["1 to 10000 paragraphs"], Number(paragraphs.Count), "Give at least one paragraph.");
            return;
        }

        for (int i = 0; i < paragraphs.Count; i++)
        {
            ValidateParagraph(paragraphs[i], context, pointer + "/" + Number(i));
        }
    }

    /// <summary>Replaces the text of a body and keeps its formatting.</summary>
    public static void Apply(TextContentJson content, TextBody body, ApplyContext context)
    {
        if (content.Paragraphs is { } paragraphs)
        {
            Replace(body, 0, body.Paragraphs.Count, paragraphs, keep: true, context);
        }
        else
        {
            body.SetText(content.Text ?? string.Empty);
        }
    }

    /// <summary>
    /// Replaces <paramref name="count"/> paragraphs of a body. With <paramref name="keep"/>, paragraph <em>n</em> takes the paragraph, end-of-paragraph
    /// and first run formatting of the old paragraph at its place, or of the last one (spec 11 section 6.6.1); runs do not take its links.
    /// </summary>
    /// <param name="body">The body.</param>
    /// <param name="first">The index of the first paragraph.</param>
    /// <param name="count">The number of paragraphs to replace, at least 1.</param>
    /// <param name="paragraphs">The checked content.</param>
    /// <param name="keep">Whether the old formatting is kept.</param>
    /// <param name="context">The context, or <see langword="null"/> for content without links to slides and picture bullets.</param>
    public static void Replace(TextBody body, int first, int count, IReadOnlyList<TextParagraphJson> paragraphs, bool keep, ApplyContext? context)
    {
        int replaced = 0;
        for (int i = first; i < first + count; i++)
        {
            replaced += AgentText.GetLength(body.Paragraphs[i]) + (i > first ? 1 : 0);
        }

        string[] texts = [.. paragraphs.Select(static paragraph => paragraph.Text ?? string.Concat(paragraph.Runs!.Select(static run => run.Text)))];
        TextEditing.RequireRoom(body, texts, count, replaced);
        TextEditReadState state = keep ? TextEditReadState.Of(body) : default;
        var added = new Paragraph[paragraphs.Count];
        for (int i = 0; i < added.Length; i++)
        {
            Paragraph template = keep ? body.Paragraphs[first + Math.Min(i, count - 1)] : new Paragraph();
            added[i] = Create(template, template.FindRun(withText: true)?.Properties ?? template.EndProperties, paragraphs[i], state, context);
        }

        using var batch = ChangeBatch.Begin(body);
        body.DetachRange(first, count);
        body.AttachRange(first, added);
    }

    /// <summary>Makes a paragraph with the paragraph and end-of-paragraph formatting of another one, as <see cref="TextBody.InsertParagraph(int, string?, FormatSource)"/> does.</summary>
    public static Paragraph CreateLikeEnd(Paragraph template, TextParagraphJson source, ApplyContext context)
    {
        return Create(template, null, source, default, context);
    }

    // A null source is the end-of-paragraph formatting as it stands, marks included.
    private static Paragraph Create(Paragraph template, RunProperties? source, TextParagraphJson content, TextEditReadState state, ApplyContext? context)
    {
        Paragraph paragraph = template.CreateEmptyWithSameFormatting();
        state.CopyFormatting(template, paragraph);
        if (content.Level is { } level)
        {
            paragraph.Properties.Level = level;
        }

        if (content.Alignment is { } alignment)
        {
            paragraph.Properties.Alignment = alignment;
        }

        if (content.Bullet is { } bullet)
        {
            BulkFormatting.ApplyPatch(paragraph.Properties, bullet.ToPatch(context));
        }

        if (content.Runs is null)
        {
            Append(paragraph, content.Text ?? string.Empty, source is null ? paragraph.EndProperties : TextEditing.FormatOf(source), source, state);
            return paragraph;
        }

        foreach (TextRunJson run in content.Runs)
        {
            RunProperties format = TextEditing.FormatOf(source ?? paragraph.EndProperties);
            format.ClickHyperlink = null;
            format.HoverHyperlink = null;
            Format(run, format, context);
            Append(paragraph, run.Text, format, null, state);
        }

        return paragraph;
    }

    private static void Append(Paragraph paragraph, string text, RunProperties format, RunProperties? source, TextEditReadState state)
    {
        if (source is null)
        {
            paragraph.AppendParagraphText(text, format);
        }
        else
        {
            paragraph.AttachRange(paragraph.Items.Count, TextEditing.CreateItems(TextEditing.SplitLines(text), format, source, state));
        }
    }
    private static void Format(TextRunJson run, RunProperties properties, ApplyContext? context)
    {
        if (run.Bold is { } bold)
        {
            properties.Bold = bold;
        }

        if (run.Italic is { } italic)
        {
            properties.Italic = italic;
        }

        if (run.Underline is { } underline)
        {
            properties.Underline = underline ? TextUnderline.Single : TextUnderline.None;
        }

        if (run.Strike is { } strike)
        {
            properties.Strike = strike ? TextStrike.Single : TextStrike.None;
        }

        if (run.Size is { } size)
        {
            properties.Size = Length.FromPoints(size);
        }

        if (run.Color is { } color)
        {
            properties.Fill = new SolidFill(color.Color);
        }

        if (run.Font is { } font)
        {
            properties.Latin = new TextFont(font);
        }

        if (run.Link is { } link)
        {
            Hyperlink hyperlink = link.Slide is { } slide ? Hyperlink.ToSlide(context!.ResolveReference<Slide>(slide))
                : link.Url is { } url ? Hyperlink.ToUrl(url)
                : ActionOf(link.Action!)!;
            properties.ClickHyperlink = link.Tooltip is { } tooltip ? hyperlink with { Tooltip = tooltip } : hyperlink;
        }
    }

    private static Hyperlink? ActionOf(string action)
    {
        return action switch
        {
            "nextSlide" => Hyperlink.NextSlide,
            "previousSlide" => Hyperlink.PreviousSlide,
            "firstSlide" => Hyperlink.FirstSlide,
            "lastSlide" => Hyperlink.LastSlide,
            "lastViewed" => Hyperlink.LastViewedSlide,
            "endShow" => Hyperlink.EndShow,
            _ => null,
        };
    }

    private static void ValidateParagraph(TextParagraphJson paragraph, ValidationContext context, string pointer)
    {
        if ((paragraph.Text is null) == (paragraph.Runs is null))
        {
            context.Report(PsaCodes.SchemaViolation, pointer, "A paragraph has exactly one of text and runs.", null, ["text", "runs"], paragraph.Text is null ? "neither" : "both", "Give text, or runs.");
        }

        ValidateParagraphParts(paragraph, context, pointer);
    }

    /// <summary>Checks the members of a paragraph, but not that it has text or runs.</summary>
    public static void ValidateParagraphParts(TextParagraphJson paragraph, ValidationContext context, string pointer)
    {
        if (paragraph.Text is { } text)
        {
            _ = TextOperationErrors.CheckCharacters(context, text, pointer + "/text", oneParagraph: true);
        }

        if (paragraph.Level is { } level and (< 0 or > 8))
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer + "/level", "A level is 0 to 8.", null, ["0 to 8"], Number(level), "Use a level from 0 to 8.");
        }

        if (paragraph.Alignment == TextAlignment.Unknown)
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer + "/alignment", "unknown is not an alignment that can be set.", null, ["left", "center", "right", "justify"], "unknown", "Choose an alignment.");
        }

        if (paragraph.Bullet is { } bullet)
        {
            bullet.Validate(context, pointer + "/bullet");
        }

        for (int i = 0; paragraph.Runs is { } runs && i < runs.Count; i++)
        {
            ValidateRun(runs[i], context, pointer + "/runs/" + Number(i));
        }
    }

    private static void ValidateRun(TextRunJson run, ValidationContext context, string pointer)
    {
        _ = TextOperationErrors.CheckCharacters(context, run.Text, pointer + "/text", oneParagraph: true);
        if (run.Size is { } size && !(size >= 1 && size <= 4000))
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer + "/size", "A font size is 1 to 4000 points.", null, ["1 to 4000"], size.ToString(CultureInfo.InvariantCulture), "Use a size in points such as 18.");
        }

        if (run.Font is { } font && TextValueChecks.FindInvalidXmlCharacter(font) >= 0)
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer + "/font", "The typeface holds a character that is not allowed.", null, ["a typeface name"], MessageText.Sanitize(font), "Give a typeface name such as Calibri.");
        }

        if (run.Link is not { } link)
        {
            return;
        }

        int given = (link.Url is null ? 0 : 1) + (link.Slide is null ? 0 : 1) + (link.Action is null ? 0 : 1);
        if (given != 1)
        {
            context.Report(PsaCodes.SchemaViolation, pointer + "/link", "A link has exactly one of url, slide and action.", null, ["url", "slide", "action"], Number(given) + " members", "Give one of url, slide and action.");
        }
        else if (link.Slide is { } slide)
        {
            _ = context.TryResolveTarget(slide, pointer + "/link/slide", out Slide? _);
        }
        else if (link.Action is { } action && ActionOf(action) is null)
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer + "/link/action", "The action is not a slide show action.", null, ["nextSlide", "previousSlide", "firstSlide", "lastSlide", "lastViewed", "endShow"], MessageText.Sanitize(action), "Use one of the listed actions.");
        }
        else if (link.Url is { } url)
        {
            try
            {
                _ = Hyperlink.ToUrl(url);
            }
            catch (ArgumentException)
            {
                context.Report(PsaCodes.ValueOutOfRange, pointer + "/link/url", "The address cannot be used as a link.", null, ["an http, https or mailto address"], MessageText.Sanitize(url), "Give a safe absolute address.");
            }
        }
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
