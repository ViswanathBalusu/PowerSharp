// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Xps.Tests;

/// <summary>
/// Tests of the page emitter (T28.03.03, FR-XPS-021, FR-XPS-022, FR-XPS-029, FR-XPS-032, SR-XPS-010, SR-XPS-011, SR-XPS-023): transforms and clips as nested
/// canvases, the folding of transforms that follow each other, inlined sub-lists, ignored tags, and the stories that name what is not written yet.
/// </summary>
/// <remarks>
/// The expected markup is worked out by hand from the row-vector convention (a point goes through the innermost matrix first: <c>x' = m11 x + m21 y + m31</c>,
/// <c>y' = m12 x + m22 y + m32</c>) and from the abbreviated geometry syntax of ECMA-388. A stand-in content handler writes one <c>Path</c> with only the <c>Data</c>
/// of each fill, so that the nesting can be read without the brush attributes; the page is read back with <see cref="XDocument"/> and shown as a compact tree, <c>Canvas[…](children)</c>.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class XpsPageEmitterTests
{
    private const string MsXpsNamespace = "http://schemas.microsoft.com/xps/2005/06";

    private static readonly SizeF s_page = new(960f, 540f);

    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);

    private static readonly string[] s_cornerPoints = ["10,20", "20,20", "20,10", "10,10"];

    // A stand-in handler: a Path with only the geometry of a fill (no brush), inside the canvases that are pending. Fills and strokes are otherwise written by the emitter (T28.03.04).
    private static bool WritePath(XpsPageEmitter emitter, Command command, DisplayList page, CommandPayloads payloads)
    {
        if (command.Opcode != Opcode.FillPath)
        {
            return false;
        }

        FillPathView fill = command.AsFillPath();
        emitter.PrepareContent();
        emitter.Page.Xml.WriteStartElement("Path", MsXpsNamespace);
        emitter.Page.Xml.WriteAttributeString("Data", XpsGeometryWriter.Write(page.Resources[fill.Path], fill.FillRule));
        emitter.Page.Xml.WriteEndElement();
        return true;
    }

    private static DisplayListBuilder Builder(ColorF? background = null)
    {
        return new DisplayListBuilder(s_page, background: background);
    }

    private static Path Polygon(params ReadOnlySpan<Vector2> points)
    {
        PathBuilder builder = new PathBuilder().MoveTo(points[0]);
        for (int i = 1; i < points.Length; i++)
        {
            _ = builder.LineTo(points[i]);
        }

        return builder.Close().ToPath();
    }

    private static Path Rectangle(float width, float height)
    {
        return Polygon(new Vector2(0f, 0f), new Vector2(width, 0f), new Vector2(width, height), new Vector2(0f, height));
    }

    // "F1 M 0,0 L 10,0 L 10,5 L 0,5 Z" for Rectangle(10, 5).
    private static string RectangleData(string rule, float width, float height)
    {
        return FormattableString.Invariant($"{rule} M 0,0 L {width},0 L {width},{height} L 0,{height} Z");
    }

    private static void Fill(DisplayListBuilder builder, Path path, FillRule rule = FillRule.NonZero)
    {
        builder.FillPath(builder.AddPath(path), builder.AddPaint(new SolidPaint(s_red)), rule);
    }

    private static Matrix3x2 Translate(float x, float y)
    {
        return Matrix3x2.CreateTranslation(x, y);
    }

    private static Matrix3x2 Scale(float x, float y)
    {
        return Matrix3x2.CreateScale(x, y);
    }

    private static XDocument EmitDocument(DisplayList page)
    {
        return EmitDocument(page, WritePath);
    }

    private static XDocument EmitDocument(DisplayList page, XpsContentHandler? handler, int? maxCommands = null, CancellationToken ct = default)
    {
        using var stream = new MemoryStream();
        using (var writer = FixedPageWriter.Begin(XpsVariant.MsXps, 960d, 540d, null, null, stream))
        {
            XpsPageEmitter emitter = maxCommands is { } limit ? new XpsPageEmitter(writer, handler, limit) : new XpsPageEmitter(writer, handler);
            emitter.EmitPage(page, ct);
            writer.Complete();
        }

        return XDocument.Parse(Encoding.UTF8.GetString(stream.ToArray()));
    }

    // The children of the root canvas as a compact tree.
    private static string Emit(DisplayListBuilder builder)
    {
        XElement root = EmitDocument(builder.Build()).Root!.Elements().Single();
        Assert.AreEqual("1.33333,0,0,1.33333,0,0", (string?)root.Attribute("RenderTransform"));
        return string.Concat(root.Elements().Select(Tree));
    }

    private static string Tree(XElement element)
    {
        var text = new StringBuilder(element.Name.LocalName);
        if (element.HasAttributes)
        {
            _ = text.Append('[').AppendJoin(';', element.Attributes().Select(static a => a.Name.LocalName + "=" + a.Value)).Append(']');
        }

        if (element.HasElements)
        {
            _ = text.Append('(').Append(string.Concat(element.Elements().Select(Tree))).Append(')');
        }

        return text.ToString();
    }

    private static string PathOf(string data)
    {
        return "Path[Data=" + data + "]";
    }

    // ------------------------------------------------------------------ transforms (FR-XPS-021, SR-XPS-010, SR-XPS-023)

    [TestMethod]
    [Requirement("FR-XPS-021")]
    [Requirement("SR-XPS-010")]
    public void ATransform_BecomesACanvasWithItsMatrixInRowVectorOrder()
    {
        DisplayListBuilder builder = Builder();
        builder.PushTransform(new Matrix3x2(2f, 0.5f, -0.25f, 3f, 10f, 20.5f));
        Fill(builder, Rectangle(10f, 5f));
        builder.PopTransform();

        Assert.AreEqual("Canvas[RenderTransform=2,0.5,-0.25,3,10,20.5](" + PathOf(RectangleData("F1", 10f, 5f)) + ")", Emit(builder));
    }

    [TestMethod]
    [Requirement("SR-XPS-023")]
    public void TheMatrix_IsRoundedToAMillionth()
    {
        DisplayListBuilder builder = Builder();
        builder.PushTransform(new Matrix3x2(1f / 3f, 0f, 0f, 2f / 3f, 0.0000004f, 1234.5678f));
        Fill(builder, Rectangle(1f, 1f));
        builder.PopTransform();

        // 1/3 = 0.333333, 2/3 = 0.666667, 4e-7 rounds to 0, and 1234.5678 as a float is 1234.5677490234 which rounds to 1234.567749.
        Assert.StartsWith("Canvas[RenderTransform=0.333333,0,0,0.666667,0,1234.567749]", Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-021")]
    public void TransformsInARow_AreFoldedIntoOneCanvas_InnermostFirst()
    {
        // A point goes through the scale (inner) first and the translation (outer) second: (2x + 10, 3y + 20).
        DisplayListBuilder builder = Builder();
        builder.PushTransform(Translate(10f, 20f));
        builder.PushTransform(Scale(2f, 3f));
        Fill(builder, Rectangle(1f, 1f));
        builder.PopTransform();
        builder.PopTransform();

        Assert.AreEqual("Canvas[RenderTransform=2,0,0,3,10,20](" + PathOf(RectangleData("F1", 1f, 1f)) + ")", Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-021")]
    public void TheOrderOfTheTransforms_DecidesTheProduct()
    {
        // Outer scale, inner translation: (x + 10) * 2 and (y + 20) * 3.
        DisplayListBuilder builder = Builder();
        builder.PushTransform(Scale(2f, 3f));
        builder.PushTransform(Translate(10f, 20f));
        Fill(builder, Rectangle(1f, 1f));
        builder.PopTransform();
        builder.PopTransform();

        Assert.StartsWith("Canvas[RenderTransform=2,0,0,3,20,60](", Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-021")]
    [Requirement("SR-XPS-023")]
    public void AFoldedRotation_UsesTheRowVectorConvention()
    {
        // Inner: a quarter turn with x' = -y, y' = x (m11 0, m12 1, m21 -1, m22 0). Outer: translation (5, 7). Result: x' = -y + 5, y' = x + 7.
        DisplayListBuilder builder = Builder();
        builder.PushTransform(Translate(5f, 7f));
        builder.PushTransform(new Matrix3x2(0f, 1f, -1f, 0f, 0f, 0f));
        Fill(builder, Rectangle(1f, 1f));
        builder.PopTransform();
        builder.PopTransform();

        Assert.StartsWith("Canvas[RenderTransform=0,1,-1,0,5,7](", Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-021")]
    [Requirement("FR-XPS-032")]
    public void Tags_Artifacts_AndElements_DoNotSeparateTransforms()
    {
        DisplayListBuilder builder = Builder();
        builder.PushTransform(Translate(10f, 20f));
        builder.BeginElement("slide:256/shape:4");
        builder.BeginArtifact(ArtifactKind.Layout);
        builder.PushTransform(Scale(2f, 3f));
        builder.BeginTag(builder.AddTag(new StructureTag(StructureRole.Sect)));
        Fill(builder, Rectangle(1f, 1f));
        builder.EndTag();
        builder.PopTransform();
        builder.EndArtifact();
        builder.EndElement();
        builder.PopTransform();

        Assert.AreEqual("Canvas[RenderTransform=2,0,0,3,10,20](" + PathOf(RectangleData("F1", 1f, 1f)) + ")", Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-021")]
    public void ATransformProduct_ThatIsTheIdentity_WritesNoCanvas()
    {
        DisplayListBuilder builder = Builder();
        builder.PushTransform(Translate(10f, 20f));
        builder.PushTransform(Translate(-10f, -20f));
        Fill(builder, Rectangle(1f, 1f));
        builder.PopTransform();
        builder.PopTransform();

        Assert.AreEqual(PathOf(RectangleData("F1", 1f, 1f)), Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-021")]
    public void ATransform_ThatIsTheIdentityOnItsOwn_WritesNoCanvas()
    {
        DisplayListBuilder builder = Builder();
        builder.PushTransform(Matrix3x2.Identity);
        Fill(builder, Rectangle(1f, 1f));
        builder.PopTransform();

        Assert.AreEqual(PathOf(RectangleData("F1", 1f, 1f)), Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-021")]
    public void ATransformWithoutContent_WritesNothing()
    {
        DisplayListBuilder builder = Builder();
        builder.PushTransform(Translate(10f, 20f));
        builder.PushTransform(Scale(2f, 3f));
        builder.PopTransform();
        builder.PopTransform();

        Assert.AreEqual(string.Empty, Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-021")]
    public void TransformsWithContentBetween_AreCanvasesOfTheirOwn()
    {
        // A is written when the first fill needs it; B is pushed afterwards, so its canvas is nested in A's instead of being folded with it.
        DisplayListBuilder builder = Builder();
        builder.PushTransform(Translate(10f, 20f));
        Fill(builder, Rectangle(1f, 1f));
        builder.PushTransform(Scale(2f, 3f));
        Fill(builder, Rectangle(2f, 2f));
        builder.PopTransform();
        Fill(builder, Rectangle(3f, 3f));
        builder.PopTransform();

        Assert.AreEqual(
            "Canvas[RenderTransform=1,0,0,1,10,20](" + PathOf(RectangleData("F1", 1f, 1f))
            + "Canvas[RenderTransform=2,0,0,3,0,0](" + PathOf(RectangleData("F1", 2f, 2f)) + ")"
            + PathOf(RectangleData("F1", 3f, 3f)) + ")",
            Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-021")]
    public void PoppingAFoldedTransform_EndsTheCanvas_AndTheRestIsWrittenAgainWhenNeeded()
    {
        // The fill inside both is in the product, the fill after the inner pop is in the outer matrix alone, in a canvas of its own.
        DisplayListBuilder builder = Builder();
        builder.PushTransform(Translate(10f, 20f));
        builder.PushTransform(Scale(2f, 3f));
        Fill(builder, Rectangle(1f, 1f));
        builder.PopTransform();
        Fill(builder, Rectangle(2f, 2f));
        builder.PopTransform();

        Assert.AreEqual(
            "Canvas[RenderTransform=2,0,0,3,10,20](" + PathOf(RectangleData("F1", 1f, 1f)) + ")"
            + "Canvas[RenderTransform=1,0,0,1,10,20](" + PathOf(RectangleData("F1", 2f, 2f)) + ")",
            Emit(builder));
    }

    // ------------------------------------------------------------------ clips (FR-XPS-022, SR-XPS-011)

    [TestMethod]
    [Requirement("FR-XPS-022")]
    [Requirement("SR-XPS-011")]
    public void AClip_BecomesACanvasWithAGeometryAndTheFillRulePrefix()
    {
        DisplayListBuilder nonZero = Builder();
        nonZero.PushClip(nonZero.AddPath(Polygon(new Vector2(0f, 0f), new Vector2(10f, 0f), new Vector2(5f, 8f))));
        Fill(nonZero, Rectangle(1f, 1f));
        nonZero.PopClip();

        DisplayListBuilder evenOdd = Builder();
        evenOdd.PushClip(evenOdd.AddPath(Polygon(new Vector2(0f, 0f), new Vector2(10f, 0f), new Vector2(5f, 8f))), FillRule.EvenOdd);
        Fill(evenOdd, Rectangle(1f, 1f));
        evenOdd.PopClip();

        string content = PathOf(RectangleData("F1", 1f, 1f));
        Assert.AreEqual("Canvas[Clip=F1 M 0,0 L 10,0 L 5,8 Z](" + content + ")", Emit(nonZero));
        Assert.AreEqual("Canvas[Clip=F0 M 0,0 L 10,0 L 5,8 Z](" + content + ")", Emit(evenOdd));
    }

    [TestMethod]
    [Requirement("FR-XPS-022")]
    public void AClipWithCurves_KeepsTheVerbsOfThePath()
    {
        var path = new PathBuilder()
            .MoveTo(new Vector2(0f, 0f))
            .QuadTo(new Vector2(5f, 10f), new Vector2(10f, 0f))
            .CubicTo(new Vector2(10f, 5f), new Vector2(5f, 5f), new Vector2(0f, 2.5f))
            .Close()
            .ToPath();
        DisplayListBuilder builder = Builder();
        builder.PushClip(builder.AddPath(path));
        Fill(builder, Rectangle(1f, 1f));
        builder.PopClip();

        Assert.StartsWith("Canvas[Clip=F1 M 0,0 Q 5,10 10,0 C 10,5 5,5 0,2.5 Z](", Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-022")]
    public void AClipInsideATransform_IsNestedInsideItsCanvas()
    {
        DisplayListBuilder builder = Builder();
        builder.PushTransform(Translate(10f, 20f));
        builder.PushClip(builder.AddPath(Rectangle(4f, 2f)));
        Fill(builder, Rectangle(1f, 1f));
        builder.PopClip();
        builder.PopTransform();

        Assert.AreEqual(
            "Canvas[RenderTransform=1,0,0,1,10,20](Canvas[Clip=" + RectangleData("F1", 4f, 2f) + "](" + PathOf(RectangleData("F1", 1f, 1f)) + "))",
            Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-022")]
    public void ATransformInsideAClip_IsNestedInsideTheClipCanvas()
    {
        DisplayListBuilder builder = Builder();
        builder.PushClip(builder.AddPath(Rectangle(4f, 2f)));
        builder.PushTransform(Translate(10f, 20f));
        Fill(builder, Rectangle(1f, 1f));
        builder.PopTransform();
        builder.PopClip();

        Assert.AreEqual(
            "Canvas[Clip=" + RectangleData("F1", 4f, 2f) + "](Canvas[RenderTransform=1,0,0,1,10,20](" + PathOf(RectangleData("F1", 1f, 1f)) + "))",
            Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-021")]
    [Requirement("FR-XPS-022")]
    public void ATransformAroundAClip_AndAnotherInsideIt_AreNotFolded()
    {
        DisplayListBuilder builder = Builder();
        builder.PushTransform(Translate(10f, 20f));
        builder.PushClip(builder.AddPath(Rectangle(4f, 2f)));
        builder.PushTransform(Scale(2f, 2f));
        Fill(builder, Rectangle(1f, 1f));
        builder.PopTransform();
        builder.PopClip();
        builder.PopTransform();

        Assert.AreEqual(
            "Canvas[RenderTransform=1,0,0,1,10,20](Canvas[Clip=" + RectangleData("F1", 4f, 2f) + "](Canvas[RenderTransform=2,0,0,2,0,0]("
            + PathOf(RectangleData("F1", 1f, 1f)) + ")))",
            Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-022")]
    public void NestedClips_AreNestedCanvases()
    {
        DisplayListBuilder builder = Builder();
        builder.PushClip(builder.AddPath(Rectangle(8f, 8f)));
        builder.PushClip(builder.AddPath(Rectangle(4f, 4f)), FillRule.EvenOdd);
        Fill(builder, Rectangle(1f, 1f));
        builder.PopClip();
        builder.PopClip();

        Assert.AreEqual(
            "Canvas[Clip=" + RectangleData("F1", 8f, 8f) + "](Canvas[Clip=" + RectangleData("F0", 4f, 4f) + "](" + PathOf(RectangleData("F1", 1f, 1f)) + "))",
            Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-022")]
    public void AClipWithoutContent_WritesNothing()
    {
        DisplayListBuilder builder = Builder();
        builder.PushClip(builder.AddPath(Rectangle(8f, 8f)));
        builder.PopClip();

        Assert.AreEqual(string.Empty, Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-022")]
    public void AClipWithAnEmptyPath_ShowsNothing_AndWritesNoCanvas()
    {
        // The builder drops what is drawn inside such a clip, so the scope is empty here; the emitter must not write a Clip="" either way.
        DisplayListBuilder builder = Builder();
        builder.PushClip(builder.AddPath(Path.Empty));
        Fill(builder, Rectangle(1f, 1f));
        builder.PopClip();
        Fill(builder, Rectangle(2f, 2f));

        Assert.AreEqual(PathOf(RectangleData("F1", 2f, 2f)), Emit(builder));
    }

    [TestMethod]
    [Requirement("SR-XPS-011")]
    public void AGlyphClip_IsACanvasWhoseClipIsTheOutlineOfTheRun()
    {
        // One glyph, a unit square scaled by the em size 10 with its origin at (10, 20) on the y-down page: x = 10 + 10 gx, y = 20 - 10 gy, so the corners
        // (0,0) (1,0) (1,1) (0,1) of the glyph land on (10,20) (20,20) (20,10) (10,10).
        DisplayListBuilder builder = Builder();
        var run = GlyphRun.Create(
            BoxFace.Instance,
            10f,
            [1u],
            GlyphPositions.FromAdvances([6f]),
            new PointF(10f, 20f),
            GlyphOrientation.Horizontal,
            0,
            null,
            "A",
            [new GlyphCluster(0, 1)]);
        builder.PushClipGlyphs(builder.AddGlyphRun(run));
        Fill(builder, Rectangle(100f, 100f));
        builder.PopClip();

        XElement canvas = EmitDocument(builder.Build()).Root!.Elements().Single().Elements().Single();
        string clip = (string)canvas.Attribute("Clip")!;
        Assert.StartsWith("F1 ", clip);
        string[] segments = clip[3..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        CollectionAssert.AreEquivalent(
            s_cornerPoints,
            segments.Where(static s => s.Contains(',')).ToArray());
        Assert.AreEqual("M", segments[0]);
        Assert.AreEqual("Z", segments[^1]);
        Assert.AreEqual(PathOf(RectangleData("F1", 100f, 100f)), Tree(canvas.Elements().Single()));
    }

    // ------------------------------------------------------------------ sub-lists (FR-XPS-029, SR-XPS-014)

    [TestMethod]
    [Requirement("FR-XPS-029")]
    public void ASubList_IsInlinedUnderItsMatrix()
    {
        DisplayListBuilder builder = Builder();
        DisplayListBuilder tile = builder.BeginSubList();
        Fill(tile, Rectangle(3f, 4f));
        SubListId id = tile.EndSubList();
        builder.DrawList(id, Translate(5f, 6f));

        Assert.AreEqual("Canvas[RenderTransform=1,0,0,1,5,6](" + PathOf(RectangleData("F1", 3f, 4f)) + ")", Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-029")]
    public void ASubListWithoutAMatrix_WritesNoCanvasOfItsOwn()
    {
        DisplayListBuilder builder = Builder();
        DisplayListBuilder tile = builder.BeginSubList();
        Fill(tile, Rectangle(3f, 4f));
        builder.DrawList(tile.EndSubList());

        Assert.AreEqual(PathOf(RectangleData("F1", 3f, 4f)), Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-029")]
    public void ASubListUsedTwice_IsInlinedTwice()
    {
        DisplayListBuilder builder = Builder();
        DisplayListBuilder tile = builder.BeginSubList();
        Fill(tile, Rectangle(3f, 4f));
        SubListId id = tile.EndSubList();
        builder.DrawList(id, Translate(5f, 6f));
        builder.DrawList(id, Translate(50f, 60f));

        string content = PathOf(RectangleData("F1", 3f, 4f));
        Assert.AreEqual(
            "Canvas[RenderTransform=1,0,0,1,5,6](" + content + ")Canvas[RenderTransform=1,0,0,1,50,60](" + content + ")",
            Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-029")]
    [Requirement("FR-XPS-021")]
    public void TheMatrixOfASubList_IsFoldedWithTheTransformsAroundIt_AndInsideIt()
    {
        // Page: translation (1, 2). DrawList: scale 2. Inside the sub-list: translation (10, 20). A point: +(10, 20), then x2, then +(1, 2): (2x + 21, 2y + 42).
        DisplayListBuilder builder = Builder();
        DisplayListBuilder tile = builder.BeginSubList();
        tile.PushTransform(Translate(10f, 20f));
        Fill(tile, Rectangle(3f, 4f));
        tile.PopTransform();
        SubListId id = tile.EndSubList();
        builder.PushTransform(Translate(1f, 2f));
        builder.DrawList(id, Scale(2f, 2f));
        builder.PopTransform();

        Assert.AreEqual("Canvas[RenderTransform=2,0,0,2,21,42](" + PathOf(RectangleData("F1", 3f, 4f)) + ")", Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-029")]
    public void NestedSubLists_AreInlinedWithTheirMatrices()
    {
        DisplayListBuilder builder = Builder();
        DisplayListBuilder inner = builder.BeginSubList();
        Fill(inner, Rectangle(3f, 4f));
        SubListId innerId = inner.EndSubList();
        DisplayListBuilder outer = builder.BeginSubList();
        outer.DrawList(innerId, Scale(2f, 2f));
        SubListId outerId = outer.EndSubList();
        builder.DrawList(outerId, Translate(5f, 6f));

        Assert.AreEqual("Canvas[RenderTransform=2,0,0,2,5,6](" + PathOf(RectangleData("F1", 3f, 4f)) + ")", Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-029")]
    public void ASubListWithAClip_KeepsItsScopesBalancedAndNested()
    {
        DisplayListBuilder builder = Builder();
        DisplayListBuilder tile = builder.BeginSubList();
        tile.PushClip(tile.AddPath(Rectangle(2f, 2f)));
        Fill(tile, Rectangle(3f, 4f));
        tile.PopClip();
        SubListId id = tile.EndSubList();
        builder.DrawList(id, Translate(5f, 6f));
        Fill(builder, Rectangle(1f, 1f));

        Assert.AreEqual(
            "Canvas[RenderTransform=1,0,0,1,5,6](Canvas[Clip=" + RectangleData("F1", 2f, 2f) + "](" + PathOf(RectangleData("F1", 3f, 4f)) + "))"
            + PathOf(RectangleData("F1", 1f, 1f)),
            Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-029")]
    public void ASubListThatExpandsToTooManyCommands_IsRefused()
    {
        // Each level draws the one below twice, so the page expands to 2^levels fills.
        DisplayListBuilder builder = Builder();
        DisplayListBuilder leaf = builder.BeginSubList();
        Fill(leaf, Rectangle(1f, 1f));
        SubListId id = leaf.EndSubList();
        for (int level = 0; level < 10; level++)
        {
            DisplayListBuilder next = builder.BeginSubList();
            next.DrawList(id, Translate(1f, 0f));
            next.DrawList(id, Translate(0f, 1f));
            id = next.EndSubList();
        }

        builder.DrawList(id);
        DisplayList page = builder.Build();

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => EmitDocument(page, WritePath, maxCommands: 1000));
        Assert.Contains("1000", exception.Message);
        _ = EmitDocument(page, WritePath, maxCommands: 10_000);
    }

    // ------------------------------------------------------------------ structure (FR-XPS-032)

    [TestMethod]
    [Requirement("FR-XPS-032")]
    public void TagsArtifactsAndElements_WriteNothing()
    {
        DisplayListBuilder builder = Builder();
        builder.BeginElement("slide:256/shape:4");
        builder.BeginTag(builder.AddTag(new StructureTag(StructureRole.Sect)));
        builder.BeginArtifact(ArtifactKind.Background);
        Fill(builder, Rectangle(1f, 1f));
        builder.EndArtifact();
        builder.EndTag();
        builder.EndElement();

        Assert.AreEqual(PathOf(RectangleData("F1", 1f, 1f)), Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-032")]
    public void ATransparentBackground_WritesNothing()
    {
        Assert.AreEqual(string.Empty, Emit(Builder(new ColorF(1f, 1f, 1f, 0f))));
        Assert.AreEqual(string.Empty, Emit(Builder()));
    }

    // ------------------------------------------------------------------ fills, strokes and the background (T28.03.04)

    private static string StrokeAttributes(string cap = "Flat", string join = "Miter", string limit = "10", string thickness = "1")
    {
        return $"StrokeEndLineCap={cap};StrokeStartLineCap={cap};StrokeLineJoin={join};StrokeMiterLimit={limit};StrokeThickness={thickness}";
    }

    private static string EmitWithoutHandler(DisplayListBuilder builder)
    {
        XElement root = EmitDocument(builder.Build(), handler: null).Root!.Elements().Single();
        return string.Concat(root.Elements().Select(Tree));
    }

    [TestMethod]
    [Requirement("FR-XPS-024")]
    [Requirement("SR-XPS-013")]
    public void AFillWithASolidPaint_IsAPathWithDataAndFill()
    {
        DisplayListBuilder builder = Builder();
        Fill(builder, Rectangle(10f, 5f), FillRule.EvenOdd);

        Assert.AreEqual("Path[Data=F0 M 0,0 L 10,0 L 10,5 L 0,5 Z;Fill=#FF0000]", EmitWithoutHandler(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-024")]
    [Requirement("SR-XPS-013")]
    [Requirement("SR-XPS-020")]
    public void AStrokeWithASolidPaint_IsAPathWithTheStrokeAttributes()
    {
        DisplayListBuilder builder = Builder();
        builder.StrokePath(
            builder.AddPath(Rectangle(10f, 5f)),
            builder.AddStroke(new StrokeStyle(3f, StrokeCap.Round, StrokeJoin.Bevel, 2f)),
            builder.AddPaint(new SolidPaint(s_red)));

        Assert.AreEqual(
            "Path[Data=F1 M 0,0 L 10,0 L 10,5 L 0,5 Z;Stroke=#FF0000;" + StrokeAttributes("Round", "Bevel", "2", "3") + "]",
            EmitWithoutHandler(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-025")]
    [Requirement("FR-XPS-026")]
    [Requirement("FR-XPS-027")]
    public void ADashedHairline_IsDividedByTheHairlineWidth_AndItsDashCapIsFlatWithoutCapsOnDashes()
    {
        DisplayListBuilder builder = Builder();
        builder.StrokePath(
            builder.AddPath(Rectangle(10f, 5f)),
            builder.AddStroke(new StrokeStyle(0f, StrokeCap.Square, dashArray: [1.5f, 0.75f], capsOnDashes: false)),
            builder.AddPaint(new SolidPaint(s_red)));

        Assert.AreEqual(
            "Path[Data=F1 M 0,0 L 10,0 L 10,5 L 0,5 Z;Stroke=#FF0000;StrokeDashArray=2 1;StrokeDashCap=Flat;StrokeDashOffset=0;StrokeEndLineCap=Square;StrokeStartLineCap=Square;StrokeLineJoin=Miter;StrokeMiterLimit=10;StrokeThickness=0.75]",
            EmitWithoutHandler(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-024")]
    public void AFillAndAStroke_LieInsideTheCanvasOfTheirTransform()
    {
        DisplayListBuilder builder = Builder();
        builder.PushTransform(Translate(5f, 6f));
        Fill(builder, Rectangle(1f, 1f));
        builder.StrokePath(builder.AddPath(Rectangle(1f, 1f)), builder.AddStroke(new StrokeStyle(1f)), builder.AddPaint(new SolidPaint(s_red)));
        builder.PopTransform();

        Assert.AreEqual(
            "Canvas[RenderTransform=1,0,0,1,5,6](Path[Data=F1 M 0,0 L 1,0 L 1,1 L 0,1 Z;Fill=#FF0000]Path[Data=F1 M 0,0 L 1,0 L 1,1 L 0,1 Z;Stroke=#FF0000;" + StrokeAttributes() + "])",
            EmitWithoutHandler(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-040")]
    public void AColorWithAlpha_CarriesItInTheBrush()
    {
        DisplayListBuilder builder = Builder();
        builder.FillPath(
            builder.AddPath(Rectangle(1f, 1f)),
            builder.AddPaint(new SolidPaint(ColorFExtensions.FromRgba8(new Rgba32(0x11, 0x22, 0x33, 0x80)))),
            FillRule.NonZero);

        Assert.AreEqual("Path[Data=F1 M 0,0 L 1,0 L 1,1 L 0,1 Z;Fill=#80112233]", EmitWithoutHandler(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-024")]
    public void ATransparentFillOrAnEmptyPath_WritesNothing_NotEvenACanvas()
    {
        DisplayListBuilder builder = Builder();
        builder.PushTransform(Translate(5f, 6f));
        builder.FillPath(builder.AddPath(Rectangle(1f, 1f)), builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 0f))), FillRule.NonZero);
        builder.StrokePath(builder.AddPath(Rectangle(1f, 1f)), builder.AddStroke(new StrokeStyle(1f)), builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 0.001f))));
        builder.FillPath(builder.AddPath(Path.Empty), builder.AddPaint(new SolidPaint(s_red)), FillRule.NonZero);
        builder.PopTransform();

        Assert.AreEqual(string.Empty, EmitWithoutHandler(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-024")]
    public void ACommandThatTheHandlerRefuses_IsWrittenByTheEmitter()
    {
        // WritePath handles fills only; the stroke falls back to the emitter, which writes it.
        DisplayListBuilder builder = Builder();
        builder.StrokePath(builder.AddPath(Rectangle(1f, 1f)), builder.AddStroke(new StrokeStyle(1f)), builder.AddPaint(new SolidPaint(s_red)));

        Assert.AreEqual("Path[Data=F1 M 0,0 L 1,0 L 1,1 L 0,1 Z;Stroke=#FF0000;" + StrokeAttributes() + "]", Emit(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-024")]
    public void ANonSolidPaint_NamesTheStoryOfItsBrush()
    {
        var stops = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, new ColorF(0f, 0f, 1f, 1f))]);
        (Paint Paint, string Story)[] cases =
        [
            // XPS has no sweep brush, and a radial gradient with a focal radius or a focal point outside its end circle is not a RadialGradientBrush (FR-XPS-042): both are raster islands.
            (new SweepGradientPaint(new PointF(0f, 0f), 0f, 1f, stops), "T28.05.03"),
            (new RadialGradientPaint(new PointF(0f, 0f), 2f, new PointF(0f, 0f), 5f, stops), "T28.05.03"),
            (new RadialGradientPaint(new PointF(9f, 0f), 0f, new PointF(0f, 0f), 5f, stops), "T28.05.03"),
            // A shape gradient is a fill-only island (FR-XPS-044); rectangle gradients (T28.04.02) and patterns (T28.04.03) are written.
            (new ShapeGradientPaint(new PathId(0), new RectangleF(1f, 1f, 2f, 2f), stops), "T28.05.03"),
        ];
        foreach ((Paint paint, string story) in cases)
        {
            DisplayListBuilder fill = Builder();
            fill.FillPath(fill.AddPath(Rectangle(1f, 1f)), fill.AddPaint(paint), FillRule.NonZero);
            NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => EmitDocument(fill.Build(), handler: null));
            Assert.Contains(story, exception.Message);
            Assert.Contains("fill", exception.Message);

            DisplayListBuilder stroke = Builder();
            stroke.StrokePath(stroke.AddPath(Rectangle(1f, 1f)), stroke.AddStroke(new StrokeStyle(1f)), stroke.AddPaint(paint));
            exception = Assert.ThrowsExactly<NotSupportedException>(() => EmitDocument(stroke.Build(), handler: null));
            Assert.Contains(story, exception.Message);
            Assert.Contains("stroke", exception.Message);
        }
    }

    [TestMethod]
    [Requirement("FR-XPS-041")]
    [Requirement("FR-XPS-042")]
    [Requirement("SR-XPS-013")]
    public void AGradientFillAndStroke_AreAPathWithAPropertyElementBrush()
    {
        var stops = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, new ColorF(0f, 0f, 1f, 1f))]);
        DisplayListBuilder builder = Builder();
        builder.PushTransform(Translate(5f, 6f));
        builder.FillPath(
            builder.AddPath(Rectangle(1f, 1f)),
            builder.AddPaint(new LinearGradientPaint(new PointF(0f, 0f), new PointF(1f, 0f), stops, ExtendMode.Reflect)),
            FillRule.EvenOdd);
        builder.StrokePath(
            builder.AddPath(Rectangle(1f, 1f)),
            builder.AddStroke(new StrokeStyle(1f)),
            builder.AddPaint(new RadialGradientPaint(new PointF(0.5f, 0.5f), 0f, new PointF(0.5f, 0.5f), 2f, stops)));
        builder.PopTransform();

        Assert.AreEqual(
            "Canvas[RenderTransform=1,0,0,1,5,6]("
            + "Path[Data=F0 M 0,0 L 1,0 L 1,1 L 0,1 Z](Path.Fill(LinearGradientBrush[ColorInterpolationMode=SRgbLinearInterpolation;SpreadMethod=Reflect;MappingMode=Absolute;StartPoint=0,0;EndPoint=1,0]"
            + "(LinearGradientBrush.GradientStops(GradientStop[Color=#FF0000;Offset=0]GradientStop[Color=#0000FF;Offset=1]))))"
            + "Path[Data=F1 M 0,0 L 1,0 L 1,1 L 0,1 Z;" + StrokeAttributes() + "](Path.Stroke(RadialGradientBrush[ColorInterpolationMode=SRgbLinearInterpolation;SpreadMethod=Pad;MappingMode=Absolute;"
            + "Center=0.5,0.5;GradientOrigin=0.5,0.5;RadiusX=2;RadiusY=2](RadialGradientBrush.GradientStops(GradientStop[Color=#FF0000;Offset=0]GradientStop[Color=#0000FF;Offset=1])))))",
            EmitWithoutHandler(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-041")]
    public void AGradientThatIsOneColorOrNothing_IsASolidFillOrWritesNothing()
    {
        var blue = new ColorF(0f, 0f, 1f, 1f);
        DisplayListBuilder builder = Builder();
        builder.FillPath(builder.AddPath(Rectangle(1f, 1f)), builder.AddPaint(new LinearGradientPaint(new PointF(0f, 0f), new PointF(1f, 0f), GradientStops.Solid(blue))), FillRule.NonZero);
        builder.FillPath(
            builder.AddPath(Rectangle(1f, 1f)),
            builder.AddPaint(new LinearGradientPaint(new PointF(2f, 2f), new PointF(2f, 2f), GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, blue)]))),
            FillRule.NonZero);
        var clear = new ColorF(1f, 0f, 0f, 0f);
        builder.FillPath(
            builder.AddPath(Rectangle(1f, 1f)),
            builder.AddPaint(new LinearGradientPaint(new PointF(0f, 0f), new PointF(1f, 0f), GradientStops.Create([new GradientStop(0f, clear), new GradientStop(1f, clear)]))),
            FillRule.NonZero);

        Assert.AreEqual(
            "Path[Data=F1 M 0,0 L 1,0 L 1,1 L 0,1 Z;Fill=#0000FF]Path[Data=F1 M 0,0 L 1,0 L 1,1 L 0,1 Z;Fill=#0000FF]",
            EmitWithoutHandler(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-041")]
    public void AGradientOnAnEmptyPath_WritesNothing_NotEvenACanvas()
    {
        var stops = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, new ColorF(0f, 0f, 1f, 1f))]);
        DisplayListBuilder builder = Builder();
        builder.PushTransform(Translate(5f, 6f));
        builder.FillPath(builder.AddPath(Path.Empty), builder.AddPaint(new LinearGradientPaint(new PointF(0f, 0f), new PointF(1f, 0f), stops)), FillRule.NonZero);
        builder.PopTransform();

        Assert.AreEqual(string.Empty, EmitWithoutHandler(builder));
    }

    [TestMethod]
    [Requirement("FR-XPS-024")]
    public void AVisibleBackground_IsAFilledPageRectangleBeforeTheContent()
    {
        DisplayListBuilder builder = Builder(new ColorF(1f, 1f, 1f, 1f));
        builder.PushTransform(Translate(5f, 6f));
        Fill(builder, Rectangle(1f, 1f));
        builder.PopTransform();

        Assert.AreEqual(
            "Path[Data=F1 M 0,0 L 960,0 L 960,540 L 0,540 Z;Fill=#FFFFFF]Canvas[RenderTransform=1,0,0,1,5,6](Path[Data=F1 M 0,0 L 1,0 L 1,1 L 0,1 Z])",
            Emit(builder));
        Assert.AreEqual(
            "Path[Data=F1 M 0,0 L 960,0 L 960,540 L 0,540 Z;Fill=#80FF8000]",
            EmitWithoutHandler(Builder(ColorFExtensions.FromRgba8(new Rgba32(0xFF, 0x80, 0x00, 0x80)))));
    }

    [TestMethod]
    public void GlyphRunsAndLayers_NameTheirStories()
    {
        DisplayListBuilder text = Builder();
        var run = GlyphRun.Create(
            BoxFace.Instance,
            10f,
            [1u],
            GlyphPositions.FromAdvances([6f]),
            new PointF(10f, 20f),
            GlyphOrientation.Horizontal,
            0,
            null,
            "A",
            [new GlyphCluster(0, 1)]);
        text.DrawGlyphRun(text.AddGlyphRun(run), text.AddPaint(new SolidPaint(s_red)));
        Assert.Contains("T28.06.01", Assert.ThrowsExactly<NotSupportedException>(() => EmitDocument(text.Build())).Message);

        DisplayListBuilder layer = Builder();
        layer.PushLayer(new PowerSharp.Graphics.Layers.LayerParams(0.5f));
        Fill(layer, Rectangle(1f, 1f));
        layer.PopLayer();
        Assert.Contains("T28.05.01", Assert.ThrowsExactly<NotSupportedException>(() => EmitDocument(layer.Build())).Message);
    }
    // ------------------------------------------------------------------ the emitter itself

    [TestMethod]
    [Requirement("FR-XPS-031")]
    public void TwoEmissions_AreByteIdentical()
    {
        static DisplayList Page()
        {
            DisplayListBuilder builder = Builder();
            builder.PushTransform(new Matrix3x2(0.5f, 0.25f, -0.25f, 0.75f, 3.3f, 4.4f));
            builder.PushClip(builder.AddPath(Polygon(new Vector2(0f, 0f), new Vector2(10.12345f, 0f), new Vector2(5f, 8f))), FillRule.EvenOdd);
            Fill(builder, Rectangle(3.3333f, 7.7777f));
            builder.PopClip();
            builder.PopTransform();
            return builder.Build();
        }

        Assert.IsTrue(XNode.DeepEquals(EmitDocument(Page()).Root, EmitDocument(Page()).Root));
    }

    [TestMethod]
    public void AnEmitter_WritesOnePage_AndOnlyIntoAFreshPageWriter()
    {
        DisplayList page = Builder().Build();
        using var stream = new MemoryStream();
        using var writer = FixedPageWriter.Begin(XpsVariant.MsXps, 960d, 540d, null, null, stream);
        var emitter = new XpsPageEmitter(writer);
        emitter.EmitPage(page);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => emitter.EmitPage(page));

        writer.StartCanvas(transform: "2,0,0,2,0,0");
        _ = Assert.ThrowsExactly<ArgumentException>(() => new XpsPageEmitter(writer));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new XpsPageEmitter(null!));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new XpsPageEmitter(FixedPageWriter.Begin(XpsVariant.OpenXps, 1d, 1d, null, null, new MemoryStream()), null, 0));
    }

    [TestMethod]
    public void Cancellation_IsCheckedBeforeEveryCommand()
    {
        DisplayListBuilder builder = Builder();
        Fill(builder, Rectangle(1f, 1f));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => EmitDocument(builder.Build(), WritePath, ct: cancellation.Token));
    }

    [TestMethod]
    public void TheOpenXpsNamespace_IsUsedForTheCanvases()
    {
        DisplayListBuilder builder = Builder();
        builder.PushTransform(Translate(1f, 2f));
        Fill(builder, Rectangle(1f, 1f));
        builder.PopTransform();
        DisplayList page = builder.Build();

        using var stream = new MemoryStream();
        using (var writer = FixedPageWriter.Begin(XpsVariant.OpenXps, 960d, 540d, null, null, stream))
        {
            new XpsPageEmitter(writer, (emitter, command, display, payloads) =>
            {
                emitter.PrepareContent();
                return true;
            }).EmitPage(page);
            writer.Complete();
        }

        XElement root = XDocument.Parse(Encoding.UTF8.GetString(stream.ToArray())).Root!;
        Assert.AreEqual("http://schemas.openxps.org/oxps/v1.0", root.Name.NamespaceName);
        Assert.AreEqual("Canvas", root.Elements().Single().Elements().Single().Name.LocalName);
        Assert.AreEqual("http://schemas.openxps.org/oxps/v1.0", root.Elements().Single().Elements().Single().Name.NamespaceName);
    }

    // A face whose glyphs are unit squares.
    private sealed class BoxFace : IFontFaceRef
    {
        private readonly FontProgram _program = FontProgram.Create(FontProgramFormat.TrueType, Encoding.UTF8.GetBytes("xps page emitter test face"));

        private BoxFace()
        {
            Identity = FontFaceIdentity.ForProgram("XpsPageEmitterTests", FontFaceIdentity.RegularWeight, FontFaceStretch.Normal, FontFaceStyle.Normal, 0, _program);
        }

        public static BoxFace Instance { get; } = new();

        public FontFaceIdentity Identity { get; }

        public int UnitsPerEm => 1000;

        public int GlyphCount => 16;

        public FontFaceMetrics Metrics { get; } = new FontFaceMetrics(0.8f, -0.2f, 0.1f, 0.5f, -0.5f, 0f);

        public FontProgram Program => _program;

        public Path GetOutline(uint glyphId)
        {
            return new PathBuilder()
                .MoveTo(new Vector2(0f, 0f))
                .LineTo(new Vector2(1f, 0f))
                .LineTo(new Vector2(1f, 1f))
                .LineTo(new Vector2(0f, 1f))
                .Close()
                .ToPath();
        }

        public float GetHorizontalAdvance(uint glyphId)
        {
            return 0.6f;
        }

        public float GetVerticalAdvance(uint glyphId)
        {
            return 1f;
        }
    }
}
