// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Linq;
using System.Numerics;
using PowerSharp.Defaults;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Handouts;

/// <summary>The places of slides on handouts (T24.11.02, FR-SCN-321, FR-SCN-322, spec 24 section 6.14).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class HandoutGridTests
{
    /// <summary>
    /// The first and the last slide as PowerPoint 16.0 build 20625 places them on pages of 540 × 720 and 720 × 540 points, measured in exported PDF files.
    /// </summary>
    [TestMethod]
    [Requirement("FR-SCN-321")]
    [DataRow(HandoutKind.One, "540 720", "960 540", "30 225 480 270", "30 225 480 270")]
    [DataRow(HandoutKind.Two, "540 720", "960 540", "30 68.4 480 270", "30 381.5 480 270")]
    [DataRow(HandoutKind.FourHorizontal, "540 720", "960 540", "37.8 141.1 221.4 124.5", "280.8 454.2 221.4 124.5")]
    [DataRow(HandoutKind.SixHorizontal, "540 720", "960 540", "37.8 88.9 221.4 124.5", "280.8 506.4 221.4 124.5")]
    [DataRow(HandoutKind.NineVertical, "540 720", "960 540", "37.8 111.7 140.4 78.9", "361.8 529.2 140.4 78.9")]
    [DataRow(HandoutKind.One, "540 720", "720 540", "37.8 185.8 464.4 348.3", "37.8 185.8 464.4 348.3")]
    [DataRow(HandoutKind.Two, "540 720", "720 540", "90 68.4 360 270", "90 381.5 360 270")]
    [DataRow(HandoutKind.SixVertical, "540 720", "720 540", "42.8 72 211.1 158.4", "285.8 489.6 211.1 158.4")]
    [DataRow(HandoutKind.One, "720 540", "960 540", "50.4 95.9 619.2 348.3", "50.4 95.9 619.2 348.3")]
    [DataRow(HandoutKind.FourHorizontal, "720 540", "960 540", "50.4 69.5 295.2 166.1", "374.4 304.4 295.2 166.1")]
    [DataRow(HandoutKind.SixHorizontal, "720 540", "960 540", "50.4 99.9 187.2 105.3", "482.4 334.8 187.2 105.3")]
    public void Slides_AreWherePowerPointPlacesThem(HandoutKind kind, string page, string slide, string first, string last)
    {
        SizeF pageSize = ParseSize(page);
        RectangleF[] cells = HandoutGrid.GetCells(pageSize, kind);

        Assert.HasCount(HandoutPageBuilder.SlotsPerPage(kind), cells);
        AssertNear(first, HandoutGrid.GetSlidePlace(ParseSize(slide), cells[0], pageSize));
        AssertNear(last, HandoutGrid.GetSlidePlace(ParseSize(slide), cells[^1], pageSize));
    }

    /// <summary>Three slides are in the left column of a portrait page and in the upper row of a landscape page, with their lines beside or below them.</summary>
    [TestMethod]
    [Requirement("FR-SCN-323")]
    [DataRow("540 720", "27,46.8 27,255.6 27,464.4", "243 0")]
    [DataRow("720 540", "36,35.1 252,35.1 468,35.1", "0 234.9")]
    public void Three_LeavesHalfOfThePageForLines(string page, string cells, string lines)
    {
        SizeF pageSize = ParseSize(page);

        Assert.AreEqual(cells, string.Join(' ', HandoutGrid.GetCells(pageSize, HandoutKind.Three).Select(static cell => FormattableString.Invariant($"{cell.X:0.#},{cell.Y:0.#}"))));
        Vector2 offset = HandoutGrid.GetLinesOffset(pageSize, HandoutKind.Three)!.Value;
        Assert.AreEqual(lines, FormattableString.Invariant($"{offset.X:0.#} {offset.Y:0.#}"));
        Assert.IsNull(HandoutGrid.GetLinesOffset(pageSize, HandoutKind.Two));
    }

    /// <summary>The cells of a page of 100 × 100 points are 45 × 43.5 points large from (5, 6.5) on.</summary>
    [TestMethod]
    [Requirement("FR-SCN-321")]
    [DataRow(HandoutKind.FourHorizontal, "5,6.5 50,6.5 5,50 50,50")]
    [DataRow(HandoutKind.FourVertical, "5,6.5 5,50 50,6.5 50,50")]
    public void Order_IsByRowOrByColumn(HandoutKind kind, string expected)
    {
        Assert.AreEqual(
            expected,
            string.Join(' ', HandoutGrid.GetCells(new SizeF(100, 100), kind).Select(static cell => FormattableString.Invariant($"{cell.X:0.#},{cell.Y:0.#}"))));
    }

    [TestMethod]
    [Requirement("FR-SCN-322")]
    public void ASlideWithoutRoom_HasNoPlace()
    {
        var page = new SizeF(100, 100);
        Assert.IsNull(HandoutGrid.GetSlidePlace(new SizeF(960, 540), new RectangleF(0, 0, 4, 90), page));
        Assert.IsNull(HandoutGrid.GetSlidePlace(new SizeF(960, 540), new RectangleF(0, 0, 90, 23), page, captionHeight: 12));
    }

    /// <summary>A slide of 720 × 540 on 612 × 792 points: 550.8 − 24.48 = 526.32 points are free across, which is 73.1% of the slide.</summary>
    [TestMethod]
    [Requirement("FR-SCN-322")]
    public void ASlide_IsFittedAndCentered()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        scene.Presentation.SetSlideSize(new SlideSize(Length.FromPoints(720), Length.FromPoints(540)), SlideSizeScaling.DoNotScale);

        ScenePage page = Build(scene, new HandoutPageLayout { Kind = HandoutKind.One, PageSize = new Size2D(Length.FromPoints(612), Length.FromPoints(792)) });

        Matrix3x2 drawn = page.Commands(Opcode.DrawList).Single().AsDrawList(page.DisplayList.Payloads).Transform;
        var corner = Vector2.Transform(Vector2.Zero, drawn);
        var opposite = Vector2.Transform(new Vector2(720, 540), drawn);
        Assert.AreEqual(42.84f, corner.X, 0.01f);
        Assert.AreEqual(396 - (526.32f * 0.375f), corner.Y, 0.01f);
        Assert.AreEqual(569.16f, opposite.X, 0.01f);
        Assert.AreEqual(396 + (526.32f * 0.375f), opposite.Y, 0.01f);
    }

    /// <summary>Measured in PowerPoint: the header and the footer of the master do not move the slides.</summary>
    [TestMethod]
    [Requirement("FR-SCN-321")]
    public void HeaderAndFooter_DoNotMoveSlides()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        var layout = new HandoutPageLayout { Kind = HandoutKind.One };
        Matrix3x2 without = Matrix(Build(scene, layout));
        DefaultTemplate.EnsureHandoutMaster(scene.Presentation).HeaderFooter = new HeaderFooterFlags(SlideNumber: false, Footer: false);

        Assert.AreEqual(without, Matrix(Build(scene, layout)));

        static Matrix3x2 Matrix(ScenePage page)
        {
            return page.Commands(Opcode.DrawList).Single().AsDrawList(page.DisplayList.Payloads).Transform;
        }
    }
    /// <summary>Slides are red, green, blue and hidden: the pages show those of the selection in its order.</summary>
    [TestMethod]
    [Requirement("FR-SCN-321")]
    [DataRow(null, "1 0 0|0 1 0/0 0 1")]
    [DataRow("2 0 1", "0 0 1|1 0 0/0 1 0")]
    [DataRow("3 0", "1 0 0")]
    public void Pages_ShowTheSelectedSlides(string? selection, string expected)
    {
        using var scene = new TestSceneEnvironment(slides: 4);
        scene.Presentation.Slides[3].Hidden = true;
        ColorSpec[] colors = [ColorSpec.FromSrgb(255, 0, 0), ColorSpec.FromSrgb(0, 255, 0), ColorSpec.FromSrgb(0, 0, 255), ColorSpec.FromSrgb(9, 9, 9)];
        for (int i = 0; i < colors.Length; i++)
        {
            scene.Presentation.Slides[i].Background.Properties = new BackgroundProperties(Fill.Solid(colors[i]));
        }

        using RenderSession session = scene.NewSession(new RenderOptions { PageLayout = new HandoutPageLayout { Kind = HandoutKind.Two, FrameSlides = false } });
        IReadOnlyList<PageRef> pages = session.GetPages(selection is null ? PageSelection.AllSlides : PageSelection.Slides([.. selection.Split(' ').Select(int.Parse)]));

        Assert.AreEqual(
            expected,
            string.Join('/', pages.Select(page => string.Join('|', session.BuildPage(page).Paints<PowerSharp.Graphics.Paints.SolidPaint>().Select(static paint => $"{paint.Color.R} {paint.Color.G} {paint.Color.B}")))));
    }

    [TestMethod]
    [Requirement("FR-SCN-321")]
    public void PageRefs_AreEqualWhenTheyShowTheSameSlides()
    {
        using var scene = new TestSceneEnvironment(slides: 4);
        using RenderSession session = scene.NewSession(new RenderOptions { PageLayout = new HandoutPageLayout() });

        PageRef all = session.GetPages(PageSelection.AllSlides)[0];
        PageRef two = session.GetPages(PageSelection.Slides(1, 2))[0];

        Assert.AreEqual(new PageRef(ScenePageKind.HandoutPage, 0, all.Source), all);
        Assert.AreEqual(session.GetPages(PageSelection.Slides(1, 2))[0], two);
        Assert.AreEqual(session.GetPages(PageSelection.Slides(1, 2))[0].GetHashCode(), two.GetHashCode());
        Assert.AreNotEqual(all, two);
    }

    [TestMethod]
    [Requirement("FR-SCN-321")]
    public void RenderPages_GivesOneImageForEachPage()
    {
        using var scene = new TestSceneEnvironment(slides: 7);
        int count = 0;
        foreach (RenderedImage image in scene.Presentation.RenderPages(
            PageSelection.AllSlides, new RasterOptions { Width = 54 }, new RenderOptions { PageLayout = new HandoutPageLayout { Kind = HandoutKind.Three } }))
        {
            image.Dispose();
            count++;
        }

        Assert.AreEqual(3, count);
    }

    private static ScenePage Build(TestSceneEnvironment scene, HandoutPageLayout layout)
    {
        using RenderSession session = scene.NewSession(new RenderOptions { PageLayout = layout });
        return session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);
    }

    private static SizeF ParseSize(string size)
    {
        float[] sides = Parse(size);
        return new SizeF(sides[0], sides[1]);
    }

    private static void AssertNear(string expected, RectangleF? actual)
    {
        float[] sides = Parse(expected);
        RectangleF place = actual!.Value;
        Assert.AreEqual(sides[0], place.X, 0.15f);
        Assert.AreEqual(sides[1], place.Y, 0.15f);
        Assert.AreEqual(sides[2], place.Width, 0.15f);
        Assert.AreEqual(sides[3], place.Height, 0.15f);
    }

    private static float[] Parse(string numbers)
    {
        return [.. numbers.Split(' ').Select(static number => float.Parse(number, CultureInfo.InvariantCulture))];
    }
}
