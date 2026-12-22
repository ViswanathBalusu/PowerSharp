// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>The error codes of the text operations (spec 11 section 12.3, FR-TXT-440) and their reports: each says what to do next.</summary>
internal static class TextOperationErrors
{
    public const string InvalidCharacterCode = "PSA1101";

    public const string OutsideTextCode = "PSA1102";

    public const string SplitsItemCode = "PSA1103";

    public const string InvalidRegexCode = "PSA1104";

    public const string RegexTimeoutCode = "PSA1105";

    public const string LanguageTagCode = "PSA1106";

    public const string BulletCode = "PSA1107";

    public const string TabStopsCode = "PSA1108";

    public const string StyleTargetCode = "PSA1109";

    public const string NoTextFitCode = "PSA1110";

    public const string ReplacementLimitCode = "PSA1111";

    public const string FieldTypeCode = "PSA1112";

    public const string LastParagraphCode = "PSA1113";

    private static readonly string[] s_fieldTypes = ["slideNumber", "dateTime", "header", "footer", "slidenum", "datetime", "datetime1..datetime13", "datetimeFigureOut"];

    public static IReadOnlyList<string> Codes { get; } =
    [
        InvalidCharacterCode, OutsideTextCode, SplitsItemCode, InvalidRegexCode, RegexTimeoutCode, LanguageTagCode, BulletCode, TabStopsCode,
        StyleTargetCode, NoTextFitCode, ReplacementLimitCode, FieldTypeCode, LastParagraphCode,
    ];

    public static string Say(FormattableString text)
    {
        return text.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Checks the characters of a text; the text of one paragraph holds no paragraph separator.</summary>
    public static bool CheckCharacters(ValidationContext context, string text, string pointer, bool oneParagraph)
    {
        try
        {
            if (oneParagraph)
            {
                TextValidation.ThrowIfInvalidParagraphText(text, "text");
            }
            else
            {
                _ = TextEditing.SplitParagraphs(text, "text");
            }

            return true;
        }
        catch (ArgumentException exception)
        {
            string detail = exception.Message.Replace(" (Parameter 'text')", string.Empty, StringComparison.Ordinal);
            context.Report(
                InvalidCharacterCode,
                pointer,
                PsaCodes.Format(InvalidCharacterCode, detail),
                null,
                ["XML text without control characters"],
                null,
                oneParagraph
                    ? "Remove control characters. Use \\u000b for a line break; for several paragraphs use one item per paragraph, or setText with \\n."
                    : "Remove control characters. Use \\n for a paragraph and \\u000b for a line break.");
            return false;
        }
    }

    /// <summary>A range or offset that is outside the text; <c>found</c> holds the text as it is now.</summary>
    public static void OutsideText(ValidationContext context, string pointer, string target, string found, string text, string? hint = null)
    {
        string range = Say($"0..{text.Length}");
        context.Report(
            OutsideTextCode,
            pointer,
            PsaCodes.Format(OutsideTextCode, Say($"{found} The text of the target has {text.Length} UTF-16 code units, so valid offsets are {range}.")),
            target,
            [range],
            Cut(text),
            hint ?? Say($"Use offsets from {range}; found holds the current text. Give an insertion point as {target}@{text.Length}..{text.Length}."));
    }

    public static void SplitsItem(ValidationContext context, string pointer, string target, RefRange range, int offset, int before, int after)
    {
        context.Report(
            SplitsItemCode,
            pointer,
            PsaCodes.Format(SplitsItemCode, Say($"Offset {offset} falls inside an item that is never split.")),
            target,
            [Say($"{before}"), Say($"{after}")],
            range.ToString(),
            Say($"Use offset {before} or {after} instead of {offset}."));
    }

    public static void InvalidRegex(ValidationContext context, string pointer, string parserMessage, int position)
    {
        context.Report(
            InvalidRegexCode,
            pointer,
            PsaCodes.Format(InvalidRegexCode, Say($"{MessageText.Truncate(parserMessage)} (at character {position})")),
            null,
            ["a .NET regular expression"],
            null,
            Say($"Correct the pattern at character {position}, or set regex to false to search for the text as it is written."));
    }

    public static void RegexTimeout(ValidationContext context, string pointer)
    {
        context.Report(RegexTimeoutCode, pointer, PsaCodes.Format(RegexTimeoutCode, null), null, null, null, "Simplify the pattern, avoid nested repetition, or narrow the scope.");
    }

    public static bool CheckLanguage(ValidationContext context, string? tag, string pointer)
    {
        if (tag is null || LanguageTag.IsWellFormed(tag))
        {
            return true;
        }

        context.Report(
            LanguageTagCode,
            pointer,
            PsaCodes.Format(LanguageTagCode, null),
            null,
            ["en-US", "de-DE", "zh-Hans-CN"],
            MessageText.Sanitize(tag),
            "Write a language, then an optional script and region, joined by hyphens, as in en-US, de-DE or zh-Hans-CN.");
        return false;
    }

    public static void Bullet(ValidationContext context, string pointer, string detail, string[] expected, string hint)
    {
        context.Report(BulletCode, pointer, PsaCodes.Format(BulletCode, detail), null, expected, null, hint);
    }

    public static void TabStops(ValidationContext context, string pointer, int count)
    {
        context.Report(
            TabStopsCode,
            pointer,
            PsaCodes.Format(TabStopsCode, Say($"{count} tab stops were given.")),
            null,
            ["at most 32 tab stops"],
            Say($"{count}"),
            Say($"Remove {count - TabStopList.MaxCount} tab stops, or use a table for this many columns."));
    }

    public static void StyleTarget(ValidationContext context, string target, string kind, string? style, string[] valid)
    {
        context.Report(
            StyleTargetCode,
            valid.Length == 0 && style is null ? "/target" : "/style",
            PsaCodes.Format(StyleTargetCode, Say($"The target is {kind}.")),
            target,
            valid.Length == 0 ? ["no style"] : valid,
            style is null ? "no style" : MessageText.Sanitize(style),
            valid.Length == 0
                ? "Leave style out: the operation changes the list style of the shape. For a master use title, body or other."
                : Say($"Set style to {string.Join(" or ", valid)} for this target."));
    }

    public static void NoTextFit(ApplyContext context, string target)
    {
        context.ReportWarning(
            NoTextFitCode,
            "/recompute",
            PsaCodes.Format(NoTextFitCode, null),
            target,
            null,
            null,
            "The values were written as given and PowerPoint recomputes them when the text is edited. Register PowerSharp.Rendering, or set recompute to false.");
    }

    public static void ReplacementLimit(ValidationContext context, string pointer, int matches, int limit)
    {
        context.Report(
            ReplacementLimitCode,
            pointer,
            PsaCodes.Format(ReplacementLimitCode, Say($"There are {matches} matches and maxReplacements is {limit}.")),
            null,
            [Say($"at most {limit} matches")],
            Say($"{matches}"),
            Say($"Raise maxReplacements to {matches}, or narrow the scope."));
    }

    public static void FieldType(ValidationContext context, string type)
    {
        context.Report(
            FieldTypeCode,
            "/type",
            PsaCodes.Format(FieldTypeCode, null),
            null,
            s_fieldTypes,
            MessageText.Sanitize(type),
            "Use slideNumber, dateTime (with format 1 to 13), header or footer; insert any other text with insertText.");
    }

    public static void LastParagraph(ApplyContext context, ElementRef body)
    {
        context.ReportWarning(
            LastParagraphCode,
            "/target",
            PsaCodes.Format(LastParagraphCode, null),
            body.ToString(),
            null,
            null,
            Say($"Write new text with setText on {body}, or remove the shape with deleteElement."));
    }

    /// <summary>The text for <c>found</c>, at most <see cref="PositionalGuards.MaxFoundLength"/> units and never half of a surrogate pair.</summary>
    internal static string Cut(string text)
    {
        if (text.Length <= PositionalGuards.MaxFoundLength)
        {
            return text;
        }

        int length = PositionalGuards.MaxFoundLength;
        return text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)] + MessageText.Ellipsis;
    }
}
