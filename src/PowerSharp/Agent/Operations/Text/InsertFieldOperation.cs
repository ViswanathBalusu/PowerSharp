// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>Inserts a field whose text follows the slide: its number, the date, the header or the footer (spec 11 section 12.3, FR-TXT-170, FR-TXT-429).</summary>
public sealed record InsertFieldOperation() : DeckOperation("insertField")
{
    /// <summary>Gets the ref of a paragraph with an empty range, such as <c>slide:257/shape:4/text/para:0@5..5</c>.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the type: <c>slideNumber</c>, <c>dateTime</c>, <c>header</c>, <c>footer</c>, or the token of the file format, such as <c>datetime4</c>.</summary>
    public required string Type { get; init; }

    /// <summary>Gets the format of a <c>dateTime</c> field, 1 to 13; the short date of the language when left out.</summary>
    public int? Format { get; init; }

    /// <summary>Gets the language of the field, a BCP 47 tag.</summary>
    public string? Language { get; init; }

    /// <summary>Gets the text that the paragraph is expected to hold, or its beginning.</summary>
    public string? ExpectText { get; init; }

    /// <summary>Gets whether a shape whose text is locked is changed.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class InsertFieldOperations
{
    public static void Validate(InsertFieldOperation operation, ValidationContext context)
    {
        if (TypeOf(operation) is null)
        {
            TextOperationErrors.FieldType(context, operation.Type);
        }

        if (operation.Format is { } format)
        {
            if (operation.Type != "dateTime")
            {
                context.Report(
                    PsaCodes.SchemaViolation, "/format", "format goes with the type dateTime.", null, ["type dateTime"], "format with another type",
                    "Leave format out, or set type to dateTime.");
            }
            else
            {
                _ = context.CheckRange<int>(format, 1, 13, "/format");
            }
        }

        _ = TextOperationErrors.CheckLanguage(context, operation.Language, "/language");
        if (TextTargets.TryOffset(context, operation.Target, paragraphOnly: true, out TextRefTarget? text))
        {
            _ = TextTargets.CheckLock(context, text.Body, operation.OverrideLocks, "/target");
            _ = TextTargets.CheckExpectText(context, operation.ExpectText, text, operation.Target);
        }
    }

    public static void Apply(InsertFieldOperation operation, ApplyContext context)
    {
        TextRefTarget text = TextTargets.Text(context, operation.Target);
        FieldType type = operation.Format is { } format ? FieldType.DateTimeFormat(format) : TypeOf(operation)!.Value;
        TextField field = TextTargets.RangeOf(text).InsertField(type);
        if (operation.Language is { } language)
        {
            field.Properties.Language = language;
        }

        context.ReportCreated(TextTargets.RefOf(field));
        context.ReportChanged(TextTargets.RefOf(text.Paragraph!));
    }

    private static FieldType? TypeOf(InsertFieldOperation operation)
    {
        FieldType type = operation.Type switch
        {
            "slideNumber" => FieldType.SlideNumber,
            "dateTime" => FieldType.DateTime,
            "header" => FieldType.Header,
            "footer" => FieldType.Footer,
            _ => TextValueChecks.FindInvalidXmlCharacter(operation.Type) >= 0 ? default : new FieldType(operation.Type),
        };
        return type.Kind == FieldKind.Unknown ? null : type;
    }
}
