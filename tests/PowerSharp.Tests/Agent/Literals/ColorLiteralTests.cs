// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Literals;

/// <summary>Color literals, every branch of the grammar of spec 04 section 6.13 (T04.10.02, FR-CORE-325, TR-CORE-014).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-325")]
[Requirement("TR-CORE-014")]
public sealed class ColorLiteralTests
{
    [TestMethod]
    [DataRow("#36c", "#3366CC")]
    [DataRow("  #4472c4 ", "#4472C4")]
    [DataRow("#FF000080", "#FF0000 alpha(50.196%)")]
    [DataRow("#FF0000FF", "#FF0000")]
    [DataRow("rgb(68 114 196)", "#4472C4")]
    [DataRow("RGBA(68, 114, 196, 0.5)", "#4472C4 alpha(50%)")]
    [DataRow("rgb(68 114 196 / 50%)", "#4472C4 alpha(50%)")]
    [DataRow("rgb(100% 0% 50%)", "#FF0080")]
    [DataRow("hsl(210 50% 40%)", "hsl(210deg 50% 40%)")]
    [DataRow("hsla(210deg, 50%, 40%, 50%)", "hsl(210deg 50% 40%) alpha(50%)")]
    [DataRow("hsl(-30deg 50% 40%)", "hsl(330deg 50% 40%)")]
    [DataRow("scrgb(100% 0% 50%)", "scrgb(100% 0% 50%)")]
    [DataRow("Accent1", "accent1")]
    [DataRow("accent 1", "accent1")]
    [DataRow("text1", "tx1")]
    [DataRow("background2", "bg2")]
    [DataRow("dark2", "dk2")]
    [DataRow("followedHyperlink", "folHlink")]
    [DataRow("cornflower blue", "cornflowerBlue")]
    [DataRow("SYS:windowtext", "sys:windowText")]
    [DataRow("accent1 lumMod(75%) lumOff(10%)", "accent1 lumMod(75%) lumOff(10%)")]
    [DataRow("accent1 lighter(40%)", "accent1 lumMod(60%) lumOff(40%)")]
    [DataRow("accent1 darker(25%)", "accent1 lumMod(75%)")]
    [DataRow("steelBlue hueOff(0.5turn) gray() comp() alpha(0.5)", "steelBlue hueOff(180deg) gray() comp() alpha(50%)")]
    [DataRow("#FF000080 shade(50%)", "#FF0000 alpha(50.196%) shade(50%)")]
    [DataRow("sys:window tint(50%)", "sys:window tint(50%)")]
    public void EveryBranch_ParsesToItsCanonicalForm(string text, string canonical)
    {
        Assert.IsTrue(ColorLiteralParser.TryParse(text, out ColorSpec? color, out ValueFailure? failure), failure?.Detail);
        Assert.AreEqual(canonical, ColorText.Describe(color));
    }

    [TestMethod]
    public void EveryTransformName_IsAcceptedWithItsKindOfArgument()
    {
        for (ColorTransformKind kind = ColorTransformKind.Tint; kind <= ColorTransformKind.InverseGamma; kind++)
        {
            var probe = new ColorTransform(kind, 0);
            string argument = kind is ColorTransformKind.Hue or ColorTransformKind.HueOffset ? "10deg" : probe.HasValue ? "10%" : "";
            string text = "accent1 " + probe.ElementName.ToUpperInvariant() + "(" + argument + ")";

            Assert.IsTrue(ColorText.TryParse(text, out ColorSpec? color, out ColorLiteralError error), text + ": " + error);
            Assert.AreEqual(kind, color.Transforms.Single().Kind);
        }
    }

    [TestMethod]
    [DataRow("", "PSA0404")]
    [DataRow("#12", "PSA0404")]
    [DataRow("rgb(1, 2)", "PSA0404")]
    [DataRow("rgb(1 2 3", "PSA0404")]
    [DataRow("rgb(1 2 3,)", "PSA0404")]
    [DataRow("rgb(1,,2,3)", "PSA0404")]
    [DataRow("rgb(256 0 0)", "PSA0407")]
    [DataRow("hsl(10 50 40%)", "PSA0404")]
    [DataRow("hsl(10 150% 40%)", "PSA0407")]
    [DataRow("lighter(10%)", "PSA0404")]
    [DataRow("notacolor", "PSA0405")]
    [DataRow("sys:nothing", "PSA0405")]
    [DataRow("accent1 lumMod", "PSA0409")]
    [DataRow("accent1 lumMod(75%", "PSA0409")]
    [DataRow("accent1 lumMod()", "PSA0409")]
    [DataRow("accent1 gray(1%)", "PSA0409")]
    [DataRow("accent1 lumMod(75%)lumOff(10%)", "PSA0409")]
    [DataRow("accent1 lumMood(75%)", "PSA0409")]
    [DataRow("accent1 lighter(150%)", "PSA0407")]
    [DataRow("accent1 tint(-1%)", "PSA0407")]
    public void Invalid_HasTheCodeAndTheNearestForm(string text, string code)
    {
        Assert.IsFalse(ColorLiteralParser.TryParse(text, out _, out ValueFailure? failure));
        Assert.AreEqual(code, failure.Code, failure.Detail);
        Assert.IsGreaterThan(0, failure.Expected.Count, failure.Detail);
    }

    [TestMethod]
    public void Error_NamesThePositionOfTheOffendingPart()
    {
        Assert.IsFalse(ColorText.TryParse("  accent1 lumMood(75%)", out _, out ColorLiteralError error));
        Assert.AreEqual(new ColorLiteralError(ColorLiteralFailure.UnknownTransform, 10, 7), error);
    }

    [TestMethod]
    public void LongerThanTheCap_IsRejected()
    {
        Assert.IsFalse(ColorLiteralParser.TryParse(new string(' ', 1020) + "#000000", out _, out ValueFailure? failure));
        Assert.AreEqual("PSA0410", failure.Code);
    }

    [TestMethod]
    [DataRow("""{ "scheme": "accent1", "transforms": [ { "lumMod": "75%" }, { "lumOff": "10%" } ] }""", "accent1 lumMod(75%) lumOff(10%)")]
    [DataRow("""{ "hex": "#4472C4" }""", "#4472C4")]
    [DataRow("""{ "preset": "cornflowerBlue", "transforms": [ { "alpha": 0.5 } ] }""", "cornflowerBlue alpha(50%)")]
    [DataRow("""{ "system": "windowText", "transforms": [ { "gray": null }, { "hueOff": "30deg" } ] }""", "sys:windowText gray() hueOff(30deg)")]
    [DataRow("""{ "theme": "accent1", "lumMod": 0.75 }""", "accent1 lumMod(75%)")]
    public void ObjectForm_IsEqualToTheStringForm(string json, string literal)
    {
        using var document = JsonDocument.Parse(json);
        Assert.IsTrue(ColorLiteralJson.TryParse(document.RootElement, out ColorSpec? fromObject, out ValueFailure? failure), failure?.Detail);
        Assert.IsTrue(ColorLiteralParser.TryParse(literal, out ColorSpec? fromString, out _));
        Assert.AreEqual(fromString, fromObject);
    }

    [TestMethod]
    public void ObjectForm_SystemColorKeepsItsLastColor()
    {
        using var document = JsonDocument.Parse("""{ "system": "windowText", "lastColor": "#010203" }""");
        Assert.IsTrue(ColorLiteralJson.TryParse(document.RootElement, out ColorSpec? color, out _));
        Assert.AreEqual(new Rgb24(1, 2, 3), color.LastColor);
    }

    [TestMethod]
    [DataRow("""{ "theme": "accent1", "transforms": [], "alpha": 0.5 }""", "PSA1001")]
    [DataRow("""{ "theme": "accent1", "lastColor": "#000000" }""", "PSA1001")]
    [DataRow("""{ "theme": "accent1", "transforms": [ { "lumMood": 1 } ] }""", "PSA0409")]
    [DataRow("""{ "theme": "accent1", "transforms": [ { "tint": 2 } ] }""", "PSA0407")]
    [DataRow("""{ "preset": "nothing" }""", "PSA0405")]
    public void ObjectForm_Invalid_HasTheCode(string json, string code)
    {
        using var document = JsonDocument.Parse(json);
        Assert.IsFalse(ColorLiteralJson.TryParse(document.RootElement, out _, out ValueFailure? failure));
        Assert.AreEqual(code, failure.Code, failure.Detail);
    }
    // Half of a surrogate pair is valid JSON and no text; a parser reports it as any other wrong literal (TR-CORE-008).
    [TestMethod]
    [DataRow("""{ "preset": "\ud800" }""")]
    [DataRow("""{ "\ud800": 1 }""")]
    [DataRow("""{ "scheme": "accent1", "transforms": [ { "\ud800": 1 } ] }""")]
    [DataRow("""{ "scheme": "accent1", "transforms": [ "\ud800" ] }""")]
    [DataRow("""{ "system": "windowText", "lastColor": "\ud800" }""")]
    [DataRow("""{ "scheme": "accent1", "transforms": [ { "lumMod": "\ud800" } ] }""")]
    public void ObjectForm_WithTextThatIsNotUnicode_IsAFailure(string json)
    {
        using var document = JsonDocument.Parse(json);
        Assert.IsFalse(ColorLiteralJson.TryParse(document.RootElement, out _, out ValueFailure? failure));
        Assert.StartsWith("PSA", failure.Code);
    }

    [TestMethod]
    [Requirement("FR-CORE-340")]
    [Requirement("FR-CORE-341")]
    public void ObjectForm_WithManyTransforms_IsReadInOneGo_AndLongTextIsRejected()
    {
        string many = "{\"hex\":\"#112233\",\"transforms\":[" + string.Join(',', Enumerable.Repeat("{\"lumMod\":\"99%\"}", 20_000)) + "]}";
        using var document = JsonDocument.Parse(many);
        Assert.IsTrue(ColorLiteralJson.TryParse(document.RootElement, out _, out _));
        long before = GC.GetAllocatedBytesForCurrentThread();
        Assert.IsTrue(ColorLiteralJson.TryParse(document.RootElement, out ColorSpec? color, out _));

        // A copy of the list for each transform would be gigabytes.
        Assert.IsLessThan(20_000_000, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.HasCount(20_000, color.Transforms);
        using var longName = JsonDocument.Parse("{\"preset\":\"" + new string('x', 1025) + "\"}");
        Assert.IsFalse(ColorLiteralJson.TryParse(longName.RootElement, out _, out ValueFailure? failure));
        Assert.AreEqual("PSA0410", failure.Code);
    }
}
