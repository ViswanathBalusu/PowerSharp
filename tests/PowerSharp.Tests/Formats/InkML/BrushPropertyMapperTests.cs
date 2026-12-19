// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats.InkML;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.InkML;

/// <summary>
/// Tests of <see cref="BrushPropertyMapper"/> (T15.12.05, FR-MED-184, FR-MED-185, SR-MED-072). The expected values come from the W3C InkML Recommendation
/// (section 4.3.2) and [MS-ODRAWXML] (Ink Content Part, ST_ExtendedBrushPropertyName): lengths in EMU are worked out by hand from the unit
/// (1 cm = 360,000 EMU, 1 in = 914,400, 1 pt = 12,700, 1 pc = 152,400, 1 mm = 36,000), a transparency of 0 to 255 is a fraction of 255.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-184")]
[Requirement("FR-MED-185")]
[Requirement("SR-MED-072")]
public sealed class BrushPropertyMapperTests
{
    private const string Ns = "http://www.w3.org/2003/InkML";

    private static InkBrushProperty P(string name, string value, string? units = null)
    {
        return new InkBrushProperty(name, value, null, units, []);
    }

    private static InkBrushMapping Map(params InkBrushProperty[] properties)
    {
        return BrushPropertyMapper.Map(properties, "b");
    }

    private static void AssertNames(IReadOnlyList<string> actual, params string[] expected)
    {
        Assert.AreEqual(string.Join('|', expected), string.Join('|', actual));
    }
    // A document as Microsoft 365 writes it: one brush, one trace that uses it.
    private static InkBrushDefinition ReadBrush(string brushBody)
    {
        string xml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<inkml:ink xmlns:inkml=\"" + Ns + "\">"
            + "<inkml:definitions><inkml:context xml:id=\"ctx0\"><inkml:inkSource xml:id=\"inkSrc0\"><inkml:traceFormat>"
            + "<inkml:channel name=\"X\" type=\"integer\" units=\"cm\"/><inkml:channel name=\"Y\" type=\"integer\" units=\"cm\"/>"
            + "</inkml:traceFormat></inkml:inkSource></inkml:context>"
            + "<inkml:brush xml:id=\"br0\">" + brushBody + "</inkml:brush></inkml:definitions>"
            + "<inkml:trace xml:id=\"t1\" contextRef=\"#ctx0\" brushRef=\"#br0\">1 2, 3 4</inkml:trace></inkml:ink>";
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        InkDocument? document = InkMLReader.Read(stream, scope, "/ppt/ink/ink1.xml");
        Assert.IsNotNull(document);
        Assert.AreEqual(0, sink.Count);
        Assert.HasCount(1, document.Traces);
        return document.Traces[0].Brush;
    }

    // ---- the defaults

    [TestMethod]
    public void NoProperties_GiveTheDefaultsOfMsOdrawxml()
    {
        InkBrushMapping mapping = Map();
        InkBrush brush = mapping.Brush;

        Assert.AreEqual("b", brush.Id);
        Assert.AreEqual(19_080L, brush.Width.Emu);   // 0.053 cm
        Assert.AreEqual(360L, brush.Height.Emu);     // 0.001 cm
        Assert.AreEqual(ColorSpec.FromSrgb(0, 0, 0), brush.Color);
        Assert.AreEqual(0, brush.Transparency.Units);
        Assert.AreEqual(InkTip.Ellipse, brush.Tip);
        Assert.IsFalse(brush.IsHighlighter);
        Assert.IsFalse(brush.IgnorePressure);
        Assert.IsFalse(brush.FitToCurve);
        Assert.IsTrue(brush.AntiAliased);
        Assert.AreEqual(InkEffect.None, brush.Effect);
        Assert.IsNull(brush.RawEffect);
        Assert.AreEqual(0L, mapping.Texture.AnchorX.Emu);
        Assert.AreEqual(0L, mapping.Texture.AnchorY.Emu);
        Assert.AreEqual(0.5, mapping.Texture.ScaleFactor);
        Assert.IsEmpty(mapping.DefaultedProperties);
        Assert.IsEmpty(mapping.UnmappedProperties);
    }

    // ---- the standard properties of a pen

    [TestMethod]
    public void StandardPen_MapsEveryProperty()
    {
        InkBrushDefinition definition = ReadBrush(
            "<inkml:brushProperty name=\"width\" value=\"0.05\" units=\"cm\"/>"
            + "<inkml:brushProperty name=\"height\" value=\"0.05\" units=\"cm\"/>"
            + "<inkml:brushProperty name=\"color\" value=\"#E71224\"/>"
            + "<inkml:brushProperty name=\"transparency\" value=\"128\"/>"
            + "<inkml:brushProperty name=\"tip\" value=\"rectangle\"/>"
            + "<inkml:brushProperty name=\"rasterOp\" value=\"copyPen\"/>"
            + "<inkml:brushProperty name=\"ignorePressure\" value=\"1\"/>"
            + "<inkml:brushProperty name=\"antiAliased\" value=\"false\"/>"
            + "<inkml:brushProperty name=\"fitToCurve\" value=\"true\"/>");

        InkBrushMapping mapping = BrushPropertyMapper.Map(definition);
        InkBrush brush = mapping.Brush;

        Assert.AreEqual("br0", brush.Id);
        Assert.AreEqual(18_000L, brush.Width.Emu);
        Assert.AreEqual(18_000L, brush.Height.Emu);
        Assert.AreEqual(ColorSpec.FromSrgb(0xE7, 0x12, 0x24), brush.Color);
        Assert.AreEqual(50_196, brush.Transparency.Units);     // 128 / 255 = 0.501960784 of 100,000 units
        Assert.AreEqual(InkTip.Rectangle, brush.Tip);
        Assert.IsFalse(brush.IsHighlighter);
        Assert.IsTrue(brush.IgnorePressure);
        Assert.IsFalse(brush.AntiAliased);
        Assert.IsTrue(brush.FitToCurve);
        Assert.AreEqual(InkEffect.None, brush.Effect);
        Assert.IsEmpty(mapping.DefaultedProperties);
        Assert.IsEmpty(mapping.UnmappedProperties);
    }

    [TestMethod]
    public void Highlighter_IsMaskPenWithTransparency()
    {
        InkBrushMapping mapping = Map(P("rasterOp", "maskPen"), P("transparency", "255"), P("tip", "rectangle"));

        Assert.IsTrue(mapping.Brush.IsHighlighter);
        Assert.AreEqual(Ratio.UnitsPerWhole, mapping.Brush.Transparency.Units);
        Assert.AreEqual(InkTip.Rectangle, mapping.Brush.Tip);
    }

    [TestMethod]
    [DataRow("black")]
    [DataRow("copyPen")]
    [DataRow("maskNotPen")]
    [DataRow("maskPenNot")]
    [DataRow("mergeNotPen")]
    [DataRow("mergePen")]
    [DataRow("mergePenNot")]
    [DataRow("noOperation")]
    [DataRow("not")]
    [DataRow("notCopyPen")]
    [DataRow("notMaskPen")]
    [DataRow("notMergePen")]
    [DataRow("notXOrPen")]
    [DataRow("white")]
    [DataRow("xOrPen")]
    public void OtherRasterOperations_AreNotHighlighters(string value)
    {
        InkBrushMapping mapping = Map(P("rasterOp", value));

        Assert.IsFalse(mapping.Brush.IsHighlighter);
        Assert.IsEmpty(mapping.DefaultedProperties);
    }

    [TestMethod]
    [DataRow("0", 0)]
    [DataRow("1", 392)]       // 1 / 255 = 0.00392157 -> 392 of 100,000
    [DataRow("51", 20_000)]   // 51 / 255 = exactly 0.2
    [DataRow("+51", 20_000)]
    [DataRow(" 255 ", 100_000)]
    public void Transparency_IsAFractionOf255(string value, int expectedUnits)
    {
        Assert.AreEqual(expectedUnits, Map(P("transparency", value)).Brush.Transparency.Units);
    }

    [TestMethod]
    [DataRow("256")]
    [DataRow("-1")]
    [DataRow("0.5")]
    [DataRow("")]
    [DataRow("opaque")]
    [DataRow("99999999999")]
    public void Transparency_OutOfRange_UsesTheDefault(string value)
    {
        InkBrushMapping mapping = Map(P("transparency", value));

        Assert.AreEqual(0, mapping.Brush.Transparency.Units);
        AssertNames(mapping.DefaultedProperties, "transparency");
    }

    // ---- lengths

    [TestMethod]
    [DataRow("2", "cm", 720_000L)]
    [DataRow("2", "mm", 72_000L)]
    [DataRow("35", "himetric", 12_600L)]
    [DataRow("2", "in", 1_828_800L)]
    [DataRow("2", "pt", 25_400L)]
    [DataRow("2", "pc", 304_800L)]
    [DataRow("0.5", "m", 18_000_000L)]
    [DataRow("0.001", "cm", 360L)]
    [DataRow(".25", "cm", 90_000L)]
    [DataRow("1.", "mm", 36_000L)]
    [DataRow("0", "cm", 0L)]
    public void Width_ConvertsFromItsUnit(string value, string units, long expectedEmu)
    {
        Assert.AreEqual(expectedEmu, Map(P("width", value, units)).Brush.Width.Emu);
        Assert.AreEqual(expectedEmu, Map(P("height", value, units)).Brush.Height.Emu);
    }

    [TestMethod]
    public void Width_WithoutUnits_UsesTheCallersUnit()
    {
        InkBrushProperty[] properties = [P("width", "2")];

        Assert.AreEqual(720_000L, BrushPropertyMapper.Map(properties).Brush.Width.Emu);
        Assert.AreEqual(1_828_800L, BrushPropertyMapper.Map(properties, null, "in").Brush.Width.Emu);
    }

    [TestMethod]
    [DataRow("-0.1", "cm")]
    [DataRow("1e2", "cm")]
    [DataRow("NaN", "cm")]
    [DataRow("Infinity", "cm")]
    [DataRow("1,5", "cm")]
    [DataRow("", "cm")]
    [DataRow("..5", "cm")]
    [DataRow("-", "cm")]
    [DataRow("1", "em")]
    [DataRow("1", "px")]
    [DataRow("1", "CM")]
    [DataRow("1", "")]
    [DataRow("99999999999999", "m")]
    [DataRow("1000000000000", "cm")]
    public void Width_NotConforming_UsesTheDefault(string value, string units)
    {
        InkBrushMapping mapping = Map(P("width", value, units));

        Assert.AreEqual(19_080L, mapping.Brush.Width.Emu);
        AssertNames(mapping.DefaultedProperties, "width");
    }

    [TestMethod]
    public void Width_VeryLongNumber_UsesTheDefault()
    {
        InkBrushMapping mapping = Map(P("width", "0." + new string('0', 100) + "1", "cm"));

        Assert.AreEqual(19_080L, mapping.Brush.Width.Emu);
    }

    // ---- color, tip and booleans

    [TestMethod]
    [DataRow("#000000", 0, 0, 0)]
    [DataRow("#FFFFFF", 255, 255, 255)]
    [DataRow("#e71224", 0xE7, 0x12, 0x24)]
    [DataRow(" #0A0b0C ", 0x0A, 0x0B, 0x0C)]
    public void Color_MapsHexDigits(string value, int r, int g, int b)
    {
        Assert.AreEqual(ColorSpec.FromSrgb((byte)r, (byte)g, (byte)b), Map(P("color", value)).Brush.Color);
    }

    [TestMethod]
    [DataRow("E71224")]
    [DataRow("#E7122")]
    [DataRow("#E712244")]
    [DataRow("#E71224FF")]
    [DataRow("#GGGGGG")]
    [DataRow("red")]
    [DataRow("")]
    public void Color_NotConforming_IsBlack(string value)
    {
        InkBrushMapping mapping = Map(P("color", value));

        Assert.AreEqual(ColorSpec.FromSrgb(0, 0, 0), mapping.Brush.Color);
        AssertNames(mapping.DefaultedProperties, "color");
    }

    [TestMethod]
    public void UnitsOnAPropertyThatTakesNone_UseTheDefault()
    {
        InkBrushMapping mapping = Map(P("color", "#FF0000", "cm"), P("transparency", "10", "%"), P("antiAliased", "false", "x"));

        Assert.AreEqual(ColorSpec.FromSrgb(0, 0, 0), mapping.Brush.Color);
        Assert.AreEqual(0, mapping.Brush.Transparency.Units);
        Assert.IsTrue(mapping.Brush.AntiAliased);
        AssertNames(mapping.DefaultedProperties, "color", "transparency", "antiAliased");
    }

    [TestMethod]
    public void Tip_DropIsNotAnOfficeTip_UsesEllipse()
    {
        InkBrushMapping mapping = Map(P("tip", "drop"));

        Assert.AreEqual(InkTip.Ellipse, mapping.Brush.Tip);
        AssertNames(mapping.DefaultedProperties, "tip");
    }

    [TestMethod]
    [DataRow("true", true)]
    [DataRow("1", true)]
    [DataRow("false", false)]
    [DataRow("0", false)]
    [DataRow(" true ", true)]
    public void Booleans_AreXsdBooleans(string value, bool expected)
    {
        InkBrush brush = Map(P("ignorePressure", value), P("fitToCurve", value), P("antiAliased", value)).Brush;

        Assert.AreEqual(expected, brush.IgnorePressure);
        Assert.AreEqual(expected, brush.FitToCurve);
        Assert.AreEqual(expected, brush.AntiAliased);
    }

    [TestMethod]
    [DataRow("T")]
    [DataRow("yes")]
    [DataRow("TRUE")]
    [DataRow("")]
    public void Booleans_NotConforming_UseTheirDefaults(string value)
    {
        InkBrushMapping mapping = Map(P("ignorePressure", value), P("fitToCurve", value), P("antiAliased", value));

        Assert.IsFalse(mapping.Brush.IgnorePressure);
        Assert.IsFalse(mapping.Brush.FitToCurve);
        Assert.IsTrue(mapping.Brush.AntiAliased);
        Assert.HasCount(3, mapping.DefaultedProperties);
    }

    [TestMethod]
    public void RasterOp_Unknown_IsNotAHighlighterAndIsReported()
    {
        InkBrushMapping mapping = Map(P("rasterOp", "multiply"));

        Assert.IsFalse(mapping.Brush.IsHighlighter);
        AssertNames(mapping.DefaultedProperties, "rasterOp");
    }

    // ---- repeats, names, unknown properties

    [TestMethod]
    public void LastPropertyOfAName_Counts()
    {
        InkBrushMapping mapping = Map(P("width", "1", "cm"), P("color", "#FF0000"), P("width", "3", "cm"));

        Assert.AreEqual(1_080_000L, mapping.Brush.Width.Emu);
        Assert.AreEqual(ColorSpec.FromSrgb(255, 0, 0), mapping.Brush.Color);
    }

    [TestMethod]
    public void NamesAreCaseSensitive_AndOtherPropertiesAreReportedOnce()
    {
        InkBrushMapping mapping = Map(P("Width", "1", "cm"), P("pressureCurve", "x"), P("pressureCurve", "y"), P("msink:foo", "z"));

        Assert.AreEqual(19_080L, mapping.Brush.Width.Emu);
        AssertNames(mapping.UnmappedProperties, "Width", "pressureCurve", "msink:foo");
        Assert.IsEmpty(mapping.DefaultedProperties);
    }

    [TestMethod]
    public void BrushThatRefinesAnother_UsesTheEffectiveProperties()
    {
        string xml = "<ink xmlns=\"" + Ns + "\"><definitions>"
            + "<brush xml:id=\"base\"><brushProperty name=\"width\" value=\"0.1\" units=\"cm\"/><brushProperty name=\"color\" value=\"#112233\"/></brush>"
            + "<brush xml:id=\"child\" brushRef=\"#base\"><brushProperty name=\"width\" value=\"0.2\" units=\"cm\"/></brush></definitions>"
            + "<trace brushRef=\"#child\">1 2</trace></ink>";
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        InkDocument? document = InkMLReader.Read(stream, scope, "/ppt/ink/ink2.xml");
        Assert.IsNotNull(document);

        InkBrush brush = BrushPropertyMapper.Map(document.Traces[0].Brush).Brush;

        Assert.AreEqual("child", brush.Id);
        Assert.AreEqual(72_000L, brush.Width.Emu);
        Assert.AreEqual(ColorSpec.FromSrgb(0x11, 0x22, 0x33), brush.Color);
    }

    [TestMethod]
    public void DefaultBrush_MapsToTheDefaults()
    {
        InkBrush brush = BrushPropertyMapper.Map(InkBrushDefinition.Default).Brush;

        Assert.AreEqual("DefaultBrush", brush.Id);
        Assert.AreEqual(19_080L, brush.Width.Emu);
        Assert.AreEqual(InkEffect.None, brush.Effect);
    }

    [TestMethod]
    public void NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => BrushPropertyMapper.Map((InkBrushDefinition)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => BrushPropertyMapper.Map((IReadOnlyList<InkBrushProperty>)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => BrushPropertyMapper.MapEffectToken(null!));
    }

    // ---- Office ink effects: one document per effect, as PowerPoint writes the brush (inkEffects, MS-ODRAWXML section 2.5)

    [TestMethod]
    [DataRow("none", InkEffect.None)]
    [DataRow("bronze", InkEffect.Bronze)]
    [DataRow("galaxy", InkEffect.Galaxy)]
    [DataRow("gold", InkEffect.Gold)]
    [DataRow("lava", InkEffect.Lava)]
    [DataRow("ocean", InkEffect.Ocean)]
    [DataRow("rainbow", InkEffect.RainbowGlitter)]
    [DataRow("rosegold", InkEffect.RoseGold)]
    [DataRow("silver", InkEffect.Silver)]
    public void InkEffect_ReadFromADocument_MapsToTheEffect(string token, InkEffect expected)
    {
        InkBrushDefinition definition = ReadBrush(
            "<inkml:brushProperty name=\"width\" value=\"0.1\" units=\"cm\"/>"
            + "<inkml:brushProperty name=\"color\" value=\"#1A2B3C\"/>"
            + "<inkml:brushProperty name=\"inkEffects\" value=\"" + token + "\"/>");

        InkBrushMapping mapping = BrushPropertyMapper.Map(definition);

        Assert.AreEqual(expected, mapping.Brush.Effect);
        Assert.IsNull(mapping.Brush.RawEffect);
        Assert.AreEqual(36_000L, mapping.Brush.Width.Emu);
        Assert.AreEqual(ColorSpec.FromSrgb(0x1A, 0x2B, 0x3C), mapping.Brush.Color);
        Assert.IsEmpty(mapping.DefaultedProperties);
        Assert.IsEmpty(mapping.UnmappedProperties);
    }

    [TestMethod]
    [DataRow("Galaxy", InkEffect.Galaxy)]
    [DataRow("GOLD", InkEffect.Gold)]
    [DataRow(" lava ", InkEffect.Lava)]
    [DataRow("rose gold", InkEffect.RoseGold)]
    [DataRow("Rose-Gold", InkEffect.RoseGold)]
    [DataRow("rose_gold", InkEffect.RoseGold)]
    [DataRow("rainbow glitter", InkEffect.RainbowGlitter)]
    [DataRow("RainbowGlitter", InkEffect.RainbowGlitter)]
    [DataRow("", InkEffect.None)]
    [DataRow("   ", InkEffect.None)]
    public void InkEffect_OtherSpellings_AreRecognised(string token, InkEffect expected)
    {
        InkBrush brush = Map(P("inkEffects", token)).Brush;

        Assert.AreEqual(expected, brush.Effect);
        Assert.IsNull(brush.RawEffect);
    }

    [TestMethod]
    [DataRow("pencil")]
    [DataRow("sparkle")]
    [DataRow("rainbowsparkle")]
    [DataRow("g a l a x y 2")]
    public void InkEffect_UnknownToken_IsKeptRaw(string token)
    {
        InkBrush brush = Map(P("inkEffects", token)).Brush;

        Assert.AreEqual(InkEffect.Unknown, brush.Effect);
        Assert.AreEqual(token, brush.RawEffect);
    }

    [TestMethod]
    public void InkEffect_VeryLongToken_IsUnknownAndKeptRaw()
    {
        string token = new string('a', 5000);

        InkBrush brush = Map(P("inkEffects", token)).Brush;

        Assert.AreEqual(InkEffect.Unknown, brush.Effect);
        Assert.AreEqual(token, brush.RawEffect);
    }

    [TestMethod]
    public void InkEffect_TheEffectNameIsCaseSensitive()
    {
        InkBrushMapping mapping = Map(P("inkeffects", "galaxy"));

        Assert.AreEqual(InkEffect.None, mapping.Brush.Effect);
        AssertNames(mapping.UnmappedProperties, "inkeffects");
    }

    // ---- the texture of an effect

    [TestMethod]
    public void Texture_MapsAnchorsInHighMetricUnitsAndScale()
    {
        InkBrushMapping mapping = Map(P("inkEffects", "galaxy"), P("anchorX", "250"), P("anchorY", "-100.5"), P("scaleFactor", "1.25"));

        Assert.AreEqual(90_000L, mapping.Texture.AnchorX.Emu);     // 250 * 0.01 mm
        Assert.AreEqual(-36_180L, mapping.Texture.AnchorY.Emu);    // -100.5 * 360 EMU
        Assert.AreEqual(1.25, mapping.Texture.ScaleFactor);
        Assert.IsEmpty(mapping.DefaultedProperties);
        Assert.IsEmpty(mapping.UnmappedProperties);
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("-1")]
    [DataRow("abc")]
    [DataRow("1e3")]
    [DataRow("100000000")]
    public void Texture_ScaleNotConforming_UsesHalf(string value)
    {
        InkBrushMapping mapping = Map(P("scaleFactor", value));

        Assert.AreEqual(0.5, mapping.Texture.ScaleFactor);
        AssertNames(mapping.DefaultedProperties, "scaleFactor");
    }

    [TestMethod]
    public void Texture_AnchorNotConforming_UsesZero()
    {
        InkBrushMapping mapping = Map(P("anchorX", "left"), P("anchorY", "99999999999999999"));

        Assert.AreEqual(0L, mapping.Texture.AnchorX.Emu);
        Assert.AreEqual(0L, mapping.Texture.AnchorY.Emu);
        AssertNames(mapping.DefaultedProperties, "anchorX", "anchorY");
    }

    // ---- the result is stable

    [TestMethod]
    public void MappingTwice_GivesEqualBrushes()
    {
        InkBrushProperty[] properties = [P("width", "0.2", "cm"), P("inkEffects", "ocean"), P("color", "#0000FF")];

        Assert.AreEqual(BrushPropertyMapper.Map(properties, "x").Brush, BrushPropertyMapper.Map(properties, "x").Brush);
    }
}
