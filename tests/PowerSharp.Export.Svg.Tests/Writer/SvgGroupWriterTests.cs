// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics.Paths;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Tests.Writer;

/// <summary>
/// Tests of the transform and clip groups (T29.03.02, FR-SVG-022, FR-SVG-023, FR-SVG-032, SR-SVG-001, SR-SVG-002). The expected matrices are worked out by hand from the
/// row-vector convention of the display list (a point goes through the innermost matrix first, <c>p' = p × inner × outer</c>) by transforming a test point through each
/// matrix in turn; the markup is written out from the spec.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgGroupWriterTests
{
    private const string Svg = "<svg xmlns=\"http://www.w3.org/2000/svg\">";

    private static readonly string[] s_expectedIds = ["cp1", "cp1", "cp2", "cp3", "cp3"];

    private static Path Triangle()
    {
        return new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(10f, 0f)).LineTo(new Vector2(5f, 8f)).Close().ToPath();
    }

    private static Path Rectangle(float left, float top, float right, float bottom)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(left, top))
            .LineTo(new Vector2(right, top))
            .LineTo(new Vector2(right, bottom))
            .LineTo(new Vector2(left, bottom))
            .Close()
            .ToPath();
    }

    // Draws something inside the current groups: an empty element, whose position in the markup shows the groups it is in.
    private static void Draw(SvgGroupWriter groups, SvgPageBuffer body, string name = "rect")
    {
        groups.Flush();
        _ = body.StartElement(name).EndElement();
    }

    // The definitions and the body between <svg> and </svg>, as the page exporter writes them.
    private static string Render(SvgPageBuffer body, SvgDefinitions? definitions = null)
    {
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            _ = writer.StartElement("svg", "http://www.w3.org/2000/svg");
            definitions?.WriteTo(writer);
            body.ReplayTo(writer);
            _ = writer.EndElement();
            writer.Finish();
        }

        string svg = text.ToString();
        if (svg == Svg[..^1] + " />")
        {
            return string.Empty;
        }

        Assert.StartsWith(Svg, svg);
        Assert.EndsWith("</svg>", svg);
        return svg[Svg.Length..^"</svg>".Length];
    }

    private static (SvgPageBuffer Body, SvgDefinitions Definitions, SvgGroupWriter Groups) Create(string prefix = "", int decimals = 3)
    {
        var body = new SvgPageBuffer(decimals);
        var definitions = new SvgDefinitions(prefix);
        return (body, definitions, new SvgGroupWriter(body, definitions));
    }

    // ------------------------------------------------------------------ transforms (FR-SVG-022, SR-SVG-001)

    [TestMethod]
    [Requirement("FR-SVG-022")]
    [Requirement("SR-SVG-001")]
    public void ATransform_BecomesAGroup_WithTheEntriesInTheOrderOfSvg()
    {
        // M11 M12 M21 M22 M31 M32 are the a b c d e f of SVG: x' = a·x + c·y + e, y' = b·x + d·y + f.
        (SvgPageBuffer body, _, SvgGroupWriter groups) = Create();

        groups.PushTransform(new Matrix3x2(1.5f, 0.25f, -0.5f, 2f, 10f, -20f));
        Draw(groups, body);
        groups.PopTransform();

        Assert.AreEqual("<g transform=\"matrix(1.5 0.25 -0.5 2 10 -20)\"><rect /></g>", Render(body));
    }

    [TestMethod]
    [Requirement("SR-SVG-001")]
    [Requirement("FR-SVG-018")]
    public void MatrixEntries_HaveSixFractionalDigits_WhateverTheCoordinateDecimals()
    {
        (SvgPageBuffer body, _, SvgGroupWriter groups) = Create(decimals: 1);

        groups.PushTransform(new Matrix3x2(0.125f, 0f, 0f, 1f, 1.0625f, 0f));
        Draw(groups, body);
        groups.PopTransform();

        // 1/8 and 17/16 are exact in single precision; six digits give 0.125 and 1.0625 where one digit would give 0.1 and 1.1.
        Assert.AreEqual("<g transform=\"matrix(0.125 0 0 1 1.0625 0)\"><rect /></g>", Render(body));
    }

    [TestMethod]
    [Requirement("SR-SVG-001")]
    [Requirement("FR-SVG-018")]
    public void MatrixEntries_AreRoundedAtTheSixthDigit()
    {
        (SvgPageBuffer body, _, SvgGroupWriter groups) = Create();

        // 0.5 / 3 = 0.1666666…; the single-precision value is 0.16666667163…, which rounds to 0.166667 at six digits.
        groups.PushTransform(new Matrix3x2(0.5f / 3f, 0f, 0f, 1f, 0f, 0f));
        Draw(groups, body);
        groups.PopTransform();

        Assert.AreEqual("<g transform=\"matrix(0.166667 0 0 1 0 0)\"><rect /></g>", Render(body));
    }

    [TestMethod]
    [Requirement("FR-SVG-022")]
    public void NothingIsWritten_ForTransformsInWhichNothingIsDrawn()
    {
        (SvgPageBuffer body, _, SvgGroupWriter groups) = Create();

        groups.PushTransform(Matrix3x2.CreateTranslation(5f, 5f));
        groups.PushTransform(Matrix3x2.CreateScale(2f));
        Assert.AreEqual(2, groups.TransformDepth);
        groups.PopTransform();
        groups.PopTransform();
        groups.Flush();

        Assert.AreEqual(0, body.OperationCount);
        Assert.AreEqual(0, groups.TransformDepth);
    }

    [TestMethod]
    [Requirement("FR-SVG-022")]
    public void ConsecutiveTransforms_FoldIntoOneGroup_WithTheInnermostFirst()
    {
        (SvgPageBuffer body, _, SvgGroupWriter groups) = Create();

        // Outer: scale by 2. Inner: translate by (10, 5). The point (1, 1) goes to (11, 6) and then to (22, 12), which matrix(2 0 0 2 20 10) gives.
        groups.PushTransform(Matrix3x2.CreateScale(2f));
        groups.PushTransform(Matrix3x2.CreateTranslation(10f, 5f));
        Assert.AreEqual(2, groups.PendingTransformCount);
        Draw(groups, body);
        Assert.AreEqual(0, groups.PendingTransformCount);
        groups.PopTransform();
        groups.PopTransform();

        Assert.AreEqual("<g transform=\"matrix(2 0 0 2 20 10)\"><rect /></g>", Render(body));
    }

    [TestMethod]
    [Requirement("FR-SVG-022")]
    public void FoldingDoesNotCommute()
    {
        (SvgPageBuffer body, _, SvgGroupWriter groups) = Create();

        // Outer: (x, y) -> (-y, x). Inner: translate by (3, 4). (0, 0) goes to (3, 4) and then to (-4, 3); (1, 0) goes to (4, 4) and then to (-4, 4).
        // matrix(0 1 -1 0 -4 3) gives (-4, 3) for (0, 0) and (0 - 0 - 4, 1 + 0 + 3) = (-4, 4) for (1, 0).
        groups.PushTransform(new Matrix3x2(0f, 1f, -1f, 0f, 0f, 0f));
        groups.PushTransform(Matrix3x2.CreateTranslation(3f, 4f));
        Draw(groups, body);
        groups.PopTransform();
        groups.PopTransform();

        Assert.AreEqual("<g transform=\"matrix(0 1 -1 0 -4 3)\"><rect /></g>", Render(body));
    }

    [TestMethod]
    [Requirement("FR-SVG-022")]
    public void ThreeTransforms_FoldInOneGroup()
    {
        (SvgPageBuffer body, _, SvgGroupWriter groups) = Create();

        // Outermost scale by 3, then translate by (1, 0), then (innermost) scale by 2: (1, 1) -> (2, 2) -> (3, 2) -> (9, 6) and (0, 0) -> (0, 0) -> (1, 0) -> (3, 0).
        // matrix(6 0 0 6 3 0) gives (6 + 3, 6) = (9, 6) and (3, 0).
        groups.PushTransform(Matrix3x2.CreateScale(3f));
        groups.PushTransform(Matrix3x2.CreateTranslation(1f, 0f));
        groups.PushTransform(Matrix3x2.CreateScale(2f));
        Draw(groups, body);
        groups.PopTransform();
        groups.PopTransform();
        groups.PopTransform();

        Assert.AreEqual("<g transform=\"matrix(6 0 0 6 3 0)\"><rect /></g>", Render(body));
    }

    [TestMethod]
    [Requirement("FR-SVG-022")]
    public void ATransformWhoseProductIsTheIdentity_WritesNoGroup()
    {
        (SvgPageBuffer body, _, SvgGroupWriter groups) = Create();

        groups.PushTransform(Matrix3x2.CreateTranslation(5f, -7f));
        groups.PushTransform(Matrix3x2.CreateTranslation(-5f, 7f));
        Draw(groups, body);
        groups.PopTransform();
        groups.PopTransform();
        groups.PushTransform(Matrix3x2.Identity);
        Draw(groups, body, "circle");
        groups.PopTransform();

        Assert.AreEqual("<rect /><circle />", Render(body));
    }

    [TestMethod]
    [Requirement("FR-SVG-022")]
    public void PoppingAFoldedTransform_EndsTheGroup_AndTheRestIsWrittenAgainWhenNeeded()
    {
        (SvgPageBuffer body, _, SvgGroupWriter groups) = Create();

        groups.PushTransform(Matrix3x2.CreateScale(2f));
        groups.PushTransform(Matrix3x2.CreateTranslation(10f, 5f));
        Draw(groups, body, "a");
        groups.PopTransform();

        // Back in the space of the scale only: the translation must not apply to what follows.
        Assert.AreEqual(1, groups.PendingTransformCount);
        Draw(groups, body, "b");
        groups.PopTransform();
        Draw(groups, body, "c");

        Assert.AreEqual(
            "<g transform=\"matrix(2 0 0 2 20 10)\"><a /></g><g transform=\"matrix(2 0 0 2 0 0)\"><b /></g><c />",
            Render(body));
    }

    [TestMethod]
    [Requirement("FR-SVG-022")]
    public void PoppingAFoldedTransform_WithNothingDrawnAfterwards_DoesNotWriteTheRest()
    {
        (SvgPageBuffer body, _, SvgGroupWriter groups) = Create();

        groups.PushTransform(Matrix3x2.CreateScale(2f));
        groups.PushTransform(Matrix3x2.CreateTranslation(10f, 5f));
        Draw(groups, body, "a");
        groups.PopTransform();
        groups.PopTransform();

        Assert.AreEqual("<g transform=\"matrix(2 0 0 2 20 10)\"><a /></g>", Render(body));
    }

    [TestMethod]
    [Requirement("FR-SVG-022")]
    public void TransformsWithContentBetween_AreNestedGroups()
    {
        (SvgPageBuffer body, _, SvgGroupWriter groups) = Create();

        groups.PushTransform(Matrix3x2.CreateTranslation(1f, 2f));
        Draw(groups, body, "a");
        groups.PushTransform(Matrix3x2.CreateTranslation(10f, 20f));
        Draw(groups, body, "b");
        groups.PopTransform();
        Draw(groups, body, "c");
        groups.PopTransform();

        Assert.AreEqual(
            "<g transform=\"matrix(1 0 0 1 1 2)\"><a /><g transform=\"matrix(1 0 0 1 10 20)\"><b /></g><c /></g>",
            Render(body));
    }

    [TestMethod]
    [Requirement("FR-SVG-022")]
    [Requirement("FR-SVG-023")]
    public void AClipGroupBetweenTwoTransforms_KeepsThemApart()
    {
        // The clip group is written inside the transform below it and outside the one above it, so the two cannot be folded.
        (SvgPageBuffer body, SvgDefinitions definitions, SvgGroupWriter groups) = Create();

        groups.PushTransform(Matrix3x2.CreateTranslation(1f, 2f));
        _ = groups.StartClip(Rectangle(0f, 0f, 5f, 5f), FillRule.NonZero);
        groups.PushTransform(Matrix3x2.CreateTranslation(10f, 20f));
        Draw(groups, body);
        groups.PopTransform();
        _ = body.EndElement();
        groups.PopTransform();

        Assert.AreEqual(
            "<defs><clipPath id=\"cp1\" clipPathUnits=\"userSpaceOnUse\"><rect x=\"0\" y=\"0\" width=\"5\" height=\"5\" clip-rule=\"nonzero\" /></clipPath></defs>" +
            "<g transform=\"matrix(1 0 0 1 1 2)\"><g clip-path=\"url(#cp1)\"><g transform=\"matrix(1 0 0 1 10 20)\"><rect /></g></g></g>",
            Render(body, definitions));
    }

    [TestMethod]
    [Requirement("FR-SVG-022")]
    public void CurrentTransform_IsTheProductOfTheOpenTransforms_WrittenOrNot()
    {
        (_, _, SvgGroupWriter groups) = Create();
        Assert.AreEqual(Matrix3x2.Identity, groups.CurrentTransform);

        groups.PushTransform(Matrix3x2.CreateScale(2f));
        groups.PushTransform(Matrix3x2.CreateTranslation(1f, 2f));

        // (0, 0) -> (1, 2) -> (2, 4).
        Assert.AreEqual(new Matrix3x2(2f, 0f, 0f, 2f, 2f, 4f), groups.CurrentTransform);
        groups.PopTransform();
        Assert.AreEqual(Matrix3x2.CreateScale(2f), groups.CurrentTransform);
        groups.PopTransform();
        Assert.AreEqual(Matrix3x2.Identity, groups.CurrentTransform);
    }

    [TestMethod]
    [Requirement("FR-SVG-022")]
    public void DeepNesting_IsFoldedAndClosedInOrder()
    {
        (SvgPageBuffer body, _, SvgGroupWriter groups) = Create();

        for (int i = 0; i < 1000; i++)
        {
            groups.PushTransform(Matrix3x2.CreateTranslation(1f, 0f));
        }

        Draw(groups, body);
        for (int i = 0; i < 1000; i++)
        {
            groups.PopTransform();
        }

        Assert.AreEqual("<g transform=\"matrix(1 0 0 1 1000 0)\"><rect /></g>", Render(body));
        Assert.AreEqual(0, groups.TransformDepth);
    }

    [TestMethod]
    [Requirement("FR-SVG-022")]
    public void Transforms_RefuseNonFiniteEntries_AndAPopWithoutAPush()
    {
        (_, _, SvgGroupWriter groups) = Create();

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => groups.PushTransform(new Matrix3x2(float.NaN, 0f, 0f, 1f, 0f, 0f)));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => groups.PushTransform(new Matrix3x2(1f, 0f, 0f, 1f, float.PositiveInfinity, 0f)));
        Assert.AreEqual(0, groups.TransformDepth);
        _ = Assert.ThrowsExactly<InvalidOperationException>(groups.PopTransform);
    }

    [TestMethod]
    [Requirement("FR-SVG-022")]
    public void FormatProduct_OfOneTwoAndNoMatrices()
    {
        Assert.AreEqual("matrix(1 0 0 1 0 0)", SvgGroupWriter.FormatProduct([]));
        Assert.AreEqual("matrix(1 0 0 1 3 4)", SvgGroupWriter.FormatProduct([Matrix3x2.CreateTranslation(3f, 4f)]));
        Assert.AreEqual("matrix(2 0 0 2 20 10)", SvgGroupWriter.FormatProduct([Matrix3x2.CreateScale(2f), Matrix3x2.CreateTranslation(10f, 5f)]));
    }

    // ------------------------------------------------------------------ clips (FR-SVG-023, SR-SVG-002)

    [TestMethod]
    [Requirement("FR-SVG-023")]
    [Requirement("SR-SVG-002")]
    public void ARectangleClip_ReferencesAClipPathDefinition_WithTheNonzeroRule()
    {
        (SvgPageBuffer body, SvgDefinitions definitions, SvgGroupWriter groups) = Create();

        string id = groups.StartClip(Rectangle(10f, 20f, 110f, 70f), FillRule.NonZero);
        Draw(groups, body);
        _ = body.EndElement();

        Assert.AreEqual("cp1", id);
        Assert.AreEqual(
            "<defs><clipPath id=\"cp1\" clipPathUnits=\"userSpaceOnUse\"><rect x=\"10\" y=\"20\" width=\"100\" height=\"50\" clip-rule=\"nonzero\" /></clipPath></defs>" +
            "<g clip-path=\"url(#cp1)\"><rect /></g>",
            Render(body, definitions));
    }

    [TestMethod]
    [Requirement("FR-SVG-023")]
    [Requirement("SR-SVG-002")]
    public void APathClip_HoldsThePathData_WithTheEvenOddRule()
    {
        (SvgPageBuffer body, SvgDefinitions definitions, SvgGroupWriter groups) = Create();

        _ = groups.StartClip(Triangle(), FillRule.EvenOdd);
        _ = body.EndElement();

        Assert.AreEqual(
            "<defs><clipPath id=\"cp1\" clipPathUnits=\"userSpaceOnUse\"><path d=\"M0 0L10 0L5 8Z\" clip-rule=\"evenodd\" /></clipPath></defs>" +
            "<g clip-path=\"url(#cp1)\" />",
            Render(body, definitions));
    }

    [TestMethod]
    [Requirement("FR-SVG-023")]
    public void ACurvedClip_UsesTheCoordinateDecimalsOfTheBuffer()
    {
        (SvgPageBuffer body, SvgDefinitions definitions, SvgGroupWriter groups) = Create(decimals: 1);
        var path = new PathBuilder()
            .MoveTo(new Vector2(0f, 0f))
            .CubicTo(new Vector2(1.26f, 2f), new Vector2(3f, 4.04f), new Vector2(5f, 5f))
            .QuadTo(new Vector2(2f, 8f), new Vector2(0f, 5f))
            .Close()
            .ToPath();

        _ = groups.StartClip(path, FillRule.NonZero);
        _ = body.EndElement();

        Assert.AreEqual(
            "<defs><clipPath id=\"cp1\" clipPathUnits=\"userSpaceOnUse\"><path d=\"M0 0C1.3 2 3 4 5 5Q2 8 0 5Z\" clip-rule=\"nonzero\" /></clipPath></defs><g clip-path=\"url(#cp1)\" />",
            Render(body, definitions));
    }

    [TestMethod]
    [Requirement("FR-SVG-032")]
    public void EqualClipPaths_AreDefinedOnce_AndDifferentOnesGetTheNextNumber()
    {
        (SvgPageBuffer body, SvgDefinitions definitions, SvgGroupWriter groups) = Create();

        string first = groups.StartClip(Triangle(), FillRule.NonZero);
        _ = body.EndElement();
        string second = groups.StartClip(Triangle(), FillRule.NonZero);
        _ = body.EndElement();
        string third = groups.StartClip(Triangle(), FillRule.EvenOdd);
        _ = body.EndElement();
        string fourth = groups.StartClip(Rectangle(0f, 0f, 1f, 1f), FillRule.NonZero);
        _ = body.EndElement();
        string fifth = groups.StartClip(Rectangle(0f, 0f, 1f, 1f), FillRule.NonZero);
        _ = body.EndElement();

        CollectionAssert.AreEqual(s_expectedIds, new[] { first, second, third, fourth, fifth });
        Assert.AreEqual(3, definitions.Count);
    }

    [TestMethod]
    [Requirement("FR-SVG-014")]
    public void TheClipPathId_CarriesThePrefix()
    {
        (SvgPageBuffer body, SvgDefinitions definitions, SvgGroupWriter groups) = Create(prefix: "d1-");

        _ = groups.StartClip(Triangle(), FillRule.NonZero);
        _ = body.EndElement();

        Assert.Contains("<clipPath id=\"d1-cp1\"", Render(body, definitions));
        Assert.Contains("<g clip-path=\"url(#d1-cp1)\" />", Render(body, definitions));
    }

    [TestMethod]
    [Requirement("FR-SVG-023")]
    public void AClipWithoutAntialiasing_AsksForHardEdges()
    {
        (SvgPageBuffer body, SvgDefinitions definitions, SvgGroupWriter groups) = Create();

        _ = groups.StartClip(Rectangle(0f, 0f, 4f, 4f), FillRule.NonZero, antialias: false);
        _ = groups.StartClip(Rectangle(0f, 0f, 4f, 4f), FillRule.NonZero, antialias: true);
        _ = body.EndElement();
        _ = body.EndElement();

        Assert.AreEqual(
            "<defs>" +
            "<clipPath id=\"cp1\" clipPathUnits=\"userSpaceOnUse\"><rect x=\"0\" y=\"0\" width=\"4\" height=\"4\" clip-rule=\"nonzero\" shape-rendering=\"crispEdges\" /></clipPath>" +
            "<clipPath id=\"cp2\" clipPathUnits=\"userSpaceOnUse\"><rect x=\"0\" y=\"0\" width=\"4\" height=\"4\" clip-rule=\"nonzero\" /></clipPath>" +
            "</defs><g clip-path=\"url(#cp1)\"><g clip-path=\"url(#cp2)\" /></g>",
            Render(body, definitions));
    }

    [TestMethod]
    [Requirement("FR-SVG-023")]
    public void AnEmptyClip_IsAClipPathWithoutShapes_ThatClipsEverything()
    {
        (SvgPageBuffer body, SvgDefinitions definitions, SvgGroupWriter groups) = Create();

        _ = groups.StartClip(Path.Empty, FillRule.NonZero);
        _ = body.EndElement();

        Assert.AreEqual(
            "<defs><clipPath id=\"cp1\" clipPathUnits=\"userSpaceOnUse\" /></defs><g clip-path=\"url(#cp1)\" />",
            Render(body, definitions));
    }

    [TestMethod]
    [Requirement("FR-SVG-023")]
    [Requirement("FR-SVG-022")]
    public void AClip_IsWrittenInsideThePendingTransforms()
    {
        // The path is in the space of the clip scope, and the group that references it is in that space too.
        (SvgPageBuffer body, SvgDefinitions definitions, SvgGroupWriter groups) = Create();

        groups.PushTransform(Matrix3x2.CreateScale(2f));
        groups.PushTransform(Matrix3x2.CreateTranslation(1f, 1f));
        _ = groups.StartClip(Rectangle(0f, 0f, 3f, 3f), FillRule.NonZero);
        Draw(groups, body);
        _ = body.EndElement();
        groups.PopTransform();
        groups.PopTransform();

        Assert.AreEqual(
            "<defs><clipPath id=\"cp1\" clipPathUnits=\"userSpaceOnUse\"><rect x=\"0\" y=\"0\" width=\"3\" height=\"3\" clip-rule=\"nonzero\" /></clipPath></defs>" +
            "<g transform=\"matrix(2 0 0 2 2 2)\"><g clip-path=\"url(#cp1)\"><rect /></g></g>",
            Render(body, definitions));
    }

    [TestMethod]
    [Requirement("FR-SVG-023")]
    public void NestedClips_AreNestedGroups_WithTheirOwnDefinitions()
    {
        (SvgPageBuffer body, SvgDefinitions definitions, SvgGroupWriter groups) = Create();

        _ = groups.StartClip(Rectangle(0f, 0f, 10f, 10f), FillRule.NonZero);
        _ = groups.StartClip(Triangle(), FillRule.EvenOdd);
        Draw(groups, body);
        _ = body.EndElement();
        _ = body.EndElement();

        Assert.Contains("<g clip-path=\"url(#cp1)\"><g clip-path=\"url(#cp2)\"><rect /></g></g>", Render(body, definitions));
    }

    [TestMethod]
    [Requirement("FR-SVG-023")]
    public void Clips_RefuseANullPath_AndARuleThatIsNotDefined()
    {
        (SvgPageBuffer body, _, SvgGroupWriter groups) = Create();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => groups.StartClip(null!, FillRule.NonZero));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => groups.StartClip(Triangle(), (FillRule)7));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => groups.StartClip(Path.Empty, (FillRule)7));
        Assert.AreEqual(0, body.OperationCount, "A refused clip writes nothing.");
    }

    [TestMethod]
    [Requirement("FR-SVG-023")]
    public void BuildClipPath_IsOneElement_WithoutAnId()
    {
        SvgPageBuffer buffer = SvgGroupWriter.BuildClipPath(Triangle(), FillRule.NonZero, antialias: true, coordinateDecimals: 3);

        Assert.IsTrue(buffer.Seal().IsSingleElement);
        Assert.IsFalse(buffer.RootHasAttribute("id"));
        Assert.IsTrue(buffer.RootHasAttribute("clipPathUnits"));
    }
}
