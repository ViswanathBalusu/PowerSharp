// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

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
    private static readonly SizeF s_letter = new(612, 792);

    /// <summary>
    /// The first and the last place on 612 × 792 points: 540 points are between the margins across, and 720 down or 648 with both bands.
    /// </summary>
    [TestMethod]
    [Requirement("FR-SCN-321")]
    [DataRow(HandoutKind.One, false, "36 36 540 720", "36 36 540 720")]
    [DataRow(HandoutKind.One, true, "36 72 540 648", "36 72 540 648")]
    [DataRow(HandoutKind.Two, false, "36 36 540 351", "36 405 540 351")]
    [DataRow(HandoutKind.Two, true, "36 72 540 315", "36 405 540 315")]
    [DataRow(HandoutKind.Three, false, "36 36 270 228", "36 528 270 228")]
    [DataRow(HandoutKind.Three, true, "36 72 270 204", "36 516 270 204")]
    [DataRow(HandoutKind.FourHorizontal, false, "36 36 261 351", "315 405 261 351")]
    [DataRow(HandoutKind.FourVertical, true, "36 72 261 315", "315 405 261 315")]
    [DataRow(HandoutKind.SixHorizontal, false, "36 36 261 228", "315 528 261 228")]
    [DataRow(HandoutKind.SixVertical, true, "36 72 261 204", "315 516 261 204")]
    [DataRow(HandoutKind.NineHorizontal, false, "36 36 168 228", "408 528 168 228")]
    [DataRow(HandoutKind.NineVertical, true, "36 72 168 204", "408 516 168 204")]
    public void Places_FillThePage(HandoutKind kind, bool bands, string first, string last)
    {
        RectangleF[] places = HandoutGrid.GetPlaces(s_letter, kind, bands, bands);

        Assert.HasCount(HandoutPageBuilder.SlotsPerPage(kind), places);
        Assert.AreEqual(first, Describe(places[0]));
        Assert.AreEqual(last, Describe(places[^1]));
    }

    [TestMethod]
    [Requirement("FR-SCN-321")]
    [DataRow(HandoutKind.FourHorizontal, "36,36 315,36 36,405 315,405")]
    [DataRow(HandoutKind.FourVertical, "36,36 36,405 315,36 315,405")]
    public void Order_IsByRowOrByColumn(HandoutKind kind, string expected)
    {
        Assert.AreEqual(expected, string.Join(' ', HandoutGrid.GetPlaces(s_letter, kind, false, false).Select(static place => $"{place.X},{place.Y}")));
    }

    [TestMethod]
    [Requirement("FR-SCN-321")]
    public void OneBand_MovesOneEdge()
    {
        Assert.AreEqual("36 72 540 684", Describe(HandoutGrid.GetPlaces(s_letter, HandoutKind.One, true, false)[0]));
        Assert.AreEqual("36 36 540 684", Describe(HandoutGrid.GetPlaces(s_letter, HandoutKind.One, false, true)[0]));
        Assert.AreEqual("36 36 0 0", Describe(HandoutGrid.GetPlaces(new SizeF(50, 50), HandoutKind.One, false, false)[0]));
    }

    /// <summary>A slide of 720 × 540 in 540 × 720 points is 540 × 405 points large.</summary>
    [TestMethod]
    [Requirement("FR-SCN-322")]
    public void ASlide_IsFittedAndCentered()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        scene.Presentation.SetSlideSize(new SlideSize(Length.FromPoints(720), Length.FromPoints(540)), SlideSizeScaling.DoNotScale);

        ScenePage page = Build(scene, new HandoutPageLayout { Kind = HandoutKind.One, PageSize = new Size2D(Length.FromPoints(612), Length.FromPoints(792)) });

        Matrix3x2 drawn = page.Commands(Opcode.DrawList).Single().AsDrawList(page.DisplayList.Payloads).Transform;
        Assert.AreEqual(new Vector2(36, 193.5f), Vector2.Transform(Vector2.Zero, drawn));
        Assert.AreEqual(new Vector2(576, 598.5f), Vector2.Transform(new Vector2(720, 540), drawn));
    }

    [TestMethod]
    [Requirement("FR-SCN-321")]
    public void Bands_AreThoseThatTheMasterEnables()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        HandoutMaster master = DefaultTemplate.EnsureHandoutMaster(scene.Presentation);
        master.HeaderFooter = new HeaderFooterFlags(SlideNumber: false, Footer: false);

        ScenePage page = Build(scene, new HandoutPageLayout { Kind = HandoutKind.One, PageSize = new Size2D(Length.FromPoints(612), Length.FromPoints(792)) });

        // 540 × 303.75 points in the middle of 684 from 72 on.
        Matrix3x2 drawn = page.Commands(Opcode.DrawList).Single().AsDrawList(page.DisplayList.Payloads).Transform;
        Assert.AreEqual(262.125f, drawn.M32, 0.01f);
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

        using RenderSession session = scene.NewSession(new RenderOptions { PageLayout = new HandoutPageLayout { Kind = HandoutKind.Two } });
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

    private static string Describe(RectangleF place)
    {
        return FormattableString.Invariant($"{place.X} {place.Y} {place.Width} {place.Height}");
    }
}
