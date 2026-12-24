// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Reporting;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Testing.Tests.Visual;

/// <summary>Tests of the visual harness with a renderer that gives prepared images (T36.04.05; FR-TST-140, FR-TST-143, FR-TST-144).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-140")]
[Requirement("FR-TST-143")]
[Requirement("FR-TST-144")]
[Requirement("FR-TST-145")]
public sealed class VisualHarnessTests
{
    private const int Width = 64;
    private const int Height = 40;

    [TestMethod]
    public void EqualPage_PassesAgainstBothBaselines()
    {
        using var fixture = new Fixture();
        VisualPage page = fixture.Page(1, Picture(), truth: Picture(), regression: Picture());

        VisualResults results = fixture.Run(page);

        Assert.IsTrue(results.Passed);
        Assert.AreEqual("truth regression", string.Join(' ', results.Pages[0].Baselines.Select(static result => result.Kind)));
        Assert.AreEqual(1.0, results.TruthMedian);
        Assert.IsNull(results.Pages[0].Actual);
        Assert.AreEqual(VisualResults.FileName, string.Join(' ', Directory.GetFileSystemEntries(fixture.Output).Select(Path.GetFileName)));
    }

    // The injected fault: a region of the page changes.
    [TestMethod]
    public void ChangedRegion_FailsAndLeavesPictures()
    {
        using var fixture = new Fixture();
        VisualPage page = fixture.Page(1, Picture(static image => Fill(image, 20, 10, 6, 5)), regression: Picture());

        VisualResults results = fixture.Run(page);

        Assert.IsFalse(results.Passed);
        BaselineResult result = results.Pages[0].Baselines.Single();
        Assert.IsTrue(result.Failed);
        Assert.AreEqual(30.0 / (Width * Height), result.Metrics!.Pixels.ShareAbove2);
        RgbaImage heatmap = TestPng.Read(File.ReadAllBytes(Path.Combine(fixture.Output, result.Heatmap!)));
        Assert.AreNotEqual(((byte)0, (byte)0, (byte)0, (byte)255), heatmap[20, 10]);
        Assert.AreEqual(((byte)0, (byte)0, (byte)0, (byte)255), heatmap[19, 10]);
        RgbaImage sideBySide = TestPng.Read(File.ReadAllBytes(Path.Combine(fixture.Output, result.SideBySide!)));
        Assert.AreEqual((3 * Width) + (2 * SideBySide.Gap), sideBySide.Width);
        Assert.IsTrue(File.Exists(Path.Combine(fixture.Output, results.Pages[0].Actual!)));

        // What is written can be read again: the triage tool works on the file.
        var read = VisualResults.Parse(File.ReadAllText(Path.Combine(fixture.Output, VisualResults.FileName)));
        Assert.AreEqual(results.ToJson(), read.ToJson());
        SarifRun sarif = fixture.Harness().ToSarif(results).WithInvocation(new HarnessInvocation("fixture", new Dictionary<string, string>())).Build();
        string json = SarifLog.Create(sarif).ToJson();
        StringAssert.Contains(json, "PSH-VI-001");
        StringAssert.Contains(json, "corpus://team/fixture/slide-1");
    }

    // Few pixels change by a lot: the SSIM stays above 0.999 and only the share of the pixels catches it, and the other way round.
    [TestMethod]
    public void EachRegressionThreshold_CountsAlone()
    {
        RgbaImage baseline = Picture();
        RgbaImage flat = Picture(static image =>
        {
            for (int i = 0; i < image.Pixels.Length; i += 4)
            {
                image.Pixels[i] = (byte)Math.Min(255, image.Pixels[i] + 3);
            }
        });
        using var fixture = new Fixture();
        VisualPage page = fixture.Page(1, flat, regression: baseline);

        BaselineResult result = fixture.Run(page).Pages[0].Baselines[0];

        Assert.IsGreaterThan(0.999, result.Metrics!.Ssim);
        Assert.IsGreaterThan(0.001, result.Metrics.Pixels.ShareAbove2);
        Assert.IsTrue(result.Failed);
        StringAssert.Contains(SarifLog.Create(fixture.Harness().ToSarif(fixture.Run(page)).WithInvocation(new HarnessInvocation("fixture", new Dictionary<string, string>())).Build()).ToJson(), "PSH-VI-002");
    }

    [TestMethod]
    public void Mask_DecidesWhetherThePagePasses()
    {
        using var fixture = new Fixture();
        RgbaImage actual = Picture(static image => Fill(image, 20, 10, 6, 5));
        VisualPage masked = fixture.Page(1, actual, regression: Picture(), masks: [new MaskRegion(20, 10, 6, 5, "the date")]);
        VisualPage partly = fixture.Page(2, actual, regression: Picture(), masks: [new MaskRegion(20, 10, 6, 3, "the date")]);

        VisualResults results = fixture.Run(masked, partly);

        Assert.IsFalse(results.Pages[0].Failed);
        Assert.IsTrue(results.Pages[1].Failed);
    }

    [TestMethod]
    public void TruthThresholds_LookAtTheSubset()
    {
        using var fixture = new Fixture();
        RgbaImage wrong = Picture(static image => Fill(image, 5, 5, 40, 25));
        VisualPage[] pages = [fixture.Page(1, Picture(), truth: Picture()), fixture.Page(2, Picture(), truth: Picture()), fixture.Page(3, wrong, truth: Picture())];

        // One bad page of three: the median is that of the good ones, so only the fifth percentile of version 1.0 fails.
        VisualResults now = fixture.Run(pages);
        VisualResults release = fixture.Harness(Thresholds.Release).Run(pages);
        VisualResults worse = fixture.Run(pages[2], fixture.Page(4, wrong, truth: Picture()), pages[0]);

        Assert.IsTrue(now.Passed);
        Assert.IsFalse(now.Pages[2].Failed);
        Assert.IsNotNull(now.Pages[2].Baselines[0].SideBySide);
        Assert.HasCount(1, release.SubsetFailures);
        StringAssert.Contains(release.SubsetFailures[0], "fifth percentile");
        StringAssert.Contains(worse.SubsetFailures.Single(), "median");
    }

    [TestMethod]
    public void Percentiles_FollowTheirDefinition()
    {
        Assert.AreEqual(2.5, Thresholds.Median([4, 1, 3, 2]));
        Assert.AreEqual(3, Thresholds.Median([5, 1, 3]));
        Assert.AreEqual(1, Thresholds.FifthPercentile(Enumerable.Range(1, 20).Select(static i => (double)i)));
        Assert.AreEqual(2, Thresholds.FifthPercentile(Enumerable.Range(1, 21).Select(static i => (double)i)));
        Assert.AreEqual(5, Thresholds.FifthPercentile(Enumerable.Range(1, 100).Select(static i => (double)i)));
    }

    [TestMethod]
    public void OtherSize_MissingImage_NoBaseline_AndNoRenderer_AreTold()
    {
        using var fixture = new Fixture();
        VisualPage size = fixture.Page(1, new RgbaImage(Width, Height + 1), regression: Picture());
        VisualPage none = fixture.Page(2, Picture());
        VisualPage missing = fixture.Page(3, Picture());
        fixture.Store.Record(BaselineStoreTests.Entry(BaselineManifest.PowerSharp, new string('b', 64), missing));
        VisualPage unknown = new("team/fixture", "notes", 1);
        VisualPage throws = new("team/fixture", "slide", 99);

        VisualResults results = fixture.Run(size, none, missing, unknown, throws);

        Assert.AreEqual("True False False True True", string.Join(' ', results.Pages.Select(static page => page.Failed)));
        Assert.AreEqual("False True True False False", string.Join(' ', results.Pages.Select(static page => page.Inconclusive)));
        StringAssert.Contains(results.Pages[0].Baselines[0].Message, "64 x 40");
        StringAssert.Contains(results.Pages[1].Message, "no baseline");
        Assert.IsNotNull(results.Pages[1].Actual);
        StringAssert.Contains(results.Pages[2].Baselines[0].Message, "neither in the cache");
        StringAssert.Contains(results.Pages[3].Message, "No renderer");
        StringAssert.Contains(results.Pages[4].Message, "KeyNotFoundException");
    }

    // Without a reference there is no comparison: the run is inconclusive, and never a pass.
    [TestMethod]
    public void PageWithoutReference_NeitherFailsNorPasses()
    {
        using var fixture = new Fixture();
        VisualPage compared = fixture.Page(1, Picture(), regression: Picture());
        VisualPage none = fixture.Page(2, Picture());

        VisualResults results = fixture.Run(compared, none);

        Assert.IsFalse(results.Passed);
        Assert.IsFalse(results.Failed);
        StringAssert.StartsWith(results.Pages[1].Message, "no reference");
        Assert.IsTrue(fixture.Run(compared).Passed);
    }

    [TestMethod]
    [Requirement("RR-TST-001")]
    public void MissingFonts_LeaveOnlyTheRegressionComparison()
    {
        using var fixture = new Fixture { MissingFonts = ["Calibri"] };
        RgbaImage other = Picture(static image => Fill(image, 5, 5, 40, 25));
        VisualPage truth = fixture.Page(1, Picture(), truth: other);
        VisualPage both = fixture.Page(2, Picture(), truth: other, regression: other);

        VisualResults results = fixture.Run(truth, both);

        Assert.IsNull(results.TruthMedian);
        Assert.IsTrue(results.Pages[0].Inconclusive);
        StringAssert.Contains(results.Pages[0].Baselines[0].Message, "Calibri");
        Assert.IsTrue(results.Pages[1].Failed);
    }

    // RR-TST-005: half of a white shape is missing, which a comparison over white cannot see.
    [TestMethod]
    public void Shape_IsAlsoComparedOverBlack()
    {
        var whole = new RgbaImage(Width, Height);
        whole.Pixels.AsSpan().Fill(255);
        RgbaImage half = whole.Clone();
        for (int i = 3; i < half.Pixels.Length / 2; i += 4)
        {
            half.Pixels[i] = 0;
        }

        using var fixture = new Fixture();
        VisualPage page = fixture.Page(1, half, regression: whole, kind: "shape");

        Assert.IsLessThan(0.9, fixture.Run(page).Pages[0].Baselines[0].Metrics!.Ssim);
    }

    [TestMethod]
    public void Page_TextFormReadsBack()
    {
        var page = new VisualPage("team/a-b", "slide", 12);

        Assert.AreEqual("team/a-b#slide-12", page.ToString());
        Assert.AreEqual(page, VisualPage.Parse(page.ToString()));
        _ = Assert.ThrowsExactly<FormatException>(() => _ = VisualPage.Parse("team/a-b"));
    }

    private static RgbaImage Picture(Action<RgbaImage>? change = null)
    {
        var image = new RgbaImage(Width, Height);
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                image[x, y] = ((byte)(x * 3), (byte)(y * 5), (byte)(((x / 8) + (y / 8)) % 2 * 200), 255);
            }
        }

        change?.Invoke(image);
        return image;
    }

    private static void Fill(RgbaImage image, int left, int top, int width, int height)
    {
        for (int y = top; y < top + height; y++)
        {
            for (int x = left; x < left + width; x++)
            {
                image[x, y] = (255, 255, 255, 255);
            }
        }
    }

    private sealed class Fixture : IPageRenderer, IDisposable
    {
        private readonly TestTempDirectory _root = new();
        private readonly Dictionary<VisualPage, RgbaImage> _pages = [];

        public Fixture()
        {
            Store = BaselineStore.Open(_root.Path);
        }

        public BaselineStore Store { get; }

        public IReadOnlyList<string> MissingFonts { get; init; } = [];

        public string Output => Path.Combine(_root.Path, "output");

        public VisualPage Page(int index, RgbaImage actual, RgbaImage? truth = null, RgbaImage? regression = null, MaskRegion[]? masks = null, string kind = "slide")
        {
            var page = new VisualPage("team/fixture", kind, index);
            _pages[page] = actual;
            foreach ((string renderer, RgbaImage? image) in new[] { (BaselineManifest.PowerPoint, truth), (BaselineManifest.PowerSharp, regression) })
            {
                if (image is not null)
                {
                    Store.Record(BaselineStoreTests.Entry(renderer, Store.PutImage(TestPng.Write(image)), page, masks ?? []));
                }
            }

            return page;
        }

        public VisualHarness Harness(Thresholds? thresholds = null)
        {
            return new VisualHarness(Store, [this], new VisualHarnessOptions { OutputDirectory = Output, Thresholds = thresholds ?? Thresholds.Milestone2 });
        }

        public VisualResults Run(params VisualPage[] pages)
        {
            return Harness().Run(pages);
        }

        public bool CanRender(VisualPage page)
        {
            return page.PageKind != "notes";
        }

        public RgbaImage Render(VisualPage page, VisualSettings settings)
        {
            return _pages[page];
        }

        public IReadOnlyList<string> GetMissingFonts(VisualPage page, VisualSettings settings)
        {
            return MissingFonts;
        }

        public void Dispose()
        {
            _root.Dispose();
        }
    }
}
