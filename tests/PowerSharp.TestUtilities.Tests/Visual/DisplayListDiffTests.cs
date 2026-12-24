// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Reporting;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Testing.Tests.Visual;

/// <summary>Tests of the comparison of display lists before the images (T36.26.01, FR-TST-149) and of the signature of a difference (T36.26.03, FR-TST-151).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-149")]
public sealed class DisplayListDiffTests
{
    private const string Approved = "page 960 540\npaint p1 solid #C00000FF\nfill rect 10 10 20 20 p1\n";
    private const string Changed = "page 960 540\npaint p1 solid #C00001FF\nfill rect 10 10 20 20 p1\n";

    private static readonly VisualPage s_page = new("team/fixture", "slide", 1);

    [TestMethod]
    public void Create_ListsTheChangedLines()
    {
        var diff = DisplayListDiff.Create(Approved, Changed);

        Assert.IsTrue(diff.IsChanged);
        Assert.AreEqual((1, 1), (diff.Added, diff.Removed));
        StringAssert.StartsWith(diff.Text, "--- approved\n+++ actual\n@@ -1,");
        StringAssert.Contains(diff.Text, "\n-paint p1 solid #C00000FF\n+paint p1 solid #C00001FF\n");
        Assert.IsFalse(DisplayListDiff.Create(Approved, Approved.ReplaceLineEndings("\r\n")).IsChanged);
    }

    [TestMethod]
    public void Create_TooManyChanges_AreCountedOnly()
    {
        string many = string.Concat(Enumerable.Range(0, DisplayListDiff.MaxLines + 1).Select(static i => $"move {i} 0\n"));

        var diff = DisplayListDiff.Create(Approved, Approved + many);

        Assert.AreEqual((DisplayListDiff.MaxLines + 1, 0), (diff.Added, diff.Removed));
        Assert.HasCount(4, diff.Text.Split('\n'));
        StringAssert.Contains(diff.Text, "@@ -4,0 +4,2001 @@");
    }

    // The pixels are equal, so only the scene tells that something changed.
    [TestMethod]
    public void ChangedList_IsReportedWhenThePagePasses()
    {
        using var fixture = new Fixture(Changed);
        fixture.Record(Approved);

        VisualResults results = fixture.Run();

        Assert.IsTrue(results.Passed);
        PageResult page = results.Pages.Single();
        Assert.AreEqual((1, 1), (page.DisplayListChange!.Added, page.DisplayListChange.Removed));
        Assert.AreEqual(Changed, File.ReadAllText(Path.Combine(fixture.Output, page.DisplayList!)));
        Assert.AreEqual(DisplayListDiff.Create(Approved, Changed).Text, File.ReadAllText(Path.Combine(fixture.Output, page.DisplayListChange.Diff!)));
        Assert.AreEqual(results.ToJson(), VisualResults.Parse(results.ToJson()).ToJson());
        string sarif = SarifLog.Create(fixture.Harness().ToSarif(results).WithInvocation(new HarnessInvocation("fixture", new Dictionary<string, string>())).Build()).ToJson();
        StringAssert.Contains(sarif, "\"ruleId\": \"PSH-VI-005\"");
        StringAssert.Contains(sarif, "\"level\": \"warning\"");
    }

    [TestMethod]
    public void EqualList_AndNoApprovedList_ReportNoChange()
    {
        using var fixture = new Fixture(Approved);
        fixture.Record(Approved);
        Assert.IsNull(fixture.Run().Pages[0].DisplayListChange);

        fixture.Record(null);
        PageResult page = fixture.Run().Pages[0];
        Assert.IsNull(page.DisplayListChange);
        Assert.IsNotNull(page.DisplayList);
    }

    // The comparison of the scenes comes first, so it is there when the page cannot be drawn.
    [TestMethod]
    public void ChangedList_IsReportedWhenThePageCannotBeDrawn()
    {
        using var fixture = new Fixture(Changed) { Throws = true };
        fixture.Record(Approved);

        PageResult page = fixture.Run().Pages[0];

        Assert.IsTrue(page.Failed);
        Assert.IsNotNull(page.DisplayListChange);
    }

    [TestMethod]
    [Requirement("FR-TST-151")]
    public void Signature_NamesThePlaceAndTheElementOnTop()
    {
        RgbaImage before = Picture();
        RgbaImage after = Picture();
        for (int y = 0; y < 10; y++)
        {
            for (int x = 0; x < 10; x++)
            {
                after[x, y] = (0, 0, 0, 255);
            }
        }

        after[159, 89] = (0, 0, 0, 255);
        PageElement[] elements = [new("master:1/shape:2", -5, -5, 200, 200), new("slide:256/shape:4", 0, 0, 12, 12), new("slide:256/shape:5", 100, 0, 12, 12)];

        var signature = DifferenceSignature.Create(before, after, elements);

        // The last pixel lies on the background, which has too small a share to be named.
        Assert.AreEqual("slide:256/shape:4", string.Join(' ', signature.Elements));
        Assert.AreEqual('3', signature.Grid[0]);
        Assert.AreEqual('1', signature.Grid[^1]);
        Assert.AreEqual(2, signature.Grid.Count(static cell => cell != '0'));
        Assert.AreEqual(1.0, signature.SimilarityTo(signature));
        Assert.AreEqual(0.75, signature.SimilarityTo(DifferenceSignature.Create(before, after, [], new ImageMask([new MaskRegion(150, 80, 10, 10, "the number")]))));
        Assert.AreEqual(0.0, DifferenceSignature.Create(before, before, elements).SimilarityTo(DifferenceSignature.Create(before, before, elements)));
    }

    private static RgbaImage Picture()
    {
        var image = new RgbaImage(160, 90);
        image.Pixels.AsSpan().Fill(255);
        return image;
    }

    private sealed class Fixture(string list) : IPageRenderer, IDisposable
    {
        private readonly TestTempDirectory _root = new();

        public bool Throws { get; init; }

        public string Output => Path.Combine(_root.Path, "output");

        public void Record(string? approved)
        {
            var store = BaselineStore.Open(_root.Path);
            store.Record(BaselineStoreTests.Entry(BaselineManifest.PowerSharp, store.PutImage(TestPng.Write(Picture())), s_page) with
            {
                DisplayListSha256 = approved is null ? null : store.PutDisplayList(approved),
            });
        }

        public VisualHarness Harness()
        {
            return new VisualHarness(BaselineStore.Open(_root.Path), [this], new VisualHarnessOptions { OutputDirectory = Output });
        }

        public VisualResults Run()
        {
            return Harness().Run([s_page]);
        }

        public bool CanRender(VisualPage page)
        {
            return true;
        }

        public RgbaImage Render(VisualPage page, VisualSettings settings)
        {
            return Throws ? throw new InvalidOperationException("The fixture cannot draw.") : Picture();
        }

        public string? GetDisplayList(VisualPage page, VisualSettings settings)
        {
            return list;
        }

        public void Dispose()
        {
            _root.Dispose();
        }
    }
}
