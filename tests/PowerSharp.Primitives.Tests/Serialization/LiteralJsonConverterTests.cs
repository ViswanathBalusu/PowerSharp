// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Serialization;

/// <summary>The JSON converters of lengths, angles, ratios, colors and color transforms, through a source-generated context (T04.10.05, IR-CORE-005).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-CORE-005")]
public sealed partial class LiteralJsonConverterTests
{
    [TestMethod]
    [DataRow("914400", 914_400L)]
    [DataRow("-1", -1L)]
    [DataRow("9223372036854775807", long.MaxValue)]
    [DataRow("\"72pt\"", 914_400L)]
    [DataRow("\" 2.54 cm \"", 914_400L)]
    [DataRow("\"\\u0031in\"", 914_400L)]
    public void Length_IsReadFromEachForm_AndWrittenInEmu(string json, long emu)
    {
        Length length = JsonSerializer.Deserialize(json, LiteralContext.Default.Length);

        Assert.AreEqual(emu, length.Emu);
        Assert.AreEqual(emu.ToString(System.Globalization.CultureInfo.InvariantCulture), JsonSerializer.Serialize(length, LiteralContext.Default.Length));
    }

    [TestMethod]
    [DataRow("30", 1_800_000, "30")]
    [DataRow("-45.5", -2_730_000, "-45.5")]
    [DataRow("\"0.25turn\"", 5_400_000, "90")]
    [DataRow("0.0000166", 1, "0.00002")]
    [DataRow("35791.39411", int.MaxValue, "35791.39412")]
    public void Angle_IsReadFromEachForm_AndWrittenInDegrees(string json, int units, string written)
    {
        Angle angle = JsonSerializer.Deserialize(json, LiteralContext.Default.Angle);

        Assert.AreEqual(units, angle.Units, 1);
        Assert.AreEqual(written, JsonSerializer.Serialize(new Angle(units), LiteralContext.Default.Angle));
    }

    [TestMethod]
    public void Angle_EveryUnitOfADegree_IsReadBackTheSame()
    {
        for (int i = 0; i <= 60_000; i++)
        {
            foreach (int units in (ReadOnlySpan<int>)[i, -i, int.MaxValue - i, int.MinValue + i])
            {
                string json = JsonSerializer.Serialize(new Angle(units), LiteralContext.Default.Angle);

                Assert.AreEqual(units, JsonSerializer.Deserialize(json, LiteralContext.Default.Angle).Units, json);
            }
        }
    }

    [TestMethod]
    [DataRow("0.75", 75_000, "\"75%\"")]
    [DataRow("-2", -200_000, "\"-200%\"")]
    [DataRow("\"33.333%\"", 33_333, "\"33.333%\"")]
    public void Ratio_IsReadFromEachForm_AndWrittenInPercent(string json, int units, string written)
    {
        Ratio ratio = JsonSerializer.Deserialize(json, LiteralContext.Default.Ratio);

        Assert.AreEqual(units, ratio.Units);
        Assert.AreEqual(written, JsonSerializer.Serialize(ratio, LiteralContext.Default.Ratio));
    }

    [TestMethod]
    [DataRow("\"#4472c4\"", "\"#4472C4\"")]
    [DataRow("\"Accent1  LUMMOD( 75% )\"", "\"accent1 lumMod(75%)\"")]
    [DataRow("""{ "scheme": "accent1", "transforms": [ { "lumMod": "75%" }, { "hueOff": 30 }, { "gray": null } ] }""", "\"accent1 lumMod(75%) hueOff(30deg) gray()\"")]
    [DataRow("""{ "transforms": [ { "alpha": 0.5 } ], "hex": "2F5597" }""", "\"#2F5597 alpha(50%)\"")]
    [DataRow("""{ "preset": "cornflowerBlue", "transforms": [] }""", "\"cornflowerBlue\"")]
    [DataRow("""{ "system": "windowText" }""", "\"sys:windowText\"")]
    [DataRow("""{ "system": "windowText", "lastColor": "#010203" }""", """{"system":"windowText","lastColor":"#010203"}""")]
    public void Color_IsReadFromStringAndObject_AndWrittenAsTheLiteral(string json, string written)
    {
        ColorSpec? color = JsonSerializer.Deserialize(json, LiteralContext.Default.ColorSpec);

        Assert.IsNotNull(color);
        string text = Write(color);
        Assert.AreEqual(written, text);
        Assert.AreEqual(color, JsonSerializer.Deserialize(text, LiteralContext.Default.ColorSpec));
    }

    [TestMethod]
    public void Color_WithALongLiteral_IsWrittenAsAnObject()
    {
        ColorSpec color = ColorSpec.FromScheme(SchemeColor.Accent1).WithTransforms(Enumerable.Repeat(new ColorTransform(ColorTransformKind.LuminanceModulation, 99_000), 300));

        string text = Write(color);

        Assert.StartsWith("""{"scheme":"accent1","transforms":[{"lumMod":"99%"},""", text);
        Assert.AreEqual(color, JsonSerializer.Deserialize(text, LiteralContext.Default.ColorSpec));
    }

    [TestMethod]
    public void Transform_OfEveryKind_IsReadBackTheSame()
    {
        foreach (ColorTransformKind kind in Enum.GetValues<ColorTransformKind>())
        {
            var transform = new ColorTransform(kind, new ColorTransform(kind, 0).HasValue ? 12_345 : 0);
            string json = JsonSerializer.Serialize(transform, LiteralContext.Default.ColorTransform);

            Assert.AreEqual(transform, JsonSerializer.Deserialize(json, LiteralContext.Default.ColorTransform), json);
        }
    }

    [TestMethod]
    public void Color_WithoutALiteral_IsNotWritten()
    {
        Assert.ThrowsExactly<JsonException>(() => Write(ColorSpec.FromUnknown("token")));
        Assert.ThrowsExactly<JsonException>(() => Write(ColorSpec.FromUnknownToken(ColorKind.Scheme, "accent9")));
        Assert.ThrowsExactly<JsonException>(() => Write(ColorSpec.FromSrgb(1, 2, 3).AddTransform(new ColorTransform((ColorTransformKind)99, 0))));
    }

    [TestMethod]
    [DataRow("1.5")]
    [DataRow("9223372036854775808")]
    [DataRow("true")]
    [DataRow("null")]
    [DataRow("\"50%\"")]
    [DataRow("\"5 parsecs\"")]
    [DataRow("[1]")]
    [DataRow("\"\\ud800pt\"")]
    public void Length_ThatIsNone_FailsWithAJsonException(string json)
    {
        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize(json, LiteralContext.Default.Length));
    }

    [TestMethod]
    [DataRow("1e300")]
    [DataRow("1e999")]
    [DataRow("35792")]
    [DataRow("\"5 degrees\"")]
    [DataRow("{}")]
    public void Angle_ThatIsNone_FailsWithAJsonException(string json)
    {
        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize(json, LiteralContext.Default.Angle));
    }

    [TestMethod]
    [DataRow("\"75\"")]
    [DataRow("\"75 %\"")]
    [DataRow("21475")]
    [DataRow("false")]
    public void Ratio_ThatIsNone_FailsWithAJsonException(string json)
    {
        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize(json, LiteralContext.Default.Ratio));
    }

    [TestMethod]
    [DataRow("7")]
    [DataRow("\"accent9\"")]
    [DataRow("{}")]
    [DataRow("""{ "transforms": [] }""")]
    [DataRow("""{ "scheme": "red" }""")]
    [DataRow("""{ "scheme": "accent1", "hex": "#112233" }""")]
    [DataRow("""{ "scheme": "accent1", "scheme": "accent1" }""")]
    [DataRow("""{ "scheme": "accent1 gray()" }""")]
    [DataRow("""{ "hex": "#12" }""")]
    [DataRow("""{ "hex": "#112233", "lastColor": "#112233" }""")]
    [DataRow("""{ "system": "windowText", "lastColor": "#112233", "lastColor": "#112233" }""")]
    [DataRow("""{ "hex": "#112233", "other": 1 }""")]
    [DataRow("""{ "hex": 5 }""")]
    [DataRow("""{ "hex": "#112233", "transforms": { "gray": null } }""")]
    [DataRow("""{ "hex": "#112233", "transforms": [ {} ] }""")]
    [DataRow("""{ "hex": "#112233", "transforms": [ "gray" ] }""")]
    [DataRow("""{ "hex": "#112233", "transforms": [ { "gray": 1 } ] }""")]
    [DataRow("""{ "hex": "#112233", "transforms": [ { "tint": "140%" } ] }""")]
    [DataRow("""{ "hex": "#112233", "transforms": [ { "lumMod": "75%", "gray": null } ] }""")]
    [DataRow("""{ "hex": "#112233", "transforms": [ { "glow": "75%" } ] }""")]
    public void Color_ThatIsNone_FailsWithAJsonException(string json)
    {
        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize(json, LiteralContext.Default.ColorSpec));
    }

    [TestMethod]
    [Requirement("FR-CORE-341")]
    public void ATextOfMoreThan1024Characters_IsRejected()
    {
        string atLimit = "\"red" + new string(' ', 1021) + "\"";
        string over = "\"red" + new string(' ', 1022) + "\"";

        Assert.AreEqual(ColorSpec.FromPreset(PresetColor.Red), JsonSerializer.Deserialize(atLimit, LiteralContext.Default.ColorSpec));
        JsonException exception = Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize(over, LiteralContext.Default.ColorSpec));
        Assert.Contains("1,024", exception.Message);
        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize("\"" + new string('1', 100_000) + "pt\"", LiteralContext.Default.Length));
    }

    private static string Write(ColorSpec color)
    {
        return JsonSerializer.Serialize(color, LiteralContext.Default.ColorSpec);
    }

    [JsonSerializable(typeof(Length))]
    [JsonSerializable(typeof(Angle))]
    [JsonSerializable(typeof(Ratio))]
    [JsonSerializable(typeof(ColorSpec))]
    [JsonSerializable(typeof(ColorTransform))]
    private sealed partial class LiteralContext : JsonSerializerContext;
}
