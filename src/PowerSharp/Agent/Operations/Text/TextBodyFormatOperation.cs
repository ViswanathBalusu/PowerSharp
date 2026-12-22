// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#pragma warning disable PSR003 // The rotation is in degrees (spec 11 section 12.3).

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>The distances of a text from the edges of its shape; a side that is left out keeps its value.</summary>
public sealed record TextInsetsJson
{
    /// <summary>Gets the left inset.</summary>
    public LengthJson? Left { get; init; }

    /// <summary>Gets the top inset.</summary>
    public LengthJson? Top { get; init; }

    /// <summary>Gets the right inset.</summary>
    public LengthJson? Right { get; init; }

    /// <summary>Gets the bottom inset.</summary>
    public LengthJson? Bottom { get; init; }
}

/// <summary>A WordArt warp; <see langword="null"/> for <see cref="Preset"/> stands for no warp (<c>null</c> in JSON).</summary>
[JsonConverter(typeof(TextWarpJsonConverter))]
public sealed record TextWarpJson
{
    /// <summary>Gets the preset, or <see langword="null"/> to remove the warp.</summary>
    public TextWarpPreset? Preset { get; init; }

    /// <summary>Gets the adjust values by name, such as <c>adj</c> and <c>adj1</c>.</summary>
    public IReadOnlyDictionary<string, long>? Adjustments { get; init; }
}

/// <summary>Sets how a text stands in its shape (spec 11 section 12.3, FR-TXT-428); a member that is left out keeps its value.</summary>
public sealed record SetTextBodyFormatOperation() : DeckOperation("setTextBodyFormat")
{
    /// <summary>Gets the ref of a shape or its text.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the insets.</summary>
    public TextInsetsJson? Insets { get; init; }

    /// <summary>Gets the vertical position of the text in the shape.</summary>
    [JsonConverter(typeof(TextAnchorConverter))]
    public TextAnchor? Anchor { get; init; }

    /// <summary>Gets whether the text as a block is centered horizontally.</summary>
    public bool? AnchorCenter { get; init; }

    /// <summary>Gets whether lines wrap at the edge of the shape (<c>square</c>) or not (<c>none</c>).</summary>
    [JsonConverter(typeof(TextWrappingConverter))]
    public TextWrapping? Wrap { get; init; }

    /// <summary>Gets the direction of the text.</summary>
    [JsonConverter(typeof(VerticalTextKindConverter))]
    public VerticalTextKind? VerticalType { get; init; }

    /// <summary>Gets the number of columns, 1 to 16.</summary>
    public int? Columns { get; init; }

    /// <summary>Gets the space between columns.</summary>
    public LengthJson? ColumnSpacing { get; init; }

    /// <summary>Gets whether columns run from right to left.</summary>
    public bool? RtlColumns { get; init; }

    /// <summary>Gets the rotation of the text inside the shape in clockwise degrees, -3600 to 3600.</summary>
    public double? Rotation { get; init; }

    /// <summary>Gets whether the text stays upright when the shape is rotated.</summary>
    public bool? Upright { get; init; }

    /// <summary>Gets the WordArt warp; <c>null</c> in JSON removes it.</summary>
    public TextWarpJson? Warp { get; init; }

    /// <summary>Gets what happens to lines that are below the shape.</summary>
    [JsonConverter(typeof(TextVerticalOverflowConverter))]
    public TextVerticalOverflow? VerticalOverflow { get; init; }

    /// <summary>Gets what happens to text that is beside the shape.</summary>
    [JsonConverter(typeof(TextHorizontalOverflowConverter))]
    public TextHorizontalOverflow? HorizontalOverflow { get; init; }

    /// <summary>Gets whether a shape whose text is locked is changed.</summary>
    public bool OverrideLocks { get; init; }
}

internal sealed class TextAnchorConverter() : JsonStringEnumConverter<TextAnchor>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class TextWrappingConverter() : JsonStringEnumConverter<TextWrapping>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class VerticalTextKindConverter() : JsonStringEnumConverter<VerticalTextKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class TextVerticalOverflowConverter() : JsonStringEnumConverter<TextVerticalOverflow>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class TextHorizontalOverflowConverter() : JsonStringEnumConverter<TextHorizontalOverflow>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

// null is a value here: it removes the warp.
internal sealed class TextWarpJsonConverter : JsonConverter<TextWarpJson>
{
    public override bool HandleNull => true;

    public override TextWarpJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return new TextWarpJson();
        }

        var element = JsonElement.ParseValue(ref reader);
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty("preset", out JsonElement preset) || preset.ValueKind != JsonValueKind.String)
        {
            throw new JsonException("A warp is null, or an object with preset and optional adjustments.");
        }

        string name = preset.GetString()!;
        TextWarpPreset? value = Enum.GetValues<TextWarpPreset>().Where(member => member != TextWarpPreset.Unknown && NameOf(member) == name).Select(static member => (TextWarpPreset?)member).FirstOrDefault()
            ?? throw new JsonException("'" + MessageText.Sanitize(name) + "' is not a warp preset; use a name such as archUp, wave1 or inflate.");
        Dictionary<string, long>? adjustments = null;
        foreach (JsonProperty member in element.EnumerateObject())
        {
            if (member.NameEquals("adjustments") && member.Value.ValueKind == JsonValueKind.Object)
            {
                adjustments = new Dictionary<string, long>(StringComparer.Ordinal);
                foreach (JsonProperty adjustment in member.Value.EnumerateObject())
                {
                    adjustments[adjustment.Name] = adjustment.Value.ValueKind == JsonValueKind.Number && adjustment.Value.TryGetInt64(out long number)
                        ? number
                        : throw new JsonException("An adjust value of a warp is a whole number.");
                }
            }
            else if (!member.NameEquals("preset"))
            {
                throw new JsonException("A warp has the members preset and adjustments.");
            }
        }

        return new TextWarpJson { Preset = value, Adjustments = adjustments };
    }

    public override void Write(Utf8JsonWriter writer, TextWarpJson value, JsonSerializerOptions options)
    {
        if (value?.Preset is not { } preset)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStartObject();
        writer.WriteString("preset", NameOf(preset));
        if (value.Adjustments is { Count: > 0 } adjustments)
        {
            writer.WriteStartObject("adjustments");
            foreach ((string name, long number) in adjustments.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
            {
                writer.WriteNumber(name, number);
            }

            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    internal static string NameOf(TextWarpPreset preset)
    {
        return JsonNamingPolicy.CamelCase.ConvertName(preset.ToString());
    }
}

internal static class TextBodyFormatOperations
{
    public static void Validate(SetTextBodyFormatOperation operation, ValidationContext context)
    {
        if (operation == new SetTextBodyFormatOperation { Target = operation.Target, OverrideLocks = operation.OverrideLocks, Id = operation.Id, As = operation.As })
        {
            context.Report(PsaCodes.SchemaViolation, "/insets", "setTextBodyFormat has no property to set.", null, ["insets", "anchor", "wrap", "columns", "warp"], "none", "Give at least one property.");
        }

        _ = TextFormatChecks.Length(context, operation.Insets?.Left, 0, int.MaxValue, "/insets/left");
        _ = TextFormatChecks.Length(context, operation.Insets?.Top, 0, int.MaxValue, "/insets/top");
        _ = TextFormatChecks.Length(context, operation.Insets?.Right, 0, int.MaxValue, "/insets/right");
        _ = TextFormatChecks.Length(context, operation.Insets?.Bottom, 0, int.MaxValue, "/insets/bottom");
        _ = TextFormatChecks.Length(context, operation.ColumnSpacing, 0, int.MaxValue, "/columnSpacing");
        if (operation.Columns is { } columns)
        {
            _ = context.CheckRange<int>(columns, 1, 16, "/columns");
        }

        if (operation.Rotation is { } rotation)
        {
            _ = context.CheckRange<double>(rotation, -3600, 3600, "/rotation");
        }

        TextFormatChecks.Known(context, operation.Anchor is TextAnchor.Unknown, "/anchor", "anchor", "center");
        TextFormatChecks.Known(context, operation.Wrap is TextWrapping.Unknown, "/wrap", "wrap", "square");
        TextFormatChecks.Known(context, operation.VerticalType is VerticalTextKind.Unknown, "/verticalType", "vertical type", "vertical270");
        TextFormatChecks.Known(context, operation.VerticalOverflow is TextVerticalOverflow.Unknown, "/verticalOverflow", "vertical overflow", "clip");
        TextFormatChecks.Known(context, operation.HorizontalOverflow is TextHorizontalOverflow.Unknown, "/horizontalOverflow", "horizontal overflow", "clip");
        TextFormatChecks.Known(context, operation.Warp?.Preset is TextWarpPreset.Unknown, "/warp/preset", "warp preset", "archUp");
        foreach (string name in operation.Warp?.Adjustments?.Keys.Order(StringComparer.Ordinal) ?? Enumerable.Empty<string>())
        {
            if (!name.StartsWith("adj", StringComparison.Ordinal) || !name.AsSpan(3).ToArray().All(char.IsAsciiDigit) || name.Length > 5)
            {
                context.Report(PsaCodes.ValueOutOfRange, "/warp/adjustments", "A warp has no adjust value of this name.", null, ["adj", "adj1", "adj2"], MessageText.Sanitize(name), "Name the adjust values adj, or adj1 and adj2 for a preset with several.");
            }
        }

        ValidateTarget(context, operation.Target, operation.OverrideLocks);
    }

    public static void Apply(SetTextBodyFormatOperation operation, ApplyContext context)
    {
        (ModelNode node, TextBody body) = Resolve(context, operation.Target);
        TextBodyProperties properties = body.Properties;
        using var batch = ChangeBatch.Begin(body);
        properties.InsetLeft = operation.Insets?.Left?.AbsoluteLength ?? properties.InsetLeft;
        properties.InsetTop = operation.Insets?.Top?.AbsoluteLength ?? properties.InsetTop;
        properties.InsetRight = operation.Insets?.Right?.AbsoluteLength ?? properties.InsetRight;
        properties.InsetBottom = operation.Insets?.Bottom?.AbsoluteLength ?? properties.InsetBottom;
        properties.AnchorCenter = operation.AnchorCenter ?? properties.AnchorCenter;
        properties.ColumnCount = operation.Columns ?? properties.ColumnCount;
        properties.ColumnSpacing = operation.ColumnSpacing?.AbsoluteLength ?? properties.ColumnSpacing;
        properties.RightToLeftColumns = operation.RtlColumns ?? properties.RightToLeftColumns;
        properties.Rotation = operation.Rotation is { } degrees ? Angle.FromDegrees(degrees) : properties.Rotation;
        properties.Upright = operation.Upright ?? properties.Upright;

        // These hold the token of a file when it is not in the schema, so they are written only when given.
        if (operation.Anchor is { } anchor)
        {
            properties.Anchor = anchor;
        }

        if (operation.Wrap is { } wrap)
        {
            properties.Wrap = wrap;
        }

        if (operation.VerticalType is { } vertical)
        {
            properties.VerticalType = vertical;
        }

        if (operation.VerticalOverflow is { } verticalOverflow)
        {
            properties.VerticalOverflow = verticalOverflow;
        }

        if (operation.HorizontalOverflow is { } horizontalOverflow)
        {
            properties.HorizontalOverflow = horizontalOverflow;
        }

        if (operation.Warp is { } warp)
        {
            properties.Warp = warp.Preset is { } preset
                ? new TextWarp(preset, warp.Adjustments?.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => new GeometryGuide(pair.Key, new GuideFormula(GuideOperator.Value, GeometryValue.Of(pair.Value)))))
                : null;
        }

        context.ReportChanged(TextTargets.RefOf(node));
    }

    /// <summary>Checks a target whose body properties are changed: a shape or its text, not a table cell.</summary>
    internal static void ValidateTarget(ValidationContext context, string target, bool overrideLocks)
    {
        if (!context.TryResolveTarget(target, "/target", out object? node) || !TextTargets.RefuseRange(context, target, "/target"))
        {
            return;
        }

        if (!TextTargets.TryOwner(node, out _, out ModelNode? owner))
        {
            TextTargets.ReportNoText(context, node, "/target", "a shape or its text");
        }
        else if (owner is TableCell or TextBody { Parent: TableCell })
        {
            context.Report(
                PsaCodes.WrongTargetKind, "/target", "The text of a table cell has no body format of its own: the cell holds the margins and the anchor, and its row grows with the text.",
                TextTargets.RefOf(owner).ToString(), ["a shape or its text"], "a table cell", "Use setRowHeight or autoFitTable to make room, or setParagraphFormat for the alignment of the text.");
        }
        else
        {
            _ = TextTargets.CheckLock(context, owner, overrideLocks, "/target");
        }
    }

    internal static (ModelNode Node, TextBody Body) Resolve(ApplyContext context, string target)
    {
        ModelNode node = context.ResolveTarget<ModelNode>(target);
        _ = TextTargets.TryOwner(node, out TextBody? body, out _);
        return (node, body ?? TextBodyOwner.Ensure((ITextBodyOwner)node));
    }
}
