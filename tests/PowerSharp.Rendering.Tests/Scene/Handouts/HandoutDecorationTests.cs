// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Handouts;

/// <summary>Frames, note lines and numbers of the slides on handouts (T24.11.03, FR-SCN-322 to FR-SCN-324, spec 24 section 6.14).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class HandoutDecorationTests
{
    // Slides of 960 × 540 points; portrait pages of 540 × 720.
    private static readonly Size2D s_page = new(Length.FromPoints(540), Length.FromPoints(720));

    [TestMethod]
    [Requirement("FR-SCN-322")]
    [DataRow(true, 2)]
    [DataRow(false, 0)]
    public void Frames_AreThinLinesAroundTheSlides(bool frames, int expected)
    {
        ScenePage page = Build(2, new HandoutPageLayout { Kind = HandoutKind.Two, PageSize = s_page, FrameSlides = frames });

        (float Width, RectangleF Bounds)[] strokes = Strokes(page);
        Assert.HasCount(expected, strokes);
        if (frames)
        {
            Assert.AreEqual(0.96f, strokes[0].Width);
            Assert.AreEqual(30f, strokes[0].Bounds.X, 0.1f);
            Assert.AreEqual(68.4f, strokes[0].Bounds.Y, 0.1f);
            Assert.AreEqual(480f, strokes[0].Bounds.Width, 0.1f);
            Assert.AreEqual(270f, strokes[0].Bounds.Height, 0.1f);
        }
    }

    /// <summary>Seven lines beside each of the two slides, the first a seventh of the slide below its top and the last level with its bottom.</summary>
    [TestMethod]
    [Requirement("FR-SCN-323")]
    public void Three_HasSevenLinesBesideEverySlide()
    {
        ScenePage page = Build(2, new HandoutPageLayout { Kind = HandoutKind.Three, PageSize = s_page, FrameSlides = false });

        Command[] strokes = page.Commands(Opcode.StrokePath);
        Assert.HasCount(2, strokes);
        PowerSharp.Graphics.Paths.Path lines = page.DisplayList.Resources.Paths[strokes[0].AsStrokePath().Path];
        Assert.AreEqual(14, lines.Points.Length);
        const float Height = 221.4f * 540 / 960;
        const float Top = 46.8f + ((208.8f - Height) / 2);
        for (int i = 0; i < 7; i++)
        {
            Assert.AreEqual(280.8f, lines.Points[2 * i].X, 0.05f);
            Assert.AreEqual(502.2f, lines.Points[(2 * i) + 1].X, 0.05f);
            Assert.AreEqual(Top + (Height * (i + 1) / 7), lines.Points[2 * i].Y, 0.05f);
        }
    }

    [TestMethod]
    [Requirement("FR-SCN-323")]
    public void OtherKinds_HaveNoLines()
    {
        Assert.IsEmpty(Strokes(Build(2, new HandoutPageLayout { Kind = HandoutKind.Two, FrameSlides = false })));
    }

    /// <summary>The number is that of the slide, not the place on the page, and in the middle of the 12 points below the slide.</summary>
    [TestMethod]
    [Requirement("FR-SCN-324")]
    public void Numbers_AreBelowTheMiddleOfTheSlides()
    {
        using var scene = new TestSceneEnvironment(slides: 2) { Fonts = TestFonts.Provider };
        scene.Presentation.FirstSlideNumber = 7;
        var layout = new HandoutPageLayout { Kind = HandoutKind.Two, PageSize = s_page, PrintSlideNumbers = true };
        using RenderSession session = scene.NewSession(new RenderOptions { PageLayout = layout });
        ScenePage page = session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);

        GlyphRun[] runs = [.. page.Commands(Opcode.DrawGlyphRun).Select(command => (GlyphRun)page.DisplayList.Resources.GlyphRuns[command.AsDrawGlyphRun(page.DisplayList.Payloads).GlyphRun])];
        Assert.AreEqual("7 8", string.Join(' ', runs.Select(static run => run.SourceText)));
        Assert.AreEqual(8f, runs[0].EmSize);
        RectangleF bounds = page.DisplayList.CommandBounds[Array.FindIndex(page.DisplayList.Commands.ToArray(), static command => command.Opcode == Opcode.DrawGlyphRun)];
        Assert.AreEqual(270f, bounds.X + (bounds.Width / 2), 1f);
        Assert.IsGreaterThan(338.4f, bounds.Y + (bounds.Height / 2));
        Assert.IsLessThan(338.4f + 12, bounds.Y + (bounds.Height / 2));
    }

    [TestMethod]
    [Requirement("FR-SCN-324")]
    public void WithoutNumbers_NoTextIsDrawn()
    {
        Assert.IsEmpty(Build(1, new HandoutPageLayout()).Commands(Opcode.DrawGlyphRun));
    }

    private static ScenePage Build(int slides, HandoutPageLayout layout)
    {
        using var scene = new TestSceneEnvironment(slides);
        using RenderSession session = scene.NewSession(new RenderOptions { PageLayout = layout });
        return session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);
    }

    private static (float Width, RectangleF Bounds)[] Strokes(ScenePage page)
    {
        return
        [
            .. page.Commands(Opcode.StrokePath).Select(command =>
            {
                StrokePathView stroke = command.AsStrokePath();
                return (page.DisplayList.Resources.Strokes[stroke.Stroke].Width, page.DisplayList.Resources.Paths[stroke.Path].Bounds);
            }),
        ];
    }
}
