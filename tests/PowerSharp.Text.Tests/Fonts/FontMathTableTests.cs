// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Tests.Fonts;

/// <summary>The public view of the MATH table of a face, <see cref="FontFace.GetMathTable"/> (FR-LYT-021), on the font of <see cref="MathTestFont"/>.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FontMathTableTests
{
    [TestMethod]
    [Requirement("FR-LYT-021")]
    public void GetMathTable_FaceWithMath_ReadsConstantsAndGlyphInfoInFontUnits()
    {
        FontMathTable math = Load(MathTestFont.Table())!;

        Assert.IsTrue(math.HasConstants);
        Assert.AreEqual(80, math.GetConstant(MathConstant.ScriptPercentScaleDown));
        Assert.AreEqual(115, math.GetConstant(MathConstant.AxisHeight));
        Assert.AreEqual(-180, math.GetConstant(MathConstant.RadicalKernAfterDegree));
        Assert.AreEqual(55, math.GetConstant(MathConstant.RadicalDegreeBottomRaisePercent));
        Assert.AreEqual(20, math.MinConnectorOverlap);

        Assert.IsTrue(math.TryGetItalicsCorrection(11, out int italics));
        Assert.AreEqual(-5, italics);
        Assert.IsFalse(math.TryGetItalicsCorrection(12, out italics));
        Assert.AreEqual(0, italics);
        Assert.IsTrue(math.TryGetTopAccentAttachment(10, out int attachment));
        Assert.AreEqual(250, attachment);
        Assert.IsFalse(math.TryGetTopAccentAttachment(11, out _));
        Assert.IsTrue(math.IsExtendedShape(21));
        Assert.IsFalse(math.IsExtendedShape(22));
    }

    [TestMethod]
    [Requirement("FR-LYT-021")]
    public void GetMathTable_Kerning_GivesHeightsAndValuesAndSelectsTheRange()
    {
        FontMathTable math = Load(MathTestFont.Table())!;

        Assert.IsTrue(math.TryGetKern(10, MathKernCorner.TopRight, out FontMathKern? kern));
        AssertValues(kern.CorrectionHeights, 100, 300);
        AssertValues(kern.KernValues, -10, -20, -30);
        Assert.AreEqual(-10, kern.GetKernAt(99.5));
        Assert.AreEqual(-20, kern.GetKernAt(100));
        Assert.AreEqual(-20, kern.GetKernAt(299.9));
        Assert.AreEqual(-30, kern.GetKernAt(300));
        Assert.AreEqual(-10, kern.GetKernAt(-1000));

        Assert.IsTrue(math.TryGetKern(12, MathKernCorner.BottomRight, out kern));
        AssertValues(kern.CorrectionHeights, -50);
        AssertValues(kern.KernValues, 8, 12);
        Assert.IsFalse(math.TryGetKern(10, MathKernCorner.TopLeft, out kern));
        Assert.IsNull(kern);
        Assert.IsFalse(math.TryGetKern(13, MathKernCorner.TopRight, out _));
    }

    [TestMethod]
    [Requirement("FR-LYT-021")]
    public void GetMathTable_Variants_GiveSizeVariantsAndAssemblyParts()
    {
        FontMathTable math = Load(MathTestFont.Table())!;

        Assert.IsTrue(math.TryGetVerticalConstruction(40, out FontMathConstruction? brace));
        Assert.HasCount(2, brace.Variants);
        Assert.AreEqual(301, brace.Variants[1].Glyph);
        Assert.AreEqual(400, brace.Variants[1].Advance);
        Assert.IsNotNull(brace.Assembly);
        Assert.AreEqual(5, brace.Assembly.ItalicsCorrection);
        Assert.HasCount(3, brace.Assembly.Parts);
        FontMathPart extender = brace.Assembly.Parts[1];
        Assert.AreEqual(501, extender.Glyph);
        Assert.AreEqual(50, extender.StartConnectorLength);
        Assert.AreEqual(50, extender.EndConnectorLength);
        Assert.AreEqual(200, extender.FullAdvance);
        Assert.IsTrue(extender.IsExtender);
        Assert.IsFalse(brace.Assembly.Parts[2].IsExtender);

        Assert.IsTrue(math.TryGetVerticalConstruction(41, out FontMathConstruction? plain));
        Assert.IsNull(plain.Assembly);
        Assert.IsTrue(math.TryGetHorizontalConstruction(60, out FontMathConstruction? arrow));
        Assert.AreEqual(61, arrow.Variants[0].Glyph);
        Assert.IsFalse(math.TryGetHorizontalConstruction(40, out _));
        Assert.IsFalse(math.TryGetVerticalConstruction(60, out FontMathConstruction? none));
        Assert.IsNull(none);
    }

    [TestMethod]
    [Requirement("FR-LYT-021")]
    public void GetMathTable_FaceWithoutMath_IsNullAndReportsNothing()
    {
        var sink = new RecordingDiagnosticsSink();
        FontFace face = Assert.ContainsSingle(FontFace.Load(MathTestFont.Create(null), new FontLoadOptions { Diagnostics = sink }));

        Assert.IsFalse(face.HasMathTable);
        Assert.IsNull(face.GetMathTable());
        sink.AssertNone();
    }

    [TestMethod]
    [Requirement("FR-LYT-021")]
    public void GetMathTable_IsReadOnce_AndSharedByEveryCall()
    {
        FontFace face = Assert.ContainsSingle(FontFace.Load(MathTestFont.Create(MathTestFont.Table())));

        Assert.IsTrue(face.HasMathTable);
        Assert.AreSame(face.GetMathTable(), face.GetMathTable());
    }

    private static void AssertValues(IReadOnlyList<int> actual, params int[] expected)
    {
        Assert.HasCount(expected.Length, actual);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], actual[i]);
        }
    }

    private static FontMathTable? Load(byte[] math)
    {
        return Assert.ContainsSingle(FontFace.Load(MathTestFont.Create(math))).GetMathTable();
    }
}
