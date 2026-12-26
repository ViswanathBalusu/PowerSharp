// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The shared schema definitions of the JSON values that operations use (spec 38 section 6.6, FR-AIX-211): <c>lengthValue</c>, <c>pointValue</c>,
/// <c>boundsValue</c> and <c>colorValue</c>. The schema export (<c>tools/PowerSharp.SchemaGen</c>) writes a reference to one of them wherever an
/// operation member has the CLR type (<see cref="LengthJson"/>, <see cref="PointJson"/>, <see cref="BoundsJson"/>, <see cref="ColorValueJson"/>),
/// so every operation says the same allowed strings and a model sees them in the schema before it sends a request.
/// </summary>
/// <remarks>
/// The <c>lengthValue</c> pattern and the lists of the <c>colorValue</c> names are built from the tables that the converters use (the units of
/// <see cref="LengthJson"/>, the theme slots and the preset and system color names of <see cref="ColorLiteralParser"/>), and a test checks that
/// each sample string the pattern accepts parses and each one it rejects does not.
/// </remarks>
internal static class OperationValueSchemas
{
    /// <summary>The ECMAScript pattern of a length string: a number with a unit, a percent, or a whole number of EMU; units in either case.</summary>
    internal const string LengthPattern =
        "^[+-]?(?:\\d+(?:\\.\\d*)?|\\.\\d+) ?(?:[eE][mM][uU]|[pP][tT]|[iI][nN]|[cC][mM]|[mM][mM]|[pP][cC]|[pP][xX])$"
        + "|^-?\\d+$"
        + "|^[+-]?(?:\\d+(?:\\.\\d*)?|\\.\\d+)%$";

    /// <summary>The ECMAScript pattern of a hex color string.</summary>
    internal const string HexColorPattern = "^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$";

    /// <summary>The ECMAScript pattern of a color string with function or transform calls, such as <c>accent1 lumMod(75%)</c>.</summary>
    internal const string ColorCallPattern = "^(?:[^()]*\\([^()]*\\))+\\s*$";

    private const string FractionDefinition =
        "{ \"anyOf\": [ { \"type\": \"number\" }, { \"type\": \"string\", \"pattern\": \"^[+-]?(?:\\\\d+(?:\\\\.\\\\d*)?|\\\\.\\\\d+)%$\" } ] }";

    private static readonly Lazy<SharedSchemaDefinition[]> s_definitions = new(Create);

    /// <summary>Gets the shared definitions, in the order of the dependencies: a definition comes after the ones it refers to.</summary>
    internal static IReadOnlyList<SharedSchemaDefinition> Definitions => s_definitions.Value;

    private static SharedSchemaDefinition[] Create()
    {
        string length = "{ \"type\": [\"integer\", \"string\"], \"maxLength\": 1024, \"pattern\": \"" + Escape(LengthPattern) + "\", "
            + "\"description\": \"A length. An integer is a count of EMU (914400 EMU are one inch). A string is a number with a unit, written as 72pt, 1in, 2.54cm, 10mm, 6pc, 96px or 914400emu, a whole number of EMU as text, or a percent such as 50%. A percent is a percent of the slide width for x and width and of the slide height for y and height, and is accepted only where the member says so. Results always report EMU integers.\" }";
        string point = """
            {
              "type": "object",
              "description": "A position on the slide: x is the horizontal and y the vertical position. A percent in x is a percent of the slide width and in y of the slide height.",
              "properties": {
                "x": { "$ref": "#/$defs/lengthValue" },
                "y": { "$ref": "#/$defs/lengthValue" }
              },
              "required": ["x", "y"],
              "additionalProperties": false
            }
            """;

        string bounds = """
            {
              "type": "object",
              "description": "A rectangle on the slide: x and y are the left and top edge. A percent in x and width is a percent of the slide width, in y and height of the slide height. The width and the height are not negative.",
              "properties": {
                "x": { "$ref": "#/$defs/lengthValue" },
                "y": { "$ref": "#/$defs/lengthValue" },
                "width": { "$ref": "#/$defs/lengthValue" },
                "height": { "$ref": "#/$defs/lengthValue" }
              },
              "required": ["x", "y", "width", "height"],
              "additionalProperties": false
            }
            """;

        return
        [
            new("lengthValue", typeof(LengthJson), length),
            new("pointValue", typeof(PointJson), point),
            new("boundsValue", typeof(BoundsJson), bounds),
            new("colorValue", typeof(ColorValueJson), ColorValue()),
        ];
    }

    private static string ColorValue()
    {
        var builder = new StringBuilder();
        _ = builder.Append("{ \"description\": \"A color: a hex string, a theme slot name, a preset color name, sys: and a system color name, rgb(), hsl() or scrgb(), each optionally followed by transforms such as lumMod(75%) or lighter(40%), or an object with one base color (theme, rgb, preset, system or hsl) and adjustments or a transforms array. Names are matched without regard to case. Fractions are numbers from 0 to 1 or percent strings such as 75%. Adjustments are applied in the order lumMod, lumOff, tint, shade, satMod, alpha.\", ");
        _ = builder.Append("\"anyOf\": [ ");
        _ = builder.Append("{ \"type\": \"string\", \"pattern\": \"").Append(Escape(HexColorPattern)).Append("\", \"description\": \"#RGB, #RRGGBB or #RRGGBBAA; the last two digits are an alpha.\" }, ");
        _ = builder.Append("{ \"type\": \"string\", \"description\": \"A theme slot.\", \"enum\": ").Append(Array(ColorLiteralParser.ThemeNames, string.Empty)).Append(" }, ");
        _ = builder.Append("{ \"type\": \"string\", \"description\": \"A preset color name.\", \"enum\": ").Append(Array(ColorLiteralParser.PresetNames, string.Empty)).Append(" }, ");
        _ = builder.Append("{ \"type\": \"string\", \"description\": \"A system color: sys: and the name.\", \"enum\": ").Append(Array(ColorLiteralParser.SystemNames, "sys:")).Append(" }, ");
        _ = builder.Append("{ \"type\": \"string\", \"maxLength\": 1024, \"pattern\": \"").Append(Escape(ColorCallPattern)).Append("\", \"description\": \"A color with functions or transforms, such as accent1 lumMod(75%) lumOff(10%) or rgb(68 114 196 / 50%).\" }, ");
        _ = builder.Append("{ \"type\": \"object\", \"description\": \"A base color with transforms in order.\", \"properties\": { \"scheme\": { \"type\": \"string\", \"enum\": ").Append(Array(ColorLiteralParser.ThemeNames, string.Empty)).Append(" }, \"theme\": { \"type\": \"string\", \"enum\": ").Append(Array(ColorLiteralParser.ThemeNames, string.Empty)).Append(" }, \"hex\": { \"type\": \"string\", \"pattern\": \"^#?[0-9a-fA-F]{6}$\" }, \"rgb\": { \"type\": \"string\", \"pattern\": \"^#?[0-9a-fA-F]{6}$\" }, \"preset\": { \"type\": \"string\" }, \"system\": { \"type\": \"string\" }, \"lastColor\": { \"type\": \"string\", \"pattern\": \"^#?[0-9a-fA-F]{6}$\" }, \"transforms\": { \"type\": \"array\", \"items\": { \"type\": \"object\", \"minProperties\": 1, \"maxProperties\": 1, \"additionalProperties\": { \"type\": [\"number\", \"string\", \"null\"] } } } }, \"oneOf\": [ { \"required\": [\"scheme\"] }, { \"required\": [\"theme\"] }, { \"required\": [\"hex\"] }, { \"required\": [\"rgb\"] }, { \"required\": [\"preset\"] }, { \"required\": [\"system\"] } ], \"additionalProperties\": false }, ");
        _ = builder.Append("{ \"type\": \"object\", \"description\": \"A theme slot with optional adjustments.\", \"properties\": { \"theme\": { \"type\": \"string\", \"enum\": ").Append(Array(ColorLiteralParser.ThemeNames, string.Empty)).Append(" }, ");
        foreach (string name in new[] { "lumMod", "lumOff", "tint", "shade", "satMod", "alpha" })
        {
            _ = builder.Append('"').Append(name).Append("\": ").Append(FractionDefinition).Append(", ");
        }

        builder.Length -= 2;
        _ = builder.Append(" }, \"required\": [\"theme\"], \"additionalProperties\": false }, ");
        _ = builder.Append("{ \"type\": \"object\", \"description\": \"An sRGB color with an optional alpha.\", \"properties\": { \"rgb\": { \"type\": \"string\", \"pattern\": \"^#?[0-9a-fA-F]{6}$\" }, \"alpha\": ").Append(FractionDefinition).Append(" }, \"required\": [\"rgb\"], \"additionalProperties\": false }, ");
        _ = builder.Append("{ \"type\": \"object\", \"description\": \"A system color.\", \"properties\": { \"system\": { \"type\": \"string\", \"enum\": ").Append(Array(ColorLiteralParser.SystemNames, string.Empty)).Append(" } }, \"required\": [\"system\"], \"additionalProperties\": false }, ");
        _ = builder.Append("{ \"type\": \"object\", \"description\": \"A color by hue, saturation and lightness, with an optional alpha.\", \"properties\": { \"hsl\": { \"type\": \"array\", \"description\": \"[hue in degrees, saturation 0 to 1, lightness 0 to 1]\", \"minItems\": 3, \"maxItems\": 3, \"items\": ").Append(FractionOrNumber()).Append(" }, \"alpha\": ").Append(FractionDefinition).Append(" }, \"required\": [\"hsl\"], \"additionalProperties\": false } ");
        _ = builder.Append("] }");
        return builder.ToString();
    }

    private static string FractionOrNumber()
    {
        return FractionDefinition;
    }

    private static string Array(IReadOnlyList<string> names, string prefix)
    {
        var builder = new StringBuilder("[");
        for (int i = 0; i < names.Count; i++)
        {
            _ = builder.Append(i == 0 ? string.Empty : ", ").Append('"').Append(prefix).Append(names[i]).Append('"');
        }

        return builder.Append(']').ToString();
    }

    private static string Escape(string text)
    {
        return JsonEncodedText.Encode(text, System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping).Value;
    }
}
