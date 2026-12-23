// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Content;

/// <summary>Tests of <see cref="ExtGState"/> (T31.07.03): the effect of each entry.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-124")]
public sealed class ExtGStateTests
{
    private static GraphicsState Apply(string entries, int recovered = 0, string before = "")
    {
        using var run = new PdfContentRun(before + " /E gs", $"/ExtGState << /E << /Type /ExtGState {entries} >> >>");
        run.AssertReported(recovered == 0 ? [] : [("PS3104", recovered)]);
        return run.State;
    }

    [TestMethod]
    public void EachEntry_HasItsEffect()
    {
        Assert.AreEqual(2.5, Apply("/LW 2.5").LineWidth);
        Assert.AreEqual(PdfLineCap.Square, Apply("/LC 2").LineCap);
        Assert.AreEqual(PdfLineJoin.Round, Apply("/LJ 1").LineJoin);
        Assert.AreEqual(4, Apply("/ML 4").MiterLimit);
        Assert.AreEqual(PdfRenderingIntent.Perceptual, Apply("/RI /Perceptual").Intent);
        Assert.AreEqual(3, Apply("/FL 3").Flatness);
        Assert.IsTrue(Apply("/SA true").StrokeAdjustment);
        Assert.IsTrue(Apply("/AIS true").AlphaIsShape);
        Assert.AreEqual(1, Apply("/OPM 1").OverprintMode);

        PdfDash dash = Apply("/D [[4 2] 1]").Dash;
        Assert.AreEqual("4 2 1", string.Create(CultureInfo.InvariantCulture, $"{string.Join(' ', dash.Lengths)} {dash.Phase}"));

        GraphicsState state = Apply("/CA 0.5");
        Assert.AreEqual((0.5, 1.0), (state.StrokeAlpha, state.FillAlpha));
        state = Apply("/ca 0.5");
        Assert.AreEqual((1.0, 0.5), (state.StrokeAlpha, state.FillAlpha));
        state = Apply("/ca 7 /CA -1");
        Assert.AreEqual((0.0, 1.0), (state.StrokeAlpha, state.FillAlpha));

        PdfTextState text = Apply("/Font [<< /Subtype /Type1 >> 9]").Text;
        Assert.AreEqual(9, text.FontSize);
        Assert.AreEqual("<</Subtype /Type1>>", PdfOpenContext.Text(text.Font!));
    }

    [TestMethod]
    [DataRow("/OP true", true, true)]
    [DataRow("/OP true /op false", true, false)]
    [DataRow("/op false /OP true", true, false)]
    [DataRow("/op true", false, true)]
    public void Overprint_IsForAreasTooWithoutAnEntryOfTheirOwn(string entries, bool stroke, bool fill)
    {
        GraphicsState state = Apply(entries);
        Assert.AreEqual((stroke, fill), (state.StrokeOverprint, state.FillOverprint));
    }

    [TestMethod]
    [DataRow("/Normal", PdfBlendMode.Normal)]
    [DataRow("/Compatible", PdfBlendMode.Normal)]
    [DataRow("/Multiply", PdfBlendMode.Multiply)]
    [DataRow("/Screen", PdfBlendMode.Screen)]
    [DataRow("/Overlay", PdfBlendMode.Overlay)]
    [DataRow("/Darken", PdfBlendMode.Darken)]
    [DataRow("/Lighten", PdfBlendMode.Lighten)]
    [DataRow("/ColorDodge", PdfBlendMode.ColorDodge)]
    [DataRow("/ColorBurn", PdfBlendMode.ColorBurn)]
    [DataRow("/HardLight", PdfBlendMode.HardLight)]
    [DataRow("/SoftLight", PdfBlendMode.SoftLight)]
    [DataRow("/Difference", PdfBlendMode.Difference)]
    [DataRow("/Exclusion", PdfBlendMode.Exclusion)]
    [DataRow("/Hue", PdfBlendMode.Hue)]
    [DataRow("/Saturation", PdfBlendMode.Saturation)]
    [DataRow("/Color", PdfBlendMode.Color)]
    [DataRow("/Luminosity", PdfBlendMode.Luminosity)]
    [DataRow("/multiply", PdfBlendMode.Normal)]
    [DataRow("/Multiply,Screen", PdfBlendMode.Normal)]
    [DataRow("[/Unknown 5 /Screen /Darken]", PdfBlendMode.Screen)]
    [DataRow("[/Compatible /Darken]", PdfBlendMode.Normal)]
    [DataRow("[]", PdfBlendMode.Normal)]
    public void BlendModes_AreRead(string mode, object expected)
    {
        Assert.AreEqual((PdfBlendMode)expected, Apply("/BM " + mode).BlendMode);
    }

    [TestMethod]
    public void SoftMasks_KeepTheMatrix()
    {
        PdfSoftMask mask = Apply("/SMask << /S /Luminosity >>", 0, "2 0 0 2 0 0 cm").SoftMask!;
        Assert.AreEqual(new PdfMatrix(2, 0, 0, 2, 0, 0), mask.Matrix);
        Assert.AreEqual("<</S /Luminosity>>", PdfOpenContext.Text(mask.Definition));

        using var run = new PdfContentRun("/A gs /B gs", "/ExtGState << /A << /SMask << /S /Alpha >> >> /B << /SMask /None >> >>");
        Assert.IsNull(run.State.SoftMask);
    }

    [TestMethod]
    [DataRow("/TR /Identity /TR2 /Default /HT /Default /BG 5 /BG2 5 /UCR 5 /UCR2 5 /UseBlackPtComp /ON /SM 0.1 /TK true /Private (x)", 0)]
    [DataRow("/LW -1 /LC 3 /LJ 1.5 /ML 0 /RI 5 /FL 200 /SA 1 /BM 5 /SMask /Other /CA /x", 10)]
    [DataRow("/ca (x) /AIS 1 /OP 1 /op 1 /OPM 2 /Font [5 5] /D [4 2]", 7)]
    [DataRow("/D [[-1 2] 0]", 1)]
    public void OtherEntries_ChangeNothing(string entries, int recovered)
    {
        GraphicsState state = Apply(entries, recovered);
        Assert.AreEqual((1.0, 10.0, 1.0, 1.0, 1.0), (state.LineWidth, state.MiterLimit, state.Flatness, state.StrokeAlpha, state.FillAlpha));
        Assert.AreSame(PdfDash.Solid, state.Dash);
        Assert.IsNull(state.Text.Font);
    }
}
