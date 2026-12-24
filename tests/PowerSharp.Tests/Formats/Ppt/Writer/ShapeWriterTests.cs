// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tests.Pictures;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>Tests of <see cref="ShapeWriter"/> and the writers of its properties (T22.20.02, FR-PPT-323, FR-PPT-324): shapes that are written and read again look the same.</summary>
[TestClass]
public sealed class ShapeWriterTests
{
    private static readonly ColorSpec s_red = ColorSpec.FromSrgb(200, 30, 40);
    private static readonly ColorSpec s_blue = ColorSpec.FromSrgb(20, 60, 180);

    // One shape or more for each name. Sizes are whole master units (1/576 inch), the unit of the anchors.
    private static readonly Dictionary<string, Action<ShapeCollection>> s_fixtures = new(StringComparer.Ordinal)
    {
        ["rectangle"] = static shapes => Add(shapes, PresetShape.Rectangle),
        ["rounded rectangle"] = static shapes => Add(shapes, PresetShape.RoundRectangle),
        ["rounded rectangle, adjusted"] = static shapes => Add(shapes, PresetShape.RoundRectangle, ("adj", 35000)),
        ["ellipse"] = static shapes => Add(shapes, PresetShape.Ellipse),
        ["triangle, adjusted"] = static shapes => Add(shapes, PresetShape.Triangle, ("adj", 20000)),
        ["diamond"] = static shapes => Add(shapes, PresetShape.Diamond),
        ["parallelogram"] = static shapes => Add(shapes, PresetShape.Parallelogram, ("adj", 40000)),
        ["trapezoid"] = static shapes => Add(shapes, PresetShape.Trapezoid),
        ["hexagon"] = static shapes => Add(shapes, PresetShape.Hexagon),
        ["octagon"] = static shapes => Add(shapes, PresetShape.Octagon),
        ["plus"] = static shapes => Add(shapes, PresetShape.Plus, ("adj", 10000)),
        ["star"] = static shapes => Add(shapes, PresetShape.Star5),
        ["right arrow"] = static shapes => Add(shapes, PresetShape.RightArrow),
        ["right arrow, adjusted"] = static shapes => Add(shapes, PresetShape.RightArrow, ("adj1", 30000), ("adj2", 70000)),
        ["down arrow"] = static shapes => Add(shapes, PresetShape.DownArrow),
        ["cube"] = static shapes => Add(shapes, PresetShape.Cube),
        ["can"] = static shapes => Add(shapes, PresetShape.Can),
        ["donut"] = static shapes => Add(shapes, PresetShape.Donut),
        ["smiley"] = static shapes => Add(shapes, PresetShape.SmileyFace),
        ["heart"] = static shapes => Add(shapes, PresetShape.Heart),
        ["bracket"] = static shapes => Add(shapes, PresetShape.LeftBracket),
        ["brace"] = static shapes => Add(shapes, PresetShape.RightBrace),
        ["callout"] = static shapes => Add(shapes, PresetShape.WedgeRectangleCallout),
        ["flow chart decision"] = static shapes => Add(shapes, PresetShape.FlowChartDecision),
        ["one round corner, newer than the format"] = static shapes => Add(shapes, PresetShape.Round1Rectangle),
        ["turned by 30 degrees"] = static shapes => Turn(Add(shapes, PresetShape.Rectangle), 30, false, false),
        ["turned by 90 degrees"] = static shapes => Turn(Add(shapes, PresetShape.RightArrow), 90, false, false),
        ["turned by 200 degrees"] = static shapes => Turn(Add(shapes, PresetShape.RightArrow), 200, false, false),
        ["turned by 300 degrees"] = static shapes => Turn(Add(shapes, PresetShape.RightArrow), 300, false, false),
        ["mirrored"] = static shapes => Turn(Add(shapes, PresetShape.RightArrow), 0, true, false),
        ["mirrored and turned"] = static shapes => Turn(Add(shapes, PresetShape.RightArrow), 60, true, false),
        ["mirrored twice and turned"] = static shapes => Turn(Add(shapes, PresetShape.RightArrow), 100, true, true),
        ["without fill"] = static shapes => Add(shapes, PresetShape.Rectangle).Format.Fill = Fill.None,
        ["solid fill"] = static shapes => Add(shapes, PresetShape.Rectangle).Format.Fill = Fill.Solid(s_red),
        ["half transparent fill"] = static shapes => Add(shapes, PresetShape.Rectangle).Format.Fill = Fill.Solid(s_red.WithAlpha(Ratio.FromPercent(50))),
        ["scheme color"] = static shapes => Add(shapes, PresetShape.Rectangle).Format.Fill = Fill.Solid(ColorSpec.FromScheme(SchemeColor.Accent2)),
        ["two colors from left to right"] = static shapes => Add(shapes, PresetShape.Rectangle).Format.Fill = Gradient(0, (0, s_red), (100, s_blue)),
        ["two colors from the top"] = static shapes => Add(shapes, PresetShape.Rectangle).Format.Fill = Gradient(90, (0, s_red), (100, s_blue)),
        ["two colors across"] = static shapes => Add(shapes, PresetShape.Rectangle).Format.Fill = Gradient(45, (0, s_red), (100, s_blue)),
        ["two colors backward"] = static shapes => Add(shapes, PresetShape.Rectangle).Format.Fill = Gradient(225, (0, s_red), (100, s_blue)),
        ["three colors"] = static shapes => Add(shapes, PresetShape.Rectangle).Format.Fill = Gradient(90, (0, s_red), (30, ColorSpec.FromSrgb(255, 255, 0)), (100, s_blue)),
        ["pattern"] = static shapes => Add(shapes, PresetShape.Rectangle).Format.Fill = Fill.Pattern(PresetPattern.DiagonalBrick, s_red, s_blue),
        ["without line"] = static shapes => Add(shapes, PresetShape.Rectangle).Format.Line = new LineProperties(fill: Fill.None),
        ["thick line"] = static shapes => Line(shapes, width: Length.FromPoints(6), fill: Fill.Solid(s_blue)),
        ["dashed line"] = static shapes => Line(shapes, width: Length.FromPoints(3), fill: Fill.Solid(s_blue), dash: LineDash.Preset(PresetLineDash.LargeDashDot)),
        ["double line"] = static shapes => Line(shapes, width: Length.FromPoints(5), fill: Fill.Solid(s_blue), compound: CompoundLine.ThickThin),
        ["round corners and ends"] = static shapes => Line(shapes, width: Length.FromPoints(5), fill: Fill.Solid(s_blue), cap: LineCap.Round, join: LineJoin.Round),
        ["bevel"] = static shapes => Line(shapes, width: Length.FromPoints(5), fill: Fill.Solid(s_blue), join: LineJoin.Bevel),
        ["shadow"] = static shapes => Add(shapes, PresetShape.Rectangle).Format.Effects = new EffectList(OuterShadow: new OuterShadow(
            ColorSpec.FromSrgb(0, 0, 0).WithAlpha(Ratio.FromPercent(40)), Length.FromPoints(4), Length.FromPoints(6), Angle.FromDegrees(45), Ratio.One, Ratio.One, Angle.Zero, Angle.Zero, RectAlignment.TopLeft, false)),
        ["preset shadow with a skew"] = static shapes => Add(shapes, PresetShape.Rectangle).Format.Effects =
            new EffectList(PresetShadow: new PresetShadow(PresetShadowKind.Shadow3, s_red, Length.FromPoints(6), Angle.FromDegrees(45))),
        ["embossed"] = static shapes => Add(shapes, PresetShape.Rectangle).Format.Effects =
            new EffectList(PresetShadow: new PresetShadow(PresetShadowKind.Shadow17, s_red, Length.FromPoints(2), Angle.FromDegrees(45))),
        ["gradient with an opacity that comes back"] = static shapes => Add(shapes, PresetShape.Rectangle).Format.Fill =
            Gradient(90, (0, s_red.WithAlpha(Ratio.FromPercent(50))), (50, s_blue.WithAlpha(Ratio.FromPercent(25))), (100, s_red.WithAlpha(Ratio.FromPercent(50)))),
        ["line"] = static shapes => shapes.AddLine(At(1, 1), At(4, 3)),
        ["line up"] = static shapes => shapes.AddLine(At(1, 3), At(4, 1)),
        ["arrow"] = static shapes => shapes.AddLine(At(1, 3), At(4, 3)).Format.Line = new LineProperties(
            Length.FromPoints(3), fill: Fill.Solid(s_red), head: new LineEnd(LineEndType.Oval, LineEndSize.Small, LineEndSize.Large), tail: new LineEnd(LineEndType.Triangle)),
        ["connected shapes"] = static shapes =>
        {
            AutoShape first = shapes.AddAutoShape(PresetShape.Rectangle, Box(1, 1, 1, 1));
            AutoShape second = shapes.AddAutoShape(PresetShape.Ellipse, Box(4, 3, 1, 1));
            _ = shapes.AddConnector(ConnectorRouting.Elbow, ConnectorEndpoint.To(first, 3), ConnectorEndpoint.To(second, 1));
        },
        ["text box"] = static shapes => shapes.AddTextBox(Box(1, 1, 3, 1), "Text of a box"),
        ["text box with settings"] = static shapes =>
        {
            TextBodyProperties text = shapes.AddTextBox(Box(1, 1, 3, 1), "Text\nof two paragraphs").TextBody!.Properties;
            (text.InsetLeft, text.InsetTop, text.InsetRight, text.InsetBottom) = (Length.FromPoints(1), Length.FromPoints(2), Length.FromPoints(3), Length.FromPoints(4));
            (text.Anchor, text.AnchorCenter, text.Wrap, text.Autofit) = (TextAnchor.Bottom, true, TextWrapping.None, new Autofit.Shape());
        },
        ["vertical text"] = static shapes => shapes.AddTextBox(Box(1, 1, 1, 3), "Down").TextBody!.Properties.VerticalType = VerticalTextKind.Vertical,
        ["text in the middle of a shape"] = static shapes => Add(shapes, PresetShape.Ellipse).TextBody!.Properties.Anchor = TextAnchor.Center,
        ["names and flags"] = static shapes =>
        {
            AutoShape shape = Add(shapes, PresetShape.Rectangle);
            (shape.Name, shape.AltText, shape.IsHidden, shape.BlackWhiteMode) = ("Façade", "What it shows", true, BlackWhiteMode.Black);
            shape.Locks = ShapeLockFlags.AspectRatio | ShapeLockFlags.Move;
        },
        ["group"] = static shapes => Group(shapes, 0),
        ["turned group"] = static shapes => Group(shapes, 90),
        ["custom geometry"] = static shapes => Add(shapes, PresetShape.Rectangle).DeclaredGeometry = Outline(),
    };

    /// <summary>Gets the names of the fixtures.</summary>
    public static IEnumerable<object[]> Names => s_fixtures.Keys.Select(static name => new object[] { name });

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void Write_Shape_IsReadBackAsItWas(string name)
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        s_fixtures[name](slide.Shapes.Shapes);

        // The binary shape of these has other lines or none, so that the outline is written.
        bool outlines = name is "trapezoid" or "donut" or "heart" or "one round corner, newer than the format";
        string[] expected = Describe(slide, outlines);

        var written = WrittenPpt.Write(presentation);

        Assert.IsEmpty(written.WriteCodes, string.Join(' ', written.WriteCodes));
        Assert.IsEmpty(written.ReadCodes, string.Join(' ', written.ReadMessages));
        Assert.AreEqual(string.Join('\n', expected), string.Join('\n', Describe(written.Presentation.Slides[0], outlines)));
    }

    [TestMethod]
    public void Fixtures_AreSixtyOrMore()
    {
        Assert.IsGreaterThanOrEqualTo(60, s_fixtures.Count);
    }

    [TestMethod]
    public void Write_Properties_AreSortedAndHaveTheirSizes()
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        foreach (Action<ShapeCollection> add in s_fixtures.Values)
        {
            add(slide.Shapes.Shapes);
        }

        var written = WrittenPpt.Write(presentation);

        WrittenRecord[] tables = [.. written.Records.SelectMany(static record => record.All).Where(static record => record.Type is RecordType.OfficeArtFOPT or RecordType.OfficeArtTertiaryFOPT)];
        Assert.IsGreaterThan(100, tables.Length);
        foreach (WrittenRecord table in tables)
        {
            Assert.AreEqual(3, table.Version);
            int previous = -1;
            long complex = 0;
            for (int i = 0; i < table.Instance; i++)
            {
                ushort id = BitConverter.ToUInt16(table.Body, 6 * i);
                Assert.IsGreaterThan(previous, id & 0x3FFF);
                previous = id & 0x3FFF;
                complex += (id & 0x8000) != 0 ? table.Number((6 * i) + 2) : 0;
            }

            Assert.AreEqual((6L * table.Instance) + complex, table.Body.Length);
        }
    }

    [TestMethod]
    public void Write_Twice_GivesTheSameBytes()
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        foreach (Action<ShapeCollection> add in s_fixtures.Values)
        {
            add(slide.Shapes.Shapes);
        }

        CollectionAssert.AreEqual(WrittenPpt.Write(presentation).File, WrittenPpt.Write(presentation).File);
    }

    [TestMethod]
    public void Write_ShapesFarOutside_AreClampedToTheAnchors()
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        _ = slide.Shapes.Shapes.AddAutoShape(PresetShape.RightArrow, PictureDeck.Box(-20_000_000_000_000, 20_000_000_000_000, 27_000_000_000_000, 27_000_000_000_000));
        Group(slide.Shapes.Shapes, 0).DeclaredGroupTransform = new DeclaredGroupTransform(
            At(0, 0), new Size2D(new Length(27_000_000_000_000), Length.Zero), At(-900_000, 0), new Size2D(new Length(27_000_000_000_000), new Length(1)), Angle.FromDegrees(77), null, true);

        Assert.HasCount(2, WrittenPpt.Write(presentation).Presentation.Slides[0].Shapes.Shapes);
    }

    // The other decks have tables, which have a writer of their own, DrawingML in the shapes, or a sound frame whose sound has no bytes.
    [TestMethod]
    [DataRow("ppt-basic")]
    [DataRow("ppt-links")]
    [DataRow("ppt-animation")]
    [DataRow("ppt-media")]
    [DataRow("ppt-ole")]
    [DataRow("ppt-shape-types")]
    [DataRow("ppt-shape-formats")]
    [DataRow("ppt-shape-custom-geometry")]
    [DataRow("ppt-shape-word-art")]
    [DataRow("ppt-shape-pairs")]
    [DataRow("ppt-text-legacy")]
    public void Write_DeckOfPowerPoint_LooksTheSame(string name)
    {
        using Presentation presentation = PptCorpus.Load(name);

        var written = WrittenPpt.Write(presentation);

        Assert.HasCount(presentation.Slides.Count, written.Presentation.Slides);
        for (int i = 0; i < presentation.Slides.Count; i++)
        {
            Assert.AreEqual(string.Join('\n', Describe(presentation.Slides[i])), string.Join('\n', Describe(written.Presentation.Slides[i])), "slide " + (i + 1));
        }
    }

    private static Presentation CreateSlide(out Slide slide)
    {
        var presentation = Presentation.Create();
        slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        slide.Shapes.Shapes.Clear();
        return presentation;
    }

    private static string[] Describe(Slide slide, bool outlines = false)
    {
        return [.. slide.Shapes.Shapes.Select(shape => ShapeSnapshot.Take(shape, slide.GetEffectiveTheme(), outlines))];
    }

    private static AutoShape Add(ShapeCollection shapes, PresetShape preset, params (string Name, long Value)[] adjustments)
    {
        AutoShape shape = shapes.AddAutoShape(preset, Box(1, 2, 3, 1.5));
        var geometry = (PresetGeometry)shape.DeclaredGeometry!;
        foreach ((string name, long value) in adjustments)
        {
            geometry = geometry.WithAdjustment(name, value);
        }

        shape.DeclaredGeometry = geometry;
        return shape;
    }

    private static void Turn(Shape shape, double degrees, bool horizontal, bool vertical)
    {
        shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(degrees), FlipHorizontal = horizontal, FlipVertical = vertical };
    }

    private static void Line(ShapeCollection shapes, Length? width = null, Fill? fill = null, LineDash? dash = null, CompoundLine? compound = null, LineCap? cap = null, LineJoin? join = null)
    {
        Add(shapes, PresetShape.Rectangle).Format.Line = new LineProperties(width, cap, compound, fill: fill, dash: dash, join: join);
    }

    private static GroupShape Group(ShapeCollection shapes, double degrees)
    {
        AutoShape first = shapes.AddAutoShape(PresetShape.Rectangle, Box(1, 1, 1, 1), "First");
        AutoShape second = shapes.AddAutoShape(PresetShape.Ellipse, Box(3, 2, 2, 1));
        Turn(second, 90, false, false);
        GroupShape group = ((ShapeTree)shapes.Owner).Group([first, second]);
        group.DeclaredGroupTransform = group.DeclaredGroupTransform! with { Rotation = Angle.FromDegrees(degrees) };
        return group;
    }

    private static CustomGeometry Outline()
    {
        return CustomGeometry.CreateBuilder()
            .BeginPath(new Length(2000), new Length(1000))
            .MoveTo(new Length(0), new Length(500))
            .LineTo(new Length(1000), new Length(0))
            .CubicBezierTo(new Length(1500), new Length(0), new Length(2000), new Length(250), new Length(2000), new Length(500))
            .LineTo(new Length(1000), new Length(1000))
            .Close()
            .EndPath()
            .Build();
    }

    private static GradientFill Gradient(double degrees, params (double Percent, ColorSpec Color)[] stops)
    {
        return Fill.LinearGradient(Angle.FromDegrees(degrees), [.. stops.Select(static stop => new GradientStop(Ratio.FromPercent(stop.Percent), stop.Color))]);
    }

    private static Point2D At(double x, double y)
    {
        return new Point2D(Length.FromInches(x), Length.FromInches(y));
    }

    private static Rect2D Box(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromInches(x), Length.FromInches(y), Length.FromInches(width), Length.FromInches(height));
    }
}
