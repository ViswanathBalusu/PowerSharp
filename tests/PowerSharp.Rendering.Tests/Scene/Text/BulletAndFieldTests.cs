// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Text;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Pictures;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Text;

/// <summary>Bullets and fields (T24.03.05).</summary>
[TestClass]
public sealed class BulletAndFieldTests
{
    [Requirement("RR-TXT-003")]
    [TestMethod]
    [Requirement("FR-SCN-141")]
    public void WingdingsBullet_HasItsOwnColor()
    {
        using TestSceneEnvironment scene = NewScene();
        Paragraph paragraph = AddText(scene).Paragraphs[0];
        _ = paragraph.AppendRun("text", Format());
        paragraph.Properties.Bullet = new Bullet.Character("\u00A7");
        paragraph.Properties.BulletFont = new BulletTypeface.Explicit(new TextFont("Wingdings"));
        paragraph.Properties.BulletColor = new BulletColor.Explicit(ColorSpec.FromSrgb(255, 0, 0));

        ScenePage page = scene.BuildSlide(0);

        (GlyphRun Run, ColorF Color)[] runs = GetRuns(page);
        Assert.HasCount(2, runs);
        Assert.AreEqual(new ColorF(1, 0, 0, 1), runs[0].Color);
        Assert.AreEqual(1, runs[0].Run.GlyphCount);
        Assert.AreEqual("text", runs[1].Run.SourceText);
        Assert.AreNotEqual(runs[0].Color, runs[1].Color);
        Assert.IsLessThan(runs[1].Run.Origin.X, runs[0].Run.Origin.X);
    }

    /// <summary>Measured in PowerPoint 16.0 build 20625: the bullet is as far before the text as in a left-aligned paragraph, also with right-to-left text.</summary>
    [TestMethod]
    [Requirement("FR-SCN-141")]
    [DataRow(false, TextAlignment.Right, 36, -36)]
    [DataRow(false, TextAlignment.Center, 36, -36)]
    [DataRow(false, TextAlignment.Right, 36, 0)]
    [DataRow(true, TextAlignment.Left, 36, -36)]
    [DataRow(true, TextAlignment.Center, 36, -36)]
    public void ABullet_GoesWithTheAlignedLine(bool isRightToLeft, TextAlignment alignment, int margin, int indent)
    {
        using TestSceneEnvironment scene = NewScene();
        Paragraph paragraph = AddText(scene).Paragraphs[0];
        _ = paragraph.AppendRun("text", Format());
        paragraph.Properties.Bullet = new Bullet.Character("\u2022");
        paragraph.Properties.MarginLeft = Length.FromPoints(margin);
        paragraph.Properties.Indent = Length.FromPoints(indent);
        paragraph.Properties.RightToLeft = isRightToLeft;
        paragraph.Properties.Alignment = isRightToLeft ? TextAlignment.Right : TextAlignment.Left;
        (GlyphRun Run, ColorF Color)[] start = GetRuns(scene.BuildSlide(0));

        paragraph.Properties.Alignment = alignment;
        (GlyphRun Run, ColorF Color)[] moved = GetRuns(scene.BuildSlide(0));

        Assert.HasCount(2, moved);
        Assert.AreNotEqual(start[1].Run.Origin.X, moved[1].Run.Origin.X, 1f);
        Assert.AreEqual(start[1].Run.Origin.X - start[0].Run.Origin.X, moved[1].Run.Origin.X - moved[0].Run.Origin.X, 0.01f);
    }

    /// <summary>A picture is 11/16 of the bullet size high (spec 12 section 6.11.7), stands on the baseline and keeps its ratio of 8 to 4 pixels.</summary>
    [Requirement("RR-TXT-003")]
    [TestMethod]
    [Requirement("FR-SCN-141")]
    [DataRow(100_000)]
    [DataRow(50_000)]
    public void PictureBullet_IsDrawnInTheBoxOfTheLayout(int percent)
    {
        using TestSceneEnvironment scene = NewScene();
        ImageReference image = PictureScene.AddImage(scene, 8, 4);
        Paragraph paragraph = AddText(scene).Paragraphs[0];
        _ = paragraph.AppendRun("text", Format());
        paragraph.Properties.Bullet = new Bullet.Picture(image);
        paragraph.Properties.BulletSize = new BulletSize.Percent(new Ratio(percent));

        ScenePage page = scene.BuildSlide(0);

        Matrix3x2 matrix = page.Commands(Opcode.DrawImage).Single().AsDrawImage(page.DisplayList.Payloads).Transform;
        float height = 20 * 11 / 16f * percent / 100_000;
        Assert.AreEqual(height, matrix.M22, 1e-3f);
        Assert.AreEqual(2 * height, matrix.M11, 1e-3f);
        Assert.AreEqual((0f, 0f), (matrix.M12, matrix.M21));
        Assert.AreEqual(GetRuns(page).Single().Run.Origin.Y, matrix.M32 + matrix.M22, 1e-3f);
    }

    [Requirement("RR-TXT-004")]
    [TestMethod]
    [Requirement("FR-SCN-141")]
    public void NumberedParagraphs_CountUp()
    {
        using TestSceneEnvironment scene = NewScene();
        TextBody body = AddText(scene);
        for (int i = 0; i < 3; i++)
        {
            Paragraph paragraph = i == 0 ? body.Paragraphs[0] : body.AddParagraph();
            _ = paragraph.AppendRun("x", Format());
            paragraph.Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod);
        }

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual("1.|x|2.|x|3.|x", string.Join('|', GetRuns(page).Select(static run => run.Run.SourceText)));
    }

    /// <summary>The clock of the options shows 2024-01-15 and counts, not the one of the presentation.</summary>
    [TestMethod]
    [Requirement("FR-SCN-142")]
    [DataRow("datetime1", "en-US", "1/15/2024")]
    [DataRow("datetime1", "de-DE", "15.01.2024")]
    [DataRow("futureField", "en-US", "cached")]
    public void Field_ShowsItsValue(string type, string language, string expected)
    {
        using TestSceneEnvironment scene = NewScene();
        TextField field = AddText(scene).Paragraphs[0].AppendField(new FieldType(type), Format(language));
        field.CachedText = "cached";

        ScenePage page = scene.BuildSlide(0, new RenderOptions { Time = scene.Clock });

        Assert.AreEqual(expected, string.Concat(GetRuns(page).Select(static run => run.Run.SourceText)));
    }

    [TestMethod]
    [Requirement("FR-SCN-023")]
    public void SlideNumber_StartsAtTheFirstOneAndCountsHiddenSlides()
    {
        using var scene = new TestSceneEnvironment(slides: 3) { Fonts = TestFonts.Provider };
        scene.Presentation.FirstSlideNumber = 10;
        scene.Presentation.Slides[1].Hidden = true;
        _ = AddText(scene, 2).Paragraphs[0].AppendField(FieldType.SlideNumber, Format());

        Assert.AreEqual("12", GetRuns(scene.BuildSlide(2)).Single().Run.SourceText);
    }

    private static TestSceneEnvironment NewScene()
    {
        return new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
    }

    private static TextBody AddText(TestSceneEnvironment scene, int slide = 0)
    {
        AutoShape shape = scene.Presentation.Slides[slide].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(100, 50, 400, 200), "x");
        shape.TextBody!.Paragraphs[0].RemoveItemAt(0);
        return shape.TextBody;
    }

    private static RunProperties Format(string language = "en-US")
    {
        return new RunProperties { Language = language, Size = Length.FromPoints(20), Latin = new TextFont(TestFonts.DefaultRegularFamily) };
    }

    private static (GlyphRun Run, ColorF Color)[] GetRuns(ScenePage page)
    {
        return [.. page.Commands(Opcode.DrawGlyphRun).Select(command => command.AsDrawGlyphRun(page.DisplayList.Payloads)).Select(view =>
            ((GlyphRun)page.DisplayList.Resources.GlyphRuns[view.GlyphRun], ((SolidPaint)page.DisplayList.Resources.Paints[view.FillPaint!.Value]).Color))];
    }
}
