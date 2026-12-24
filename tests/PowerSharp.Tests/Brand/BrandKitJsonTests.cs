// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Brand.Fixtures;

namespace PowerSharp.Tests.Brand;

/// <summary>The JSON of a brand kit and its schema (T40.15.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-104")]
public sealed class BrandKitJsonTests
{
    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private const string Full =
        "{\"allowedFonts\":[\"Contoso Text\",\"Contoso Display\"],\"palette\":[\"accent1\",\"#1F3864\",\"steelBlue\"],\"colorTolerance\":4.5,\"minFontSize\":12,\"gridSpacing\":8.5,"
        + "\"snapTolerance\":1.5,\"logos\":[{\"imageSha256\":\"" + Hash + "\",\"required\":false,\"placements\":[{\"area\":{\"x\":-10,\"y\":2.25,\"width\":100,\"height\":50},"
        + "\"minSize\":{\"width\":20,\"height\":10},\"maxSize\":{\"width\":40,\"height\":20}},{\"layout\":\"Title Slide\",\"area\":{\"x\":0,\"y\":0,\"width\":1,\"height\":1},"
        + "\"minSize\":{\"width\":0,\"height\":0},\"maxSize\":{\"width\":1,\"height\":1}}]}],\"titles\":[{\"layout\":\"Blank\",\"bounds\":{\"x\":36,\"y\":20,\"width\":600,\"height\":80},\"tolerance\":3}]}";

    private static readonly Lazy<JsonSchemaValidator> s_schema = new(static () =>
    {
        Assert.IsTrue(AgentSchemas.TryGetText(BrandKitSchema.SchemaName, out string? text));
        using var document = JsonDocument.Parse(text);
        return JsonSchemaValidator.Create(document.RootElement);
    });

    private static bool IsValid(string json)
    {
        using var document = JsonDocument.Parse(json);
        return s_schema.Value.Validate(document.RootElement).IsValid;
    }

    [TestMethod]
    public void AKit_RoundTripsThroughItsJson()
    {
        Assert.IsTrue(BrandKit.TryParse(Full, out BrandKit? kit, out OpError? error));

        Assert.IsNull(error);
        Assert.AreEqual(Full, kit.ToJson());
        Assert.AreEqual(Length.FromPoints(12), kit.MinFontSize);
        Assert.AreEqual(new Length(107_950), kit.GridSpacing);
        CollectionAssert.AreEqual(new[] { ColorSpec.FromScheme(SchemeColor.Accent1), ColorSpec.FromSrgb(0x1F, 0x38, 0x64), ColorSpec.FromPreset(PresetColor.SteelBlue) }, kit.Palette.ToArray());
        Assert.IsFalse(kit.Logos[0].IsRequired);
        Assert.IsNull(kit.Logos[0].Placements[0].LayoutName);
        Assert.AreEqual(BrandDeckBuilder.Points(36, 20, 600, 80), kit.Titles[0].Bounds);
        Assert.IsTrue(IsValid(Full));
    }

    [TestMethod]
    public void EveryLengthInEmu_SurvivesTheRoundTrip()
    {
        foreach (long emu in new[] { 1L, 2, 12_699, 12_701, 25_400, 914_401, 123_456_789, Length.MaxCoordinate.Emu })
        {
            BrandKit kit = Empty() with { GridSpacing = new Length(emu) };

            Assert.IsTrue(BrandKit.TryParse(kit.ToJson(), out BrandKit? read, out _), emu.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.AreEqual(emu, read.GridSpacing.Emu);
        }
    }

    [TestMethod]
    public void TheKitOfATemplate_IsValidAndRoundTrips()
    {
        (Presentation presentation, _) = BrandDeckBuilder.NewDeck();
        string json = presentation.DeriveBrandKit().ToJson();

        Assert.IsTrue(IsValid(json));
        Assert.IsTrue(BrandKit.TryParse(json, out BrandKit? kit, out _));
        Assert.AreEqual(json, kit.ToJson());
    }

    [TestMethod]
    public void AnEmptyObject_IsAKitWithTheDefaults()
    {
        Assert.IsTrue(BrandKit.TryParse("{}", out BrandKit? kit, out _));

        Assert.IsTrue(IsValid("{}"));
        Assert.AreEqual(Empty().ToJson(), kit.ToJson());
        Assert.AreEqual(BrandKit.DefaultColorTolerance, kit.ColorTolerance);
        Assert.AreEqual(BrandKit.DefaultToleranceEmu, kit.SnapTolerance.Emu);
    }

    // The last column says whether the schema finds the error too; the rest needs more than a schema.
    [TestMethod]
    [DataRow("""{ "palette": [ "accent1", "nope" ] }""", "/palette/1", false)]
    [DataRow("""{ "palette": null }""", "/palette", true)]
    [DataRow("""{ "allowedFonts": [ "A", 3 ] }""", "/allowedFonts/1", true)]
    [DataRow("""{ "allowedFonts": [ "A", "a" ] }""", "/allowedFonts/1", false)]
    [DataRow("""{ "colorTolerance": 101 }""", "/colorTolerance", true)]
    [DataRow("""{ "minFontSize": "12" }""", "/minFontSize", true)]
    [DataRow("""{ "gridSpacing": -1 }""", "/gridSpacing", true)]
    [DataRow("""{ "logos": [ { "imageSha256": "ab" } ] }""", "/logos/0/imageSha256", true)]
    [DataRow("""{ "logos": [ {} ] }""", "/logos/0", true)]
    [DataRow("""{ "titles": [ { "layout": "A" } ] }""", "/titles/0", true)]
    [DataRow("""{ "titles": [ { "layout": "", "bounds": { "width": 1, "height": 1 } } ] }""", "/titles/0/layout", true)]
    [DataRow("""{ "titles": [ { "layout": "A", "bounds": { "width": 1, "height": 1, "z": 1 } } ] }""", "/titles/0/bounds/z", true)]
    [DataRow("""{ "a/b~c": 1 }""", "/a~1b~0c", true)]
    [DataRow("""[]""", "", true)]
    public void AnInvalidKit_HasThePointerOfTheFirstError(string json, string expected, bool isSchemaError)
    {
        Assert.IsFalse(BrandKit.TryParse(json, out BrandKit? kit, out OpError? error));

        Assert.IsNull(kit);
        Assert.AreEqual("PSA4006", error.Code);
        Assert.AreEqual(expected, error.JsonPointer);
        Assert.AreEqual(!isSchemaError, IsValid(json));
    }

    [TestMethod]
    [DataRow("{")]
    [DataRow("""{ "gridSpacing": 1, "gridSpacing": 2 }""")]
    public void ATextThatIsNoJson_IsAnErrorAndNoException(string json)
    {
        Assert.IsFalse(BrandKit.TryParse(json, out _, out OpError? error));

        Assert.AreEqual("PSA4006", error.Code);
        Assert.AreEqual(string.Empty, error.JsonPointer);
    }

    [TestMethod]
    [Requirement("FR-AIX-014")]
    public void ColorText_IsEscapedInTheMessage()
    {
        string json = JsonSerializer.Serialize(new Dictionary<string, string[]> { ["palette"] = ["x" + (char)0x202E + "\n"] });

        Assert.IsFalse(BrandKit.TryParse(json, out _, out OpError? error));

        Assert.Contains(@"'x\u202E\u000A'", error.Message);
    }

    [TestMethod]
    public void AColorWithAdjustments_IsNotWrittenWithoutThem()
    {
        BrandKit kit = Empty() with { Palette = [ColorSpec.FromScheme(SchemeColor.Accent1).WithAlpha(Ratio.FromPercent(50))] };

        _ = Assert.ThrowsExactly<NotSupportedException>(() => kit.ToJson());

        (Presentation presentation, Slide slide) = BrandDeckBuilder.NewDeck();
        _ = slide.Shapes.Shapes.AddTextBox(BrandDeckBuilder.Points(3, 200, 200, 50), "a");
        LintReport report = new DeckLinter().Lint(presentation, new LintOptions { BrandKit = kit with { GridSpacing = Length.FromPoints(8) } });
        LintFinding finding = report.Findings.First(static finding => finding.RuleId == "PSL4004");
        Assert.IsEmpty(finding.SuggestedOps);
        Assert.IsNotNull(report.ToJson(OperationRegistry.Core));
    }

    private static BrandKit Empty()
    {
        return new BrandKit([], [], default, default, [], []);
    }
}
