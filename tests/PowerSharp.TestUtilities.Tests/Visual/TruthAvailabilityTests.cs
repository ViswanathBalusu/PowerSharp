// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Testing.Tests.Visual;

/// <summary>Tests of runs without pictures of PowerPoint (T36.15.04; FR-TST-175), and of the platforms that a picture can come from.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-175")]
public sealed class TruthAvailabilityTests
{
    private static readonly ReferenceProvenance s_mac = new(ReferenceProvenance.MacOS, "27.3", "manual", "2026-12-25", new string('a', 64), false);

    [TestMethod]
    public void EveryPicture_GivesNoNote()
    {
        using var fixture = new Fixture();
        VisualPage page = fixture.Page(1, truth: true);

        Assert.IsNull(TruthAvailability.Create(fixture.Store, [page]).Note);
        Assert.IsNull(fixture.Run(page).TruthSkipped);
    }

    // Without the runner the regression baselines decide, and the results say what was not compared.
    [TestMethod]
    public void NoPicture_FallsBackToTheRegressionBaselines()
    {
        using var fixture = new Fixture();
        VisualPage never = fixture.Page(1, truth: false);
        VisualPage notFetched = fixture.Page(2, truth: false);
        fixture.Store.Record(BaselineStoreTests.Entry(BaselineManifest.PowerPoint, new string('b', 64), notFetched));
        VisualPage mac = fixture.Page(3, truth: false);
        fixture.Store.Record(BaselineStoreTests.Entry(BaselineManifest.PowerPoint, fixture.Picture, mac) with { Provenance = s_mac });
        VisualPage compared = fixture.Page(4, truth: true);

        VisualResults results = fixture.Run(never, notFetched, mac, compared);

        Assert.IsTrue(results.Passed);
        Assert.AreEqual(
            "truth skipped: 3 of 4 pages were not compared with PowerPoint (windows): 1 have no picture of PowerPoint, 1 have one of another platform only, 1 have one that is neither in the cache nor in the store.",
            results.TruthSkipped);
        Assert.AreEqual(results.TruthSkipped, VisualResults.Parse(results.ToJson()).TruthSkipped);
        Assert.IsTrue(results.Pages.All(static page => page.Baselines.Any(static baseline => baseline is { Kind: "regression", Metrics: not null })));
    }

    // Falling back does not hide a regression.
    [TestMethod]
    public void NoPicture_StillFailsOnARegression()
    {
        using var fixture = new Fixture { Shade = 200 };

        VisualResults results = fixture.Run(fixture.Page(1, truth: false));

        Assert.IsTrue(results.Failed);
        Assert.IsNotNull(results.TruthSkipped);
    }

    [TestMethod]
    [Requirement("FR-TST-170")]
    public void Run_ComparesWithOnePlatformOnly()
    {
        using var fixture = new Fixture();
        VisualPage page = fixture.Page(1, truth: false);
        fixture.Store.Record(BaselineStoreTests.Entry(BaselineManifest.PowerPoint, fixture.Picture, page) with { Provenance = s_mac });

        Assert.IsNull(fixture.Run(page).TruthMedian);
        Assert.AreEqual(1.0, fixture.Run(ReferenceProvenance.MacOS, page).TruthMedian);
    }

    [TestMethod]
    [Requirement("FR-TST-171")]
    [Requirement("FR-TST-174")]
    public void CommittedPicture_NeedsItsProvenance()
    {
        BaselineEntry without = BaselineStoreTests.Entry(BaselineManifest.PowerPoint, new string('b', 64));
        (BaselineEntry Entry, string? Problem)[] cases =
        [
            (without, "needs its provenance"),
            (without with { Provenance = s_mac }, null),
            (without with { Provenance = s_mac with { Platform = "linux" } }, "platform"),
            (without with { Provenance = s_mac with { Runner = " " } }, "runner"),
            (without with { Provenance = s_mac with { FontsSha256 = "x" } }, "fontsSha256"),
            (without with { Provenance = s_mac with { Date = "today" } }, "date of the export"),
            (BaselineStoreTests.Entry(BaselineManifest.PowerSharp, new string('b', 64)) with { Provenance = s_mac }, "only a truth baseline"),
        ];

        foreach ((BaselineEntry entry, string? problem) in cases)
        {
            IReadOnlyList<string> problems = BaselineManifest.Empty.With(entry).Validate("team", committed: true);
            Assert.HasCount(problem is null ? 0 : 1, problems, string.Join('\n', problems));
            StringAssert.Contains(string.Join('\n', problems), problem ?? string.Empty);
        }

        Assert.IsEmpty(BaselineManifest.Empty.With(without).Validate("team"));
    }

    private sealed class Fixture : IPageRenderer, IDisposable
    {
        private readonly TestTempDirectory _root = new();

        public Fixture()
        {
            Store = BaselineStore.Open(_root.Path);
            Picture = Store.PutImage(TestPng.Write(Draw(100)));
        }

        public BaselineStore Store { get; }

        public string Picture { get; }

        public byte Shade { get; init; } = 100;

        public VisualPage Page(int index, bool truth)
        {
            VisualPage page = new("team/fixture", "slide", index);
            Store.Record(BaselineStoreTests.Entry(BaselineManifest.PowerSharp, Picture, page));
            if (truth)
            {
                Store.Record(BaselineStoreTests.Entry(BaselineManifest.PowerPoint, Picture, page));
            }

            return page;
        }

        public VisualResults Run(params VisualPage[] pages)
        {
            return Run(ReferenceProvenance.Windows, pages);
        }

        public VisualResults Run(string platform, params VisualPage[] pages)
        {
            return new VisualHarness(Store, [this], new VisualHarnessOptions { TruthPlatform = platform }).Run(pages);
        }

        public bool CanRender(VisualPage page)
        {
            return true;
        }

        public RgbaImage Render(VisualPage page, VisualSettings settings)
        {
            return Draw(Shade);
        }

        public void Dispose()
        {
            _root.Dispose();
        }

        private static RgbaImage Draw(byte shade)
        {
            RgbaImage image = new(32, 18);
            for (int y = 0; y < image.Height; y++)
            {
                for (int x = 0; x < image.Width; x++)
                {
                    image[x, y] = (shade, (byte)(x * 4), (byte)(y * 4), 255);
                }
            }

            return image;
        }
    }
}
