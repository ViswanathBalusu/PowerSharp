// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts.OpenType.Layout;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Tests.Fonts.OpenType;

/// <summary>The GDEF (FR-LYT-018) and MATH (FR-LYT-021) readers of T12.01.07, on tables built in code and then broken.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class GdefMathTableTests
{
    // ------------------------------------------------------------------ GDEF

    [TestMethod]
    [Requirement("FR-LYT-018")]
    public void Gdef13_EveryStructure_IsRead()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        GdefTable gdef = GdefTable.Parse(SampleGdef(), reporter)!;

        Assert.IsEmpty(LayoutTestData.Faults(sink), LayoutTestData.Describe(sink));
        Assert.AreEqual(1, gdef.MajorVersion);
        Assert.AreEqual(3, gdef.MinorVersion);
        Assert.AreEqual(GlyphClass.Base, gdef.GetGlyphClass(5));
        Assert.AreEqual(GlyphClass.Ligature, gdef.GetGlyphClass(10));
        Assert.AreEqual(GlyphClass.Mark, gdef.GetGlyphClass(25));
        Assert.AreEqual(GlyphClass.Component, gdef.GetGlyphClass(30));
        Assert.AreEqual(GlyphClass.Unassigned, gdef.GetGlyphClass(40), "Class 7 is not defined.");
        Assert.AreEqual(GlyphClass.Unassigned, gdef.GetGlyphClass(100));

        CollectionAssert.AreEqual(new ushort[] { 3, 7 }, gdef.GetAttachmentPoints(10).ToArray());
        Assert.AreEqual(0, gdef.GetAttachmentPoints(11).Count);

        Assert.AreEqual(3, gdef.GetLigatureCaretCount(10));
        Assert.AreEqual(new CaretValue(1, 500, -1, default), gdef.GetLigatureCaret(10, 0));
        Assert.AreEqual(12, gdef.GetLigatureCaret(10, 1).PointIndex);
        CaretValue withDevice = gdef.GetLigatureCaret(10, 2);
        Assert.AreEqual(900, withDevice.Coordinate);
        Assert.AreEqual(3, withDevice.Device.GetDelta(10));
        Assert.AreEqual(0, gdef.GetLigatureCaretCount(11));
        Assert.Throws<ArgumentOutOfRangeException>(() => gdef.GetLigatureCaret(10, 3));

        Assert.AreEqual(1, gdef.GetMarkAttachmentClass(20));
        Assert.AreEqual(2, gdef.GetMarkAttachmentClass(22));
        Assert.AreEqual(0, gdef.GetMarkAttachmentClass(23));

        Assert.AreEqual(2, gdef.MarkGlyphSetCount);
        Assert.IsTrue(gdef.IsInMarkGlyphSet(0, 21));
        Assert.IsFalse(gdef.IsInMarkGlyphSet(0, 22));
        Assert.IsTrue(gdef.IsInMarkGlyphSet(1, 22));
        Assert.IsFalse(gdef.IsInMarkGlyphSet(2, 22));

        Assert.AreNotEqual(LayoutData.None, gdef.ItemVariationStorePosition);
        Assert.AreEqual(1, LayoutTestData.U16(gdef.Data.ToArray(), (int)gdef.ItemVariationStorePosition));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Gdef_GlyphClassesOutsideTheTable_DisableOnlyTheGlyphClasses()
    {
        byte[] data = SampleGdef();
        data[4] = 0xFF;
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        GdefTable gdef = GdefTable.Parse(data, reporter)!;

        Assert.IsNull(gdef.GlyphClasses);
        Assert.AreEqual(GlyphClass.Unassigned, gdef.GetGlyphClass(5));
        Assert.AreEqual(3, gdef.GetLigatureCaretCount(10));
        Assert.AreEqual(2, gdef.MarkGlyphSetCount);
        Assert.AreEqual("GDEF/GlyphClassDef/ClassDef", LayoutTestData.Faults(sink).Single().Location!.RecordPath);
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Gdef_ShortHeaderUnknownCaretAndWrongVersion_AreReportedWithPS1202()
    {
        byte[] shortHeader = new TableWriter().U16(1, 2, 0, 0, 0, 0).ToArray();
        byte[] badCaret = SampleGdef();
        int caretList = LayoutTestData.U16(badCaret, 8);
        int ligGlyph = caretList + LayoutTestData.U16(badCaret, caretList + 4);
        int firstCaret = ligGlyph + LayoutTestData.U16(badCaret, ligGlyph + 2);
        badCaret[firstCaret + 1] = 9;
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        GdefTable truncated = GdefTable.Parse(shortHeader, reporter)!;
        GdefTable caret = GdefTable.Parse(badCaret, reporter)!;

        Assert.AreEqual(0, truncated.MarkGlyphSetCount);
        Assert.AreEqual(0, caret.GetLigatureCaret(10, 0).Format);
        Assert.AreEqual(12, caret.GetLigatureCaret(10, 1).PointIndex, "The other carets are kept.");
        Assert.IsNull(GdefTable.Parse(new TableWriter().U16(2, 0).ToArray(), reporter));
        Assert.IsNull(GdefTable.Parse(new byte[] { 0, 1 }, reporter));
        Assert.HasCount(4, LayoutTestData.Faults(sink));
    }

    // ------------------------------------------------------------------ MATH

    [TestMethod]
    [Requirement("FR-LYT-021")]
    public void Math_Constants_AreReadInTableOrder()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        MathTable math = MathTable.Parse(SampleMath(), reporter)!;

        Assert.IsEmpty(LayoutTestData.Faults(sink), LayoutTestData.Describe(sink));
        Assert.IsTrue(math.HasConstants);
        Assert.AreEqual(56, MathTable.ConstantCount);
        for (int i = 0; i < MathTable.ConstantCount; i++)
        {
            Assert.AreEqual(ConstantValue(i), math.GetConstant((MathConstant)i), ((MathConstant)i).ToString());
        }

        Assert.AreEqual(70, math.GetConstant(MathConstant.ScriptPercentScaleDown));
        Assert.AreEqual(-56, math.GetConstant(MathConstant.RadicalDegreeBottomRaisePercent));
        Assert.AreEqual(5, math.GetConstantDevice(MathConstant.MathLeading).GetDelta(12));
        Assert.AreEqual(DeviceTableKind.None, math.GetConstantDevice(MathConstant.AxisHeight).Kind);
        Assert.AreEqual(DeviceTableKind.None, math.GetConstantDevice(MathConstant.ScriptPercentScaleDown).Kind);
    }

    [TestMethod]
    [Requirement("FR-LYT-021")]
    public void Math_GlyphInfo_GivesItalicsAccentsShapesAndKerning()
    {
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        MathTable math = MathTable.Parse(SampleMath(), reporter)!;

        Assert.IsTrue(math.TryGetItalicsCorrection(11, out MathValue italics));
        Assert.AreEqual(-5, italics.Value);
        Assert.IsFalse(math.TryGetItalicsCorrection(12, out _));
        Assert.IsTrue(math.TryGetTopAccentAttachment(10, out MathValue accent));
        Assert.AreEqual(250, accent.Value);
        Assert.IsTrue(math.IsExtendedShape(21));
        Assert.IsFalse(math.IsExtendedShape(10));

        Assert.IsTrue(math.TryGetKern(10, MathKernCorner.TopRight, out MathKern kern));
        Assert.IsFalse(math.TryGetKern(10, MathKernCorner.BottomLeft, out _));
        Assert.IsFalse(math.TryGetKern(11, MathKernCorner.TopRight, out _));
        Assert.AreEqual(2, kern.HeightCount);
        Assert.AreEqual(300, kern.GetCorrectionHeight(1).Value);
        Assert.AreEqual(-10, kern.GetKernAt(50));
        Assert.AreEqual(-20, kern.GetKernAt(100));
        Assert.AreEqual(-20, kern.GetKernAt(299));
        Assert.AreEqual(-30, kern.GetKernAt(1000));
    }

    [TestMethod]
    [Requirement("FR-LYT-021")]
    public void Math_Variants_GiveSizeVariantsAndAssemblies()
    {
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        MathTable math = MathTable.Parse(SampleMath(), reporter)!;

        Assert.AreEqual(20, math.MinConnectorOverlap);
        Assert.IsTrue(math.TryGetVerticalConstruction(40, out MathGlyphConstruction parenthesis));
        Assert.AreEqual(2, parenthesis.VariantCount);
        Assert.AreEqual(new MathGlyphVariant(300, 200), parenthesis.GetVariant(1));
        Assert.IsTrue(parenthesis.HasAssembly);
        MathGlyphAssembly assembly = parenthesis.Assembly;
        Assert.AreEqual(5, assembly.ItalicsCorrection.Value);
        Assert.AreEqual(3, assembly.PartCount);
        Assert.AreEqual(new MathGlyphPart(501, 50, 50, 200, 1), assembly.GetPart(1));
        Assert.IsTrue(assembly.GetPart(1).IsExtender);
        Assert.IsFalse(assembly.GetPart(2).IsExtender);

        Assert.IsTrue(math.TryGetVerticalConstruction(41, out MathGlyphConstruction plain));
        Assert.IsFalse(plain.HasAssembly);
        Assert.AreEqual(41, plain.GetVariant(0).Glyph);
        Assert.IsTrue(math.TryGetHorizontalConstruction(60, out MathGlyphConstruction arrow));
        Assert.AreEqual(new MathGlyphVariant(61, 400), arrow.GetVariant(0));
        Assert.IsFalse(math.TryGetHorizontalConstruction(40, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => arrow.GetVariant(1));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Math_ConstructionOutsideTheTable_SkipsOnlyThatGlyph()
    {
        byte[] data = SampleMath();
        int variants = LayoutTestData.U16(data, 8);
        data[variants + 12] = 0xFF;                       // the second vertical construction offset
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        MathTable math = MathTable.Parse(data, reporter)!;

        Assert.IsTrue(math.TryGetVerticalConstruction(40, out _));
        Assert.IsFalse(math.TryGetVerticalConstruction(41, out _));
        Assert.IsTrue(math.TryGetHorizontalConstruction(60, out _));
        Assert.AreEqual("MATH/MathVariants/Vertical/Construction[1]", LayoutTestData.Faults(sink).Single().Location!.RecordPath);
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Math_TruncatedConstantsOrWrongVersion_AreReportedWithPS1202()
    {
        byte[] data = SampleMath();
        int constants = LayoutTestData.U16(data, 4);
        byte[] truncated = data[..(constants + 100)];
        truncated[6] = truncated[7] = truncated[8] = truncated[9] = 0;
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        MathTable math = MathTable.Parse(truncated, reporter)!;

        Assert.IsFalse(math.HasConstants);
        Assert.AreEqual(0, math.GetConstant(MathConstant.AxisHeight));
        Assert.IsFalse(math.TryGetVerticalConstruction(40, out _));
        Assert.IsNull(MathTable.Parse(new TableWriter().U16(2, 0, 0, 0, 0).ToArray(), reporter));
        Assert.IsNull(MathTable.Parse(new byte[] { 0, 1, 0, 0 }, reporter));
        Assert.HasCount(3, LayoutTestData.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-435")]
    public void MutatedGdefAndMath_NeverThrow()
    {
        Random random = TestRandom.Create();
        byte[][] samples = [SampleGdef(), SampleMath()];
        for (int iteration = 0; iteration < 400; iteration++)
        {
            byte[] data = (byte[])samples[iteration % 2].Clone();
            for (int i = random.Next(1, 8); i > 0; i--)
            {
                data[random.Next(data.Length)] = (byte)random.Next(256);
            }

            (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
            if (iteration % 2 == 0)
            {
                var gdef = GdefTable.Parse(data, reporter);
                for (ushort glyph = 0; glyph < 64 && gdef is not null; glyph++)
                {
                    _ = gdef.GetGlyphClass(glyph);
                    _ = gdef.GetAttachmentPoints(glyph).ToArray();
                    for (int k = 0; k < gdef.GetLigatureCaretCount(glyph); k++)
                    {
                        _ = gdef.GetLigatureCaret(glyph, k);
                    }
                }

                continue;
            }

            var math = MathTable.Parse(data, reporter);
            for (ushort glyph = 0; glyph < 64 && math is not null; glyph++)
            {
                math.TryGetItalicsCorrection(glyph, out _);
                if (math.TryGetKern(glyph, MathKernCorner.TopRight, out MathKern kern))
                {
                    _ = kern.GetKernAt(150);
                }

                if (math.TryGetVerticalConstruction(glyph, out MathGlyphConstruction construction) && construction.HasAssembly)
                {
                    for (int p = 0; p < construction.Assembly.PartCount; p++)
                    {
                        _ = construction.Assembly.GetPart(p);
                    }
                }
            }
        }
    }

    // ------------------------------------------------------------------ builders

    private static int ConstantValue(int index)
    {
        return index switch
        {
            0 => 70,
            1 => 50,
            2 or 3 => index * 100,
            55 => -56,
            _ => (index * 10) - 100,
        };
    }

    /// <summary>A GDEF 1.3 table with every structure.</summary>
    internal static byte[] SampleGdef()
    {
        var w = new TableWriter();
        w.U16(1, 3);
        int glyphClasses = w.Offset16();
        int attachList = w.Offset16();
        int caretList = w.Offset16();
        int markClasses = w.Offset16();
        int markSets = w.Offset16();
        int store = w.Offset32();

        w.Here16(glyphClasses, 0);
        w.ClassDef2((1, 9, 1), (10, 10, 2), (20, 29, 3), (30, 30, 4), (40, 40, 7));

        w.Here16(attachList, 0);
        int al = w.Position;
        int attachCoverage = w.Offset16();
        w.U16(1);
        int point = w.Offset16();
        w.Here16(point, al);
        w.U16(2, 3, 7);
        w.Here16(attachCoverage, al);
        w.Coverage1(10);

        w.Here16(caretList, 0);
        int cl = w.Position;
        int caretCoverage = w.Offset16();
        w.U16(1);
        int ligGlyph = w.Offset16();
        w.Here16(ligGlyph, cl);
        int lg = w.Position;
        w.U16(3);
        int caret0 = w.Offset16();
        int caret1 = w.Offset16();
        int caret2 = w.Offset16();
        w.Here16(caret0, lg);
        w.U16(1, 500);
        w.Here16(caret1, lg);
        w.U16(2, 12);
        w.Here16(caret2, lg);
        int c2 = w.Position;
        w.U16(3, 900);
        int device = w.Offset16();
        w.Here16(device, c2);
        w.U16(10, 10, 3, 0x0300);
        w.Here16(caretCoverage, cl);
        w.Coverage1(10);

        w.Here16(markClasses, 0);
        w.ClassDef1(20, 1, 1, 2);

        w.Here16(markSets, 0);
        int ms = w.Position;
        w.U16(1, 2);
        int set0 = w.Offset32();
        int set1 = w.Offset32();
        w.Here32(set0, ms);
        w.Coverage1(20, 21);
        w.Here32(set1, ms);
        w.Coverage1(22);

        w.Here32(store, 0);
        int vs = w.Position;
        w.U16(1);
        int regions = w.Offset32();
        w.U16(1);
        int itemData = w.Offset32();
        w.Here32(regions, vs);
        w.U16(1, 0);
        w.Here32(itemData, vs);
        w.U16(0, 0, 0);
        return w.ToArray();
    }

    /// <summary>A MATH table with constants, glyph information and variants.</summary>
    internal static byte[] SampleMath()
    {
        var w = new TableWriter();
        w.U16(1, 0);
        int constantsField = w.Offset16();
        int glyphInfoField = w.Offset16();
        int variantsField = w.Offset16();

        w.Here16(constantsField, 0);
        int constants = w.Position;
        w.U16(ConstantValue(0), ConstantValue(1), ConstantValue(2), ConstantValue(3));
        int leadingDevice = -1;
        for (int i = 4; i < 55; i++)
        {
            w.U16(ConstantValue(i));
            int field = w.Offset16();
            leadingDevice = i == 4 ? field : leadingDevice;
        }

        w.U16(ConstantValue(55));
        w.Here16(leadingDevice, constants);
        w.U16(12, 12, 3, 0x0500);

        w.Here16(glyphInfoField, 0);
        int gi = w.Position;
        int italicsField = w.Offset16();
        int accentsField = w.Offset16();
        int shapesField = w.Offset16();
        int kernsField = w.Offset16();

        w.Here16(italicsField, gi);
        int it = w.Position;
        int italicsCoverage = w.Offset16();
        w.U16(2, 40, 0, -5, 0);
        w.Here16(italicsCoverage, it);
        w.Coverage1(10, 11);

        w.Here16(accentsField, gi);
        int ac = w.Position;
        int accentCoverage = w.Offset16();
        w.U16(1, 250, 0);
        w.Here16(accentCoverage, ac);
        w.Coverage1(10);

        w.Here16(shapesField, gi);
        w.Coverage1(20, 21);

        w.Here16(kernsField, gi);
        int ki = w.Position;
        int kernCoverage = w.Offset16();
        w.U16(1);
        int topRight = w.Offset16();
        w.U16(0, 0, 0);
        w.Here16(topRight, ki);
        w.U16(2, 100, 0, 300, 0, -10, 0, -20, 0, -30, 0);
        w.Here16(kernCoverage, ki);
        w.Coverage1(10);

        w.Here16(variantsField, 0);
        int mv = w.Position;
        w.U16(20);
        int verticalCoverage = w.Offset16();
        int horizontalCoverage = w.Offset16();
        w.U16(2, 1);
        int vertical0 = w.Offset16();
        int vertical1 = w.Offset16();
        int horizontal0 = w.Offset16();
        w.Here16(vertical0, mv);
        int c0 = w.Position;
        int assemblyField = w.Offset16();
        w.U16(2, 40, 100, 300, 200);
        w.Here16(assemblyField, c0);
        w.U16(5, 0, 3);
        w.U16(500, 0, 50, 300, 0);
        w.U16(501, 50, 50, 200, 1);
        w.U16(502, 50, 0, 300, 0);
        w.Here16(vertical1, mv);
        w.U16(0, 1, 41, 100);
        w.Here16(horizontal0, mv);
        w.U16(0, 1, 61, 400);
        w.Here16(verticalCoverage, mv);
        w.Coverage1(40, 41);
        w.Here16(horizontalCoverage, mv);
        w.Coverage1(60);
        return w.ToArray();
    }
}
