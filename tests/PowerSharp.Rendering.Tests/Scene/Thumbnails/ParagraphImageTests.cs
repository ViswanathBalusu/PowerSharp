// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Scene.Frames;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Tables;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Thumbnails;

/// <summary>The images of single paragraphs (T24.14.05, FR-SCN-386).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ParagraphImageTests
{
    /// <summary>The second paragraph has two lines of 24 points and a bullet; the turn of the shape does not show.</summary>
    [TestMethod]
    [Requirement("FR-SCN-386")]
    [DataRow(0)]
    [DataRow(30)]
    public void TheSecondOfThreeParagraphs_IsAlone(int degrees)
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        AutoShape shape = AddText(scene);
        float four = scene.BuildSlide(0).Metrics.Find(ElementRef.Of(shape))!.Text!.ContentBounds.Height;
        shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(degrees) };

        ScenePage page = Build(scene, shape, shape.TextBody!.Paragraphs[1]);

        string text = TestSceneEnvironment.Text(page);
        Assert.Contains("second", text);
        Assert.Contains("line", text);
        Assert.DoesNotContain("first", text);
        Assert.DoesNotContain("third", text);

        // The bullet and one run for each line.
        Assert.HasCount(3, page.Commands(Opcode.DrawGlyphRun).ToArray());
        Assert.AreEqual(four / 2, page.DisplayList.PageSize.Height, 0.01);
        Assert.IsGreaterThan(20, page.DisplayList.PageSize.Width);
        Assert.IsLessThan(300, page.DisplayList.PageSize.Width);
    }

    [TestMethod]
    [Requirement("FR-SCN-386")]
    public void TheImage_ShowsTheBulletAtItsLeftEdge()
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        AutoShape shape = AddText(scene);

        using RenderedImage image = shape.TextBody!.Paragraphs[1].RenderToImage(new RasterOptions { Dpi = 72 });

        // The bullet is red and before the indent of 18 points.
        bool isRed = false;
        for (int y = 0; y < image.Height; y++)
        {
            ReadOnlySpan<byte> row = image.Pixels.GetRowSpan(y);
            for (int x = 0; x < 18; x++)
            {
                isRed |= row[(4 * x) + 3] > 100 && row[4 * x] > 200 && row[(4 * x) + 1] < 60;
            }
        }

        Assert.IsTrue(isRed);
        Assert.AreEqual(0, image.Pixels.GetRowSpan(0)[3]);
    }

    [TestMethod]
    [Requirement("FR-SCN-386")]
    public void AParagraphOfACell_IsAlone()
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        Table table = FrameScene.Add(scene.Presentation.Slides[0], new Table([Length.FromPoints(200), Length.FromPoints(100)], [Length.FromPoints(60)]), width: 300, height: 60);
        _ = TableTestDeck.Write(table[0, 0], "other");
        TableCell cell = TableTestDeck.Write(table[0, 1], "cell");

        ScenePage page = Build(scene, table, cell.TextBody!.Paragraphs[0]);

        Assert.HasCount(1, page.Commands(Opcode.DrawGlyphRun).ToArray());
        Assert.Contains("cell", TestSceneEnvironment.Text(page));
        Assert.IsLessThan(100, page.DisplayList.PageSize.Width);
    }

    [TestMethod]
    [Requirement("FR-SCN-386")]
    public void AParagraphOfNoShape_IsRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new Paragraph().RenderToImage());
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => ((Paragraph)null!).RenderToImage());
    }

    private static ScenePage Build(TestSceneEnvironment scene, Shape shape, Paragraph paragraph)
    {
        using RenderSession session = scene.NewSession(null);
        return session.BuildParagraphPage(ElementRef.Of(shape), paragraph, default);
    }

    private static AutoShape AddText(TestSceneEnvironment scene)
    {
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(100, 50, 400, 200));
        TextBody body = shape.EnsureTextBody();
        body.SetText("first\nsecond\vline\nthird");
        Paragraph second = body.Paragraphs[1];
        second.Properties.MarginLeft = Length.FromPoints(18);
        second.Properties.Indent = Length.FromPoints(-18);
        second.Properties.Bullet = new Bullet.Character("\u2022");
        second.Properties.BulletColor = new BulletColor.Explicit(ColorSpec.FromSrgb(255, 0, 0));
        return shape;
    }
}
