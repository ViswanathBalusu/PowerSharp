// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Reflection;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Content;

/// <summary>Tests of <see cref="GraphicsState"/> and <see cref="GraphicsStateStack"/> (T31.07.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-121")]
[Requirement("FR-IMP-122")]
[Requirement("FR-IMP-123")]
public sealed class GraphicsStateTests
{
    // Changes every member of the state.
    private const string Everything =
        "2 0 0 3 4 5 cm 0 0 9 9 re W n 1 0 0 RG 0 1 0 rg 1 Tc 2 Tw 50 Tz 14 TL /F 12 Tf 3 Tr 4 Ts 7 w 1 J 2 j 5 M [3 1] 2 d /Saturation ri 40 i /E gs ";

    private const string Resources =
        "/Font << /F << /Subtype /Type1 >> >> /ExtGState << /E << /SA true /BM /Multiply /SMask << /S /Alpha >> /CA 0.5 /ca 0.25 /AIS true /OP true /op true /OPM 1 >> >>";

    [TestMethod]
    public void EveryMember_IsSetSavedAndRestored()
    {
        using var set = new PdfContentRun(Everything, Resources);
        using var restored = new PdfContentRun("q " + Everything + "Q", Resources);
        using var saved = new PdfContentRun(Everything + "q Q", Resources);
        var initial = new GraphicsState();
        foreach (PropertyInfo property in typeof(GraphicsState).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            object? before = property.GetValue(initial);
            Assert.AreNotEqual(before, property.GetValue(set.State), property.Name);
            Assert.AreEqual(before, property.GetValue(restored.State), property.Name);
            if (property.PropertyType.IsValueType)
            {
                Assert.AreEqual(property.GetValue(set.State), property.GetValue(saved.State), property.Name);
            }
        }

        set.AssertReported();
        restored.AssertReported();
        GraphicsState state = set.State;
        Assert.AreEqual(new PdfMatrix(2, 0, 0, 3, 4, 5), state.Matrix);
        Assert.AreEqual((7.0, PdfLineCap.Round, PdfLineJoin.Bevel, 5.0), (state.LineWidth, state.LineCap, state.LineJoin, state.MiterLimit));
        Assert.AreEqual("3 1 | 2", string.Join(' ', state.Dash.Lengths) + " | " + state.Dash.Phase);
        Assert.AreEqual((PdfRenderingIntent.Saturation, 40.0), (state.Intent, state.Flatness));
        PdfTextState text = state.Text;
        Assert.AreEqual((1.0, 2.0, 50.0, 14.0, 12.0, 3, 4.0), (text.CharacterSpacing, text.WordSpacing, text.HorizontalScaling, text.Leading, text.FontSize, text.RenderingMode, text.Rise));
    }

    [TestMethod]
    public void TextOperators_ChangeTheTextState()
    {
        using var run = new PdfContentRun("BT 1 -15 TD 3 4 (a) \" ET /Perceptual ri /AbsoluteColorimetric ri");
        Assert.AreEqual((15.0, 3.0, 4.0), (run.State.Text.Leading, run.State.Text.WordSpacing, run.State.Text.CharacterSpacing));
        Assert.AreEqual(PdfRenderingIntent.AbsoluteColorimetric, run.State.Intent);
        run.AssertReported(("PS3104", 1)); // There is no font.
    }

    [TestMethod]
    [DataRow("-1 w 3 J -1 j 0 M 101 i 8 Tr 1.5 Tr", "PS3104", 7)]
    [DataRow("/Missing gs /Missing 12 Tf", "PS3107", 2)]
    [DataRow("1 w Q 1 w Q", "PS3104", 2)]
    [DataRow("q q q Q", "PS3104", 2)]
    public void BadValues_ChangeNothing(string content, string code, int count)
    {
        using var run = new PdfContentRun(content);
        run.AssertReported((code, count));
        Assert.AreEqual((1.0, 10.0, 1.0, 0), (run.State.LineWidth, run.State.MiterLimit, run.State.Flatness, run.State.Text.RenderingMode));
        Assert.IsFalse(run.Page.IsTruncated);
    }

    [TestMethod]
    public void ExtraRestores_DoNotReachBeyondTheForm()
    {
        // The form restores once too often and leaves two states open; the page goes on with its own.
        using var run = new PdfContentRun("3 w q 4 w /X Do 0 0 m 1 1 l S Q", "/XObject << /X 5 0 R >>", null, ("<< /Subtype /Form >>", "Q 9 w q q"u8.ToArray()));
        Assert.AreEqual(4, run.Path.Stroke!.Width);
        Assert.AreEqual(3, run.State.LineWidth);
        run.AssertReported(("PS3104", 3));
    }

    [TestMethod]
    public void TooManySaves_EndThePage()
    {
        var limits = new PdfImportLimits { MaxGraphicsStateDepth = 3 };
        using var enough = new PdfContentRun("q q q Q Q Q 0 0 5 5 re f", string.Empty, limits);
        Assert.HasCount(1, enough.Page.Marks);
        enough.AssertReported();

        using var tooMany = new PdfContentRun("0 0 5 5 re f q q q q Q Q Q Q 0 0 5 5 re f", string.Empty, limits);
        Assert.HasCount(1, tooMany.Page.Marks);
        Assert.IsTrue(tooMany.Page.IsTruncated);
        tooMany.AssertReported(("PS3119", 1));
    }

    [TestMethod]
    public void TooManyOperators_EndThePage()
    {
        using var run = new PdfContentRun("0 0 5 5 re f 0 0 5 5 re f 0 0 5 5 re f", string.Empty, new PdfImportLimits { MaxOperatorsPerPage = 4 });
        Assert.HasCount(2, run.Page.Marks);
        Assert.AreEqual(4, run.Page.OperatorCount);
        Assert.IsTrue(run.Page.IsTruncated);
        run.AssertReported(("PS3119", 1));
    }

    [TestMethod]
    public void Matrices_AreMultipliedInFront()
    {
        // First the scale, then the translation, of the point (1, 1).
        using var run = new PdfContentRun("1 0 0 1 10 20 cm 2 0 0 3 0 0 cm");
        Assert.AreEqual(new PdfPoint(12, 23), run.State.Matrix.Transform(1, 1));
    }

    [TestMethod]
    public void AMatrixWithoutAnInverse_HidesUntilItIsRestored()
    {
        using var run = new PdfContentRun(
            "q 0 0 0 0 5 5 cm 0 0 1 1 re f BI /W 1 /H 1 /IM true ID x EI /S sh 1 0 0 1 0 0 cm 0 0 1 1 re f Q 0 0 7 7 re f", "/Shading << /S << /ShadingType 2 /ColorSpace /DeviceGray /Coords [0 0 1 1] /Function << /FunctionType 2 /Domain [0 1] /N 1 >> >> >>");
        Assert.AreEqual(new PdfRectangle(0, 0, 7, 7), run.Path.Path.Bounds);
        run.AssertReported();
    }

    [TestMethod]
    [DataRow("750 0 d0 1 0 0 rg 0 0 1 1 re f", false, 255)]
    [DataRow("750 0 0 0 9 9 d1 1 0 0 rg 0 0 1 1 re f", false, 0)]
    [DataRow("1 0 0 rg 0 0 1 1 re f", true, 0)]
    public void ANestedStream_StartsWithAStateAndLeavesThePage(string content, bool uncolored, int red)
    {
        using var run = new PdfContentRun("0 0 5 5 re f 7 w", string.Empty, null, ("<< >>", System.Text.Encoding.ASCII.GetBytes(content + " 3 w q")));
        var stream = (Import.Pdf.Syntax.PdfStream)run.Document.Document.Store.Resolve(new Import.Pdf.Syntax.PdfReference(5, 0));
        var start = new GraphicsState { Matrix = new PdfMatrix(2, 0, 0, 2, 10, 10) };

        PageContent nested = run.Interpreter.InterpretNested(stream, Import.Pdf.Syntax.PdfDictionary.Empty, start, uncolored);

        var mark = (PathMark)nested.Marks.Single();
        Assert.AreEqual(new PdfRectangle(10, 10, 12, 12), mark.Path.Bounds);
        Assert.AreEqual(red, mark.Fill!.Color.R);
        Assert.IsNull(nested.Page);
        Assert.AreEqual(1, start.LineWidth, "The state of the caller stays.");
        Assert.AreEqual(7, run.State.LineWidth, "So does that of the page.");
        Assert.HasCount(1, run.Page.Marks);
        run.AssertReported(("PS3104", 1));
    }

    [TestMethod]
    [DataRow("750 0 d0 1 0 0 0 9 9 d1", 750.0, false)]
    [DataRow("750 0 9 8 -1 -2 d1", 750.0, true)]
    [DataRow("0 0 1 1 re f", null, false)]
    public void Glyphs_SayTheirWidthAndBounds(string content, double? width, bool bounded)
    {
        using var run = new PdfContentRun(content, string.Empty, null, ("<< >>", System.Text.Encoding.ASCII.GetBytes(content)));
        var stream = (Import.Pdf.Syntax.PdfStream)run.Document.Document.Store.Resolve(new Import.Pdf.Syntax.PdfReference(5, 0));
        PdfGlyphMetrics? glyph = run.Interpreter.InterpretNested(stream, Import.Pdf.Syntax.PdfDictionary.Empty, new GraphicsState()).Glyph;
        Assert.AreEqual(width, glyph?.Width);
        Assert.AreEqual(bounded ? new PdfRectangle(-1, -2, 9, 8) : null, glyph?.Bounds);
        Assert.AreEqual(bounded, glyph?.IsUncolored ?? false);
        Assert.IsNull(run.Page.Glyph);
    }

    [TestMethod]
    public void NestedStreams_CountAgainstThePage()
    {
        using var run = new PdfContentRun("0 0 5 5 re f", string.Empty, new PdfImportLimits { MaxOperatorsPerPage = 5 }, ("<< >>", "0 0 1 1 re f"u8.ToArray()));
        var stream = (Import.Pdf.Syntax.PdfStream)run.Document.Document.Store.Resolve(new Import.Pdf.Syntax.PdfReference(5, 0));
        Assert.HasCount(1, run.Interpreter.InterpretNested(stream, Import.Pdf.Syntax.PdfDictionary.Empty, new GraphicsState()).Marks);
        PageContent second = run.Interpreter.InterpretNested(stream, Import.Pdf.Syntax.PdfDictionary.Empty, new GraphicsState());
        Assert.IsEmpty(second.Marks);
        Assert.IsTrue(second.IsTruncated);
    }

    [TestMethod]
    public void APage_StartsWithTheInitialState()
    {
        using var run = new PdfContentRun("9 w q /T BMC");
        PageContent again = run.Interpreter.Interpret(run.Page.Page!);
        Assert.AreEqual(run.Page.OperatorCount, again.OperatorCount);
        run.AssertReported(("PS3104", 4));
    }
}
