// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Tests.Writer;

/// <summary>
/// Tests of strokes (T29.03.03, FR-SVG-025, FR-SVG-026, SR-SVG-010, RR-SVG-006): the attributes of every style value, the miter limit that is always written,
/// dashes and their offset, hairlines with <c>vector-effect</c> or at a fixed width, and the dashed strokes that become outlines. The expected text is written out
/// from the spec; the outlines are checked by their geometry, worked out from the cap rules (a square cap extends a dash by half the width).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgStrokeWriterTests
{
    private static string Attributes(StrokeStyle style, float? hairlineWidth = null, int decimals = 3)
    {
        var buffer = new SvgPageBuffer(decimals);
        _ = buffer.StartElement("path");
        SvgStrokeWriter.WriteAttributes(buffer, style, hairlineWidth);
        _ = buffer.EndElement();
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            buffer.ReplayTo(writer);
            writer.Finish();
        }

        const string Start = "<path ";
        const string End = " />";
        string markup = text.ToString();
        Assert.StartsWith(Start, markup);
        Assert.EndsWith(End, markup);
        return markup[Start.Length..^End.Length];
    }

    private static Path Line(float x0, float x1)
    {
        return new PathBuilder().MoveTo(new Vector2(x0, 0f)).LineTo(new Vector2(x1, 0f)).ToPath();
    }

    // The bounding box of each subpath of a path made of lines, in drawing order.
    private static List<RectangleF> SubpathBounds(Path path)
    {
        var boxes = new List<RectangleF>();
        float left = 0f, top = 0f, right = 0f, bottom = 0f;
        bool open = false;
        int point = 0;
        foreach (PathVerb verb in path.Verbs)
        {
            if (verb == PathVerb.Close)
            {
                continue;
            }

            Vector2 p = path.Points[point++];
            if (verb == PathVerb.MoveTo)
            {
                if (open)
                {
                    boxes.Add(new RectangleF(left, top, right - left, bottom - top));
                }

                (left, top, right, bottom) = (p.X, p.Y, p.X, p.Y);
                open = true;
            }
            else
            {
                (left, top, right, bottom) = (MathF.Min(left, p.X), MathF.Min(top, p.Y), MathF.Max(right, p.X), MathF.Max(bottom, p.Y));
            }
        }

        if (open)
        {
            boxes.Add(new RectangleF(left, top, right - left, bottom - top));
        }

        return boxes;
    }

    // ------------------------------------------------------------------ attributes (FR-SVG-025, SR-SVG-010)

    [TestMethod]
    [Requirement("FR-SVG-025")]
    [Requirement("SR-SVG-010")]
    public void ASolidStroke_WritesWidthCapJoinAndMiterLimit_EvenAtTheirDefaults()
    {
        // The display-list miter limit is 10 and the SVG one is 4, so it is written; cap and join are named too.
        Assert.AreEqual(
            "stroke-width=\"2\" stroke-linecap=\"butt\" stroke-linejoin=\"miter\" stroke-miterlimit=\"10\"",
            Attributes(new StrokeStyle(2f)));
    }

    [TestMethod]
    [Requirement("SR-SVG-010")]
    [DataRow(StrokeCap.Flat, "butt")]
    [DataRow(StrokeCap.Round, "round")]
    [DataRow(StrokeCap.Square, "square")]
    public void Caps_MapToTheLinecapKeywords(StrokeCap cap, string expected)
    {
        Assert.AreEqual(expected, SvgStrokeWriter.CapValue(cap));
        Assert.AreEqual($"stroke-width=\"1\" stroke-linecap=\"{expected}\" stroke-linejoin=\"miter\" stroke-miterlimit=\"10\"", Attributes(new StrokeStyle(1f, cap)));
    }

    [TestMethod]
    [Requirement("SR-SVG-010")]
    [DataRow(StrokeJoin.Miter, "miter")]
    [DataRow(StrokeJoin.Round, "round")]
    [DataRow(StrokeJoin.Bevel, "bevel")]
    public void Joins_MapToTheLinejoinKeywords(StrokeJoin join, string expected)
    {
        Assert.AreEqual(expected, SvgStrokeWriter.JoinValue(join));
        Assert.AreEqual($"stroke-width=\"1\" stroke-linecap=\"butt\" stroke-linejoin=\"{expected}\" stroke-miterlimit=\"10\"", Attributes(new StrokeStyle(1f, join: join)));
    }

    [TestMethod]
    [Requirement("SR-SVG-010")]
    public void CapsAndJoins_ThatAreNotDefined_AreRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgStrokeWriter.CapValue((StrokeCap)9));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgStrokeWriter.JoinValue((StrokeJoin)9));
    }

    [TestMethod]
    [Requirement("FR-SVG-025")]
    [Requirement("FR-SVG-018")]
    public void WidthAndMiterLimit_HaveTheCoordinateDecimals()
    {
        Assert.AreEqual(
            "stroke-width=\"1.235\" stroke-linecap=\"round\" stroke-linejoin=\"bevel\" stroke-miterlimit=\"2.5\"",
            Attributes(new StrokeStyle(1.23456f, StrokeCap.Round, StrokeJoin.Bevel, 2.5f)));
        Assert.AreEqual(
            "stroke-width=\"1.2\" stroke-linecap=\"butt\" stroke-linejoin=\"miter\" stroke-miterlimit=\"1.4\"",
            Attributes(new StrokeStyle(1.23456f, miterLimit: 1.41421f), decimals: 1));
    }

    [TestMethod]
    [Requirement("FR-SVG-025")]
    [Requirement("SR-SVG-010")]
    public void ADashedStroke_WritesTheArrayAndTheOffsetInAbsoluteLengths()
    {
        Assert.AreEqual(
            "stroke-width=\"2\" stroke-linecap=\"butt\" stroke-linejoin=\"miter\" stroke-miterlimit=\"10\" stroke-dasharray=\"6 2.5 1 2.5\" stroke-dashoffset=\"1.5\"",
            Attributes(new StrokeStyle(2f, dashArray: [6f, 2.5f, 1f, 2.5f], dashOffset: 1.5f)));
    }

    [TestMethod]
    [Requirement("FR-SVG-025")]
    public void TheDashOffset_IsWrittenAsItIs_AlsoNegativeOrZero()
    {
        Assert.EndsWith("stroke-dasharray=\"4 2\" stroke-dashoffset=\"-3\"", Attributes(new StrokeStyle(1f, dashArray: [4f, 2f], dashOffset: -3f)));
        Assert.EndsWith("stroke-dasharray=\"4 2\" stroke-dashoffset=\"0\"", Attributes(new StrokeStyle(1f, dashArray: [4f, 2f])));
        Assert.EndsWith("stroke-dasharray=\"4 2\" stroke-dashoffset=\"17.25\"", Attributes(new StrokeStyle(1f, dashArray: [4f, 2f], dashOffset: 17.25f)));
    }

    [TestMethod]
    [Requirement("FR-SVG-025")]
    public void ASolidStroke_WritesNoDashAttributes()
    {
        string attributes = Attributes(new StrokeStyle(3f, dashOffset: 5f));

        Assert.DoesNotContain("dash", attributes);
    }

    [TestMethod]
    [Requirement("FR-SVG-025")]
    public void CapsOnDashesFalse_WithFlatCaps_IsStillWrittenWithDashes()
    {
        // Flat caps add nothing to a dash, so SVG, which caps every dash, draws the same.
        var style = new StrokeStyle(2f, StrokeCap.Flat, dashArray: [4f, 2f], capsOnDashes: false);

        Assert.IsFalse(SvgStrokeWriter.NeedsOutline(style));
        Assert.Contains("stroke-dasharray=\"4 2\"", Attributes(style));
    }

    // ------------------------------------------------------------------ hairlines (FR-SVG-026, RR-SVG-006)

    [TestMethod]
    [Requirement("FR-SVG-026")]
    [Requirement("RR-SVG-006")]
    public void AHairline_IsOneWide_WithANonScalingStroke()
    {
        Assert.AreEqual(
            "stroke-width=\"1\" stroke-linecap=\"butt\" stroke-linejoin=\"miter\" stroke-miterlimit=\"10\" vector-effect=\"non-scaling-stroke\"",
            Attributes(StrokeStyle.Hairline));
    }

    [TestMethod]
    [Requirement("FR-SVG-026")]
    public void AHairline_KeepsItsCapJoinAndDashes()
    {
        Assert.AreEqual(
            "stroke-width=\"1\" stroke-linecap=\"round\" stroke-linejoin=\"bevel\" stroke-miterlimit=\"3\" stroke-dasharray=\"2 2\" stroke-dashoffset=\"0\" vector-effect=\"non-scaling-stroke\"",
            Attributes(new StrokeStyle(0f, StrokeCap.Round, StrokeJoin.Bevel, 3f, [2f, 2f])));
    }

    [TestMethod]
    [Requirement("FR-SVG-026")]
    public void AHairlineOfTheSimplePreset_IsAFixedWidth_WithoutVectorEffect()
    {
        // Spec 29 section 6.1: fixed 0.75 pt in the Simple preset.
        Assert.AreEqual(
            "stroke-width=\"0.75\" stroke-linecap=\"butt\" stroke-linejoin=\"miter\" stroke-miterlimit=\"10\"",
            Attributes(StrokeStyle.Hairline, SvgStrokeWriter.SimpleHairlineWidth));
        Assert.AreEqual(0.75f, SvgStrokeWriter.SimpleHairlineWidth);
    }

    [TestMethod]
    [Requirement("FR-SVG-026")]
    public void TheFixedHairlineWidth_DoesNotChangeStrokesThatAreNotHairlines()
    {
        Assert.AreEqual(
            "stroke-width=\"2\" stroke-linecap=\"butt\" stroke-linejoin=\"miter\" stroke-miterlimit=\"10\"",
            Attributes(new StrokeStyle(2f), 0.75f));
    }

    [TestMethod]
    [Requirement("FR-SVG-026")]
    [DataRow(0f)]
    [DataRow(-1f)]
    [DataRow(float.NaN)]
    [DataRow(float.PositiveInfinity)]
    public void AFixedHairlineWidth_MustBePositiveAndFinite(float width)
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Attributes(StrokeStyle.Hairline, width));
    }

    [TestMethod]
    [Requirement("FR-SVG-025")]
    public void WriteAttributes_RefusesNullsAndABufferWithoutAStartTag()
    {
        var buffer = new SvgPageBuffer();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgStrokeWriter.WriteAttributes(null!, new StrokeStyle(1f)));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgStrokeWriter.WriteAttributes(buffer, null!));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => SvgStrokeWriter.WriteAttributes(buffer, new StrokeStyle(1f)));
    }

    // ------------------------------------------------------------------ outline conversion (FR-SVG-025)

    [TestMethod]
    [Requirement("FR-SVG-025")]
    public void NeedsOutline_IsTrueForDashedStrokesWithCapsThatSvgWouldRepeat()
    {
        float[] dashes = [4f, 2f];

        Assert.IsTrue(SvgStrokeWriter.NeedsOutline(new StrokeStyle(2f, StrokeCap.Round, dashArray: dashes, capsOnDashes: false)));
        Assert.IsTrue(SvgStrokeWriter.NeedsOutline(new StrokeStyle(2f, StrokeCap.Square, dashArray: dashes, capsOnDashes: false)));
        Assert.IsFalse(SvgStrokeWriter.NeedsOutline(new StrokeStyle(2f, StrokeCap.Flat, dashArray: dashes, capsOnDashes: false)));
        Assert.IsFalse(SvgStrokeWriter.NeedsOutline(new StrokeStyle(2f, StrokeCap.Round, dashArray: dashes, capsOnDashes: true)));
        Assert.IsFalse(SvgStrokeWriter.NeedsOutline(new StrokeStyle(2f, StrokeCap.Round, capsOnDashes: false)), "A solid stroke has no dashes to cap.");
        Assert.IsFalse(SvgStrokeWriter.NeedsOutline(new StrokeStyle(0f, StrokeCap.Round, dashArray: dashes, capsOnDashes: false)), "A hairline never has an outline.");
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgStrokeWriter.NeedsOutline(null!));
    }

    [TestMethod]
    [Requirement("FR-SVG-025")]
    public void TheOutlineOfSquareCapsWithoutCapsOnDashes_CapsOnlyTheEndsOfTheSubpath()
    {
        // The line runs from x = 0 to 10; width 2 gives half-width 1. Dashes of 4 on, 2 off: [0, 4] and [6, 10]. Only the ends of the line, x = 0 and x = 10, get
        // the square cap, which reaches 1 beyond them: [-1, 4] and [6, 11], each from y = -1 to 1.
        var style = new StrokeStyle(2f, StrokeCap.Square, dashArray: [4f, 2f], capsOnDashes: false);

        Assert.IsTrue(SvgStrokeWriter.TryCreateOutline(Line(0f, 10f), style, Matrix3x2.Identity, null, out Path outline, out _));

        List<RectangleF> boxes = SubpathBounds(outline);
        Assert.HasCount(2, boxes);
        AssertBox(boxes[0], -1f, -1f, 4f, 1f);
        AssertBox(boxes[1], 6f, -1f, 11f, 1f);
    }

    [TestMethod]
    [Requirement("FR-SVG-025")]
    public void TheOutlineOfRoundCaps_ReachesHalfAWidthBeyondTheEnds_WithinTheTolerance()
    {
        // The same line with round caps: the cap is a half disk of radius 1 at each end of the line, so the extent is [-1, 4] and [6, 11] in x and [-1, 1] in y.
        var style = new StrokeStyle(2f, StrokeCap.Round, dashArray: [4f, 2f], capsOnDashes: false);

        Assert.IsTrue(SvgStrokeWriter.TryCreateOutline(Line(0f, 10f), style, Matrix3x2.Identity, null, out Path outline, out _));

        List<RectangleF> boxes = SubpathBounds(outline);
        Assert.HasCount(2, boxes);
        AssertBox(boxes[0], -1f, -1f, 4f, 1f, SvgStrokeWriter.OutlineTolerance + 1e-4f);
        AssertBox(boxes[1], 6f, -1f, 11f, 1f, SvgStrokeWriter.OutlineTolerance + 1e-4f);
    }

    [TestMethod]
    [Requirement("FR-SVG-025")]
    public void TheOutlineTolerance_IsMeasuredOnThePage_NotInUserSpace()
    {
        // A circle of radius 1 in user space scaled by 100 on the page: the outline of the stroke must be as fine on the page as for a circle of radius 100.
        var circle = new PathBuilder()
            .MoveTo(new Vector2(1f, 0f))
            .CubicTo(new Vector2(1f, 0.5523f), new Vector2(0.5523f, 1f), new Vector2(0f, 1f))
            .CubicTo(new Vector2(-0.5523f, 1f), new Vector2(-1f, 0.5523f), new Vector2(-1f, 0f))
            .CubicTo(new Vector2(-1f, -0.5523f), new Vector2(-0.5523f, -1f), new Vector2(0f, -1f))
            .CubicTo(new Vector2(0.5523f, -1f), new Vector2(1f, -0.5523f), new Vector2(1f, 0f))
            .Close()
            .ToPath();
        var style = new StrokeStyle(0.1f, StrokeCap.Round, dashArray: [0.5f, 0.2f], capsOnDashes: false);

        Assert.IsTrue(SvgStrokeWriter.TryCreateOutline(circle, style, Matrix3x2.Identity, null, out Path coarse, out _));
        Assert.IsTrue(SvgStrokeWriter.TryCreateOutline(circle, style, Matrix3x2.CreateScale(100f), null, out Path fine, out _));

        Assert.IsGreaterThan(coarse.PointCount, fine.PointCount);
    }

    [TestMethod]
    [Requirement("FR-SVG-025")]
    public void ADashedStrokeThatDrawsNothing_HasAnEmptyOutline()
    {
        // A zero-length line with flat caps draws nothing, with dashes or without.
        var dot = new PathBuilder().MoveTo(new Vector2(3f, 3f)).LineTo(new Vector2(3f, 3f)).ToPath();
        var style = new StrokeStyle(2f, StrokeCap.Flat, dashArray: [1f, 1f], capsOnDashes: false);

        Assert.IsTrue(SvgStrokeWriter.TryCreateOutline(dot, style, Matrix3x2.Identity, null, out Path outline, out _));
        Assert.IsTrue(outline.IsEmpty);
    }

    [TestMethod]
    [Requirement("FR-SVG-025")]
    public void AHairline_HasNoOutline()
    {
        Assert.IsFalse(SvgStrokeWriter.TryCreateOutline(Line(0f, 10f), StrokeStyle.Hairline, Matrix3x2.Identity, null, out Path outline, out _));
        Assert.IsTrue(outline.IsEmpty);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgStrokeWriter.TryCreateOutline(null!, StrokeStyle.Hairline, Matrix3x2.Identity, null, out _, out _));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgStrokeWriter.TryCreateOutline(Line(0f, 1f), null!, Matrix3x2.Identity, null, out _, out _));
    }

    [TestMethod]
    [Requirement("FR-SVG-025")]
    public void TryCreateOutline_LongPath_KeepsTheDashesThatAreSeen()
    {
        // 2,000,000 points with a dash every 20 points, of which 200 points are seen.
        var style = new StrokeStyle(2f, StrokeCap.Round, dashArray: [10f, 10f], capsOnDashes: false);

        Assert.IsTrue(SvgStrokeWriter.TryCreateOutline(Line(-1_000_000f, 1_000_000f), style, Matrix3x2.Identity, new RectangleF(0f, -50f, 200f, 100f), out Path seen, out bool isTooFine));
        Assert.IsTrue(SvgStrokeWriter.TryCreateOutline(Line(-1_000f, 1_000f), style, Matrix3x2.Identity, new RectangleF(0f, -50f, 200f, 100f), out Path whole, out _));

        Assert.IsFalse(isTooFine);
        Assert.AreEqual(100, SubpathBounds(whole).Count);
        Assert.IsTrue(SubpathBounds(seen).Count is >= 30 and <= 34);
        Assert.IsTrue(seen.Bounds.Left <= -190f && seen.Bounds.Right >= 390f);
    }

    [TestMethod]
    [Requirement("FR-SVG-025")]
    public void TryCreateOutline_MoreDashesThanAFileCanHold_IsTooFine()
    {
        var style = new StrokeStyle(2f, StrokeCap.Round, dashArray: [0.001f, 0.001f], capsOnDashes: false);

        Assert.IsFalse(SvgStrokeWriter.TryCreateOutline(Line(0f, 200f), style, Matrix3x2.Identity, new RectangleF(0f, -50f, 200f, 100f), out _, out bool isTooFine));

        Assert.IsTrue(isTooFine);
    }

    private static void AssertBox(RectangleF box, float left, float top, float right, float bottom, float tolerance = 1e-4f)
    {
        Assert.AreEqual(left, box.X, tolerance, "left");
        Assert.AreEqual(top, box.Y, tolerance, "top");
        Assert.AreEqual(right, box.X + box.Width, tolerance, "right");
        Assert.AreEqual(bottom, box.Y + box.Height, tolerance, "bottom");
    }
}
