// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Schemas;

/// <summary>
/// The primitives schema (T04.10.05, FR-CORE-320, FR-CORE-321): 200 valid and 200 invalid literals against its <c>$defs</c>, and that the schema, the
/// parsers of the operations and the converters of the types say the same of each.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-320")]
[Requirement("FR-CORE-321")]
[Requirement("IR-CORE-005")]
public sealed partial class PrimitivesSchemaTests
{
    private static readonly string[] s_definitions = ["length", "angle", "ratio", "color", "colorTransform"];
    private static readonly string[] s_unitTransforms = ["tint", "shade", "alpha"];
    private static readonly string[] s_angleTransforms = ["hue", "hueOff"];
    private static readonly string[] s_emptyTransforms = ["comp", "inv", "gray", "gamma", "invGamma"];

    [TestMethod]
    public void TheSchema_IsPublishedWithItsDefinitions()
    {
        JsonElement schema = Schema();

        Assert.AreEqual("https://schemas.powersharp.dev/agent/primitives/1.0/primitives.schema.json", schema.GetProperty("$id").GetString());
        CollectionAssert.AreEquivalent(s_definitions, schema.GetProperty("$defs").EnumerateObject().Select(static def => def.Name).ToArray());
        CollectionAssert.Contains(AgentSchemas.Names.ToArray(), "primitives");
    }

    [TestMethod]
    public void TheNames_AreThoseOfTheParser()
    {
        JsonElement defs = Schema().GetProperty("$defs");
        string[][] lists = [.. defs.GetProperty("color").GetProperty("anyOf").EnumerateArray()
            .Where(static form => form.TryGetProperty("enum", out _))
            .Select(static form => form.GetProperty("enum").EnumerateArray().Select(static name => name.GetString()!).ToArray())];

        Assert.HasCount(3, lists);
        CollectionAssert.AreEqual(ColorLiteralParser.ThemeNames.ToArray(), lists[0]);
        CollectionAssert.AreEqual(ColorLiteralParser.PresetNames.ToArray(), lists[1]);
        CollectionAssert.AreEqual(ColorLiteralParser.SystemNames.Select(static name => "sys:" + name).ToArray(), lists[2]);
        CollectionAssert.AreEquivalent(
            Enum.GetValues<ColorTransformKind>().Select(static kind => new ColorTransform(kind, 0).ElementName).ToArray(),
            defs.GetProperty("colorTransform").GetProperty("properties").EnumerateObject().Select(static member => member.Name).ToArray());
    }

    [TestMethod]
    public void EveryValidLiteral_IsAcceptedByTheSchemaTheParserAndTheConverter()
    {
        Literal[] literals = [.. Valid()];

        Assert.IsGreaterThanOrEqualTo(200, literals.Select(static literal => literal.Json).Distinct(StringComparer.Ordinal).Count());
        AssertEach(literals, valid: true);
    }

    [TestMethod]
    public void EveryInvalidLiteral_IsRejectedByTheSchemaTheParserAndTheConverter()
    {
        Literal[] literals = [.. Invalid()];

        Assert.IsGreaterThanOrEqualTo(200, literals.Select(static literal => literal.Definition + literal.Json).Distinct(StringComparer.Ordinal).Count());
        AssertEach(literals, valid: false);
    }

    [TestMethod]
    public void WhatAConverterWrites_IsValid()
    {
        Dictionary<string, JsonSchemaValidator> validators = Validators();
        List<string> failures = [];
        foreach (Literal literal in Valid())
        {
            string written = literal.Definition switch
            {
                "length" => JsonSerializer.Serialize(JsonSerializer.Deserialize(literal.Json, PrimitivesContext.Default.Length), PrimitivesContext.Default.Length),
                "angle" => JsonSerializer.Serialize(JsonSerializer.Deserialize(literal.Json, PrimitivesContext.Default.Angle), PrimitivesContext.Default.Angle),
                "ratio" => JsonSerializer.Serialize(JsonSerializer.Deserialize(literal.Json, PrimitivesContext.Default.Ratio), PrimitivesContext.Default.Ratio),
                "color" => JsonSerializer.Serialize(JsonSerializer.Deserialize(literal.Json, PrimitivesContext.Default.ColorSpec)!, PrimitivesContext.Default.ColorSpec),
                _ => JsonSerializer.Serialize(JsonSerializer.Deserialize(literal.Json, PrimitivesContext.Default.ColorTransform), PrimitivesContext.Default.ColorTransform),
            };
            if (!validators[literal.Definition].Validate(JsonElement.Parse(written)).IsValid)
            {
                failures.Add(literal.Definition + " " + literal.Json + " is written as " + written);
            }
        }

        Assert.IsEmpty(failures, string.Join('\n', failures));
    }

    private static void AssertEach(Literal[] literals, bool valid)
    {
        Dictionary<string, JsonSchemaValidator> validators = Validators();
        List<string> failures = [];
        foreach (Literal literal in literals)
        {
            var value = JsonElement.Parse(literal.Json);
            (string Who, bool Accepts)[] answers =
            [
                ("the schema", validators[literal.Definition].Validate(value).IsValid),
                ("the parser of the operations", OperationsAccept(literal.Definition, value)),
                ("the converter", ConverterAccepts(literal.Definition, literal.Json)),
            ];
            failures.AddRange(answers.Where(answer => answer.Accepts != valid).Select(answer => answer.Who + (valid ? " rejects " : " accepts ") + literal.Definition + " " + literal.Json));
        }

        Assert.IsEmpty(failures, string.Join('\n', failures));
    }

    private static bool OperationsAccept(string definition, JsonElement value)
    {
        return definition switch
        {
            "length" => UnitLiterals.TryReadLength(value, ReferenceDimension.None, out _, out _),
            "angle" => UnitLiterals.TryReadAngle(value, out _, out _),
            "ratio" => UnitLiterals.TryReadRatio(value, "the ratio", int.MinValue, int.MaxValue, out _, out _),
            "color" => value.ValueKind switch
            {
                JsonValueKind.String => ColorLiteralParser.TryParse(value.GetString(), out _, out _),
                JsonValueKind.Object => ColorLiteralJson.TryParse(value, out _, out _),
                _ => false,
            },
            _ => ColorLiteralJson.TryParse(JsonElement.Parse("{\"scheme\":\"accent1\",\"transforms\":[" + value.GetRawText() + "]}"), out _, out _),
        };
    }

    private static bool ConverterAccepts(string definition, string json)
    {
        try
        {
            _ = definition switch
            {
                "length" => JsonSerializer.Deserialize(json, PrimitivesContext.Default.Length).ToString(),
                "angle" => JsonSerializer.Deserialize(json, PrimitivesContext.Default.Angle).ToString(),
                "ratio" => JsonSerializer.Deserialize(json, PrimitivesContext.Default.Ratio).ToString(),
                "color" => JsonSerializer.Deserialize(json, PrimitivesContext.Default.ColorSpec)?.ToString() ?? throw new JsonException("null"),
                _ => JsonSerializer.Deserialize(json, PrimitivesContext.Default.ColorTransform).ToString(),
            };
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static IEnumerable<Literal> Valid()
    {
        string[] numbers = ["0", "1", "72", "2.5", "-3", "+4", ".5", "12.", "-0.25"];
        foreach (string number in numbers)
        {
            foreach (string unit in new[] { "pt", "in", "cm", "mm", "pc", "px", "emu", " pt" })
            {
                yield return Text("length", number + unit);
            }

            foreach (string unit in new[] { "deg", "rad", "turn", " deg" })
            {
                yield return Text("angle", number + unit);
            }

            yield return Text("ratio", number + "%");
        }

        foreach (string json in new[] { "0", "914400", "-12700", "\"914400\"", "\"72PT\"", "\"1In\"" })
        {
            yield return new Literal("length", json);
        }

        foreach (string json in new[] { "0", "45", "-45.5", "359.99", "\"45\"", "\"30DEG\"" })
        {
            yield return new Literal("angle", json);
        }

        foreach (string json in new[] { "0", "0.75", "-0.5", "1.4" })
        {
            yield return new Literal("ratio", json);
        }

        string[] bases = ["#ABC", "#2F5597", "#2f559780", "accent1", "tx1", "hlink", "red", "cornflowerBlue", "sys:windowText", "rgb(1 2 3)", "rgb(1, 2, 3)", "rgba(10% 20% 30% / 50%)", "hsl(210deg 100% 50%)", "hsla(210, 100%, 50%, 0.5)", "scrgb(10% -20% 130%)"];
        string[] calls = ["", " lumMod(75%)", " lumMod(75%) lumOff(25%)", " gray()", " hueOff(30deg) alpha(0.5)", " lighter(40%) comp() inv() gamma() invGamma()"];
        foreach (string color in bases)
        {
            foreach (string call in calls)
            {
                yield return Text("color", color + call);
            }
        }

        foreach (string color in new[] { "\"scheme\":\"accent1\"", "\"hex\":\"#2F5597\"", "\"hex\":\"2F5597\"", "\"preset\":\"red\"", "\"system\":\"windowText\"", "\"system\":\"windowText\",\"lastColor\":\"#010203\"" })
        {
            yield return new Literal("color", "{" + color + "}");
            yield return new Literal("color", "{" + color + ",\"transforms\":[]}");
            yield return new Literal("color", "{" + color + ",\"transforms\":[{\"lumMod\":\"75%\"},{\"gray\":null},{\"hueOff\":-30},{\"alpha\":0.5}]}");
        }

        foreach (string name in Enum.GetValues<ColorTransformKind>().Select(static kind => new ColorTransform(kind, 0).ElementName))
        {
            if (s_emptyTransforms.Contains(name))
            {
                yield return new Literal("colorTransform", "{\"" + name + "\":null}");
                continue;
            }

            foreach (string value in s_angleTransforms.Contains(name) ? new[] { "0", "30", "\"30deg\"" } : ["0", "1", "0.5", "\"50%\"", "\"100%\""])
            {
                yield return new Literal("colorTransform", "{\"" + name + "\":" + value + "}");
            }
        }
    }

    private static IEnumerable<Literal> Invalid()
    {
        string[] wrongTypes = ["true", "false", "null", "[]", "[1]", "{}"];
        foreach (string definition in s_definitions)
        {
            foreach (string json in definition is "color" or "colorTransform" ? [.. wrongTypes, "1", "0.5"] : wrongTypes)
            {
                yield return new Literal(definition, json);
            }
        }

        string[] texts = ["", " ", "pt", "deg", "%", "+", "-", ".", "1,5pt", "1,5deg", "1,5%", "1e3pt", "1e3deg", "1e3%", "5 parsecs", "5degrees", "5 %", "5 percent", "--1pt", "--1deg", "--1%", "1pt2", "1deg2", "1%2", "0x10", "#", "\u0661pt", "NaN", "Infinity", "1 2 pt"];
        foreach (string text in texts)
        {
            yield return Text("length", text);
            yield return Text("angle", text);
            yield return Text("ratio", text);
        }

        foreach (string text in new[] { "45deg", "1.5", "+5" })
        {
            yield return Text("length", text);
        }

        yield return new Literal("length", "1.5");
        yield return new Literal("length", "\"" + new string('1', 1100) + "pt\"");
        foreach (string text in new[] { "72pt", "50%", "+5", "5." })
        {
            yield return Text("angle", text);
        }

        foreach (string text in new[] { "75", "0.75", "72pt" })
        {
            yield return Text("ratio", text);
        }

        string[] colors =
        [
            "", " ", "#", "#12", "#1234", "#12345", "#1234567", "#GGG", "2F5597", "accent7", "accent", "reddish", "sys:", "sys:nothing", "windowText", "rgb()", "rgb(1 2)", "rgb(1 2 3", "rgb(256 0 0)", "rgb(-1 0 0)", "rgb(1 2 3 4)",
            "rgb(1 2 3 / 150%)", "hsl(1 2 3)", "hsl(210 120% 50%)", "scrgb(1 2 3)", "cmyk(1 2 3 4)", "accent1 lumMod", "accent1 lumMod()", "accent1 lumMod(75%", "accent1 lumMod(abc)", "accent1 glow(75%)",
            "accent1 tint(150%)", "accent1 tint(-5%)", "accent1 alphaMod(-5%)", "accent1 gray(5%)", "accent1 red", "accent1 lumMod(75%) x", "lumMod(75%)", "accent1 hueOff(5pt)", "accent1,red", "red;", "none", "inherit", "var(--x)",
            "accent1 alphaOff(101%)", "accent1 lumMod(7 5%)",
        ];
        foreach (string text in colors)
        {
            yield return Text("color", text);
        }

        string[] objects =
        [
            """{"scheme":"accent9"}""", """{"scheme":5}""", """{"hex":"#12"}""", """{"hex":"red"}""", """{"preset":"accent1"}""", """{"system":"red"}""", """{"scheme":"accent1","hex":"#112233"}""", """{"transforms":[]}""",
            """{"scheme":"accent1","lastColor":"#112233"}""", """{"system":"windowText","lastColor":"x"}""", """{"scheme":"accent1","transforms":{}}""", """{"scheme":"accent1","transforms":["gray"]}""", """{"scheme":"accent1","transforms":[{}]}""",
            """{"scheme":"accent1","transforms":[{"gray":1}]}""", """{"scheme":"accent1","transforms":[{"lumMod":"75%","gray":null}]}""", """{"scheme":"accent1","other":1}""", """{"color":"accent1"}""", """{"hex":"#11223344"}""",
        ];
        foreach (string json in objects)
        {
            yield return new Literal("color", json);
        }

        foreach (string name in s_unitTransforms)
        {
            foreach (string value in new[] { "1.5", "-0.5", "\"150%\"", "\"-5%\"", "\"75\"", "null", "true" })
            {
                yield return new Literal("colorTransform", "{\"" + name + "\":" + value + "}");
            }
        }

        foreach (string json in new[] { """{"glow":"5%"}""", """{"lumMod":"75%","lumOff":"5%"}""", """{"hue":360}""", """{"hue":-1}""", """{"hue":"50%"}""", """{"gray":0}""", """{"comp":"5%"}""", """{"lumMod":"30deg"}""", "\"gray\"" })
        {
            yield return new Literal("colorTransform", json);
        }
    }

    private static Literal Text(string definition, string text)
    {
        return new Literal(definition, "\"" + text + "\"");
    }

    private static JsonElement Schema()
    {
        Assert.IsTrue(AgentSchemas.TryGetText("primitives", out string? text));
        return JsonElement.Parse(text);
    }

    private static Dictionary<string, JsonSchemaValidator> Validators()
    {
        JsonElement defs = Schema().GetProperty("$defs");
        return defs.EnumerateObject().ToDictionary(
            static def => def.Name,
            def => JsonSchemaValidator.Create(JsonElement.Parse("{\"$ref\":\"#/$defs/" + def.Name + "\",\"$defs\":" + defs.GetRawText() + "}")),
            StringComparer.Ordinal);
    }

    private readonly record struct Literal(string Definition, string Json);

    [JsonSerializable(typeof(Length))]
    [JsonSerializable(typeof(Angle))]
    [JsonSerializable(typeof(Ratio))]
    [JsonSerializable(typeof(ColorSpec))]
    [JsonSerializable(typeof(ColorTransform))]
    private sealed partial class PrimitivesContext : JsonSerializerContext;
}
