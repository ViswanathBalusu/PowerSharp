// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>A line in an operation (spec 10 section 12.3, <c>LineSpec</c>): <c>"none"</c>, <c>"inherit"</c>, or an object with the members to change; the others keep their declared values.</summary>
/// <param name="Value">The JSON value.</param>
[JsonConverter(typeof(LineSpecJsonConverter))]
public sealed record LineSpecJson(JsonElement Value);

internal sealed class LineSpecJsonConverter : JsonConverter<LineSpecJson>
{
    public override LineSpecJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return new LineSpecJson(JsonElement.ParseValue(ref reader));
    }

    public override void Write(Utf8JsonWriter writer, LineSpecJson value, JsonSerializerOptions options)
    {
        value.Value.WriteTo(writer);
    }
}

/// <summary>A parsed <see cref="LineSpecJson"/>: the change of the declared line.</summary>
internal sealed record LineRequest(Func<LineProperties?, LineProperties?> Change)
{
    internal static readonly FrozenDictionary<string, PresetLineDash> Dashes = new Dictionary<string, PresetLineDash>
    {
        ["solid"] = PresetLineDash.Solid,
        ["dot"] = PresetLineDash.Dot,
        ["dash"] = PresetLineDash.Dash,
        ["lgDash"] = PresetLineDash.LargeDash,
        ["dashDot"] = PresetLineDash.DashDot,
        ["lgDashDot"] = PresetLineDash.LargeDashDot,
        ["lgDashDotDot"] = PresetLineDash.LargeDashDotDot,
        ["sysDash"] = PresetLineDash.SystemDash,
        ["sysDot"] = PresetLineDash.SystemDot,
        ["sysDashDot"] = PresetLineDash.SystemDashDot,
        ["sysDashDotDot"] = PresetLineDash.SystemDashDotDot,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    internal static readonly FrozenDictionary<string, LineCap> Caps = new Dictionary<string, LineCap>
    {
        ["flat"] = LineCap.Flat,
        ["round"] = LineCap.Round,
        ["square"] = LineCap.Square,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    internal static readonly FrozenDictionary<string, CompoundLine> Compounds = new Dictionary<string, CompoundLine>
    {
        ["single"] = CompoundLine.Single,
        ["double"] = CompoundLine.Double,
        ["thickThin"] = CompoundLine.ThickThin,
        ["thinThick"] = CompoundLine.ThinThick,
        ["triple"] = CompoundLine.Triple,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    internal static readonly FrozenDictionary<string, PenAlignment> PenAlignments = new Dictionary<string, PenAlignment>
    {
        ["center"] = PenAlignment.Center,
        ["inset"] = PenAlignment.Inset,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    internal static readonly FrozenDictionary<string, LineEndType> EndTypes = new Dictionary<string, LineEndType>
    {
        ["none"] = LineEndType.None,
        ["triangle"] = LineEndType.Triangle,
        ["stealth"] = LineEndType.Stealth,
        ["diamond"] = LineEndType.Diamond,
        ["oval"] = LineEndType.Oval,
        ["arrow"] = LineEndType.Arrow,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    internal static readonly FrozenDictionary<string, LineEndSize> EndSizes = new Dictionary<string, LineEndSize>
    {
        ["small"] = LineEndSize.Small,
        ["medium"] = LineEndSize.Medium,
        ["large"] = LineEndSize.Large,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    internal static readonly FrozenDictionary<string, LineSketchType> Sketches = new Dictionary<string, LineSketchType>
    {
        ["none"] = LineSketchType.None,
        ["curved"] = LineSketchType.Curved,
        ["freehand"] = LineSketchType.Freehand,
        ["scribble"] = LineSketchType.Scribble,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, int> s_joins = new Dictionary<string, int>
    {
        ["round"] = 0,
        ["bevel"] = 1,
        ["miter"] = 2,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public static LineRequest? Parse(SpecReader reader, JsonElement value, string pointer)
    {
        if (value.ValueKind == JsonValueKind.String && value.GetString() == "inherit")
        {
            return new LineRequest(static _ => null);
        }

        if (value.ValueKind == JsonValueKind.String && value.GetString() == "none")
        {
            // A declared line without a stroke; what else the line declares stays.
            return new LineRequest(static line => (line ?? new LineProperties()) with { Fill = Fill.None });
        }

        int errors = reader.Context.Errors.Count;
        if (!reader.Object(value, pointer, "width", "color", "fill", "dash", "cap", "join", "miterLimit", "compound", "alignment", "head", "tail", "sketch"))
        {
            return null;
        }

        Length? width = reader.Length(value, "width", pointer, 0, LineProperties.MaxWidth.Emu, "PSA1005");
        ColorSpec? color = reader.Color(value, "color", pointer);
        Fill? fill = null;
        if (value.TryGetProperty("fill", out JsonElement spec))
        {
            if (color is not null)
            {
                reader.Violation(pointer + "/fill", "color and fill both set the paint of the line.", ["color", "fill"], null, "Give one of color and fill.");
            }

            fill = FillRequest.Parse(reader, spec, pointer + "/fill", FillUse.Line)?.Fill;
        }
        else if (color is not null)
        {
            fill = Fill.Solid(color);
        }

        LineDash? dash = value.TryGetProperty("dash", out JsonElement pattern) ? DashOf(reader, pattern, pointer + "/dash") : null;
        LineCap? cap = reader.Token(value, "cap", pointer, Caps, PsaCodes.SchemaViolation);
        CompoundLine? compound = reader.Token(value, "compound", pointer, Compounds, PsaCodes.SchemaViolation);
        PenAlignment? alignment = reader.Token(value, "alignment", pointer, PenAlignments, PsaCodes.SchemaViolation);
        int? join = reader.Token(value, "join", pointer, s_joins, PsaCodes.SchemaViolation);
        double? limit = reader.Number(value, "miterLimit", pointer, 1, 20_000, PsaCodes.ValueOutOfRange);
        if (limit is not null && join is 0 or 1)
        {
            reader.Violation(pointer + "/miterLimit", "miterLimit goes with join miter.", ["join miter"], null, "Set join to miter, or leave miterLimit out.");
        }

        LineJoin? joined = join switch
        {
            0 => new RoundJoin(),
            1 => new BevelJoin(),
            _ when join is 2 || limit is not null => new MiterJoin(limit is { } number ? new Ratio((int)Math.Round(number * Ratio.UnitsPerWhole)) : null),
            _ => null,
        };
        (LineEndType? Type, LineEndSize? Width, LineEndSize? Length)? head = End(reader, value, "head", pointer);
        (LineEndType? Type, LineEndSize? Width, LineEndSize? Length)? tail = End(reader, value, "tail", pointer);
        LineSketchType? sketch = reader.Token(value, "sketch", pointer, Sketches, PsaCodes.SchemaViolation);
        if (reader.Context.Errors.Count != errors)
        {
            return null;
        }

        if (value.GetPropertyCount() == 0)
        {
            reader.Violation(pointer, "The line has no member.", ["width", "color", "dash"], "an empty object", "Give at least one member to change.");
            return null;
        }

        return new LineRequest(declared =>
        {
            LineProperties line = declared ?? new LineProperties();
            return line with
            {
                Width = width ?? line.Width,
                Fill = fill ?? line.Fill,
                Dash = dash ?? line.Dash,
                Cap = cap ?? line.Cap,
                Compound = compound ?? line.Compound,
                Alignment = alignment ?? line.Alignment,
                Join = joined ?? line.Join,
                Head = Apply(line.Head, head),
                Tail = Apply(line.Tail, tail),
                Sketch = sketch is { } type ? new LineSketch(type, line.Sketch?.Seed) : line.Sketch,
            };
        });
    }

    private static LineEnd? Apply(LineEnd? declared, (LineEndType? Type, LineEndSize? Width, LineEndSize? Length)? change)
    {
        return change is { } end
            ? new LineEnd(end.Type ?? declared?.Type ?? LineEndType.None, end.Width ?? declared?.Width, end.Length ?? declared?.Length)
            : declared;
    }

    private static (LineEndType? Type, LineEndSize? Width, LineEndSize? Length)? End(SpecReader reader, JsonElement line, string name, string pointer)
    {
        if (!line.TryGetProperty(name, out JsonElement value) || !reader.Object(value, pointer + "/" + name, "type", "width", "length"))
        {
            return null;
        }

        string at = pointer + "/" + name;
        return (
            reader.Token(value, "type", at, EndTypes, PsaCodes.SchemaViolation),
            reader.Token(value, "width", at, EndSizes, PsaCodes.SchemaViolation),
            reader.Token(value, "length", at, EndSizes, PsaCodes.SchemaViolation));
    }

    private static LineDash? DashOf(SpecReader reader, JsonElement value, string pointer)
    {
        const string Hint = "Use a preset such as dash, sysDot or lgDashDot, or an array of positive dash and space lengths in multiples of the width, such as [4, 2].";
        if (value.ValueKind == JsonValueKind.String)
        {
            return reader.TokenOf(value.GetString()!, pointer, Dashes, "PSA1006") is { } preset ? LineDash.Preset(preset) : null;
        }

        if (value.ValueKind == JsonValueKind.Array && value.GetArrayLength() is > 0 and <= 64 && value.GetArrayLength() % 2 == 0)
        {
            var stops = new List<DashStop>();
            var lengths = new List<double>();
            foreach (JsonElement item in value.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Number || item.GetDouble() is not (> 0 and <= 20_000))
                {
                    reader.Error("PSA1006", pointer, "A custom dash has positive lengths.", ["numbers above 0"], item.GetRawText(), Hint);
                    return null;
                }

                lengths.Add(item.GetDouble());
            }

            for (int i = 0; i < lengths.Count; i += 2)
            {
                stops.Add(new DashStop(
                    new Ratio((int)Math.Round(lengths[i] * Ratio.UnitsPerWhole)),
                    new Ratio((int)Math.Round(lengths[i + 1] * Ratio.UnitsPerWhole))));
            }

            return LineDash.Custom(stops);
        }

        reader.Error("PSA1006", pointer, "The dash is neither a preset nor pairs of lengths.", ["a preset name", "[dash, space, ...]"], value.GetRawText(), Hint);
        return null;
    }
}
