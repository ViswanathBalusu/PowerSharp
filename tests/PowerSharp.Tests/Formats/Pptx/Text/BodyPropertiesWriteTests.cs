// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Text;

/// <summary>
/// Tests of the writer of <c>a:bodyPr</c> (<see cref="BodyPropertiesWriter"/>, T11.02.02, SR-TXT-001, SR-TXT-018 to SR-TXT-020, SR-TXT-022, SR-TXT-028, SR-TXT-163, SR-TXT-164,
/// SR-TXT-167). The expected texts are written by hand from the attribute and child order of <c>CT_TextBodyProperties</c> in ECMA-376 Part 1 section 21.1.2.1.1 and the value forms of
/// spec 11 section 5.1 (integer EMU, 1/60,000 degree and 1/1,000 percent in Transitional, percent strings in Strict); the round-trip tests read the fixtures of the reader tests with
/// <see cref="BodyPropertiesReader"/>, write them and read the result again.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-TXT-001")]
[Requirement("SR-TXT-018")]
[Requirement("SR-TXT-019")]
[Requirement("SR-TXT-020")]
[Requirement("SR-TXT-022")]
[Requirement("SR-TXT-028")]
[Requirement("SR-TXT-163")]
[Requirement("SR-TXT-164")]
[Requirement("SR-TXT-167")]
public sealed class BodyPropertiesWriteTests
{
    private const string ExtLst = "<a:extLst><a:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000002}\"><x:data xmlns:x=\"urn:test:x\" v=\"1\"/></a:ext></a:extLst>";

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static string Write(
        TextBodyProperties source,
        IReadOnlyList<GeometryGuide>? guides = null,
        OoxmlConformance conformance = OoxmlConformance.Transitional,
        bool withEmitter = true)
    {
        var sink = new RecordingDiagnosticsSink();
        string xml = TextPropertiesWriteHarness.Run(
            (writer, emitter, _) => BodyPropertiesWriter.Write(writer, source, withEmitter ? emitter : null, guides),
            sink,
            [source],
            conformance);
        sink.AssertNone();
        return TextPropertiesWriteHarness.WithoutDeclarations(xml);
    }

    private static TextBodyProperties Read(string bodyPr, out IReadOnlyList<GeometryGuide> guides, ConformanceClass conformance = ConformanceClass.Transitional)
    {
        using TextReadHarness harness = new(bodyPr, conformance);
        var target = new TextBodyProperties();
        guides = BodyPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder).WarpGuides;
        harness.Finish();
        return target;
    }

    // Reads a fixture, writes it and reads the written text; both reads must give the same model, and the written text is returned.
    private static string RoundTrip(string bodyPr)
    {
        TextBodyProperties first = Read(bodyPr, out IReadOnlyList<GeometryGuide> firstGuides);
        string written = Write(first, firstGuides);
        TextBodyProperties second = Read(written, out IReadOnlyList<GeometryGuide> secondGuides);
        Assert.AreEqual(Dump(first, firstGuides), Dump(second, secondGuides), "Written: " + written);
        Assert.AreEqual(written, Write(second, secondGuides), "A second write differs.");
        return written;
    }

    private static GeometryGuide Guide(string name, string formula)
    {
        return new GeometryGuide(name, GuideFormula.Parse(formula, name));
    }

    // Every declared member of the properties, the raw tokens, the guides and the preserved content (with its anchors), in one text.
    private static string Dump(TextBodyProperties p, IReadOnlyList<GeometryGuide> guides)
    {
        string autofit = p.Autofit switch
        {
            null => "-",
            Autofit.None => "none",
            Autofit.Shape => "shape",
            Autofit.Normal n => "normal:" + n.FontScale?.Units + ":" + n.LineSpacingReduction?.Units,
            _ => "?",
        };
        string preserved = string.Join(
            ",",
            p.Preserved.Select(static x => TextReadHarness.Describe(x) + "=" + TextPropertiesWriteHarness.WithoutDeclarations(x.Text ?? string.Empty)));
        return string.Join(
            ";",
            "rot=" + p.Rotation?.Units,
            "spcFirstLastPara=" + p.SpaceFirstLastParagraph,
            "vertOverflow=" + p.VerticalOverflow + "/" + p.VerticalOverflowRawToken,
            "horzOverflow=" + p.HorizontalOverflow + "/" + p.HorizontalOverflowRawToken,
            "vert=" + p.VerticalType + "/" + p.VerticalTypeRawToken,
            "wrap=" + p.Wrap + "/" + p.WrapRawToken,
            "ins=" + p.InsetLeft?.Emu + "," + p.InsetTop?.Emu + "," + p.InsetRight?.Emu + "," + p.InsetBottom?.Emu,
            "numCol=" + p.ColumnCount,
            "spcCol=" + p.ColumnSpacing?.Emu,
            "rtlCol=" + p.RightToLeftColumns,
            "fromWordArt=" + p.FromWordArt,
            "anchor=" + p.Anchor + "/" + p.AnchorRawToken,
            "anchorCtr=" + p.AnchorCenter,
            "forceAA=" + p.ForceAntialias,
            "upright=" + p.Upright,
            "compatLnSpc=" + p.CompatibleLineSpacing,
            "warp=" + p.WarpPreset + "/" + p.WarpPresetRawToken,
            "guides=" + string.Join(",", guides.Select(static g => g.Name + ":" + g.Formula.Text)),
            "autofit=" + autofit,
            "preserved=" + preserved);
    }

    // ---- element and attributes (SR-TXT-001, SR-TXT-018, SR-TXT-019) -----------------------------------------------------------------

    [TestMethod]
    public void NothingDeclared_IsWrittenAsAnEmptyBodyPr()
    {
        Assert.AreEqual("<a:bodyPr />", Write(new TextBodyProperties()));
    }

    [TestMethod]
    public void AllNineteenAttributes_AreWrittenInSchemaOrder_WithBooleansAsOneAndZero()
    {
        var source = new TextBodyProperties
        {
            // Set in an order that is not the schema order.
            CompatibleLineSpacing = false,
            Upright = true,
            ForceAntialias = false,
            AnchorCenter = true,
            Anchor = TextAnchor.Center,
            FromWordArt = true,
            RightToLeftColumns = true,
            ColumnSpacing = new Length(63_500),
            ColumnCount = 3,
            InsetBottom = new Length(50_800),
            InsetRight = new Length(38_100),
            InsetTop = new Length(25_400),
            InsetLeft = new Length(12_700),
            Wrap = TextWrapping.None,
            VerticalType = VerticalTextKind.Vertical270,
            HorizontalOverflow = TextHorizontalOverflow.Clip,
            VerticalOverflow = TextVerticalOverflow.Ellipsis,
            SpaceFirstLastParagraph = true,
            Rotation = new Angle(5_400_000),
        };

        Assert.AreEqual(
            "<a:bodyPr rot=\"5400000\" spcFirstLastPara=\"1\" vertOverflow=\"ellipsis\" horzOverflow=\"clip\" vert=\"vert270\" wrap=\"none\" "
            + "lIns=\"12700\" tIns=\"25400\" rIns=\"38100\" bIns=\"50800\" numCol=\"3\" spcCol=\"63500\" rtlCol=\"1\" fromWordArt=\"1\" anchor=\"ctr\" "
            + "anchorCtr=\"1\" forceAA=\"0\" upright=\"1\" compatLnSpc=\"0\" />",
            Write(source));
    }

    [TestMethod]
    public void ADeclaredDefault_IsWritten_AndAnUndeclaredOneIsNot()
    {
        var source = new TextBodyProperties
        {
            Wrap = TextWrapping.Square,
            InsetLeft = new Length(91_440),
            ColumnCount = 1,
            SpaceFirstLastParagraph = false,
            Rotation = new Angle(0),
        };

        Assert.AreEqual("<a:bodyPr rot=\"0\" spcFirstLastPara=\"0\" wrap=\"square\" lIns=\"91440\" numCol=\"1\" />", Write(source));
    }

    [TestMethod]
    public void OneDeclaredInset_IsTheOnlyInsetWritten()
    {
        Assert.AreEqual("<a:bodyPr tIns=\"0\" />", Write(new TextBodyProperties { InsetTop = Length.Zero }));
    }

    [TestMethod]
    public void NegativeInset_IsWrittenAsDeclared()
    {
        Assert.AreEqual("<a:bodyPr lIns=\"-91440\" bIns=\"91440\" />", RoundTrip("<a:bodyPr lIns=\"-91440\" bIns=\"91440\" />"));
    }

    [TestMethod]
    public void Rotation_IsWrittenWithoutNormalization()
    {
        foreach (int units in new[] { -2_700_000, 0, 21_600_000 })
        {
            string text = units.ToString(System.Globalization.CultureInfo.InvariantCulture);

            Assert.AreEqual("<a:bodyPr rot=\"" + text + "\" />", Write(new TextBodyProperties { Rotation = new Angle(units) }));
        }
    }

    [TestMethod]
    public void EnumerationTokens_AreWrittenForEveryMember()
    {
        // The schema tokens of ST_TextVertOverflowType, ST_TextHorzOverflowType, ST_TextVerticalType, ST_TextWrappingType and ST_TextAnchoringType, written out by hand.
        (TextVerticalOverflow Member, string Token)[] vertOverflow =
            [(TextVerticalOverflow.Overflow, "overflow"), (TextVerticalOverflow.Ellipsis, "ellipsis"), (TextVerticalOverflow.Clip, "clip")];
        (TextHorizontalOverflow Member, string Token)[] horzOverflow = [(TextHorizontalOverflow.Overflow, "overflow"), (TextHorizontalOverflow.Clip, "clip")];
        (VerticalTextKind Member, string Token)[] vert =
        [
            (VerticalTextKind.Horizontal, "horz"), (VerticalTextKind.Vertical, "vert"), (VerticalTextKind.Vertical270, "vert270"), (VerticalTextKind.WordArtVertical, "wordArtVert"),
            (VerticalTextKind.EastAsianVertical, "eaVert"), (VerticalTextKind.MongolianVertical, "mongolianVert"), (VerticalTextKind.WordArtVerticalRtl, "wordArtVertRtl"),
        ];
        (TextWrapping Member, string Token)[] wrap = [(TextWrapping.None, "none"), (TextWrapping.Square, "square")];
        (TextAnchor Member, string Token)[] anchor =
            [(TextAnchor.Top, "t"), (TextAnchor.Center, "ctr"), (TextAnchor.Bottom, "b"), (TextAnchor.Justified, "just"), (TextAnchor.Distributed, "dist")];

        foreach ((TextVerticalOverflow member, string token) in vertOverflow)
        {
            Assert.AreEqual("<a:bodyPr vertOverflow=\"" + token + "\" />", Write(new TextBodyProperties { VerticalOverflow = member }), token);
        }

        foreach ((TextHorizontalOverflow member, string token) in horzOverflow)
        {
            Assert.AreEqual("<a:bodyPr horzOverflow=\"" + token + "\" />", Write(new TextBodyProperties { HorizontalOverflow = member }), token);
        }

        foreach ((VerticalTextKind member, string token) in vert)
        {
            Assert.AreEqual("<a:bodyPr vert=\"" + token + "\" />", Write(new TextBodyProperties { VerticalType = member }), token);
        }

        foreach ((TextWrapping member, string token) in wrap)
        {
            Assert.AreEqual("<a:bodyPr wrap=\"" + token + "\" />", Write(new TextBodyProperties { Wrap = member }), token);
        }

        foreach ((TextAnchor member, string token) in anchor)
        {
            // anchor and anchorCtr are independent: only the declared one is written.
            Assert.AreEqual("<a:bodyPr anchor=\"" + token + "\" />", Write(new TextBodyProperties { Anchor = member }), token);
        }
    }

    [TestMethod]
    public void UnknownTokens_AreWrittenBackAsTheirRawToken()
    {
        const string Fixture = "<a:bodyPr vertOverflow=\"fade\" horzOverflow=\"wrapAround\" vert=\"sideways\" wrap=\"balanced\" anchor=\"CTR\" />";

        Assert.AreEqual(Fixture, RoundTrip(Fixture));
    }

    [TestMethod]
    [DataRow("true", "1")]
    [DataRow("false", "0")]
    [DataRow("1", "1")]
    [DataRow("0", "0")]
    public void Booleans_AreWrittenAsOneOrZeroWhateverFormTheFileUsed(string read, string written)
    {
        string fixture = "<a:bodyPr spcFirstLastPara=\"" + read + "\" rtlCol=\"" + read + "\" fromWordArt=\"" + read + "\" anchorCtr=\"" + read + "\" forceAA=\"" + read
            + "\" upright=\"" + read + "\" compatLnSpc=\"" + read + "\" />";
        string expected = "<a:bodyPr spcFirstLastPara=\"" + written + "\" rtlCol=\"" + written + "\" fromWordArt=\"" + written + "\" anchorCtr=\"" + written + "\" forceAA=\""
            + written + "\" upright=\"" + written + "\" compatLnSpc=\"" + written + "\" />";

        Assert.AreEqual(expected, RoundTrip(fixture));
    }

    [TestMethod]
    public void ValueOutsideItsRange_IsWrittenBackAsInTheFile_WhileUnedited()
    {
        // SR-TXT-162: the model holds the clamped value, and the lexical value of the file is written back while the property is unedited (TextValueForms).
        string written = RoundTrip("<a:bodyPr numCol=\"17\" spcCol=\"-12700\" />");

        Assert.AreEqual("<a:bodyPr numCol=\"17\" spcCol=\"-12700\" />", written);
    }

    // ---- autofit (SR-TXT-022) ---------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void NoAutofit_AndSpAutoFit_AreWrittenAsEmptyElements()
    {
        Assert.AreEqual("<a:bodyPr><a:noAutofit /></a:bodyPr>", Write(new TextBodyProperties { Autofit = new Autofit.None() }));
        Assert.AreEqual("<a:bodyPr><a:spAutoFit /></a:bodyPr>", Write(new TextBodyProperties { Autofit = new Autofit.Shape() }));
    }

    [TestMethod]
    public void NormAutofit_WritesFontScaleAndReductionOnlyWhenDeclared()
    {
        Assert.AreEqual("<a:bodyPr><a:normAutofit /></a:bodyPr>", Write(new TextBodyProperties { Autofit = new Autofit.Normal() }));
        Assert.AreEqual(
            "<a:bodyPr><a:normAutofit fontScale=\"62500\" /></a:bodyPr>",
            Write(new TextBodyProperties { Autofit = new Autofit.Normal(fontScale: new Ratio(62_500)) }));
        Assert.AreEqual(
            "<a:bodyPr><a:normAutofit lnSpcReduction=\"20000\" /></a:bodyPr>",
            Write(new TextBodyProperties { Autofit = new Autofit.Normal(lineSpacingReduction: new Ratio(20_000)) }));
        Assert.AreEqual(
            "<a:bodyPr><a:normAutofit fontScale=\"92500\" lnSpcReduction=\"10000\" /></a:bodyPr>",
            Write(new TextBodyProperties { Autofit = new Autofit.Normal(new Ratio(92_500), new Ratio(10_000)) }));
    }

    [TestMethod]
    public void NormAutofit_DeclaredDefaults_AreWritten()
    {
        // A declared 100 % scale and a declared 0 reduction are declarations (SR-TXT-022 writes them "only when declared").
        Assert.AreEqual(
            "<a:bodyPr><a:normAutofit fontScale=\"100000\" lnSpcReduction=\"0\" /></a:bodyPr>",
            Write(new TextBodyProperties { Autofit = new Autofit.Normal(new Ratio(100_000), Ratio.Zero) }));
    }

    [TestMethod]
    public void NormAutofit_InStrictOutput_WritesPercentStrings()
    {
        var source = new TextBodyProperties { Autofit = new Autofit.Normal(new Ratio(92_500), new Ratio(10_000)) };

        Assert.AreEqual(
            "<a:bodyPr><a:normAutofit fontScale=\"92.5%\" lnSpcReduction=\"10%\" /></a:bodyPr>",
            Write(source, conformance: OoxmlConformance.Strict));
    }

    [TestMethod]
    public void NormAutofit_ReadFromEitherForm_RoundTripsToTheIntegerForm()
    {
        Assert.AreEqual(
            "<a:bodyPr><a:normAutofit fontScale=\"92500\" lnSpcReduction=\"20000\" /></a:bodyPr>",
            RoundTrip("<a:bodyPr><a:normAutofit fontScale=\"92.5%\" lnSpcReduction=\"20%\" /></a:bodyPr>"));
    }

    // ---- warp (SR-TXT-025, SR-TXT-026) ------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Warp_WithGuides_WritesThemInTheOrderGiven()
    {
        var source = new TextBodyProperties { WarpPreset = TextWarpPreset.Wave2 };
        GeometryGuide[] guides = [Guide("adj2", "val 0"), Guide("adj1", "val 12500")];

        Assert.AreEqual(
            "<a:bodyPr><a:prstTxWarp prst=\"textWave2\"><a:avLst><a:gd name=\"adj2\" fmla=\"val 0\" /><a:gd name=\"adj1\" fmla=\"val 12500\" /></a:avLst></a:prstTxWarp></a:bodyPr>",
            Write(source, guides));
    }

    [TestMethod]
    public void Warp_WithoutGuides_WritesAnEmptyAvLst_AsPowerPointDoes()
    {
        Assert.AreEqual(
            "<a:bodyPr><a:prstTxWarp prst=\"textNoShape\"><a:avLst /></a:prstTxWarp></a:bodyPr>",
            Write(new TextBodyProperties { WarpPreset = TextWarpPreset.NoShape }));
    }

    [TestMethod]
    public void Guides_WithoutADeclaredWarp_AreNotWritten()
    {
        Assert.AreEqual("<a:bodyPr />", Write(new TextBodyProperties(), [Guide("adj1", "val 1")]));
    }

    [TestMethod]
    public void Warp_KeepsTheFormulaTextOfTheFile_AndAnUnknownPresetIsWrittenBack()
    {
        string written = RoundTrip(
            "<a:bodyPr><a:prstTxWarp prst=\"textSpiral\"><a:avLst><a:gd name=\"adj1\" fmla=\"val 12500\"/><a:gd name=\"adj2\" fmla=\"val  0\"/></a:avLst></a:prstTxWarp></a:bodyPr>");

        Assert.AreEqual(
            "<a:bodyPr><a:prstTxWarp prst=\"textSpiral\"><a:avLst><a:gd name=\"adj1\" fmla=\"val 12500\" /><a:gd name=\"adj2\" fmla=\"val  0\" /></a:avLst></a:prstTxWarp></a:bodyPr>",
            written);
    }

    [TestMethod]
    public void EveryWarpPresetToken_IsWrittenAsItsSchemaToken()
    {
        string[] tokens =
        [
            "textNoShape", "textPlain", "textStop", "textTriangle", "textTriangleInverted", "textChevron", "textChevronInverted", "textRingInside", "textRingOutside", "textArchUp",
            "textArchDown", "textCircle", "textButton", "textArchUpPour", "textArchDownPour", "textCirclePour", "textButtonPour", "textCurveUp", "textCurveDown", "textCanUp",
            "textCanDown", "textWave1", "textWave2", "textDoubleWave1", "textWave4", "textInflate", "textDeflate", "textInflateBottom", "textDeflateBottom", "textInflateTop",
            "textDeflateTop", "textDeflateInflate", "textDeflateInflateDeflate", "textFadeRight", "textFadeLeft", "textFadeUp", "textFadeDown", "textSlantUp", "textSlantDown",
            "textCascadeUp", "textCascadeDown",
        ];
        Assert.HasCount(41, tokens);

        foreach (string token in tokens)
        {
            TextBodyProperties read = Read("<a:bodyPr><a:prstTxWarp prst=\"" + token + "\"><a:avLst/></a:prstTxWarp></a:bodyPr>", out _);

            Assert.AreEqual(
                "<a:bodyPr><a:prstTxWarp prst=\"" + token + "\"><a:avLst /></a:prstTxWarp></a:bodyPr>",
                Write(read),
                token);
        }
    }

    // ---- children order and preserved content (SR-TXT-020, SR-TXT-028, SR-TXT-163, SR-TXT-164) -----------------------------------------

    [TestMethod]
    public void Children_AreWrittenAsWarp_Autofit_ThreeD_ExtensionList()
    {
        string written = RoundTrip(
            "<a:bodyPr anchor=\"ctr\"><a:prstTxWarp prst=\"textPlain\"><a:avLst/></a:prstTxWarp><a:normAutofit fontScale=\"50000\"/>"
            + "<a:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d><a:sp3d extrusionH=\"12700\"/>" + ExtLst + "</a:bodyPr>");

        int warp = written.IndexOf("<a:prstTxWarp", StringComparison.Ordinal);
        int autofit = written.IndexOf("<a:normAutofit", StringComparison.Ordinal);
        int scene = written.IndexOf("<a:scene3d", StringComparison.Ordinal);
        int shape = written.IndexOf("<a:sp3d", StringComparison.Ordinal);
        int extensions = written.IndexOf("<a:extLst", StringComparison.Ordinal);
        Assert.IsTrue(warp > 0 && warp < autofit && autofit < scene && scene < shape && shape < extensions, written);
        Assert.IsTrue(written.StartsWith("<a:bodyPr anchor=\"ctr\">", StringComparison.Ordinal), written);
        Assert.IsTrue(written.EndsWith("</a:extLst></a:bodyPr>", StringComparison.Ordinal), written);
    }

    [TestMethod]
    public void FlatTx_IsWrittenBackWhereItSat()
    {
        string written = RoundTrip("<a:bodyPr><a:noAutofit/><a:flatTx z=\"635\"/></a:bodyPr>");

        Assert.AreEqual("<a:bodyPr><a:noAutofit /><a:flatTx z=\"635\" /></a:bodyPr>", TextPropertiesWriteHarness.WithoutDeclarations(written).Replace("<a:flatTx z=\"635\"/>", "<a:flatTx z=\"635\" />", StringComparison.Ordinal));
    }

    [TestMethod]
    public void UnknownChildren_AreWrittenBackBetweenTheMappedChildrenWhereTheyStood()
    {
        string written = RoundTrip("<a:bodyPr><x:first/><a:prstTxWarp prst=\"textPlain\"/><x:second/><a:spAutoFit/><x:third/></a:bodyPr>");

        int first = written.IndexOf("<x:first", StringComparison.Ordinal);
        int warp = written.IndexOf("<a:prstTxWarp", StringComparison.Ordinal);
        int second = written.IndexOf("<x:second", StringComparison.Ordinal);
        int autofit = written.IndexOf("<a:spAutoFit", StringComparison.Ordinal);
        int third = written.IndexOf("<x:third", StringComparison.Ordinal);
        Assert.IsTrue(first > 0 && first < warp && warp < second && second < autofit && autofit < third, written);
    }

    [TestMethod]
    public void PreservedContent_BehindARemovedChild_IsStillWrittenAfterTheChildrenThatRemain()
    {
        TextBodyProperties source = Read("<a:bodyPr><a:prstTxWarp prst=\"textPlain\"/><a:noAutofit/><a:scene3d><a:camera prst=\"orthographicFront\"/></a:scene3d></a:bodyPr>", out _);
        source.WarpPreset = null;

        string written = Write(source);

        Assert.IsTrue(written.StartsWith("<a:bodyPr><a:noAutofit />", StringComparison.Ordinal), written);
        Assert.Contains("<a:scene3d>", written);
        Assert.IsTrue(written.IndexOf("<a:noAutofit", StringComparison.Ordinal) < written.IndexOf("<a:scene3d", StringComparison.Ordinal), written);
    }

    [TestMethod]
    public void ExtensionList_IsWrittenLast_AndItsExtensionsKeepTheirOrder()
    {
        const string Two =
            "<a:extLst><a:ext uri=\"{AAAAAAAA-0000-0000-0000-00000000000B}\"><x:b xmlns:x=\"urn:test:x\"/></a:ext><a:ext uri=\"{AAAAAAAA-0000-0000-0000-00000000000A}\"><x:a xmlns:x=\"urn:test:x\"/></a:ext></a:extLst>";
        string written = RoundTrip("<a:bodyPr><a:noAutofit/>" + Two + "</a:bodyPr>");

        Assert.IsTrue(written.IndexOf("000B", StringComparison.Ordinal) < written.IndexOf("000A", StringComparison.Ordinal), written);
        Assert.IsTrue(written.IndexOf("<a:noAutofit", StringComparison.Ordinal) < written.IndexOf("<a:extLst", StringComparison.Ordinal), written);
    }

    [TestMethod]
    public void UnknownAttributes_AreWrittenAfterTheKnownOnes_AtTheSameElement()
    {
        string written = RoundTrip("<a:bodyPr dirty=\"0\" anchor=\"ctr\" x:note=\"n\" wrap=\"none\" />");

        Assert.IsTrue(written.StartsWith("<a:bodyPr wrap=\"none\" anchor=\"ctr\" dirty=\"0\" ", StringComparison.Ordinal), written);
        Assert.Contains("note=\"n\"", written);
    }

    [TestMethod]
    public void WithoutAnEmitter_PreservedContentIsDropped_AndTheKnownContentIsWritten()
    {
        TextBodyProperties source = Read(
            "<a:bodyPr foo=\"1\" anchor=\"b\"><x:first/><a:noAutofit/><a:scene3d><a:camera prst=\"orthographicFront\"/></a:scene3d>" + ExtLst + "</a:bodyPr>",
            out _);
        Assert.IsTrue(source.HasPreserved);

        Assert.AreEqual("<a:bodyPr anchor=\"b\"><a:noAutofit /></a:bodyPr>", Write(source, withEmitter: false));
    }

    // ---- round trips of the reader fixtures (T11.02.01) ----------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("<a:bodyPr />")]
    [DataRow("<a:bodyPr rot=\"5400000\" spcFirstLastPara=\"1\" vertOverflow=\"ellipsis\" horzOverflow=\"clip\" vert=\"vert270\" wrap=\"none\" lIns=\"12700\" tIns=\"25400\" rIns=\"38100\" bIns=\"50800\" numCol=\"3\" spcCol=\"63500\" rtlCol=\"1\" fromWordArt=\"1\" anchor=\"ctr\" anchorCtr=\"1\" forceAA=\"0\" upright=\"1\" compatLnSpc=\"0\" />")]
    [DataRow("<a:bodyPr tIns=\"0\" />")]
    [DataRow("<a:bodyPr lIns=\"-91440\" bIns=\"91440\" />")]
    [DataRow("<a:bodyPr><a:noAutofit /></a:bodyPr>")]
    [DataRow("<a:bodyPr><a:spAutoFit /></a:bodyPr>")]
    [DataRow("<a:bodyPr><a:normAutofit /></a:bodyPr>")]
    [DataRow("<a:bodyPr><a:normAutofit fontScale=\"62500\" /></a:bodyPr>")]
    [DataRow("<a:bodyPr><a:normAutofit fontScale=\"1000\" lnSpcReduction=\"13200000\" /></a:bodyPr>")]
    [DataRow("<a:bodyPr wrap=\"square\" rtlCol=\"0\" anchor=\"t\"><a:prstTxWarp prst=\"textNoShape\"><a:avLst /></a:prstTxWarp><a:normAutofit fontScale=\"92500\" lnSpcReduction=\"10000\" /></a:bodyPr>")]
    [DataRow("<a:bodyPr><a:prstTxWarp prst=\"textWave2\"><a:avLst><a:gd name=\"adj1\" fmla=\"val 12500\" /><a:gd name=\"adj2\" fmla=\"val 0\" /></a:avLst></a:prstTxWarp></a:bodyPr>")]
    public void CanonicalFixtures_WriteBackToTheSameText(string fixture)
    {
        Assert.AreEqual(fixture, RoundTrip(fixture));
    }

    [TestMethod]
    public void TheSameModel_WritesTheSameBytes()
    {
        TextBodyProperties source = Read("<a:bodyPr wrap=\"none\" x:n=\"1\"><a:noAutofit/><x:late/>" + ExtLst + "</a:bodyPr>", out _);

        Assert.AreEqual(Write(source), Write(source));
    }

    [TestMethod]
    public void Write_RejectsNullArguments()
    {
        var sink = new RecordingDiagnosticsSink();
        _ = TextPropertiesWriteHarness.Run(
            (writer, _, _) =>
            {
                _ = Assert.ThrowsExactly<ArgumentNullException>(() => BodyPropertiesWriter.Write(null!, new TextBodyProperties()));
                _ = Assert.ThrowsExactly<ArgumentNullException>(() => BodyPropertiesWriter.Write(writer, null!));
                _ = Assert.ThrowsExactly<ArgumentNullException>(() => BodyPropertiesWriter.Write(writer, new TextBodyProperties(), prefix: null!));
            },
            sink);
    }
}
