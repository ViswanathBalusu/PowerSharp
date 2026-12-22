// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.EndToEnd;

/// <summary>
/// Tests of the dispatch of <see cref="PdfPageEmitter"/> (T27.01.08): golden content streams for each kind of command it writes, the
/// commands it ignores, the constructs it refuses until their stories land, and the balance of marked content around text objects. The
/// expected operator texts are written by hand from ISO 32000-2 sections 8.2 to 8.5 and 14.6 and spec 27 section 4.4, with every operator
/// on its own line (FR-PDF-067).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PdfPageEmitterTests
{
    private const string Flip = "1 0 0 -1 0 100 cm\n";
    private const string RedRect = "1 0 0 rg\n10 10 30 20 re\nf\n";

    private const string Header = "psdl-text 1\npage Slide 0 \"emitter\"\nsize 200 100\n";
    private const string Shapes =
        "path1 = M 10 10 L 40 10 L 40 30 L 10 30 Z\n" +
        "path2 = M 0 0 L 10 0 L 10 10 L 0 10 Z\n" +
        "path3 = M 0 0 L 10 0\n" +
        "paint1 = Solid rgba(1 0 0 1)\n" +
        "paint2 = Solid rgba(0 0 1 1)\n" +
        "stroke1 = width 1\n";

    private static readonly PdfContentWriterSettings s_lines = new() { OneOperatorPerLine = true };

    private static string Emit(string body, string? background = null, PdfContentWriterSettings? settings = null)
    {
        string text = Header + "background " + (background ?? "none") + "\n" + Shapes + body;
        return Emit(ExportedPdf.Read(text), settings);
    }

    private static string Emit(DisplayList page, PdfContentWriterSettings? settings = null, CancellationToken ct = default)
    {
        using PooledBufferWriter output = new(initialCapacity: 1);
        PdfPageEmitter emitter = new(new PdfContentWriter(output, settings ?? s_lines), new PdfResourceScope());
        emitter.EmitPage(page, ct);
        return Encoding.ASCII.GetString(output.WrittenSpan);
    }

    private static Path Rect(float x, float y, float width, float height)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(x, y))
            .LineTo(new Vector2(x + width, y))
            .LineTo(new Vector2(x + width, y + height))
            .LineTo(new Vector2(x, y + height))
            .Close()
            .ToPath();
    }

    // Golden content ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-050")]
    [Requirement("FR-PDF-054")]
    public void FillPath_WritesTheFlipThenTheFill()
    {
        Assert.AreEqual(Flip + RedRect, Emit("FillPath path1 paint1 NonZero\n"));
    }

    [TestMethod]
    [Requirement("FR-PDF-055")]
    public void StrokePath_WritesTheStrokeColorAndS()
    {
        Assert.AreEqual(Flip + "0 0 1 RG\n0 0 m\n10 0 l\nS\n", Emit("StrokePath path3 stroke1 paint2\n"));
    }

    [TestMethod]
    [Requirement("FR-PDF-058")]
    public void FillThenStrokeOfTheSamePath_IsOneFillAndStroke()
    {
        string content = Emit("FillPath path1 paint1 NonZero\nStrokePath path1 stroke1 paint2\n");
        Assert.Contains("\n10 10 30 20 re\nB\n", content);
        Assert.DoesNotContain("\nf\n", content);
        Assert.DoesNotContain("\nS\n", content);

        string separate = Emit("FillPath path1 paint1 NonZero\nStrokePath path2 stroke1 paint2\n");
        Assert.Contains("\nf\n", separate);
        Assert.Contains("\nS\n", separate);
    }

    [TestMethod]
    [Requirement("FR-PDF-014")]
    public void Background_IsAFullPageRectangleBeforeTheCommands()
    {
        Assert.AreEqual(Flip + "/Artifact <</Type/Background/BBox[0 0 200 100]>> BDC\n1 1 1 rg\n0 0 200 100 re\nf\nEMC\n" + RedRect, Emit("FillPath path1 paint1 NonZero\n", background: "rgba(1 1 1 1)"));
        Assert.AreEqual(Flip + RedRect, Emit("FillPath path1 paint1 NonZero\n", background: "rgba(1 1 1 0)"));
    }

    [TestMethod]
    [Requirement("FR-PDF-051")]
    [Requirement("FR-PDF-052")]
    public void TransformAndClip_ShareOneSaveAroundTheirContent()
    {
        string body =
            "PushTransform [1 0 0 1 10 20]\n" +
            "  PushClip path2 EvenOdd antialias\n" +
            "    FillPath path1 paint1 NonZero\n" +
            "  PopClip\n" +
            "PopTransform\n" +
            "FillPath path1 paint1 NonZero\n";
        Assert.AreEqual(Flip + "q\n1 0 0 1 10 20 cm\n0 0 10 10 re\nW*\nn\n" + RedRect + "Q\n" + RedRect, Emit(body));
    }

    [TestMethod]
    [Requirement("FR-PDF-061")]
    [Requirement("SR-PDF-028")]
    public void DrawList_IsInlinedUnderItsMatrix()
    {
        string body =
            "sub1 = {\n" +
            "  FillPath path1 paint1 NonZero\n" +
            "}\n" +
            "DrawList sub1 [2 0 0 2 5 5]\n" +
            "FillPath path1 paint1 NonZero\n";
        Assert.AreEqual(Flip + "q\n2 0 0 2 5 5 cm\n" + RedRect + "Q\n" + RedRect, Emit(body));
    }

    [TestMethod]
    [Requirement("FR-PDF-061")]
    public void NestedDrawLists_FoldTheirMatrices()
    {
        Path rect = Rect(10, 10, 30, 20);
        ColorF red = new(1, 0, 0, 1);

        DisplayListBuilder inner = new(new SizeF(200, 100));
        inner.FillPath(inner.AddPath(rect), inner.AddPaint(new SolidPaint(red)));
        DisplayListBuilder middle = new(new SizeF(200, 100));
        middle.DrawList(middle.ImportSubList(inner.Build()), Matrix3x2.CreateTranslation(3, 4));
        DisplayListBuilder page = new(new SizeF(200, 100));
        page.DrawList(page.ImportSubList(middle.Build()), new Matrix3x2(2, 0, 0, 2, 5, 5));

        // p × inner × outer: x' = 2(x + 3) + 5, y' = 2(y + 4) + 5.
        Assert.AreEqual(Flip + "q\n2 0 0 2 11 13 cm\n" + RedRect + "Q\n", Emit(page.Build()));
    }

    [TestMethod]
    [Requirement("FR-PDF-054")]
    public void FullyTransparentPaints_DrawNothing()
    {
        string body = "paint3 = Solid rgba(1 0 0 0)\nFillPath path1 paint3 NonZero\nStrokePath path3 stroke1 paint3\n";
        Assert.AreEqual(Flip, Emit(body));
    }

    [TestMethod]
    public void LayerWithOnlyAClip_IsAClip()
    {
        string body =
            "PushLayer opacity 1 clip path2\n" +
            "  FillPath path1 paint1 NonZero\n" +
            "PopLayer\n" +
            "PushLayer opacity 1\n" +
            "  FillPath path1 paint1 NonZero\n" +
            "PopLayer\n";
        Assert.AreEqual(Flip + "q\n0 0 10 10 re\nW\nn\n" + RedRect + "Q\n" + RedRect, Emit(body));
    }

    // Ignored commands -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-062")]
    [Requirement("FR-PDF-063")]
    public void TagsArtifactsAndElements_WriteNoOperators()
    {
        Path rect = Rect(10, 10, 30, 20);
        ColorF red = new(1, 0, 0, 1);

        DisplayListBuilder tagged = new(new SizeF(200, 100));
        PathId path = tagged.AddPath(rect);
        PaintId paint = tagged.AddPaint(new SolidPaint(red));
        tagged.BeginArtifact(ArtifactKind.Background);
        tagged.FillPath(path, paint);
        tagged.EndArtifact();
        tagged.BeginTag(tagged.AddTag(new StructureTag(StructureRole.Sect)));
        tagged.BeginElement("shape-1");
        tagged.FillPath(path, paint);
        tagged.EndElement();
        tagged.EndTag();

        DisplayListBuilder plain = new(new SizeF(200, 100));
        PathId plainPath = plain.AddPath(rect);
        PaintId plainPaint = plain.AddPaint(new SolidPaint(red));
        plain.FillPath(plainPath, plainPaint);
        plain.FillPath(plainPath, plainPaint);

        string expected = Emit(plain.Build());
        Assert.AreEqual(Flip + RedRect + "10 10 30 20 re\nf\n", expected);
        Assert.AreEqual(expected, Emit(tagged.Build()));
    }

    // Refused constructs -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void SemiTransparentPaint_NamesTheExtGStateTasks()
    {
        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit("paint3 = Solid rgba(1 0 0 0.5)\nFillPath path1 paint3 NonZero\n"));
        Assert.Contains("T27.04.01", exception.Message);
        _ = Assert.ThrowsExactly<NotSupportedException>(() => Emit("FillPath path1 paint1 NonZero\n", background: "rgba(1 1 1 0.5)"));
    }

    [TestMethod]
    public void Gradient_NamesTheShadingStory()
    {
        string body = "paint3 = LinearGradient start (0 0) end (120 120) stop 0 rgba(1 0 0 1) stop 1 rgba(0 0 1 1)\nFillPath path1 paint3 NonZero\n";
        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit(body));
        Assert.Contains("S27.06", exception.Message);
    }

    [TestMethod]
    public void LayerWithOpacity_NamesTheTransparencyStory()
    {
        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit("PushLayer opacity 0.5\n  FillPath path1 paint1 NonZero\nPopLayer\n"));
        Assert.Contains("S27.05", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-PDF-066")]
    public void NestingBeyondTheSaveLimit_WithoutTheRewriteOfTheProfile_IsRefused()
    {
        string body =
            "PushClip path2 NonZero antialias\n" +
            "  PushClip path1 NonZero antialias\n" +
            "    PushClip path2 EvenOdd antialias\n" +
            "      FillPath path1 paint1 NonZero\n" +
            "    PopClip\n" +
            "  PopClip\n" +
            "PopClip\n";
        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit(body, settings: new PdfContentWriterSettings { OneOperatorPerLine = true, MaxSaveDepth = 2 }));
        Assert.Contains("FR-PDF-066", exception.Message);
    }

    [TestMethod]
    public void EmitPage_Twice_Throws()
    {
        using PooledBufferWriter output = new();
        PdfPageEmitter emitter = new(new PdfContentWriter(output, s_lines), new PdfResourceScope());
        DisplayList page = ExportedPdf.Read(Header + "background none\n" + Shapes + "FillPath path1 paint1 NonZero\n");
        emitter.EmitPage(page);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => emitter.EmitPage(page));
    }

    [TestMethod]
    public void EmitPage_Canceled_Throws()
    {
        DisplayList page = ExportedPdf.Read(Header + "background none\n" + Shapes + "FillPath path1 paint1 NonZero\n");
        using CancellationTokenSource canceled = new();
        canceled.Cancel();
        _ = Assert.ThrowsExactly<OperationCanceledException>(() => Emit(page, ct: canceled.Token));
    }

    // Marked content and text objects ----------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-065")]
    public void MarkedContent_EnclosesWholeTextObjects()
    {
        using PooledBufferWriter output = new();
        PdfPageEmitter emitter = new(new PdfContentWriter(output, s_lines), new PdfResourceScope());
        emitter.BeginMarkedContent("Artifact"u8);
        emitter.BeginTextObject();
        Assert.IsTrue(emitter.InTextObject);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => emitter.BeginMarkedContent("Span"u8));
        _ = Assert.ThrowsExactly<InvalidOperationException>(emitter.EndMarkedContent);
        _ = Assert.ThrowsExactly<InvalidOperationException>(emitter.BeginTextObject);
        emitter.EndTextObject();
        emitter.EndMarkedContent();
        Assert.AreEqual(0, emitter.MarkedContentDepth);
        _ = Assert.ThrowsExactly<InvalidOperationException>(emitter.EndMarkedContent);
        _ = Assert.ThrowsExactly<InvalidOperationException>(emitter.EndTextObject);

        Assert.AreEqual("/Artifact BMC\nBT\nET\nEMC\n", Encoding.ASCII.GetString(output.WrittenSpan));
    }
}
