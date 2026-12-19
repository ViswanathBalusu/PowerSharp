// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>
/// The layout measurement contract that the layout rules read (T38.04.07, FR-AIX-051): the value types hold what a measurement service
/// gives them and refuse values that no layout can have, so that a rule can trust what it reads.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-051")]
public sealed class SlideMeasurementTests
{
    private static readonly ElementRef s_shape = ElementRef.Parse("slide:256/shape:4");
    private static readonly ElementRef s_other = ElementRef.Parse("slide:256/shape:5");
    private static readonly ElementRef s_range = ElementRef.Parse("slide:256/shape:4/text@3..9");
    private static readonly RectangleF s_bounds = new(10, 20, 300, 40);
    private static readonly ColorF s_black = new(0, 0, 0, 1);
    private static readonly ColorF s_white = new(1, 1, 1, 1);

    [TestMethod]
    public void Slide_KeepsTheElementsBackToFrontAndFindsThemByRef()
    {
        var back = new ElementMeasurement(s_shape, s_bounds, s_bounds, 0);
        var front = new ElementMeasurement(s_other, s_bounds, s_bounds, 0.25);

        var slide = new SlideMeasurement(new SizeF(960, 540), [back, front]);

        Assert.AreEqual(new SizeF(960, 540), slide.PageSize);
        Assert.AreSame(back, slide.Elements[0]);
        Assert.AreSame(front, slide.Elements[1]);
        Assert.IsTrue(slide.TryFind(s_other, out ElementMeasurement? found));
        Assert.AreSame(front, found);
        Assert.IsFalse(slide.TryFind(ElementRef.Parse("slide:256/shape:6"), out found));
        Assert.IsNull(found);
        Assert.IsEmpty(new SlideMeasurement(new SizeF(960, 540)).Elements);
    }

    [TestMethod]
    public void Slide_WithAnElementTwice_IsRefused()
    {
        var one = new ElementMeasurement(s_shape, s_bounds, s_bounds, 0);
        var again = new ElementMeasurement(ElementRef.Parse("slide:256/shape:4"), s_bounds, s_bounds, 0);

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => new SlideMeasurement(new SizeF(960, 540), [one, again]));

        Assert.Contains("slide:256/shape:4", exception.Message);
        _ = Assert.ThrowsExactly<ArgumentException>(() => new SlideMeasurement(new SizeF(960, 540), [one, null!]));
    }

    [TestMethod]
    [DataRow(0f, 540f)]
    [DataRow(960f, -1f)]
    [DataRow(float.NaN, 540f)]
    [DataRow(960f, float.PositiveInfinity)]
    public void Slide_WithoutAUsablePageSize_IsRefused(float width, float height)
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SlideMeasurement(new SizeF(width, height)));
    }

    [TestMethod]
    public void Element_KeepsWhatItWasGiven()
    {
        var geometry = new RectangleF(0, 0, 100, 50);
        var visual = new RectangleF(-2, -2, 104, 54);
        var text = new TextMeasurement(s_bounds, s_bounds, 0, 0, 1);
        var picture = new PictureMeasurement(new SizeF(144, 72), 300, 150);

        var element = new ElementMeasurement(s_shape, geometry, visual, 0.5, text, picture);

        Assert.AreSame(s_shape, element.Ref);
        Assert.AreEqual(geometry, element.GeometryBounds);
        Assert.AreEqual(visual, element.VisualBounds);
        Assert.AreEqual(0.5, element.OffPageFraction);
        Assert.AreSame(text, element.Text);
        Assert.AreSame(picture, element.Picture);
        Assert.IsNull(new ElementMeasurement(s_shape, geometry, visual, 1).Text);
    }

    [TestMethod]
    public void Element_WithAnImpossibleValue_IsRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new ElementMeasurement(null!, s_bounds, s_bounds, 0));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new ElementMeasurement(s_range, s_bounds, s_bounds, 0));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ElementMeasurement(s_shape, new RectangleF(float.NaN, 0, 1, 1), s_bounds, 0));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ElementMeasurement(s_shape, s_bounds, new RectangleF(0, 0, float.PositiveInfinity, 1), 0));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ElementMeasurement(s_shape, s_bounds, s_bounds, -0.01));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ElementMeasurement(s_shape, s_bounds, s_bounds, 1.01));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ElementMeasurement(s_shape, s_bounds, s_bounds, double.NaN));
    }

    [TestMethod]
    public void Text_KeepsWhatItWasGiven()
    {
        var content = new RectangleF(10, 20, 300, 70);
        var run = new TextRunMeasurement(s_range, 14, true, s_black, [s_white]);

        var text = new TextMeasurement(content, s_bounds, 30, 2, 5, 0.75, [run]);

        Assert.AreEqual(content, text.ContentBounds);
        Assert.AreEqual(s_bounds, text.AvailableBounds);
        Assert.AreEqual(30, text.OverflowPoints);
        Assert.AreEqual(2, text.OverflowLines);
        Assert.AreEqual(5, text.LineCount);
        Assert.AreEqual(0.75, text.FontScaleApplied);
        Assert.AreSame(run, text.Runs.Single());
        Assert.AreEqual(1, new TextMeasurement(content, s_bounds, 0, 0, 1).FontScaleApplied);
        Assert.IsEmpty(new TextMeasurement(content, s_bounds, 0, 0, 1).Runs);
    }

    [TestMethod]
    public void Text_WithAnImpossibleValue_IsRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextMeasurement(s_bounds, s_bounds, -1, 0, 1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextMeasurement(s_bounds, s_bounds, double.NaN, 0, 1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextMeasurement(s_bounds, s_bounds, double.PositiveInfinity, 0, 1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextMeasurement(s_bounds, s_bounds, 0, -1, 1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextMeasurement(s_bounds, s_bounds, 0, 0, -1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextMeasurement(s_bounds, s_bounds, 0, 0, 1, 0));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextMeasurement(s_bounds, s_bounds, 0, 0, 1, 1.5));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextMeasurement(new RectangleF(0, 0, float.NaN, 1), s_bounds, 0, 0, 1));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new TextMeasurement(s_bounds, s_bounds, 0, 0, 1, 1, [null!]));
    }

    [TestMethod]
    public void Run_KeepsWhatItWasGivenAndCopiesTheBackgrounds()
    {
        ColorF[] backgrounds = [s_white, new ColorF(0.5f, 0.5f, 0.5f, 1)];

        var run = new TextRunMeasurement(s_range, 11.5, false, new ColorF(0.1f, 0.2f, 0.3f, 0.5f), backgrounds);
        backgrounds[0] = s_black;

        Assert.AreSame(s_range, run.Ref);
        Assert.AreEqual(11.5, run.FontSizePoints);
        Assert.IsFalse(run.IsBold);
        Assert.AreEqual(new ColorF(0.1f, 0.2f, 0.3f, 0.5f), run.Color);
        CollectionAssert.AreEqual(new[] { s_white, new ColorF(0.5f, 0.5f, 0.5f, 1) }, run.Backgrounds.ToArray());
    }

    [TestMethod]
    public void Run_WithAnImpossibleValue_IsRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new TextRunMeasurement(null!, 12, false, s_black, [s_white]));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new TextRunMeasurement(s_range, 12, false, s_black, null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new TextRunMeasurement(s_shape, 12, false, s_black, [s_white]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new TextRunMeasurement(s_range, 12, false, s_black, []));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextRunMeasurement(s_range, 0, false, s_black, [s_white]));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TextRunMeasurement(s_range, double.NaN, false, s_black, [s_white]));
    }

    [TestMethod]
    public void Picture_KeepsWhatItWasGiven()
    {
        var picture = new PictureMeasurement(new SizeF(288, 144), 1200, 600);

        Assert.AreEqual(new SizeF(288, 144), picture.Destination);
        Assert.AreEqual(1200, picture.SourcePixelWidth);
        Assert.AreEqual(600, picture.SourcePixelHeight);
    }

    [TestMethod]
    public void Picture_WithAnImpossibleValue_IsRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PictureMeasurement(new SizeF(0, 144), 10, 10));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PictureMeasurement(new SizeF(144, float.NaN), 10, 10));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PictureMeasurement(new SizeF(144, 72), 0, 10));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PictureMeasurement(new SizeF(144, 72), 10, 0));
    }
}
