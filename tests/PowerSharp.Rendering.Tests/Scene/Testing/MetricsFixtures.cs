// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Rendering.Tests.Scene.Testing;

/// <summary>
/// The fixtures of the group "metrics" (T24.25.08, TR-SCN-016): the situations that the layout lint rules look for, which are shapes beyond the slide, shapes that meet
/// only with their lines and effects, and text that is higher than its box (spec 38, PSL3820 and the rules about geometry).
/// </summary>
internal static class MetricsFixtures
{
    public static IReadOnlyList<CatalogFixture> All { get; } =
    [
        new("metrics", "OffPage", OffPage),
        new("metrics", "Extents", Extents),
        new("metrics", "Overflow", Overflow) { HasFonts = true },
        new("metrics", "Cells", Cells) { HasFonts = true },
    ];

    /// <summary>The slide is 960 by 540. The shapes leave it on every side, and the last one lies beside it.</summary>
    private static Slide OffPage(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        foreach ((string name, int x, int y, int width, int height) in new[]
        {
            ("inside", 100, 100, 200, 100),
            ("left", -50, 100, 200, 100),
            ("right", 900, 250, 200, 100),
            ("top", 400, -10, 200, 100),
            ("wide", -100, 400, 2000, 100),
            ("beside", 1000, 0, 100, 50),
        })
        {
            SceneDeckFactory.AddPlain(slide.Shapes.Shapes, name, SceneDeckFactory.Red, x, y, width, height);
        }

        return slide;
    }

    private static Slide Extents(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        Plain("turned", 50, 50).Transform = new DeclaredTransform(null, null, Angle.FromDegrees(30), null, null);
        Plain("round", 200, 50).Format.Line = Line(new RoundJoin());
        Plain("miter", 350, 50).Format.Line = Line(new MiterJoin(Ratio.FromFraction(3)));
        Plain("miterOverTheCap", 500, 50).Format.Line = Line(new MiterJoin(Ratio.FromFraction(20)));
        Plain("shadow", 700, 50).Format.Effects = new EffectList(OuterShadow: new OuterShadow(
            SceneDeckFactory.Rgb(0), Length.FromPoints(4), Length.FromPoints(10), default, Ratio.One, Ratio.One, default, default, RectAlignment.TopLeft, false));
        Plain("glow", 50, 200).Format.Effects = new EffectList(Glow: new Glow(SceneDeckFactory.Rgb(SceneDeckFactory.Blue), Length.FromPoints(5)));
        Connector arrow = slide.Shapes.Shapes.AddConnector(ConnectorRouting.Straight, ConnectorEndpoint.At(At(200, 220)), ConnectorEndpoint.At(At(300, 220)));
        arrow.Name = "arrow";
        arrow.Format.Line = Line(new RoundJoin()) with { Tail = new LineEnd(LineEndType.Triangle, LineEndSize.Large, LineEndSize.Large) };
        AutoShape second = Plain("second", 500, 300);
        second.Format.Line = Line(new RoundJoin());
        GroupShape group = slide.Shapes.Group([Plain("first", 350, 200), second]);
        group.Name = "group";
        return slide;

        AutoShape Plain(string name, double x, double y)
        {
            return SceneDeckFactory.AddPlain(slide.Shapes.Shapes, name, SceneDeckFactory.Red, x, y);
        }
    }

    /// <summary>Boxes without insets, 60 points high, in which 2 lines of 24 points fit.</summary>
    private static Slide Overflow(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        AddText("fits", 50, "one two", TextAnchor.Top);
        AddText("top", 200, "one two three four", TextAnchor.Top);
        AddText("middle", 350, "one two three four", TextAnchor.Center);
        AddText("bottom", 500, "one two three four", TextAnchor.Bottom);
        AddText("clipped", 650, "one two three four", TextAnchor.Top).VerticalOverflow = TextVerticalOverflow.Clip;
        return slide;

        TextBodyProperties AddText(string name, double x, string words, TextAnchor anchor)
        {
            TextBody body = TextFixtures.AddBox(slide, name, x, 50, 60, 60).TextBody!;
            _ = body.Paragraphs[0].AppendRun(words, TextFixtures.Format());
            TextBodyProperties properties = body.Properties;
            properties.InsetLeft = properties.InsetTop = properties.InsetRight = properties.InsetBottom = Length.Zero;
            properties.Anchor = anchor;
            return properties;
        }
    }

    /// <summary>A table whose frame says 400 by 200 and whose cells are 100 and 50 wide and 40 high.</summary>
    private static Slide Cells(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        Table table = slide.Shapes.Shapes.AddTable(1, 2, TestSceneEnvironment.Box(100, 50, 150, 40));
        table.Name = "table";
        table.Columns[0].Width = Length.FromPoints(100);
        table.Columns[1].Width = Length.FromPoints(50);
        for (int i = 0; i < 2; i++)
        {
            Paragraph paragraph = table[0, i].TextBody!.Paragraphs[0];
            _ = paragraph.AppendRun("a", TextFixtures.Format());
        }

        return slide;
    }

    private static LineProperties Line(LineJoin join)
    {
        return new LineProperties { Width = Length.FromPoints(6), Fill = Fill.Solid(SceneDeckFactory.Rgb(SceneDeckFactory.Blue)), Join = join };
    }

    private static Point2D At(double x, double y)
    {
        return new Point2D(Length.FromPoints(x), Length.FromPoints(y));
    }
}
