// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Thumbnails;

/// <summary>The sizes and the content of the pages of single shapes (T24.14.01, FR-SCN-380, FR-SCN-381, FR-SCN-383) and their images (FR-SCN-491).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ShapeImagePageTests
{
    // The upright rectangle around 200 × 100 points turned by 30°.
    private static readonly double s_width = (200 * Math.Cos(Math.PI / 6)) + 50;
    private static readonly double s_height = 100 + (100 * Math.Cos(Math.PI / 6));

    /// <summary>The shadow is 10 points to the right and has no blur.</summary>
    [TestMethod]
    [Requirement("FR-SCN-380")]
    [Requirement("FR-SCN-381")]
    public void TheBounds_DecideTheSizeOfThePage()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AddTurned(scene);
        shape.Format.Line = new LineProperties { Fill = Fill.None };
        shape.Format.Effects = new EffectList(OuterShadow: new OuterShadow(
            ColorSpec.FromSrgb(0, 0, 0), Length.Zero, Length.FromPoints(10), default, Ratio.One, Ratio.One, default, default, RectAlignment.Center, RotateWithShape: false));

        AssertPage(scene, shape, ShapeImageBounds.Slide, 960, 540, 200 - (s_width / 2), 150 - (s_height / 2));
        AssertPage(scene, shape, ShapeImageBounds.Shape, s_width, s_height, 0, 0);
        AssertPage(scene, shape, ShapeImageBounds.Appearance, s_width + 10, s_height, 0, 0);
        AssertPage(scene, shape, ShapeImageBounds.Frame, s_width, s_height, 0, 0);
    }

    /// <summary>What reaches beyond the outline is measured as on the slide.</summary>
    [TestMethod]
    [Requirement("FR-SCN-381")]
    public void Appearance_HasRoomForTheArrowhead()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape line = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Line, TestSceneEnvironment.Box(100, 100, 200, 0));
        line.Format.Line = new LineProperties
        {
            Width = Length.FromPoints(6),
            Fill = Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)),
            Tail = new LineEnd(LineEndType.Triangle, LineEndSize.Large, LineEndSize.Large),
        };
        RectangleF visual = scene.BuildSlide(0).Metrics.Find(ElementRef.Of(line))!.VisualBounds;

        ScenePage page = Build(scene, line, ShapeImageBounds.Appearance);

        // A large head is five times as wide as the line.
        Assert.AreEqual(30, visual.Height, 0.01);
        Assert.AreEqual(visual.Width, page.DisplayList.PageSize.Width, 0.01);
        Assert.AreEqual(visual.Height, page.DisplayList.PageSize.Height, 0.01);
        RectangleF drawn = page.Metrics.Find(ElementRef.Of(line))!.VisualBounds;
        Assert.AreEqual(0, drawn.X, 0.01);
        Assert.AreEqual(0, drawn.Y, 0.01);
    }

    [TestMethod]
    [Requirement("FR-SCN-381")]
    public void ALevelLine_HasAPage()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape line = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Line, TestSceneEnvironment.Box(100, 100, 200, 0));

        Assert.AreEqual(new SizeF(200, 1), Build(scene, line, ShapeImageBounds.Shape).DisplayList.PageSize);
    }

    [TestMethod]
    [Requirement("FR-SCN-383")]
    public void APlaceholder_KeepsItsInheritedText()
    {
        using var scene = new TestSceneEnvironment { Fonts = TestFonts.Provider };
        SlideLayout layout = scene.Presentation.Layouts.First(static layout => layout.Shapes.Shapes.Any(static shape => shape.Placeholder?.Type is PlaceholderType.Title));
        Slide slide = scene.Presentation.Slides.Add(layout);
        AutoShape title = slide.Shapes.Shapes.OfType<AutoShape>().First(static shape => shape.Placeholder?.Type is PlaceholderType.Title);
        title.EnsureTextBody().SetText("Inherited");

        ScenePage page = Build(scene, title, ShapeImageBounds.Shape);

        string expected = GlyphRuns(scene.BuildSlide(0));
        Assert.Contains("Inherited", expected);
        Assert.AreEqual(expected, GlyphRuns(page));
    }

    [TestMethod]
    [Requirement("FR-SCN-380")]
    public void AGroup_BringsItsDescendantsAndNothingElse()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ShapeCollection shapes = scene.Presentation.Slides[0].Shapes.Shapes;
        _ = TestSceneEnvironment.AddBox(shapes, "other", 0, 0);
        AutoShape a = TestSceneEnvironment.AddBox(shapes, "a", 100, 100);
        AutoShape b = TestSceneEnvironment.AddBox(shapes, "b", 300, 200);
        AutoShape hidden = TestSceneEnvironment.AddBox(shapes, "hidden", 200, 150);
        GroupShape group = scene.Presentation.Slides[0].Shapes.Group([a, b, hidden]);
        hidden.IsHidden = true;

        ScenePage page = Build(scene, group, ShapeImageBounds.Shape);

        Assert.AreEqual(new SizeF(300, 150), page.DisplayList.PageSize);
        CollectionAssert.AreEqual(new[] { ElementRef.Of(group), ElementRef.Of(a), ElementRef.Of(b) }, page.Metrics.Elements.Select(static element => element.Ref).ToArray());
        Assert.AreEqual(new RectangleF(200, 100, 100, 50), page.Metrics.Elements[2].GeometryBounds);

        // One of its shapes alone, and the hidden one because it is asked for.
        Assert.HasCount(1, Build(scene, b, ShapeImageBounds.Shape).Metrics.Elements);
        Assert.HasCount(1, Build(scene, hidden, ShapeImageBounds.Shape).Metrics.Elements);
    }

    [TestMethod]
    [Requirement("FR-SCN-491")]
    public void AnImage_IsThatPartOfTheSlide()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AddTurned(scene);
        shape.Format.Line = new LineProperties { Fill = Fill.None };
        shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(255, 0, 0));

        using RenderedImage slide = scene.Presentation.Slides[0].RenderToImage(new RasterOptions { Width = 480 });
        using RenderedImage whole = shape.RenderToImage(new ShapeImageOptions(ShapeImageBounds.Slide, IncludeBackground: true, new RasterOptions { Width = 480 }));
        using RenderedImage alone = shape.RenderToImage();

        for (int y = 0; y < slide.Height; y++)
        {
            Assert.IsTrue(slide.Pixels.GetRowSpan(y).SequenceEqual(whole.Pixels.GetRowSpan(y)), $"Row {y} differs.");
        }

        // 223.2 × 186.6 points at 96 dpi; the corners are outside of the turned rectangle.
        Assert.AreEqual(298, alone.Width, 1);
        Assert.AreEqual(249, alone.Height, 1);
        Assert.AreEqual(scene.Presentation.Version, alone.PresentationVersion);
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 0 }, alone.Pixels.GetRowSpan(2)[^12..^8].ToArray());
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255 }, alone.Pixels.GetRowSpan(124).Slice(4 * 149, 4).ToArray());
    }

    internal static AutoShape AddTurned(TestSceneEnvironment scene, PresetShape preset = PresetShape.Rectangle)
    {
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(preset, TestSceneEnvironment.Box(100, 100, 200, 100));
        shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(30) };
        return shape;
    }

    internal static ScenePage Build(TestSceneEnvironment scene, Shape shape, ShapeImageBounds bounds)
    {
        return Build(scene, shape, new ShapePageOptions(bounds));
    }

    internal static ScenePage Build(TestSceneEnvironment scene, Shape shape, ShapePageOptions options, RenderOptions? render = null)
    {
        using RenderSession session = scene.NewSession(render);
        return session.BuildShapePage(ElementRef.Of(shape), options);
    }

    private static void AssertPage(TestSceneEnvironment scene, AutoShape shape, ShapeImageBounds bounds, double width, double height, double x, double y)
    {
        ScenePage page = Build(scene, shape, bounds);
        Assert.AreEqual(new PageRef(ScenePageKind.ShapeImage, 0, ElementRef.Of(shape)), page.Page);
        Assert.AreEqual(PowerSharp.Graphics.PageKind.ShapeThumbnail, page.DisplayList.Info.Kind);
        Assert.AreEqual(width, page.DisplayList.PageSize.Width, 0.01, bounds.ToString());
        Assert.AreEqual(height, page.DisplayList.PageSize.Height, 0.01, bounds.ToString());
        RectangleF drawn = page.Metrics.Find(ElementRef.Of(shape))!.GeometryBounds;
        Assert.AreEqual(x, drawn.X, 0.01, bounds.ToString());
        Assert.AreEqual(y, drawn.Y, 0.01, bounds.ToString());
    }

    private static string GlyphRuns(ScenePage page)
    {
        return string.Join('\n', TestSceneEnvironment.Text(page).Split('\n').Select(static line => line.Trim()).Where(static line => line.StartsWith("em ", StringComparison.Ordinal) || line.StartsWith("text ", StringComparison.Ordinal)));
    }
}
