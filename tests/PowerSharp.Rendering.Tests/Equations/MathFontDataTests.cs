// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>
/// The MATH data access of the math layout (T19.12.01, FR-MTH-180, FR-LYT-021). The bundled test font set has no math font, so the
/// tests read <see cref="MathTestFont"/>, a font whose MATH table holds known values; the expectations are the font units of that table
/// (listed on <see cref="MathTestFont.Table"/>) times the font size over 1000 units per em, worked out here by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MathFontDataTests
{
    private const float Tolerance = 0.0001f;

    [TestMethod]
    [Requirement("FR-LYT-021")]
    public void Create_FaceWithMathTable_GivesDataOfTheFace()
    {
        FontFace face = Load(MathTestFont.Table());

        var data = MathFontData.Create(face);

        Assert.IsNotNull(data);
        Assert.AreSame(face, data.Face);
        Assert.AreEqual(1000, data.UnitsPerEm);
        Assert.IsTrue(data.HasConstants);
    }

    [TestMethod]
    [Requirement("FR-LYT-021")]
    public void Create_FaceWithoutMathTable_GivesNull()
    {
        FontFace face = Load(null);

        Assert.IsNull(MathFontData.Create(face));
        Assert.IsNull(face.GetMathTable());
        Assert.ThrowsExactly<ArgumentNullException>(() => MathFontData.Create(null!));
    }

    [TestMethod]
    [Requirement("FR-LYT-021")]
    public void Create_UnsupportedMajorVersion_GivesNullAndReportsPS1202()
    {
        byte[] math = MathTestFont.Table();
        math[1] = 2;
        var sink = new RecordingDiagnosticsSink();
        FontFace face = Load(math, sink);

        Assert.IsNull(MathFontData.Create(face));
        Assert.IsNull(MathFontData.Create(face));

        sink.AssertCount("PS1202", 1);
    }

    [TestMethod]
    [Requirement("FR-MTH-180")]
    public void GetConstant_LengthConstants_AreScaledToTheFontSize()
    {
        MathFontData data = Data();

        // AxisHeight is 115 units, FractionRuleThickness 214, SuperscriptShiftUp 133, UpperLimitGapMin 154, RadicalKernAfterDegree -180.
        Assert.AreEqual(1.15f, data.GetConstant(MathConstant.AxisHeight, 10), Tolerance);
        Assert.AreEqual(2.14f, data.GetConstant(MathConstant.FractionRuleThickness, 10), Tolerance);
        Assert.AreEqual(1.33f, data.GetConstant(MathConstant.SuperscriptShiftUp, 10), Tolerance);
        Assert.AreEqual(1.54f, data.GetConstant(MathConstant.UpperLimitGapMin, 10), Tolerance);
        Assert.AreEqual(-1.8f, data.GetConstant(MathConstant.RadicalKernAfterDegree, 10), Tolerance);
        Assert.AreEqual(15f, data.GetConstant(MathConstant.DelimitedSubFormulaMinHeight, 10), Tolerance);
        Assert.AreEqual(18f, data.GetConstant(MathConstant.DisplayOperatorMinHeight, 10), Tolerance);

        Assert.AreEqual(2.76f, data.GetConstant(MathConstant.AxisHeight, 24), Tolerance);
        Assert.AreEqual(5.136f, data.GetConstant(MathConstant.FractionRuleThickness, 24), Tolerance);
        Assert.AreEqual(0f, data.GetConstant(MathConstant.AxisHeight, 0));
    }

    [TestMethod]
    [Requirement("FR-MTH-180")]
    public void GetConstant_PercentageConstants_AreNotScaled()
    {
        MathFontData data = Data();

        foreach (float size in new[] { 0f, 10f, 24f })
        {
            Assert.AreEqual(80f, data.GetConstant(MathConstant.ScriptPercentScaleDown, size));
            Assert.AreEqual(60f, data.GetConstant(MathConstant.ScriptScriptPercentScaleDown, size));
            Assert.AreEqual(55f, data.GetConstant(MathConstant.RadicalDegreeBottomRaisePercent, size));
        }

        Assert.IsTrue(MathFontData.IsPercentage(MathConstant.ScriptPercentScaleDown));
        Assert.IsTrue(MathFontData.IsPercentage(MathConstant.ScriptScriptPercentScaleDown));
        Assert.IsTrue(MathFontData.IsPercentage(MathConstant.RadicalDegreeBottomRaisePercent));
        Assert.IsFalse(MathFontData.IsPercentage(MathConstant.DelimitedSubFormulaMinHeight));
        Assert.IsFalse(MathFontData.IsPercentage(MathConstant.MathLeading));
    }

    [TestMethod]
    [Requirement("FR-MTH-180")]
    public void GetRawConstant_EveryConstant_ReadsItsOwnRecord()
    {
        MathFontData data = Data();

        for (int constant = 0; constant < 56; constant++)
        {
            int expected = constant switch
            {
                0 => 80,
                1 => 60,
                2 => 1500,
                3 => 1800,
                54 => -180,
                55 => 55,
                _ => 100 + (3 * constant),
            };
            Assert.AreEqual(expected, data.GetRawConstant((MathConstant)constant), ((MathConstant)constant).ToString());
        }

        Assert.AreEqual(0, data.GetRawConstant((MathConstant)56));
        Assert.AreEqual(0, data.GetRawConstant((MathConstant)(-1)));
    }

    [TestMethod]
    [Requirement("FR-MTH-180")]
    public void GetScale_InvalidFontSize_Throws()
    {
        MathFontData data = Data();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => data.GetScale(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => data.GetScale(float.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => data.GetScale(float.PositiveInfinity));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => data.GetConstant(MathConstant.AxisHeight, -1));
        Assert.AreEqual(0.012f, data.GetScale(12), 1e-7f);
    }

    [TestMethod]
    [Requirement("FR-LYT-021")]
    public void GetItalicsCorrection_CoveredGlyphs_AreScaled()
    {
        MathFontData data = Data();

        Assert.AreEqual(0.8f, data.GetItalicsCorrection(10, 20), Tolerance);
        Assert.AreEqual(-0.1f, data.GetItalicsCorrection(11, 20), Tolerance);
        Assert.AreEqual(0f, data.GetItalicsCorrection(12, 20));
        Assert.AreEqual(0f, data.GetItalicsCorrection(10, 0));
    }

    [TestMethod]
    [Requirement("FR-LYT-021")]
    public void TryGetTopAccentAttachment_CoveredGlyph_IsScaled()
    {
        MathFontData data = Data();

        Assert.IsTrue(data.TryGetTopAccentAttachment(10, 20, out float attachment));
        Assert.AreEqual(5f, attachment, Tolerance);
        Assert.IsFalse(data.TryGetTopAccentAttachment(11, 20, out attachment));
        Assert.AreEqual(0f, attachment);
    }

    [TestMethod]
    [Requirement("FR-LYT-021")]
    public void IsExtendedShape_ReportsTheCoveredGlyphs()
    {
        MathFontData data = Data();

        Assert.IsTrue(data.IsExtendedShape(20));
        Assert.IsTrue(data.IsExtendedShape(21));
        Assert.IsFalse(data.IsExtendedShape(10));
        Assert.IsFalse(data.IsExtendedShape(22));
    }

    [TestMethod]
    [Requirement("FR-LYT-021")]
    public void GetKern_HeightsAroundTheCorrectionHeights_PickTheRange()
    {
        MathFontData data = Data();

        // Glyph 10, top right: correction heights 100 and 300 units, kern values -10, -20, -30 units; 10 pt is 0.01 pt per unit.
        Assert.AreEqual(-0.1f, data.GetKern(10, MathKernCorner.TopRight, 0.5f, 10), Tolerance, "Below the first height.");
        Assert.AreEqual(-0.1f, data.GetKern(10, MathKernCorner.TopRight, -5f, 10), Tolerance, "Far below the baseline.");
        Assert.AreEqual(-0.2f, data.GetKern(10, MathKernCorner.TopRight, 1f, 10), Tolerance, "At the first height: the next range.");
        Assert.AreEqual(-0.2f, data.GetKern(10, MathKernCorner.TopRight, 2.5f, 10), Tolerance, "Between the heights.");
        Assert.AreEqual(-0.3f, data.GetKern(10, MathKernCorner.TopRight, 3f, 10), Tolerance, "At the last height: the last value.");
        Assert.AreEqual(-0.3f, data.GetKern(10, MathKernCorner.TopRight, 100f, 10), Tolerance, "Above the last height.");

        // At 20 pt the same units are 0.02 pt each.
        Assert.AreEqual(-0.2f, data.GetKern(10, MathKernCorner.TopRight, 1f, 20), Tolerance, "50 units.");
        Assert.AreEqual(-0.6f, data.GetKern(10, MathKernCorner.TopRight, 7f, 20), Tolerance, "350 units.");
    }

    [TestMethod]
    [Requirement("FR-LYT-021")]
    public void GetKern_NegativeCorrectionHeight_AndMissingCorners()
    {
        MathFontData data = Data();

        // Glyph 12, bottom right: one correction height at -50 units, kern values 8 and 12 units.
        Assert.AreEqual(0.08f, data.GetKern(12, MathKernCorner.BottomRight, -0.6f, 10), Tolerance);
        Assert.AreEqual(0.12f, data.GetKern(12, MathKernCorner.BottomRight, -0.5f, 10), Tolerance);
        Assert.AreEqual(0.12f, data.GetKern(12, MathKernCorner.BottomRight, 4f, 10), Tolerance);

        Assert.AreEqual(0f, data.GetKern(10, MathKernCorner.BottomLeft, 1f, 10), "No table for the corner.");
        Assert.AreEqual(0f, data.GetKern(12, MathKernCorner.TopRight, 1f, 10), "No table for the corner.");
        Assert.AreEqual(0f, data.GetKern(11, MathKernCorner.TopRight, 1f, 10), "No kerning for the glyph.");
        Assert.AreEqual(0f, data.GetKern(10, MathKernCorner.TopRight, 1f, 0), "A zero size has no kerning.");
        Assert.AreEqual(0f, data.GetKern(10, MathKernCorner.TopRight, float.NaN, 10));
        Assert.AreEqual(0f, data.GetKern(10, (MathKernCorner)9, 1f, 10));
    }

    [TestMethod]
    [Requirement("FR-LYT-021")]
    public void GetVerticalConstruction_VariantsAndAssembly_AreScaled()
    {
        MathFontData data = Data();

        MathConstruction? construction = data.GetVerticalConstruction(40, 20);

        Assert.IsNotNull(construction);
        Assert.HasCount(2, construction.Variants);
        Assert.AreEqual(300, construction.Variants[0].Glyph);
        Assert.AreEqual(4f, construction.Variants[0].Advance, Tolerance);
        Assert.AreEqual(301, construction.Variants[1].Glyph);
        Assert.AreEqual(8f, construction.Variants[1].Advance, Tolerance);

        MathAssembly? assembly = construction.Assembly;
        Assert.IsNotNull(assembly);
        Assert.AreEqual(0.1f, assembly.ItalicsCorrection, Tolerance);
        Assert.AreEqual(0.4f, assembly.MinConnectorOverlap, Tolerance);
        Assert.HasCount(3, assembly.Parts);
        AssertPart(assembly.Parts[0], 500, 0f, 1f, 6f, false);
        AssertPart(assembly.Parts[1], 501, 1f, 1f, 4f, true);
        AssertPart(assembly.Parts[2], 502, 1f, 0f, 6f, false);
        Assert.AreEqual(0.4f, data.GetMinConnectorOverlap(20), Tolerance);
    }

    [TestMethod]
    [Requirement("FR-LYT-021")]
    public void GetVerticalConstruction_GlyphWithoutAssembly_HasNone()
    {
        MathFontData data = Data();

        MathConstruction? construction = data.GetVerticalConstruction(41, 10);

        Assert.IsNotNull(construction);
        MathVariant variant = Assert.ContainsSingle(construction.Variants);
        Assert.AreEqual(41, variant.Glyph);
        Assert.AreEqual(1f, variant.Advance, Tolerance);
        Assert.IsNull(construction.Assembly);
    }

    [TestMethod]
    [Requirement("FR-LYT-021")]
    public void GetHorizontalConstruction_AndTheOtherDirection_AreSeparate()
    {
        MathFontData data = Data();

        MathConstruction? arrow = data.GetHorizontalConstruction(60, 10);

        Assert.IsNotNull(arrow);
        MathVariant variant = Assert.ContainsSingle(arrow.Variants);
        Assert.AreEqual(61, variant.Glyph);
        Assert.AreEqual(4f, variant.Advance, Tolerance);
        Assert.IsNull(arrow.Assembly);

        Assert.IsNull(data.GetVerticalConstruction(60, 10));
        Assert.IsNull(data.GetHorizontalConstruction(40, 10));
        Assert.IsNull(data.GetVerticalConstruction(99, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => data.GetVerticalConstruction(40, -1));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Constants_OutsideTheTable_ReadAsZeroWhileGlyphDataStays()
    {
        byte[] math = MathTestFont.Table();
        math[4] = 0x7F;                                    // the constants offset points beyond the table
        var sink = new RecordingDiagnosticsSink();

        MathFontData data = MathFontData.Create(Load(math, sink))!;

        Assert.IsFalse(data.HasConstants);
        Assert.AreEqual(0f, data.GetConstant(MathConstant.AxisHeight, 10));
        Assert.AreEqual(0, data.GetRawConstant(MathConstant.ScriptPercentScaleDown));
        Assert.AreEqual(0.8f, data.GetItalicsCorrection(10, 20), Tolerance);
        Assert.IsNotNull(data.GetVerticalConstruction(40, 20));
        sink.AssertCount("PS1202", 1);
    }

    private static MathFontData Data()
    {
        return MathFontData.Create(Load(MathTestFont.Table()))!;
    }

    private static FontFace Load(byte[]? math, RecordingDiagnosticsSink? sink = null)
    {
        var options = new FontLoadOptions { Diagnostics = sink };
        IReadOnlyList<FontFace> faces = FontFace.Load(MathTestFont.Create(math), options);
        return Assert.ContainsSingle(faces);
    }

    private static void AssertPart(MathAssemblyPart part, int glyph, float start, float end, float advance, bool extender)
    {
        Assert.AreEqual(glyph, part.Glyph);
        Assert.AreEqual(start, part.StartConnectorLength, Tolerance);
        Assert.AreEqual(end, part.EndConnectorLength, Tolerance);
        Assert.AreEqual(advance, part.FullAdvance, Tolerance);
        Assert.AreEqual(extender, part.IsExtender);
    }
}
