// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.RichText;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Text;

/// <summary>
/// Tests of the reader of <c>a:bodyPr</c> (<see cref="BodyPropertiesReader"/>, T11.02.01, SR-TXT-001 to SR-TXT-017, SR-TXT-021 to SR-TXT-026, SR-TXT-028). The documents
/// are written by hand; the expected values are worked out from the attribute definitions of ECMA-376 Part 1 section 21.1.2.1.1 (EMU for lengths, 1/60,000 degree for angles,
/// 1/1,000 percent for percentages) and from spec 11 section 5.1, not taken from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-TXT-001")]
[Requirement("SR-TXT-002")]
[Requirement("SR-TXT-009")]
[Requirement("SR-TXT-021")]
[Requirement("SR-TXT-022")]
[Requirement("SR-TXT-024")]
[Requirement("SR-TXT-025")]
[Requirement("SR-TXT-026")]
[Requirement("SR-TXT-028")]
[Requirement("SR-TXT-003")]
[Requirement("SR-TXT-004")]
[Requirement("SR-TXT-005")]
[Requirement("SR-TXT-006")]
[Requirement("SR-TXT-007")]
[Requirement("SR-TXT-008")]
[Requirement("SR-TXT-010")]
[Requirement("SR-TXT-011")]
[Requirement("SR-TXT-012")]
[Requirement("SR-TXT-013")]
[Requirement("SR-TXT-014")]
[Requirement("SR-TXT-015")]
[Requirement("SR-TXT-016")]
[Requirement("SR-TXT-017")]
[Requirement("SR-TXT-023")]
public sealed class BodyPropertiesReadTests
{
    private static readonly string[] s_noPayloads = [];

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static TextBodyProperties Read(string bodyPr, out TextReadHarness harness, ConformanceClass conformance = ConformanceClass.Transitional, string after = "")
    {
        harness = new TextReadHarness(bodyPr + after, conformance);
        var target = new TextBodyProperties();
        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);
        return target;
    }

    private static TextBodyProperties Read(string bodyPr)
    {
        using TextReadHarness harness = new(bodyPr);
        var target = new TextBodyProperties();
        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);
        harness.Finish();
        harness.Sink.AssertNone();
        return target;
    }

    // ---- attributes -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void EmptyBodyPr_DeclaresNothing()
    {
        TextBodyProperties target = Read("<a:bodyPr/>");

        Assert.IsNull(target.Rotation);
        Assert.IsNull(target.SpaceFirstLastParagraph);
        Assert.IsNull(target.VerticalOverflow);
        Assert.IsNull(target.HorizontalOverflow);
        Assert.IsNull(target.VerticalType);
        Assert.IsNull(target.Wrap);
        Assert.IsNull(target.InsetLeft);
        Assert.IsNull(target.InsetTop);
        Assert.IsNull(target.InsetRight);
        Assert.IsNull(target.InsetBottom);
        Assert.IsNull(target.ColumnCount);
        Assert.IsNull(target.ColumnSpacing);
        Assert.IsNull(target.RightToLeftColumns);
        Assert.IsNull(target.FromWordArt);
        Assert.IsNull(target.Anchor);
        Assert.IsNull(target.AnchorCenter);
        Assert.IsNull(target.ForceAntialias);
        Assert.IsNull(target.Upright);
        Assert.IsNull(target.CompatibleLineSpacing);
        Assert.IsNull(target.Warp);
        Assert.IsNull(target.Autofit);
        Assert.IsFalse(target.HasPreserved);
    }

    [TestMethod]
    public void AllNineteenAttributes_AreRead()
    {
        TextBodyProperties target = Read(
            "<a:bodyPr rot=\"5400000\" spcFirstLastPara=\"1\" vertOverflow=\"ellipsis\" horzOverflow=\"clip\" vert=\"vert270\" wrap=\"none\" "
            + "lIns=\"12700\" tIns=\"25400\" rIns=\"38100\" bIns=\"50800\" numCol=\"3\" spcCol=\"63500\" rtlCol=\"true\" fromWordArt=\"1\" anchor=\"ctr\" "
            + "anchorCtr=\"1\" forceAA=\"0\" upright=\"true\" compatLnSpc=\"false\"/>");

        Assert.AreEqual(5_400_000, target.Rotation!.Value.Units);
        Assert.AreEqual(true, target.SpaceFirstLastParagraph);
        Assert.AreEqual(TextVerticalOverflow.Ellipsis, target.VerticalOverflow);
        Assert.AreEqual(TextHorizontalOverflow.Clip, target.HorizontalOverflow);
        Assert.AreEqual(VerticalTextKind.Vertical270, target.VerticalType);
        Assert.AreEqual(TextWrapping.None, target.Wrap);
        Assert.AreEqual(12_700, target.InsetLeft!.Value.Emu);
        Assert.AreEqual(25_400, target.InsetTop!.Value.Emu);
        Assert.AreEqual(38_100, target.InsetRight!.Value.Emu);
        Assert.AreEqual(50_800, target.InsetBottom!.Value.Emu);
        Assert.AreEqual(3, target.ColumnCount);
        Assert.AreEqual(63_500, target.ColumnSpacing!.Value.Emu);
        Assert.AreEqual(true, target.RightToLeftColumns);
        Assert.AreEqual(true, target.FromWordArt);
        Assert.AreEqual(TextAnchor.Center, target.Anchor);
        Assert.AreEqual(true, target.AnchorCenter);
        Assert.AreEqual(false, target.ForceAntialias);
        Assert.AreEqual(true, target.Upright);
        Assert.AreEqual(false, target.CompatibleLineSpacing);
        Assert.IsFalse(target.HasPreserved);
    }

    [TestMethod]
    [DataRow("rot", "-2700000", -2_700_000)]
    [DataRow("rot", "0", 0)]
    [DataRow("rot", "21600000", 21_600_000)]
    public void Rotation_IsKeptAsWrittenWithoutNormalization(string attribute, string text, int units)
    {
        TextBodyProperties target = Read("<a:bodyPr " + attribute + "=\"" + text + "\"/>");

        Assert.AreEqual(units, target.Rotation!.Value.Units);
    }

    [TestMethod]
    [DataRow("true", true)]
    [DataRow("false", false)]
    [DataRow("1", true)]
    [DataRow("0", false)]
    public void Booleans_AreReadAsXsdBoolean(string text, bool expected)
    {
        TextBodyProperties target = Read("<a:bodyPr spcFirstLastPara=\"" + text + "\" rtlCol=\"" + text + "\" fromWordArt=\"" + text + "\" anchorCtr=\"" + text
            + "\" forceAA=\"" + text + "\" upright=\"" + text + "\" compatLnSpc=\"" + text + "\"/>");

        Assert.AreEqual(expected, target.SpaceFirstLastParagraph);
        Assert.AreEqual(expected, target.RightToLeftColumns);
        Assert.AreEqual(expected, target.FromWordArt);
        Assert.AreEqual(expected, target.AnchorCenter);
        Assert.AreEqual(expected, target.ForceAntialias);
        Assert.AreEqual(expected, target.Upright);
        Assert.AreEqual(expected, target.CompatibleLineSpacing);
    }

    [TestMethod]
    public void InvalidBoolean_IsReportedAndLeftUndeclared()
    {
        using TextReadHarness harness = new("<a:bodyPr upright=\"maybe\" anchorCtr=\"1\"/>");
        var target = new TextBodyProperties();

        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.IsNull(target.Upright);
        Assert.AreEqual(true, target.AnchorCenter);
        _ = harness.Sink.Only("PS0414");
    }

    [TestMethod]
    [DataRow("vertOverflow", "overflow", TextVerticalOverflow.Overflow)]
    [DataRow("vertOverflow", "ellipsis", TextVerticalOverflow.Ellipsis)]
    [DataRow("vertOverflow", "clip", TextVerticalOverflow.Clip)]
    public void VerticalOverflow_ReadsEveryToken(string attribute, string token, TextVerticalOverflow expected)
    {
        TextBodyProperties target = Read("<a:bodyPr " + attribute + "=\"" + token + "\"/>");

        Assert.AreEqual(expected, target.VerticalOverflow);
        Assert.IsNull(target.VerticalOverflowRawToken);
    }

    [TestMethod]
    [DataRow("overflow", TextHorizontalOverflow.Overflow)]
    [DataRow("clip", TextHorizontalOverflow.Clip)]
    public void HorizontalOverflow_ReadsEveryToken(string token, TextHorizontalOverflow expected)
    {
        TextBodyProperties target = Read("<a:bodyPr horzOverflow=\"" + token + "\"/>");

        Assert.AreEqual(expected, target.HorizontalOverflow);
    }

    [TestMethod]
    [DataRow("horz", VerticalTextKind.Horizontal)]
    [DataRow("vert", VerticalTextKind.Vertical)]
    [DataRow("vert270", VerticalTextKind.Vertical270)]
    [DataRow("wordArtVert", VerticalTextKind.WordArtVertical)]
    [DataRow("eaVert", VerticalTextKind.EastAsianVertical)]
    [DataRow("mongolianVert", VerticalTextKind.MongolianVertical)]
    [DataRow("wordArtVertRtl", VerticalTextKind.WordArtVerticalRtl)]
    public void VerticalType_ReadsEverySchemaToken(string token, VerticalTextKind expected)
    {
        TextBodyProperties target = Read("<a:bodyPr vert=\"" + token + "\"/>");

        Assert.AreEqual(expected, target.VerticalType);
        Assert.IsNull(target.VerticalTypeRawToken);
    }

    [TestMethod]
    [DataRow("none", TextWrapping.None)]
    [DataRow("square", TextWrapping.Square)]
    public void Wrap_ReadsEveryToken(string token, TextWrapping expected)
    {
        TextBodyProperties target = Read("<a:bodyPr wrap=\"" + token + "\"/>");

        Assert.AreEqual(expected, target.Wrap);
    }

    [TestMethod]
    [DataRow("t", TextAnchor.Top)]
    [DataRow("ctr", TextAnchor.Center)]
    [DataRow("b", TextAnchor.Bottom)]
    [DataRow("just", TextAnchor.Justified)]
    [DataRow("dist", TextAnchor.Distributed)]
    public void Anchor_ReadsEveryToken_AndIsIndependentOfAnchorCenter(string token, TextAnchor expected)
    {
        TextBodyProperties target = Read("<a:bodyPr anchor=\"" + token + "\"/>");

        Assert.AreEqual(expected, target.Anchor);
        Assert.IsNull(target.AnchorCenter);
    }

    [TestMethod]
    public void UnknownTokens_AreKeptWithTheirTokenAndReportedWithPs1103()
    {
        using TextReadHarness harness = new("<a:bodyPr vert=\"sideways\" anchor=\"CTR\" wrap=\"balanced\"/>");
        var target = new TextBodyProperties();

        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.AreEqual(VerticalTextKind.Unknown, target.VerticalType);
        Assert.AreEqual("sideways", target.VerticalTypeRawToken);
        Assert.AreEqual(TextAnchor.Unknown, target.Anchor);
        Assert.AreEqual("CTR", target.AnchorRawToken);
        Assert.AreEqual(TextWrapping.Unknown, target.Wrap);
        Assert.AreEqual("balanced", target.WrapRawToken);
        Assert.AreEqual(3, harness.Sink.With("PS1103").Count);
        Assert.AreEqual("a:txBody/a:bodyPr/@vert", harness.Sink.With("PS1103")[0].Location!.XmlPath);
    }

    [TestMethod]
    public void EmptyToken_IsNotAValueAndIsReported()
    {
        using TextReadHarness harness = new("<a:bodyPr anchor=\"\" wrap=\"none\"/>");
        var target = new TextBodyProperties();

        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.IsNull(target.Anchor);
        Assert.AreEqual(TextWrapping.None, target.Wrap);
        _ = harness.Sink.Only("PS1103");
    }

    // ---- insets, columns -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void OneDeclaredInset_LeavesTheOthersUndeclared()
    {
        TextBodyProperties target = Read("<a:bodyPr tIns=\"0\"/>");

        Assert.IsNull(target.InsetLeft);
        Assert.AreEqual(0, target.InsetTop!.Value.Emu);
        Assert.IsNull(target.InsetRight);
        Assert.IsNull(target.InsetBottom);
    }

    [TestMethod]
    public void NegativeInset_IsKeptAsDeclaredWithoutADiagnostic()
    {
        TextBodyProperties target = Read("<a:bodyPr lIns=\"-91440\" bIns=\"91440\"/>");

        Assert.AreEqual(-91_440, target.InsetLeft!.Value.Emu);
        Assert.AreEqual(91_440, target.InsetBottom!.Value.Emu);
    }

    [TestMethod]
    public void InsetsInTheUniversalMeasureForm_AreReadInEmu()
    {
        // 1 inch is 914400 EMU, 1 cm is 360000 EMU.
        TextBodyProperties target = Read("<a:bodyPr lIns=\"1in\" rIns=\"1cm\"/>");

        Assert.AreEqual(914_400, target.InsetLeft!.Value.Emu);
        Assert.AreEqual(360_000, target.InsetRight!.Value.Emu);
    }

    [TestMethod]
    [DataRow("1", 1)]
    [DataRow("16", 16)]
    [DataRow("0", 1)]
    [DataRow("17", 16)]
    [DataRow("-4", 1)]
    [DataRow("2000", 16)]
    public void ColumnCount_IsClampedIntoOneToSixteenWithPs1103WhenOutside(string text, int expected)
    {
        using TextReadHarness harness = new("<a:bodyPr numCol=\"" + text + "\"/>");
        var target = new TextBodyProperties();

        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.AreEqual(expected, target.ColumnCount);
        bool outside = text is "0" or "17" or "-4" or "2000";
        harness.Sink.AssertCount("PS1103", outside ? 1 : 0);
        harness.Sink.AssertCount(outside ? 1 : 0);
    }

    [TestMethod]
    public void ColumnSpacing_IsClampedToZeroWithPs1103WhenNegative()
    {
        using TextReadHarness harness = new("<a:bodyPr spcCol=\"-12700\"/>");
        var target = new TextBodyProperties();

        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.AreEqual(0, target.ColumnSpacing!.Value.Emu);
        _ = harness.Sink.Only("PS1103");
    }

    // ---- autofit ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void NoAutofit_ReadsAsNone()
    {
        TextBodyProperties target = Read("<a:bodyPr><a:noAutofit/></a:bodyPr>");

        Assert.IsInstanceOfType<Autofit.None>(target.Autofit);
    }

    [TestMethod]
    public void SpAutoFit_ReadsAsShape()
    {
        TextBodyProperties target = Read("<a:bodyPr><a:spAutoFit/></a:bodyPr>");

        Assert.IsInstanceOfType<Autofit.Shape>(target.Autofit);
    }

    [TestMethod]
    public void NormAutofit_WithoutAttributes_DeclaresNeitherScaleNorReduction()
    {
        TextBodyProperties target = Read("<a:bodyPr><a:normAutofit/></a:bodyPr>");

        var normal = (Autofit.Normal)target.Autofit!;
        Assert.IsNull(normal.FontScale);
        Assert.IsNull(normal.LineSpacingReduction);
    }

    [TestMethod]
    [DataRow("fontScale=\"92500\" lnSpcReduction=\"10000\"", 92_500, 10_000)]
    [DataRow("fontScale=\"92.5%\" lnSpcReduction=\"20%\"", 92_500, 20_000)]
    [DataRow("fontScale=\"100000\" lnSpcReduction=\"0\"", 100_000, 0)]
    [DataRow("fontScale=\"1%\" lnSpcReduction=\"13200%\"", 1_000, 13_200_000)]
    public void NormAutofit_ReadsScaleAndReduction_AsIntegersAndPercentStrings(string attributes, int scaleUnits, int reductionUnits)
    {
        TextBodyProperties target = Read("<a:bodyPr><a:normAutofit " + attributes + "/></a:bodyPr>");

        var normal = (Autofit.Normal)target.Autofit!;
        Assert.AreEqual(scaleUnits, normal.FontScale!.Value.Units);
        Assert.AreEqual(reductionUnits, normal.LineSpacingReduction!.Value.Units);
    }

    [TestMethod]
    public void NormAutofit_OnlyFontScale_LeavesTheReductionUndeclared()
    {
        TextBodyProperties target = Read("<a:bodyPr><a:normAutofit fontScale=\"62500\"/></a:bodyPr>");

        var normal = (Autofit.Normal)target.Autofit!;
        Assert.AreEqual(62_500, normal.FontScale!.Value.Units);
        Assert.IsNull(normal.LineSpacingReduction);
    }

    [TestMethod]
    [DataRow("0", 1_000)]
    [DataRow("150000", 100_000)]
    public void NormAutofit_FontScaleOutsideItsRange_IsClampedWithPs1103(string text, int expectedUnits)
    {
        using TextReadHarness harness = new("<a:bodyPr><a:normAutofit fontScale=\"" + text + "\"/></a:bodyPr>");
        var target = new TextBodyProperties();

        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        var normal = (Autofit.Normal)target.Autofit!;
        Assert.AreEqual(expectedUnits, normal.FontScale!.Value.Units);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    public void NormAutofit_ReductionAboveItsRange_IsClampedWithPs1103()
    {
        using TextReadHarness harness = new("<a:bodyPr><a:normAutofit lnSpcReduction=\"14000000\"/></a:bodyPr>");
        var target = new TextBodyProperties();

        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.AreEqual(13_200_000, ((Autofit.Normal)target.Autofit!).LineSpacingReduction!.Value.Units);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    public void NormAutofit_InAStrictPackage_ReadsPercentStringsAndNotesIntegers()
    {
        using TextReadHarness harness = new("<a:bodyPr><a:normAutofit fontScale=\"92.5%\" lnSpcReduction=\"10000\"/></a:bodyPr>", ConformanceClass.Strict);
        var target = new TextBodyProperties();

        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        var normal = (Autofit.Normal)target.Autofit!;
        Assert.AreEqual(92_500, normal.FontScale!.Value.Units);
        Assert.AreEqual(10_000, normal.LineSpacingReduction!.Value.Units);
        harness.Sink.AssertNone("PS1103");
    }

    [TestMethod]
    public void MoreThanOneAutofitChoice_KeepsTheFirstAndReportsPs1103()
    {
        using TextReadHarness harness = new("<a:bodyPr><a:spAutoFit/><a:noAutofit/><a:normAutofit fontScale=\"50000\"/></a:bodyPr>");
        var target = new TextBodyProperties();

        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);
        harness.Finish();

        Assert.IsInstanceOfType<Autofit.Shape>(target.Autofit);
        // Two later choices are dropped, one diagnostic each.
        Assert.AreEqual(2, harness.Sink.With("PS1103").Count);
        harness.Sink.AssertCount(2);
        Assert.IsFalse(target.HasPreserved);
    }

    // ---- warp ---------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void PrstTxWarp_ReadsThePresetAndKeepsTextNoShapeApartFromNoWarp()
    {
        TextBodyProperties noShape = Read("<a:bodyPr><a:prstTxWarp prst=\"textNoShape\"><a:avLst/></a:prstTxWarp></a:bodyPr>");
        TextBodyProperties arch = Read("<a:bodyPr><a:prstTxWarp prst=\"textArchUp\"><a:avLst/></a:prstTxWarp></a:bodyPr>");
        TextBodyProperties none = Read("<a:bodyPr/>");

        Assert.IsNotNull(noShape.Warp);
        Assert.AreEqual(TextWarpPreset.NoShape, noShape.Warp.Preset);
        Assert.AreEqual(0, noShape.Warp.Adjustments.Count);
        Assert.AreEqual(TextWarpPreset.ArchUp, arch.Warp!.Preset);
        Assert.IsNull(none.Warp);
    }

    [TestMethod]
    public void PrstTxWarp_UnknownPreset_IsKeptWithItsToken()
    {
        using TextReadHarness harness = new("<a:bodyPr><a:prstTxWarp prst=\"textSpiral\"/></a:bodyPr>");
        var target = new TextBodyProperties();

        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.AreEqual(TextWarpPreset.Unknown, target.Warp!.Preset);
        Assert.AreEqual("textSpiral", target.Warp.RawToken);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    public void PrstTxWarp_WithoutPreset_IsDroppedWithPs1103()
    {
        using TextReadHarness harness = new("<a:bodyPr><a:prstTxWarp><a:avLst><a:gd name=\"adj\" fmla=\"val 5\"/></a:avLst></a:prstTxWarp><a:noAutofit/></a:bodyPr>");
        var target = new TextBodyProperties();

        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.IsNull(target.Warp);
        Assert.IsInstanceOfType<Autofit.None>(target.Autofit);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    public void PrstTxWarp_Guides_AreReadInFileOrderWithTheirFormulaText()
    {
        using TextReadHarness harness = new(
            "<a:bodyPr><a:prstTxWarp prst=\"textWave2\"><a:avLst><a:gd name=\"adj1\" fmla=\"val 12500\"/><a:gd name=\"adj2\" fmla=\"val  0\"/></a:avLst></a:prstTxWarp></a:bodyPr>");
        var target = new TextBodyProperties();

        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        TextWarp warp = target.Warp!;
        Assert.AreEqual(TextWarpPreset.Wave2, warp.Preset);
        Assert.AreEqual(2, warp.Adjustments.Count);
        Assert.AreEqual("adj1", warp.Adjustments[0].Name);
        Assert.AreEqual("val 12500", warp.Adjustments[0].Formula.Text);
        Assert.AreEqual("adj2", warp.Adjustments[1].Name);
        Assert.AreEqual("val  0", warp.Adjustments[1].Formula.Text);
        harness.Sink.AssertNone();
    }

    [TestMethod]
    public void PrstTxWarp_GuideWithABadFormulaOrNoName_IsDroppedWithPs1103()
    {
        using TextReadHarness harness = new(
            "<a:bodyPr><a:prstTxWarp prst=\"textWave2\"><a:avLst><a:gd name=\"adj1\" fmla=\"frobnicate 1\"/><a:gd fmla=\"val 5\"/><a:gd name=\"adj2\" fmla=\"val 7\"/></a:avLst></a:prstTxWarp></a:bodyPr>");
        var target = new TextBodyProperties();

        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.AreEqual(1, target.Warp!.Adjustments.Count);
        Assert.AreEqual("adj2", target.Warp.Adjustments[0].Name);
        Assert.AreEqual(1, harness.Sink.With("PS1103").Count);
    }

    [TestMethod]
    public void PrstTxWarp_MoreGuidesThanTheLimit_FailsTheLoad()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxGeometryGuides = 2 };
        using TextReadHarness harness = new(
            "<a:bodyPr><a:prstTxWarp prst=\"textWave2\"><a:avLst><a:gd name=\"a\" fmla=\"val 1\"/><a:gd name=\"b\" fmla=\"val 2\"/><a:gd name=\"c\" fmla=\"val 3\"/></a:avLst></a:prstTxWarp></a:bodyPr>",
            ConformanceClass.Transitional,
            limits);
        var target = new TextBodyProperties();

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder));
    }

    [TestMethod]
    public void MoreThanOneWarp_KeepsTheFirstAndReportsPs1103()
    {
        using TextReadHarness harness = new("<a:bodyPr><a:prstTxWarp prst=\"textPlain\"/><a:prstTxWarp prst=\"textStop\"/></a:bodyPr>");
        var target = new TextBodyProperties();

        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.AreEqual(TextWarpPreset.Plain, target.Warp!.Preset);
        _ = harness.Sink.Only("PS1103");
    }

    // ---- preservation -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ThreeDElements_AreMappedToTheModel()
    {
        const string Content =
            "<a:bodyPr><a:prstTxWarp prst=\"textPlain\"/><a:normAutofit/>"
            + "<a:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d>"
            + "<a:sp3d extrusionH=\"12700\"/>"
            + "</a:bodyPr>";
        using TextReadHarness harness = new(Content);
        var target = new TextBodyProperties();

        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);
        harness.Finish();

        Assert.AreEqual(PresetCamera.OrthographicFront, target.Scene3D!.Camera.Preset);
        Assert.AreEqual(new Length(12700), ((Text3DSpec.Extruded)target.Text3D!).Shape.ExtrusionHeight);
        Assert.IsEmpty(target.Preserved);
        harness.Sink.AssertNone();
    }

    [TestMethod]
    public void FlatTx_IsMappedToTheModel()
    {
        using TextReadHarness harness = new("<a:bodyPr><a:flatTx z=\"635\"/></a:bodyPr>");
        var target = new TextBodyProperties();

        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);
        harness.Finish();

        Assert.AreEqual(new Text3DSpec.Flat(new Length(635)), target.Text3D);
        Assert.IsEmpty(target.Preserved);
    }

    [TestMethod]
    public void UnknownChild_AfterADroppedDuplicate_IsAnchoredByTheMappedChildrenOnly()
    {
        // The second autofit is dropped, so it does not count: x:extra sits behind the one mapped child.
        using TextReadHarness harness = new("<a:bodyPr><a:noAutofit/><a:spAutoFit/><x:extra/></a:bodyPr>");
        var target = new TextBodyProperties();

        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);
        harness.Finish();

        Assert.AreEqual("Element x:extra BeforeChild(1)", string.Join("|", TextReadHarness.Describe(target.Preserved)));
    }

    [TestMethod]
    public void ExtLst_IsKeptAtTheExtensionListAnchor()
    {
        using TextReadHarness harness = new(
            "<a:bodyPr><a:noAutofit/><a:extLst><a:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000001}\"><x:data xmlns:x=\"urn:test:x\" v=\"1\"/></a:ext></a:extLst></a:bodyPr>");
        var target = new TextBodyProperties();

        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);
        harness.Finish();

        PreservedPayload payload = target.Preserved.Single();
        Assert.AreEqual(PreservedKind.Extension, payload.Kind);
        Assert.AreEqual(PreservedAnchor.ExtensionList, payload.Anchor);
        Assert.Contains("urn:test:x", payload.Text!);
        Assert.IsInstanceOfType<Autofit.None>(target.Autofit);
    }

    [TestMethod]
    public void UnknownAttributes_AreKeptAtTheAttributesAnchor_AndKnownOnesAreNot()
    {
        using TextReadHarness harness = new("<a:bodyPr wrap=\"none\" foo=\"1\" x:bar=\"2\"/>");
        var target = new TextBodyProperties();

        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);
        harness.Finish();

        Assert.AreEqual(TextWrapping.None, target.Wrap);
        PreservedPayload[] payloads = [.. target.Preserved];
        Assert.AreEqual(2, payloads.Length);
        Assert.IsTrue(payloads.All(static p => p.Kind == PreservedKind.Attribute && p.Anchor == PreservedAnchor.Attributes));
        Assert.AreEqual("foo|bar", string.Join("|", payloads.Select(static p => p.LocalName)));
        Assert.AreEqual("1", payloads[0].Text);
        Assert.AreEqual("2", payloads[1].Text);
    }

    [TestMethod]
    public void WithoutARecorder_UnknownContentIsDropped_AndTheKnownContentIsRead()
    {
        using TextReadHarness harness = new("<a:bodyPr foo=\"1\" anchor=\"b\"><a:scene3d/><a:spAutoFit/></a:bodyPr>");
        var target = new TextBodyProperties();

        BodyPropertiesReader.Read(harness.Context, harness.Reader, target);

        Assert.AreEqual(TextAnchor.Bottom, target.Anchor);
        Assert.IsInstanceOfType<Autofit.Shape>(target.Autofit);
        Assert.IsFalse(target.HasPreserved);
        Assert.AreEqual("EndElement:bodyPr", harness.Position());
    }

    // ---- position and repair ----------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_LeavesTheReaderOnTheEndTag_OrOnTheStartTagOfAnEmptyElement()
    {
        using (TextReadHarness full = new("<a:bodyPr><a:noAutofit/></a:bodyPr><a:lstStyle/>"))
        {
            BodyPropertiesReader.Read(full.Context, full.Reader, new TextBodyProperties(), full.Recorder);
            Assert.AreEqual("EndElement:bodyPr", full.Position());
            Assert.IsTrue(full.Reader.Read());
            Assert.AreEqual("Element:lstStyle", full.Position());
        }

        using (TextReadHarness empty = new("<a:bodyPr anchor=\"t\"/><a:lstStyle/>"))
        {
            BodyPropertiesReader.Read(empty.Context, empty.Reader, new TextBodyProperties(), empty.Recorder);
            Assert.AreEqual("Element:bodyPr", empty.Position());
            Assert.IsTrue(empty.Reader.Read());
            Assert.AreEqual("Element:lstStyle", empty.Position());
        }
    }

    [TestMethod]
    public void Read_OnAnAttribute_MovesBackToTheElement()
    {
        using TextReadHarness harness = new("<a:bodyPr anchor=\"b\"/>");
        _ = harness.Reader.MoveToFirstAttribute();
        var target = new TextBodyProperties();

        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.AreEqual(TextAnchor.Bottom, target.Anchor);
    }

    [TestMethod]
    public void Read_NotOnAnElement_Throws()
    {
        using TextReadHarness harness = new("<a:bodyPr/>");
        while (harness.Reader.NodeType != XmlNodeType.EndElement && harness.Reader.Read())
        {
        }

        _ = Assert.ThrowsExactly<ArgumentException>(() => BodyPropertiesReader.Read(harness.Context, harness.Reader, new TextBodyProperties(), harness.Recorder));
    }

    [TestMethod]
    public void ReportMissing_ReportsPs1101AtTheTextBody()
    {
        using TextReadHarness harness = new("<a:lstStyle/><a:p/>");

        BodyPropertiesReader.ReportMissing(harness.Context, harness.Reader);

        Diagnostic diagnostic = harness.Sink.Only("PS1101");
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual(TextReadHarness.PartName, diagnostic.Location!.PartName);
    }

    [TestMethod]
    public void ReportMissing_RejectsNullArguments()
    {
        using TextReadHarness harness = new("<a:bodyPr/>");

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => BodyPropertiesReader.ReportMissing(null!, harness.Reader));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => BodyPropertiesReader.ReportMissing(harness.Context, null!));
    }

    [TestMethod]
    public void Read_RejectsNullArguments()
    {
        using TextReadHarness harness = new("<a:bodyPr/>");
        var target = new TextBodyProperties();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => BodyPropertiesReader.Read(null!, harness.Reader, target));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => BodyPropertiesReader.Read(harness.Context, null!, target));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => BodyPropertiesReader.Read(harness.Context, harness.Reader, null!));
    }

    [TestMethod]
    public void StrictNamespace_ReadsWithTheSameMapping()
    {
        using TextReadHarness harness = new(
            "<a:bodyPr wrap=\"none\" lIns=\"100\"><a:prstTxWarp prst=\"textStop\"/><a:spAutoFit/></a:bodyPr>", ConformanceClass.Strict);
        var target = new TextBodyProperties();

        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.AreEqual(TextWrapping.None, target.Wrap);
        Assert.AreEqual(100, target.InsetLeft!.Value.Emu);
        Assert.AreEqual(TextWarpPreset.Stop, target.Warp!.Preset);
        Assert.IsInstanceOfType<Autofit.Shape>(target.Autofit);
    }

    [TestMethod]
    public void ReadsOnlyTheBodyPrOfTextBody_AndMarksNothingPreservedForAKnownDocument()
    {
        using TextReadHarness harness = new("<a:bodyPr rot=\"60000\"/><a:lstStyle/><a:p><a:r><a:t>x</a:t></a:r></a:p>");
        var target = new TextBodyProperties();

        BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);
        harness.Finish();

        Assert.AreEqual(60_000, target.Rotation!.Value.Units);
        CollectionAssert.AreEqual(s_noPayloads, TextReadHarness.Describe(target.Preserved));
        CollectionAssert.AreEqual(s_noPayloads, TextReadHarness.Describe(harness.Root.Preserved));
    }

    // Keeps the helper that reads into a returned harness referenced, for the tests that need to look at the sink afterwards.
    [TestMethod]
    public void HarnessHelper_ReturnsTheSinkOfTheRead()
    {
        TextBodyProperties target = Read("<a:bodyPr numCol=\"20\"/>", out TextReadHarness harness);
        using (harness)
        {
            Assert.AreEqual(16, target.ColumnCount);
            _ = harness.Sink.Only("PS1103");
        }
    }
}
