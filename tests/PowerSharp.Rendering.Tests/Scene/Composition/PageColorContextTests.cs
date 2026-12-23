// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Tests.Scene.Composition;

/// <summary>
/// Every color of a page comes from the theme and the color map of that page, whichever page declares it (T08.10.01, RR-THM-001). The parts of the
/// product draw here; <see cref="PageColorMapTests"/> tests the composition with parts of its own.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-THM-001")]
public sealed class PageColorContextTests
{
    [TestMethod]
    public void AnInvertedMap_ChangesTheShapesOfTheMasterAndTheLayout()
    {
        using TestSceneEnvironment scene = CreateDeck(AddShapes, onSlide: true);

        TestSceneEnvironment.AssertSnapshot(scene.BuildSlide(0), "InvertedSlide");
    }

    /// <summary>A map on the slide gives the same page as the same map on the master, where no color could come from another page.</summary>
    [TestMethod]
    [DataRow("shapes")]
    [DataRow("table")]
    [DataRow("chart")]
    [Timeout(TestTimeouts.Slow)]
    public void AMapOfTheSlide_DrawsAsThatOfTheMaster(string content)
    {
        Action<ShapeCollection> add = content switch { "shapes" => AddShapes, "table" => AddTable, _ => AddChart };
        using TestSceneEnvironment onSlide = CreateDeck(add, onSlide: true);
        using TestSceneEnvironment onMaster = CreateDeck(add, onSlide: false);
        using TestSceneEnvironment plain = CreateDeck(add, onSlide: null);

        string drawn = TestSceneEnvironment.Text(onSlide.BuildSlide(0));

        Assert.AreEqual(TestSceneEnvironment.Text(onMaster.BuildSlide(0)), drawn);
        Assert.AreNotEqual(TestSceneEnvironment.Text(plain.BuildSlide(0)), drawn, "The content shows the map.");
    }

    // The colors of the four slots that a map swaps are red, green, blue and yellow, so a color of the wrong map is seen in the snapshot.
    private static TestSceneEnvironment CreateDeck(Action<ShapeCollection> add, bool? onSlide)
    {
        var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        Slide slide = scene.Presentation.Slides[0];
        SlideLayout layout = slide.Layout!;
        SlideMaster master = layout.Master!;
        master.Theme.Colors.Dark1 = ColorSpec.FromSrgb(255, 0, 0);
        master.Theme.Colors.Light1 = ColorSpec.FromSrgb(0, 255, 0);
        master.Theme.Colors.Dark2 = ColorSpec.FromSrgb(0, 0, 255);
        master.Theme.Colors.Light2 = ColorSpec.FromSrgb(255, 255, 0);
        add(master.Shapes.Shapes);
        add(layout.Shapes.Shapes);
        ColorMap inverted = master.ColorMap.Clone();
        (inverted.Background1, inverted.Text1) = (inverted.Text1, inverted.Background1);
        (inverted.Background2, inverted.Text2) = (inverted.Text2, inverted.Background2);
        (inverted.Accent1, inverted.Accent2) = (inverted.Accent2, inverted.Accent1);
        if (onSlide == true)
        {
            slide.ColorMapOverride = inverted;
        }
        else if (onSlide == false)
        {
            master.ColorMap = inverted;
        }

        return scene;
    }

    private static void AddShapes(ShapeCollection shapes)
    {
        // The first shape has the fill, the line and the text color of the style matrix.
        AddText(TestSceneEnvironment.AddBox(shapes, "styled", x: 10, y: 10), null);

        AutoShape gradient = TestSceneEnvironment.AddBox(shapes, "gradient", x: 130, y: 10);
        gradient.Format.Fill = Fill.LinearGradient(Angle.Zero, new GradientStop(Ratio.Zero, Scheme(SchemeColor.Background1)), new GradientStop(Ratio.One, Scheme(SchemeColor.Text2)));
        gradient.Format.Line = LineProperties.Solid(Scheme(SchemeColor.Text1), Length.FromPoints(2));
        AddText(gradient, Scheme(SchemeColor.Background2));

        AutoShape pattern = TestSceneEnvironment.AddBox(shapes, "pattern", x: 250, y: 10);
        pattern.Format.Fill = new PatternFill(PresetPattern.Cross, Scheme(SchemeColor.Text1), Scheme(SchemeColor.Background2));
        pattern.Format.Effects = new EffectList(OuterShadow: new OuterShadow(
            Scheme(SchemeColor.Text2), Length.FromPoints(2), Length.FromPoints(4), default, Ratio.FromPercent(100), Ratio.FromPercent(100), default, default, RectAlignment.TopLeft, false));
    }

    private static void AddTable(ShapeCollection shapes)
    {
        Table table = shapes.AddTable(2, 2, TestSceneEnvironment.Box(20, 100, 200, 80));
        table[0, 0].TextBody!.Paragraphs[0].AppendRun("head", new RunProperties { Latin = new TextFont(TestFonts.DefaultRegularFamily) });
    }

    private static void AddChart(ShapeCollection shapes)
    {
        ChartFrame frame = shapes.AddChart(ChartType.ClusteredColumn, TestSceneEnvironment.Box(20, 100, 300, 200));
        frame.Chart.Format.Fill = Fill.Solid(Scheme(SchemeColor.Background1));
    }

    private static void AddText(AutoShape shape, ColorSpec? color)
    {
        shape.EnsureTextBody().Paragraphs[0].AppendRun("Text", new RunProperties { Latin = new TextFont(TestFonts.DefaultRegularFamily), Fill = color is { } own ? Fill.Solid(own) : null });
    }

    private static ColorSpec Scheme(SchemeColor color)
    {
        return ColorSpec.FromScheme(color);
    }
}
