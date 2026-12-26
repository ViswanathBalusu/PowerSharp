// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>
/// The color value of operation JSON (T10.16.01, FR-FMT-401, spec 10 section 12.3): hex, theme slot, preset name and object forms parse to a
/// <see cref="ColorSpec"/> through the source-generated converter; a failure of a string has the shared literal code (PSA0404, PSA0405, PSA0409, PSA0410), a rejected object has <c>PSA1001</c>, a fraction has <c>PSA0403</c> or <c>PSA0407</c>; all name the JSON path, list the nearest
/// slot and preset names and say what is allowed.
/// </summary>
/// <remarks>
/// Expected numbers are computed by hand: a fraction is 100,000 units (0.75 is 75,000); an alpha byte b is round(b × 100,000 / 255) units
/// (0x80 is 128, so 50,196); a hue of 210 degrees is 210 × 60,000 = 12,600,000 units.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-401")]
[Requirement("FR-AIX-211")]
public sealed class ColorValueJsonTests
{
    private static readonly OperationRegistry s_registry = new OperationRegistryBuilder().Add(new PlaceModule()).Build();

    // ------------------------------------------------------------------ strings

    [TestMethod]
    [DataRow("#4472C4", 0x44, 0x72, 0xC4)]
    [DataRow("#4472c4", 0x44, 0x72, 0xC4)]
    [DataRow("#abc", 0xAA, 0xBB, 0xCC)]
    [DataRow("#000", 0, 0, 0)]
    [DataRow("#FFFFFFFF", 0xFF, 0xFF, 0xFF)]
    public void Read_HexString_IsAnSrgbColor(string text, int r, int g, int b)
    {
        ColorSpec color = Read(JsonSerializer.Serialize(text));

        Assert.AreEqual(ColorKind.Srgb, color.Kind);
        Assert.AreEqual(new Rgb24((byte)r, (byte)g, (byte)b), color.Srgb);
        Assert.IsEmpty(color.Transforms);
    }

    [TestMethod]
    public void Read_HexWithAlphaDigits_AddsAnAlphaTransform()
    {
        ColorSpec color = Read("\"#4472C480\"");

        Assert.AreEqual(new Rgb24(0x44, 0x72, 0xC4), color.Srgb);
        Assert.HasCount(1, color.Transforms);
        Assert.AreEqual(ColorTransformKind.Alpha, color.Transforms[0].Kind);
        Assert.AreEqual(50_196, color.Transforms[0].Value, "0x80 = 128; 128 / 255 of 100,000 units, rounded");
    }

    [TestMethod]
    [DataRow("accent1", SchemeColor.Accent1)]
    [DataRow("accent6", SchemeColor.Accent6)]
    [DataRow("ACCENT1", SchemeColor.Accent1)]
    [DataRow("Accent 2", SchemeColor.Accent2)]
    [DataRow("tx1", SchemeColor.Text1)]
    [DataRow("text1", SchemeColor.Text1)]
    [DataRow("tx2", SchemeColor.Text2)]
    [DataRow("bg1", SchemeColor.Background1)]
    [DataRow("background2", SchemeColor.Background2)]
    [DataRow("dk1", SchemeColor.Dark1)]
    [DataRow("lt2", SchemeColor.Light2)]
    [DataRow("dark2", SchemeColor.Dark2)]
    [DataRow("hlink", SchemeColor.Hyperlink)]
    [DataRow("hyperlink", SchemeColor.Hyperlink)]
    [DataRow("folHlink", SchemeColor.FollowedHyperlink)]
    [DataRow("followed-hyperlink", SchemeColor.FollowedHyperlink)]
    [DataRow("phClr", SchemeColor.PlaceholderColor)]
    public void Read_ThemeSlotName_IsASchemeColor(string text, SchemeColor slot)
    {
        ColorSpec color = Read(JsonSerializer.Serialize(text));

        Assert.AreEqual(ColorKind.Scheme, color.Kind);
        Assert.AreEqual(slot, color.Scheme);
    }

    [TestMethod]
    [DataRow("steelBlue", PresetColor.SteelBlue)]
    [DataRow("STEELBLUE", PresetColor.SteelBlue)]
    [DataRow("steel blue", PresetColor.SteelBlue)]
    [DataRow("steel_blue", PresetColor.SteelBlue)]
    [DataRow("darkBlue", PresetColor.DarkBlue)]
    [DataRow("dkBlue", PresetColor.DkBlue)]
    public void Read_PresetColorName_IsAPresetColor(string text, PresetColor expected)
    {
        ColorSpec color = Read(JsonSerializer.Serialize(text));

        Assert.AreEqual(ColorKind.Preset, color.Kind);
        Assert.AreEqual(expected, color.Preset);
    }

    [TestMethod]
    [DataRow("sys:windowText", SystemColor.WindowText)]
    [DataRow("SYS:WINDOWTEXT", SystemColor.WindowText)]
    [DataRow("sys:window", SystemColor.Window)]
    [DataRow("sys:3dDkShadow", SystemColor.ThreeDDarkShadow)]
    public void Read_SysPrefix_IsASystemColor(string text, SystemColor expected)
    {
        ColorSpec color = Read(JsonSerializer.Serialize(text));

        Assert.AreEqual(ColorKind.System, color.Kind);
        Assert.AreEqual(expected, color.System);
    }

    // ------------------------------------------------------------------ objects

    [TestMethod]
    public void Read_ThemeObject_AppliesTheAdjustmentsInTheFixedOrder()
    {
        ColorSpec fixedOrder = Read("{\"theme\":\"accent1\",\"lumMod\":0.75,\"lumOff\":0.25}");
        ColorSpec otherOrder = Read("{\"lumOff\":\"25%\",\"lumMod\":\"75%\",\"theme\":\"accent1\"}");

        Assert.AreEqual(SchemeColor.Accent1, fixedOrder.Scheme);
        Assert.AreEqual(
            "LuminanceModulation=75000,LuminanceOffset=25000",
            string.Join(",", fixedOrder.Transforms.Select(static t => t.Kind + "=" + t.Value.ToString(CultureInfo.InvariantCulture))));
        Assert.AreEqual(fixedOrder, otherOrder, "the order of the members does not matter");
    }

    [TestMethod]
    public void Read_ThemeObjectWithEveryAdjustment_KeepsTheOrderLumModLumOffTintShadeSatModAlpha()
    {
        ColorSpec color = Read("{\"alpha\":0.5,\"satMod\":1.2,\"shade\":0.9,\"tint\":0.4,\"lumOff\":-0.1,\"lumMod\":0.8,\"theme\":\"tx1\"}");

        Assert.AreEqual(SchemeColor.Text1, color.Scheme);
        Assert.AreEqual(
            "LuminanceModulation=80000,LuminanceOffset=-10000,Tint=40000,Shade=90000,SaturationModulation=120000,Alpha=50000",
            string.Join(",", color.Transforms.Select(static t => t.Kind + "=" + t.Value.ToString(CultureInfo.InvariantCulture))));
    }

    [TestMethod]
    public void Read_RgbSystemAndHslObjects()
    {
        ColorSpec rgb = Read("{\"rgb\":\"#4472C4\",\"alpha\":0.5}");
        ColorSpec rgbBare = Read("{\"rgb\":\"4472c4\"}");
        ColorSpec system = Read("{\"system\":\"windowText\"}");
        ColorSpec systemPrefixed = Read("{\"system\":\"sys:windowText\"}");
        ColorSpec hsl = Read("{\"hsl\":[210,0.5,0.4],\"alpha\":\"25%\"}");

        Assert.AreEqual(new Rgb24(0x44, 0x72, 0xC4), rgb.Srgb);
        Assert.AreEqual(50_000, rgb.Transforms.Single().Value);
        Assert.AreEqual(rgb.Srgb, rgbBare.Srgb);
        Assert.AreEqual(SystemColor.WindowText, system.System);
        Assert.AreEqual(system, systemPrefixed);
        Assert.AreEqual(ColorKind.Hsl, hsl.Kind);
        Assert.AreEqual(12_600_000, hsl.Hsl.Hue.Units);
        Assert.AreEqual(50_000, hsl.Hsl.Saturation.Units);
        Assert.AreEqual(40_000, hsl.Hsl.Luminance.Units);
        Assert.AreEqual(25_000, hsl.Transforms.Single().Value);
    }

    [TestMethod]
    public void Read_HslHueOutsideACircle_IsWrapped()
    {
        Assert.AreEqual(Read("{\"hsl\":[30,0.5,0.5]}").Hsl.Hue, Read("{\"hsl\":[390,0.5,0.5]}").Hsl.Hue);
        Assert.AreEqual(Read("{\"hsl\":[330,0.5,0.5]}").Hsl.Hue, Read("{\"hsl\":[-30,0.5,0.5]}").Hsl.Hue);
    }

    // ------------------------------------------------------------------ writing

    [TestMethod]
    [DataRow("\"#4472C4\"")]
    [DataRow("\"accent1\"")]
    [DataRow("\"tx1\"")]
    [DataRow("\"steelBlue\"")]
    [DataRow("\"dkBlue\"")]
    [DataRow("\"sys:windowText\"")]
    public void Write_PlainColor_IsTheCanonicalString(string json)
    {
        Assert.AreEqual(json, JsonSerializer.Serialize(ReadValue(json), PlaceJsonContext.Default.ColorValueJson));
    }

    [TestMethod]
    [DataRow("{\"theme\":\"accent1\",\"lumMod\":0.75,\"lumOff\":0.25}")]
    [DataRow("{\"theme\":\"tx2\",\"tint\":0.4,\"shade\":0.9,\"satMod\":1.2,\"alpha\":0.5}")]
    [DataRow("{\"rgb\":\"#4472C4\",\"alpha\":0.5}")]
    [DataRow("{\"hsl\":[210,0.5,0.4],\"alpha\":0.25}")]
    [DataRow("{\"hsl\":[210,0.5,0.4]}")]
    public void Write_ColorWithAdjustments_IsTheObjectFormAndRoundTrips(string json)
    {
        ColorValueJson value = ReadValue(json);

        string written = JsonSerializer.Serialize(value, PlaceJsonContext.Default.ColorValueJson);

        Assert.AreEqual(json, written);
        Assert.AreEqual(value, ReadValue(written));
    }

    [TestMethod]
    public void Write_HexWithAlphaDigits_BecomesTheRgbAlphaObject()
    {
        Assert.AreEqual(
            "{\"rgb\":\"#4472C4\",\"alpha\":0.50196}",
            JsonSerializer.Serialize(ReadValue("\"#4472C480\""), PlaceJsonContext.Default.ColorValueJson));
    }

    [TestMethod]
    public void Write_ColorThatTheObjectCannotSay_IsTheCanonicalStringAndReadsBack()
    {
        ColorSpec preset = ColorSpec.FromPreset(PresetColor.SteelBlue).AddTransform(ColorTransform.Alpha(new Ratio(50_000)));

        string json = JsonSerializer.Serialize(ColorValueJson.FromColor(preset), PlaceJsonContext.Default.ColorValueJson);

        Assert.AreEqual("\"steelBlue alpha(50%)\"", json);
        Assert.AreEqual(preset, ReadValue(json).Color);
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(ColorValueJson.FromColor(ColorSpec.FromUnknown("Accent1")), PlaceJsonContext.Default.ColorValueJson));
    }

    // ------------------------------------------------------------------ errors: code, path, nearest names, what is allowed

    [TestMethod]
    [DataRow("\"\"", "/ops/0/color", "PSA0404")]
    [DataRow("\"#12\"", "/ops/0/color", "PSA0404")]
    [DataRow("\"#12345\"", "/ops/0/color", "PSA0404")]
    [DataRow("\"#GGGGGG\"", "/ops/0/color", "PSA0404")]
    [DataRow("\"notacolor\"", "/ops/0/color", "PSA0405")]
    [DataRow("\"sys:nothing\"", "/ops/0/color", "PSA0405")]
    [DataRow("\"rgb(1, 2)\"", "/ops/0/color", "PSA0404")]
    [DataRow("\"accent1 lumMod(seventy)\"", "/ops/0/color", "PSA0409")]
    [DataRow("\"accent1 alpha(150%)\"", "/ops/0/color", "PSA0407")]
    [DataRow("\"foo(1)\"", "/ops/0/color", "PSA0409")]
    [DataRow("\"lighter(10%)\"", "/ops/0/color", "PSA0404")]
    [DataRow("7", "/ops/0/color", "PSA0404")]
    [DataRow("true", "/ops/0/color", "PSA0404")]
    [DataRow("[1,2,3]", "/ops/0/color", "PSA0404")]
    [DataRow("{}", "/ops/0/color", "PSA1001")]
    [DataRow("{\"alpha\":0.5}", "/ops/0/color", "PSA1001")]
    [DataRow("{\"theme\":\"accent1\",\"rgb\":\"#000000\"}", "/ops/0/color/rgb", "PSA1001")]
    [DataRow("{\"theme\":\"accent9\"}", "/ops/0/color/theme", "PSA0405")]
    [DataRow("{\"theme\":1}", "/ops/0/color/theme", "PSA1001")]
    [DataRow("{\"rgb\":\"#12\"}", "/ops/0/color/rgb", "PSA0404")]
    [DataRow("{\"system\":\"nothing\"}", "/ops/0/color/system", "PSA0405")]
    [DataRow("{\"theme\":\"accent1\",\"alpha\":2}", "/ops/0/color/alpha", "PSA0403")]
    [DataRow("{\"theme\":\"accent1\",\"alpha\":\"lots\"}", "/ops/0/color/alpha", "PSA0403")]
    [DataRow("{\"theme\":\"accent1\",\"lumOff\":1.5}", "/ops/0/color/lumOff", "PSA0407")]
    [DataRow("{\"theme\":\"accent1\",\"lumMod\":-1}", "/ops/0/color/lumMod", "PSA0407")]
    [DataRow("{\"theme\":\"accent1\",\"tint\":null}", "/ops/0/color/tint", "PSA0403")]
    [DataRow("{\"rgb\":\"#000000\",\"lumMod\":0.5}", "/ops/0/color/lumMod", "PSA1001")]
    [DataRow("{\"system\":\"windowText\",\"alpha\":0.5}", "/ops/0/color/alpha", "PSA1001")]
    [DataRow("{\"theme\":\"accent1\",\"colour\":1}", "/ops/0/color/colour", "PSA1001")]
    [DataRow("{\"hsl\":[1,2]}", "/ops/0/color/hsl", "PSA1001")]
    [DataRow("{\"hsl\":[\"x\",0.5,0.5]}", "/ops/0/color/hsl/0", "PSA1001")]
    [DataRow("{\"hsl\":[10,1.5,0.5]}", "/ops/0/color/hsl/1", "PSA0403")]
    [DataRow("{\"hsl\":[10,0.5,-0.5]}", "/ops/0/color/hsl/2", "PSA0407")]
    public void Read_InvalidColor_HasTheCodeOfItsKindAtTheOffendingPathWithWhatIsAllowed(string value, string jsonPath, string code)
    {
        RequestReadResult result = ReadRequest("{\"op\":\"place\",\"color\":" + value + ",\"bounds\":{\"x\":0,\"y\":0,\"width\":1,\"height\":1}}");

        Assert.IsFalse(result.Succeeded);
        RequestError error = result.Errors.Single();
        Assert.AreEqual(code, error.Code, error.Message);
        Assert.AreEqual(jsonPath, error.JsonPointer, error.Message);
        StringAssert.Contains(error.Message, jsonPath, "the message names the JSON path");
        Assert.IsTrue(error.Message.StartsWith(PsaCodes.Get(code).MessageTemplate, StringComparison.Ordinal));
        Assert.IsGreaterThan(0, error.Expected.Count, "what is allowed is listed: " + error.Message);
        Assert.IsFalse(string.IsNullOrWhiteSpace(error.Hint));
        Assert.AreEqual(error.Hint, OpError.From(error).Hint);
    }

    [TestMethod]
    public void Read_MisspelledSlot_ListsTheNearestSlotAndTheSlotNames()
    {
        RequestError error = ReadRequest("{\"op\":\"place\",\"color\":\"acent1\",\"bounds\":{\"x\":0,\"y\":0,\"width\":1,\"height\":1}}").Errors.Single();

        Assert.AreEqual("accent1", error.Expected[0], "the nearest name comes first");
        Assert.IsLessThanOrEqualTo(3, error.Expected.Count);
        StringAssert.Contains(error.Message, "'accent1'");
        StringAssert.Contains(error.Hint, "accent1 to accent6");
        StringAssert.Contains(error.Hint, "folHlink");
        Assert.AreEqual("acent1", error.Found);
    }

    [TestMethod]
    public void Read_MisspelledPreset_ListsTheNearestPresetNames()
    {
        RequestError error = ReadRequest("{\"op\":\"place\",\"color\":\"steelblu\",\"bounds\":{\"x\":0,\"y\":0,\"width\":1,\"height\":1}}").Errors.Single();

        CollectionAssert.Contains(error.Expected.ToArray(), "steelBlue");
        StringAssert.Contains(error.Hint, "steelBlue");
    }

    [TestMethod]
    public void Read_AFunctionStyleColorWithAMissingComponent_NamesTheForms()
    {
        RequestError error = ReadRequest("{\"op\":\"place\",\"color\":\"rgb(1, 2)\",\"bounds\":{\"x\":0,\"y\":0,\"width\":1,\"height\":1}}").Errors.Single();

        StringAssert.Contains(error.Message, "rgb(1, 2)");
        StringAssert.Contains(error.Hint, "#RRGGBB");
    }

    [TestMethod]
    public void Read_OutOfRangeFraction_SuggestsThePercentFormWhenItLooksLikeOne()
    {
        RequestError error = ReadRequest("{\"op\":\"place\",\"color\":{\"theme\":\"accent1\",\"tint\":50},\"bounds\":{\"x\":0,\"y\":0,\"width\":1,\"height\":1}}").Errors.Single();

        Assert.AreEqual("/ops/0/color/tint", error.JsonPointer);
        StringAssert.Contains(error.Hint, "\"50%\"");
        StringAssert.Contains(error.Hint, "0.5");
        Assert.AreEqual("50", error.Found);
    }

    [TestMethod]
    public void Read_DuplicateMemberInAColorObject_IsRejectedAtTheMember()
    {
        JsonException exception = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize("{\"theme\":\"accent1\",\"alpha\":0.5,\"alpha\":0.6}", PlaceJsonContext.Default.ColorValueJson));

        StringAssert.Contains(exception.Message, PsaCodes.Get("PSA1001").MessageTemplate);
        StringAssert.Contains(exception.Message, "twice");
    }

    [TestMethod]
    public void Read_TooLongString_IsRejectedWithoutEchoingIt()
    {
        RequestError error = ReadRequest("{\"op\":\"place\",\"color\":\"" + new string('a', 2000) + "\",\"bounds\":{\"x\":0,\"y\":0,\"width\":1,\"height\":1}}").Errors.Single();

        Assert.AreEqual("PSA0410", error.Code);
        Assert.IsLessThan(900, error.Message.Length);
    }

    [TestMethod]
    public void Read_StringBeyondTheRawByteGuard_IsPsa0410()
    {
        RequestError error = ReadRequest("{\"op\":\"place\",\"color\":\"" + new string('a', 7000) + "\",\"bounds\":{\"x\":0,\"y\":0,\"width\":1,\"height\":1}}").Errors.Single();

        Assert.AreEqual("PSA0410", error.Code);
        Assert.AreEqual("/ops/0/color", error.JsonPointer);
    }

    [TestMethod]
    public void Read_BadStringInAnObjectMember_HasTheStringCodeAtTheMember()
    {
        RequestError hex = ReadRequest("{\"op\":\"place\",\"color\":{\"rgb\":\"#12\"},\"bounds\":{\"x\":0,\"y\":0,\"width\":1,\"height\":1}}").Errors.Single();
        RequestError name = ReadRequest("{\"op\":\"place\",\"color\":{\"theme\":\"acent1\",\"lumMod\":0.5},\"bounds\":{\"x\":0,\"y\":0,\"width\":1,\"height\":1}}").Errors.Single();

        Assert.AreEqual(("PSA0404", "/ops/0/color/rgb"), (hex.Code, hex.JsonPointer));
        Assert.AreEqual(("PSA0405", "/ops/0/color/theme"), (name.Code, name.JsonPointer));
        Assert.AreEqual("accent1", name.Expected[0]);
    }

    [TestMethod]
    public void Read_FractionAboveOneForAZeroToOneMember_IsPsa0403WithThePercentHint_AndOtherOutOfRangeIsPsa0407()
    {
        RequestError above = ReadRequest("{\"op\":\"place\",\"color\":{\"theme\":\"accent1\",\"alpha\":50},\"bounds\":{\"x\":0,\"y\":0,\"width\":1,\"height\":1}}").Errors.Single();
        RequestError below = ReadRequest("{\"op\":\"place\",\"color\":{\"theme\":\"accent1\",\"alpha\":-0.5},\"bounds\":{\"x\":0,\"y\":0,\"width\":1,\"height\":1}}").Errors.Single();
        RequestError modulation = ReadRequest("{\"op\":\"place\",\"color\":{\"theme\":\"accent1\",\"lumMod\":5000},\"bounds\":{\"x\":0,\"y\":0,\"width\":1,\"height\":1}}").Errors.Single();

        Assert.AreEqual("PSA0403", above.Code);
        StringAssert.Contains(above.Hint, "\"50%\"");
        Assert.AreEqual("PSA0407", below.Code);
        Assert.AreEqual("PSA0407", modulation.Code);
    }

    [TestMethod]
    public void Read_ColorOfAnOperation_ReachesTheOperationRecord()
    {
        RequestReadResult result = ReadRequest("{\"op\":\"place\",\"color\":{\"theme\":\"accent2\",\"lumMod\":0.5},\"bounds\":{\"x\":0,\"y\":0,\"width\":1,\"height\":1}}");

        Assert.IsTrue(result.Succeeded, string.Join("; ", result.Errors));
        var operation = (PlaceOperation)result.Request.Operations[0];
        Assert.AreEqual(SchemeColor.Accent2, operation.Color!.Color.Scheme);
        Assert.AreEqual(50_000, operation.Color.Color.Transforms.Single().Value);
        Assert.IsNull(operation.From);
    }

    // ------------------------------------------------------------------ the parser entry point and the schema

    [TestMethod]
    public void TryParse_StringForms()
    {
        Assert.IsTrue(ColorValueJson.TryParse("accent3", out ColorValueJson? slot));
        Assert.AreEqual(SchemeColor.Accent3, slot.Color.Scheme);
        Assert.AreEqual("accent3", slot.ToString());
        Assert.IsFalse(ColorValueJson.TryParse("nope", out ColorValueJson? none));
        Assert.IsNull(none);
        Assert.IsFalse(ColorValueJson.TryParse(null, out _));
    }

    [TestMethod]
    public void Schema_DefinesColorValueWithEveryAllowedString()
    {
        Assert.IsTrue(SchemaConstraints.Core.TryGetDefinition(typeof(ColorValueJson), out SharedSchemaDefinition? definition));
        Assert.AreEqual("colorValue", definition.Name);
        string schema = definition.Schema.GetRawText();
        foreach (string name in new[] { "accent1", "accent6", "dk1", "lt2", "tx1", "bg2", "hlink", "folHlink", "phClr", "steelBlue", "sys:windowText", "lumMod", "satMod", "#" })
        {
            StringAssert.Contains(schema, name);
        }

        Assert.IsGreaterThanOrEqualTo(190, definition.Schema.GetProperty("anyOf")[2].GetProperty("enum").GetArrayLength(), "the preset names of the schema are listed");
        foreach (JsonElement preset in definition.Schema.GetProperty("anyOf")[2].GetProperty("enum").EnumerateArray())
        {
            Assert.IsTrue(ColorValueJson.TryParse(preset.GetString(), out _), "every listed preset parses: " + preset.GetString());
        }

        foreach (JsonElement theme in definition.Schema.GetProperty("anyOf")[1].GetProperty("enum").EnumerateArray())
        {
            Assert.IsTrue(ColorValueJson.TryParse(theme.GetString(), out _), "every listed slot parses: " + theme.GetString());
        }

        foreach (JsonElement system in definition.Schema.GetProperty("anyOf")[3].GetProperty("enum").EnumerateArray())
        {
            Assert.IsTrue(ColorValueJson.TryParse(system.GetString(), out _), "every listed system color parses: " + system.GetString());
        }
    }

    [TestMethod]
    public void Schema_ValidatorAgreesWithTheConverter()
    {
        JsonSchemaValidator validator = ValidatorFor();
        string[] valid =
        [
            "\"#4472C4\"", "\"#abc\"", "\"#4472C480\"", "\"accent1\"", "\"tx1\"", "\"steelBlue\"", "\"sys:windowText\"",
            "{\"theme\":\"accent1\",\"lumMod\":0.75,\"lumOff\":0.25}", "{\"theme\":\"accent1\",\"alpha\":\"50%\"}", "{\"rgb\":\"#4472C4\",\"alpha\":0.5}",
            "{\"system\":\"windowText\"}", "{\"hsl\":[210,0.5,0.4],\"alpha\":0.5}",
        ];
        string[] invalid = ["\"#12\"", "\"nonsense\"", "\"sys:nothing\"", "7", "true", "null", "{}", "{\"theme\":\"accent1\",\"rgb\":\"#000000\"}", "{\"rgb\":\"#123\"}", "{\"theme\":\"accent9\"}", "{\"hsl\":[1,2]}", "{\"theme\":\"accent1\",\"alpha\":true}"];

        foreach (string json in valid)
        {
            Assert.IsTrue(validator.Validate(JsonElement.Parse(json)).IsValid, "schema: " + json);
            Assert.IsNotNull(ReadValue(json), "converter: " + json);
        }

        foreach (string json in invalid)
        {
            Assert.IsFalse(validator.Validate(JsonElement.Parse(json)).IsValid, "schema: " + json);
            if (json != "null")
            {
                _ = Assert.Throws<JsonException>(() => ReadValue(json), "converter: " + json);
            }
        }
    }

    [TestMethod]
    public void Culture_DoesNotChangeReadingOrWriting()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            foreach (string name in new[] { "de-DE", "fr-FR", "tr-TR", "ar-SA" })
            {
                try
                {
                    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
                }
                catch (CultureNotFoundException)
                {
                    continue;
                }

                string json = "{\"theme\":\"accent1\",\"lumMod\":0.75,\"alpha\":0.5}";
                Assert.AreEqual(json, JsonSerializer.Serialize(ReadValue(json), PlaceJsonContext.Default.ColorValueJson), name);
                Assert.AreEqual(SchemeColor.Accent1, Read("\"ACCENT1\"").Scheme, name);
                Assert.AreEqual(PresetColor.SteelBlue, Read("\"STEELBLUE\"").Preset, name + ": no Turkish dotless-i problems");
                Assert.AreEqual(SystemColor.WindowText, Read("\"SYS:WINDOWTEXT\"").System, name);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    // ------------------------------------------------------------------ helpers

    private static ColorValueJson ReadValue(string json)
    {
        return JsonSerializer.Deserialize(json, PlaceJsonContext.Default.ColorValueJson)!;
    }

    private static ColorSpec Read(string json)
    {
        return ReadValue(json).Color;
    }

    private static RequestReadResult ReadRequest(string operationJson)
    {
        return RequestReader.Read(Encoding.UTF8.GetBytes("{\"ops\":[" + operationJson + "]}"), s_registry);
    }

    private static JsonSchemaValidator ValidatorFor()
    {
        var builder = new StringBuilder("{ \"$defs\": {");
        bool first = true;
        foreach (SharedSchemaDefinition shared in SchemaConstraints.Core.Definitions)
        {
            builder.Append(first ? string.Empty : ",").Append('"').Append(shared.Name).Append("\":").Append(shared.Schema.GetRawText());
            first = false;
        }

        builder.Append("}, \"$ref\": \"#/$defs/colorValue\" }");
        return JsonSchemaValidator.Create(JsonElement.Parse(builder.ToString()));
    }
}
