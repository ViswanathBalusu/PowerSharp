// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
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
    public string? Text { get; init; }

    /// <summary>Gets the runs.</summary>
    public IReadOnlyList<TextRunJson>? Runs { get; init; }

    /// <summary>Gets the level, 0 to 8.</summary>
    public int? Level { get; init; }

    /// <summary>Gets the bullet.</summary>
    public BulletJson? Bullet { get; init; }

    /// <summary>Gets the alignment.</summary>
    [JsonConverter(typeof(ParagraphAlignmentConverter))]
    public TextAlignment? Alignment { get; init; }
}

/// <summary>One run of a paragraph and the formatting it declares.</summary>
public sealed record TextRunJson
{
    /// <summary>Gets the text.</summary>
    public required string Text { get; init; }

    /// <summary>Gets whether the run is bold.</summary>
    public bool? Bold { get; init; }

    /// <summary>Gets whether the run is italic.</summary>
    public bool? Italic { get; init; }

    /// <summary>Gets whether the run has a single underline.</summary>
    public bool? Underline { get; init; }

    /// <summary>Gets whether the run is struck through once.</summary>
    public bool? Strike { get; init; }

    /// <summary>Gets the font size in points, 1 to 4000.</summary>
    public double? Size { get; init; }

    /// <summary>Gets the Latin typeface.</summary>
    public string? Font { get; init; }

    /// <summary>Gets the link of a click on the run.</summary>
    public TextLinkJson? Link { get; init; }
}

/// <summary>The kind of bullet of a paragraph.</summary>
public enum BulletKindJson
{
    /// <summary>No bullet.</summary>
    None,

    /// <summary>A character.</summary>
    Character,

    /// <summary>An automatic number.</summary>
    Number,
}

/// <summary>The bullet of a paragraph.</summary>
public sealed record BulletJson
{
    /// <summary>Gets the kind.</summary>
    [JsonConverter(typeof(BulletKindConverter))]
    public required BulletKindJson Kind { get; init; }

    /// <summary>Gets the character of a character bullet, 1 to 8 UTF-16 units; <c>•</c> by default.</summary>
    [JsonPropertyName("char")]
    public string? Character { get; init; }

    /// <summary>Gets the <c>ST_TextAutonumberScheme</c> token of a numbered bullet; <c>arabicPeriod</c> by default.</summary>
    public string? Scheme { get; init; }

    /// <summary>Gets the first number, 1 to 32767.</summary>
    public int? StartAt { get; init; }
}

/// <summary>What a click on a run does: exactly one of <see cref="Url"/>, <see cref="Slide"/> and <see cref="Action"/>.</summary>
public sealed record TextLinkJson
{
    /// <summary>Gets the address.</summary>
    public string? Url { get; init; }

    /// <summary>Gets the ref of the slide to go to.</summary>
    public string? Slide { get; init; }

    /// <summary>Gets the slide show action: <c>nextSlide</c>, <c>previousSlide</c>, <c>firstSlide</c>, <c>lastSlide</c>, <c>lastViewed</c> or <c>endShow</c>.</summary>
    public string? Action { get; init; }

    /// <summary>Gets the tooltip.</summary>
    public string? Tooltip { get; init; }
}

internal sealed class ParagraphAlignmentConverter() : JsonStringEnumConverter<TextAlignment>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class BulletKindConverter() : JsonStringEnumConverter<BulletKindJson>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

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
            CheckCharacters(context, content.Text ?? string.Empty, pointer, paragraphText: false);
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

    public static void Apply(TextContentJson content, TextBody body, ApplyContext context)
    {
        if (content.Paragraphs is not { } paragraphs)
        {
            body.SetText(content.Text ?? string.Empty);
            return;
        }

        // Empty paragraphs first, so that each takes the formatting of the empty paragraph of the new shape.
        body.SetText(new string('\n', paragraphs.Count - 1));
        for (int i = 0; i < paragraphs.Count; i++)
        {
            TextParagraphJson source = paragraphs[i];
            Paragraph paragraph = body.Paragraphs[i];
            if (source.Level is { } level)
            {
                paragraph.Properties.Level = level;
            }

            if (source.Alignment is { } alignment)
            {
                paragraph.Properties.Alignment = alignment;
            }

            if (source.Bullet is { } bullet)
            {
                paragraph.Properties.Bullet = ToBullet(bullet);
            }

            if (source.Runs is null)
            {
                paragraph.AppendParagraphText(source.Text ?? string.Empty, TextEditing.FormatOf(paragraph.EndProperties));
                continue;
            }

            foreach (TextRunJson run in source.Runs)
            {
                RunProperties properties = TextEditing.FormatOf(paragraph.EndProperties);
                Format(run, properties, context);
                paragraph.AppendParagraphText(run.Text, properties);
            }
        }
    }

    private static void Format(TextRunJson run, RunProperties properties, ApplyContext context)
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

        if (run.Font is { } font)
        {
            properties.Latin = new TextFont(font);
        }

        if (run.Link is { } link)
        {
            Hyperlink hyperlink = link.Slide is { } slide ? Hyperlink.ToSlide(context.ResolveTarget<Slide>(slide))
                : link.Url is { } url ? Hyperlink.ToUrl(url)
                : ActionOf(link.Action!)!;
            properties.ClickHyperlink = link.Tooltip is { } tooltip ? hyperlink with { Tooltip = tooltip } : hyperlink;
        }
    }

    private static Bullet ToBullet(BulletJson bullet)
    {
        return bullet.Kind switch
        {
            BulletKindJson.Character => new Bullet.Character(bullet.Character ?? "\u2022"),
            BulletKindJson.Number => new Bullet.AutoNumber(
                bullet.Scheme is { } token ? TextTokens.AutoNumber.Parse(token) : AutoNumberScheme.ArabicPeriod,
                bullet.StartAt ?? 1),
            _ => new Bullet.None(),
        };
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

        if (paragraph.Text is { } text)
        {
            CheckCharacters(context, text, pointer + "/text", paragraphText: true);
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
            ValidateBullet(bullet, context, pointer + "/bullet");
        }

        for (int i = 0; paragraph.Runs is { } runs && i < runs.Count; i++)
        {
            ValidateRun(runs[i], context, pointer + "/runs/" + Number(i));
        }
    }

    private static void ValidateBullet(BulletJson bullet, ValidationContext context, string pointer)
    {
        if (bullet.Character is { } value && (value.Length is 0 or > 8 || TextValueChecks.FindInvalidXmlCharacter(value) >= 0))
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer + "/char", "A bullet character is 1 to 8 UTF-16 units of XML text.", null, ["1 to 8 units"], MessageText.Sanitize(value), "Give one character, such as \u2022.");
        }

        if (bullet.Scheme is { } token && TextTokens.AutoNumber.Parse(token) == AutoNumberScheme.Unknown)
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer + "/scheme", "The scheme is not an ST_TextAutonumberScheme token.", null, ["arabicPeriod", "alphaLcPeriod", "romanUcPeriod"], MessageText.Sanitize(token), "Use a scheme token such as arabicPeriod.");
        }

        if (bullet.StartAt is { } start and (< 1 or > 32_767))
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer + "/startAt", "startAt is 1 to 32767.", null, ["1 to 32767"], Number(start), "Use a number from 1 to 32767.");
        }
    }

    private static void ValidateRun(TextRunJson run, ValidationContext context, string pointer)
    {
        CheckCharacters(context, run.Text, pointer + "/text", paragraphText: true);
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

    // A paragraph of a list cannot hold a paragraph separator; the string form splits at them.
    private static void CheckCharacters(ValidationContext context, string text, string pointer, bool paragraphText)
    {
        string checkedText = paragraphText
            ? text
            : text.Replace('\r', TextValidation.LineSeparator).Replace('\n', TextValidation.LineSeparator).Replace(TextValidation.ParagraphSeparator, TextValidation.LineSeparator);
        try
        {
            TextValidation.ThrowIfInvalidParagraphText(checkedText, "text");
        }
        catch (ArgumentException exception)
        {
            context.Report("PSA1101", pointer, PsaCodes.Format("PSA1101", exception.Message), null, ["XML text without control characters"], null, "Remove control characters, or use \\v for a line break.");
        }
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
