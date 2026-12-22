// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>A level of a text style: 1 to 9, or the default of all levels.</summary>
[JsonConverter(typeof(TextStyleLevelJsonConverter))]
public sealed record TextStyleLevelJson
{
    /// <summary>Gets the level from 1, or <see langword="null"/> for the default of all levels (<c>default</c>).</summary>
    public int? Level { get; init; }
}

internal sealed class TextStyleLevelJsonConverter : JsonConverter<TextStyleLevelJson>
{
    public override TextStyleLevelJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out int level) ? new TextStyleLevelJson { Level = level }
            : reader.TokenType == JsonTokenType.String && reader.ValueTextEquals("default") ? new TextStyleLevelJson()
            : throw new JsonException("A level of a text style is 1 to 9 or \"default\".");
    }

    public override void Write(Utf8JsonWriter writer, TextStyleLevelJson value, JsonSerializerOptions options)
    {
        if (value.Level is { } level)
        {
            writer.WriteNumberValue(level);
        }
        else
        {
            writer.WriteStringValue("default");
        }
    }
}

/// <summary>Changes one level of a text style that many texts inherit from: of a master, the notes master, the deck or one shape (spec 11 section 12.3, FR-TXT-433).</summary>
public sealed record SetTextStyleOperation() : DeckOperation("setTextStyle")
{
    /// <summary>Gets the ref of a master, <c>notesMaster</c>, <c>deck</c>, or a shape or its text for its list style.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the style: <c>title</c>, <c>body</c> or <c>other</c> of a master, <c>notes</c> of the notes master, <c>default</c> of the deck; left out for a shape.</summary>
    public string? Style { get; init; }

    /// <summary>Gets the level, 1 to 9 or <c>default</c>. Level 1 is that of paragraphs with level 0.</summary>
    public required TextStyleLevelJson Level { get; init; }

    /// <summary>Gets the paragraph formatting.</summary>
    public ParagraphFormatJson? Paragraph { get; init; }

    /// <summary>Gets the run formatting.</summary>
    public RunFormatJson? Run { get; init; }

    /// <summary>Gets whether a shape whose text is locked is changed.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class SetTextStyleOperations
{
    public static void Validate(SetTextStyleOperation operation, ValidationContext context)
    {
        if (operation.Level.Level is { } level)
        {
            _ = context.CheckRange<int>(level, 1, 9, "/level");
        }

        if (operation.Paragraph is null && operation.Run is null)
        {
            context.Report(PsaCodes.SchemaViolation, "/paragraph", "setTextStyle needs paragraph or run.", null, ["paragraph", "run"], "neither", "Give the formatting to change.");
        }

        operation.Paragraph?.Validate(context, "/paragraph");
        operation.Run?.Validate(context, "/run");
        if (operation.Paragraph?.Level is not null)
        {
            context.Report(PsaCodes.SchemaViolation, "/paragraph/level", "A level of a style has no level of its own.", null, ["no level"], "level", "Leave paragraph.level out; level names the level of the style.");
        }

        if (!context.TryResolveTarget(operation.Target, "/target", out object? node) || !TextTargets.RefuseRange(context, operation.Target, "/target"))
        {
            return;
        }

        (string kind, string[] valid) = node switch
        {
            SlideMaster => ("a master", (string[])["title", "body", "other"]),
            NotesMaster => ("the notes master", ["notes"]),
            PowerSharp.Presentation => ("the deck", ["default"]),
            _ => ("a shape", []),
        };
        if (valid.Length > 0)
        {
            if (Array.IndexOf(valid, operation.Style) < 0)
            {
                TextOperationErrors.StyleTarget(context, operation.Target, kind, operation.Style, valid);
            }

            return;
        }

        if (!TextTargets.TryOwner(node, out _, out ModelNode? owner))
        {
            TextTargets.ReportNoText(context, node, "/target", "a master, the notes master, the deck or a shape with text");
            return;
        }

        if (operation.Style is not null)
        {
            TextOperationErrors.StyleTarget(context, operation.Target, kind, operation.Style, valid);
        }

        _ = TextTargets.CheckLock(context, owner, operation.OverrideLocks, "/target");
    }

    public static void Apply(SetTextStyleOperation operation, ApplyContext context)
    {
        object node = context.ResolveTarget<object>(operation.Target);
        var reference = ElementRef.Of(node);
        context.ReportChanging(reference);
        ListStyle style = StyleOf(node, operation.Style);
        using var batch = ChangeBatch.Begin(style);
        ParagraphProperties level = operation.Level.Level is { } number ? style.GetOrCreateLevel(number - 1) : style.GetOrCreateDefaultLevel();
        if (operation.Paragraph is { } paragraph)
        {
            BulkFormatting.ApplyPatch(level, paragraph.ToPatch());
        }

        operation.Run?.ApplyTo(level.DefaultRunProperties);
        context.ReportChanged(reference);
    }

    private static ListStyle StyleOf(object node, string? style)
    {
        switch (node)
        {
            case SlideMaster master:
                return style switch
                {
                    "title" => master.TitleStyle,
                    "body" => master.BodyStyle,
                    _ => master.OtherStyle,
                };
            case NotesMaster notes:
                return notes.NotesStyle;
            case PowerSharp.Presentation deck:
                return deck.DefaultTextStyle;
            default:
                _ = TextTargets.TryOwner(node, out TextBody? body, out _);
                return (body ?? TextBodyOwner.Ensure((ITextBodyOwner)node)).ListStyle;
        }
    }
}
