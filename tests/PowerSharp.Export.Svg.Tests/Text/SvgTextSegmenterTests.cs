// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Svg.Text;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Svg.Tests.Text;

/// <summary>
/// Tests of the segments of a run and of the text element around them (T29.08.01, FR-SVG-060, FR-SVG-061, FR-SVG-072, spec 29 section 6.4). The positions are worked out
/// from the advances of 10 points and the origin (100, 50).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgTextSegmenterTests
{
    private const string Text = "<text y=\"50\" font-family=\"ft1\" font-size=\"20\" fill=\"#000000\" xml:space=\"preserve\" style=\"font-synthesis:none\">";

    private static string Body(string svg)
    {
        return svg[svg.IndexOf("<text", StringComparison.Ordinal)..];
    }

    [TestMethod]
    [Requirement("FR-SVG-060")]
    [Requirement("FR-SVG-061")]
    public void SingleCharacters_ShareOneSpanWithAListOfPositions()
    {
        string svg = SvgTextScene.Emit([SvgTextScene.Run(SvgTextScene.Face(), "AB A", [1, 2, 5, 1])]);

        Assert.AreEqual(Text + "<tspan><tspan x=\"100 110 120 130\">AB A</tspan></tspan></text>", Body(svg));
    }

    [TestMethod]
    [Requirement("FR-SVG-061")]
    public void ALigature_IsASpanOfItsOwnWithOnePosition()
    {
        // A, the ligature of A and B (glyph 3), F.
        GlyphRun run = SvgTextScene.Run(SvgTextScene.Face(), "AABF", [1, 3, 6], [new(0, 1), new(1, 2), new(3, 1)]);

        Assert.AreEqual(
            Text + "<tspan><tspan x=\"100\">A</tspan><tspan x=\"110\">AB</tspan><tspan x=\"120\">F</tspan></tspan></text>",
            Body(SvgTextScene.Emit([run])));
    }

    [TestMethod]
    [Requirement("FR-SVG-061")]
    public void ALetterWithACombiningMark_IsPlacedAtItsBaseGlyph()
    {
        // The mark (glyph 6 stands in for it) is drawn 3 points back and 4 points up; its cluster has the position of the letter.
        GlyphRun run = SvgTextScene.Run(SvgTextScene.Face(), "BA\u0301", [2, 1, 6], [new(0, 1), new(1, 2), new(1, 2)], [default, default, new PointF(-3f, -4f)]);

        List<SvgTextSegment> segments = SvgTextSegmenter.Split(run);

        Assert.HasCount(2, segments);
        Assert.AreEqual("A\u0301", segments[1].Text);
        Assert.AreEqual("110", string.Join(' ', segments[1].X));
        Assert.IsNull(segments[1].Y);
    }

    [TestMethod]
    [Requirement("FR-SVG-061")]
    public void ACharacterOutsideTheBmp_IsASpanOfItsOwn()
    {
        GlyphRun run = SvgTextScene.Run(SvgTextScene.Face(), "A\U0001F600B", [1, 4, 2], [new(0, 1), new(1, 2), new(3, 1)]);

        List<SvgTextSegment> segments = SvgTextSegmenter.Split(run);

        Assert.AreEqual("A|\U0001F600|B", string.Join('|', segments.Select(static s => s.Text)));
        Assert.AreEqual("110", string.Join(' ', segments[1].X));
    }

    [TestMethod]
    [Requirement("FR-SVG-061")]
    public void VerticalOffsets_GiveListsOfBaselines()
    {
        GlyphRun run = SvgTextScene.Run(SvgTextScene.Face(), "AB", [1, 2], [new(0, 1), new(1, 1)], [default, new PointF(0f, -5f)]);

        string body = Body(SvgTextScene.Emit([run]));

        Assert.Contains("<tspan x=\"100 110\" y=\"50 45\">AB</tspan>", body);
        Assert.StartsWith("<text font-family", body);
    }

    [TestMethod]
    [Requirement("FR-SVG-061")]
    public void ARightToLeftRun_IsInTheOrderOfItsText()
    {
        // The glyphs are in visual order: the first character is the rightmost one.
        GlyphRun run = SvgTextScene.Run(SvgTextScene.Face(), "\u05D0\u05D1", [2, 1], [new(1, 1), new(0, 1)], bidiLevel: 1);

        SvgTextSegment segment = SvgTextSegmenter.Split(run).Single();

        Assert.AreEqual("\u05D0\u05D1", segment.Text);
        Assert.AreEqual("110 100", string.Join(' ', segment.X));
    }

    [TestMethod]
    [Requirement("FR-SVG-061")]
    public void ControlCharacters_AreSpaces_SoThatTheListKeepsItsLength()
    {
        SvgTextSegment segment = SvgTextSegmenter.Split(SvgTextScene.Run(SvgTextScene.Face(), "A\u000B\u0001B", [1, 5, 5, 2])).Single();

        Assert.AreEqual("A  B", segment.Text);
        Assert.HasCount(4, segment.X);
    }

    [TestMethod]
    [Requirement("FR-SVG-060")]
    public void Svg2_KeepsSpacesWithAStyle()
    {
        string svg = SvgTextScene.Emit([SvgTextScene.Run(SvgTextScene.Face(), "A", [1])], profile: SvgProfile.Svg2);

        Assert.Contains("style=\"font-synthesis:none;white-space:pre\"", svg);
        Assert.DoesNotContain("xml:space", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-072")]
    public void TheLanguage_IsWrittenWhenItIsNotThatOfTheDocument()
    {
        FontFace face = SvgTextScene.Face();

        Assert.Contains(" xml:lang=\"fr-FR\"", SvgTextScene.Emit([SvgTextScene.Run(face, "A", [1], language: "fr-FR")], language: "en-US"));
        Assert.Contains(" lang=\"fr-FR\"", SvgTextScene.Emit([SvgTextScene.Run(face, "A", [1], language: "fr-FR")], profile: SvgProfile.Svg2, language: "en-US"));
        Assert.DoesNotContain("lang=", SvgTextScene.Emit([SvgTextScene.Run(face, "A", [1], language: "en-us")], language: "en-US"));
    }

    [TestMethod]
    [Requirement("FR-SVG-060")]
    public void AnOutlinedRun_HasTheStrokeAttributesOfAPath()
    {
        string svg = SvgTextScene.Emit(
            [SvgTextScene.Run(SvgTextScene.Face(), "A", [1])],
            draw: static (DisplayListBuilder builder, GlyphRunId run, PaintId paint) =>
                builder.DrawGlyphRun(run, null, builder.AddStroke(new StrokeStyle(2f)), builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f)))));

        Assert.Contains("fill=\"none\" stroke=\"#ff0000\" stroke-width=\"2\"", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-086")]
    public void ARunMarker_MakesTheRunTheTargetOfTheCallback()
    {
        string svg = SvgTextScene.Emit(
            [SvgTextScene.Run(SvgTextScene.Face(), "A", [1])],
            draw: static (DisplayListBuilder builder, GlyphRunId run, PaintId paint) =>
            {
                builder.BeginElement("slide:1/shape:2/text/para:0/run:1");
                builder.DrawGlyphRun(run, paint);
                builder.EndElement();
                builder.DrawGlyphRun(run, paint);
            },
            onTextSpan: static span =>
            {
                span.Id = "total";
                span.SetAttribute("class", "key");
            });

        Assert.Contains("<tspan id=\"total\" class=\"key\"><tspan x=\"100\">A</tspan></tspan>", svg);
        Assert.Contains("<tspan><tspan x=\"100\">A</tspan></tspan>", svg);
    }
}
