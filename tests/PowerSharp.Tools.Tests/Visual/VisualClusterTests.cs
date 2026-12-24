// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;
using PowerSharp.VisualTool;
using VisualCli = PowerSharp.VisualTool.Cli;

namespace PowerSharp.Tools.Tests.Visual;

/// <summary>Tests of the grouping of failing pages by their cause (T36.26.03, FR-TST-151), with synthetic failures.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-151")]
public sealed class VisualClusterTests
{
    private const string Logo = "master:1/shape:7";

    [TestMethod]
    public void OneElementUnderTheDifferences_IsOneCause()
    {
        // The logo of the master is in another place on the second page, so only its ref joins them.
        Cluster cluster = Cluster.Create([Failing("team/deck#slide-1", Grid(0, 1), Logo), Failing("team/deck#slide-2", Grid(140, 143), "slide:9/shape:2", Logo)]).Single();

        Assert.HasCount(2, cluster.Pages);
        StringAssert.Contains(cluster.Cause, Logo);
    }

    [TestMethod]
    public void OnePlaceInSeveralFiles_IsOneCause()
    {
        IReadOnlyList<Cluster> clusters = Cluster.Create([
            Failing("team/first#slide-1", Grid(10, 11, 12, 13, 14), "slide:1/shape:1"),
            Failing("team/second#slide-1", Grid(10, 11, 12, 13), "slide:1/shape:9"),
            Failing("team/third#slide-1", Grid(10, 90, 91), "slide:1/shape:1"),
        ]);

        // The third page shares the ref with the first one, but refs of two files have nothing to do with each other.
        Assert.AreEqual("2 1", string.Join(' ', clusters.Select(static cluster => cluster.Pages.Count)));
        StringAssert.Contains(clusters[0].Cause, "the same places");
        Assert.IsNull(clusters[1].Cause);
    }

    [TestMethod]
    public void OneMessage_IsOneCause()
    {
        static PageResult NotDrawn(string page, string message)
        {
            return new PageResult { Page = page, Settings = VisualSettings.Default, Failed = true, Baselines = [], Message = message };
        }

        IReadOnlyList<Cluster> clusters = Cluster.Create([
            NotDrawn("team/a#slide-1", "Rendering failed: NotSupportedException: warp"),
            Failing("team/a#slide-2", Grid(3), Logo),
            NotDrawn("team/b#slide-1", "Rendering failed: NotSupportedException: warp"),
            NotDrawn("team/b#slide-2", "No renderer draws this page."),
        ]);

        Assert.AreEqual("2 1 1", string.Join(' ', clusters.Select(static cluster => cluster.Pages.Count)));
    }

    // From the renderer to the list of the triage: three pages lose the logo of the master, and one has another fault.
    [TestMethod]
    public void Triage_ShowsOneItemForEachCause()
    {
        using var directory = new TestTempDirectory();
        VisualPage[] pages = [.. Enumerable.Range(1, 5).Select(static number => new VisualPage("team/deck", "slide", number))];
        var baselines = BaselineStore.Open(directory.Path);
        foreach (VisualPage page in pages)
        {
            baselines.Record(new BaselineEntry
            {
                Corpus = page.Corpus,
                PageKind = page.PageKind,
                PageIndex = page.PageIndex,
                Renderer = BaselineManifest.PowerSharp,
                RendererVersion = "1",
                RendererBuild = "1",
                Settings = new VisualSettings(96, 96, "color"),
                Sha256 = baselines.PutImage(TestPng.Write(Renderer.Draw(page.PageIndex, faulty: false))),
                DisplayListSha256 = baselines.PutDisplayList(Renderer.List(faulty: false)),
                Approval = new BaselineApproval("A. Maintainer", "2026-12-01", "First", "T36.26.03"),
            });
        }

        string results = directory.GetPath("results");
        _ = new VisualHarness(baselines, [new Renderer()], new VisualHarnessOptions { OutputDirectory = results }).Run(pages);
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };

        int code = VisualCli.Run(["triage", "--results", results], output, error, directory.Path, TimeProvider.System, static _ => null);

        string text = output.ToString();
        Assert.AreEqual(VisualCli.Failed, code, error.ToString());
        StringAssert.Contains(text, "4 of 5 pages fail");
        StringAssert.Contains(text, "They have 2 probable causes.");
        StringAssert.Contains(text, "  2 more with the same element: " + Logo);
        StringAssert.Contains(text, "display list: 1 lines added, 1 removed: ");
        Assert.HasCount(2, text.Split("elements under the differences: ").Skip(1).ToArray());
        Assert.IsTrue(File.Exists(text.Split('\n').First(static line => line.Contains("display list: ", StringComparison.Ordinal)).Split("removed: ")[1]));
    }

    // The digit 3 in each of the cells.
    private static string Grid(params int[] cells)
    {
        return string.Concat(Enumerable.Range(0, DifferenceSignature.Columns * DifferenceSignature.Rows).Select(cell => cells.Contains(cell) ? '3' : '0'));
    }

    private static PageResult Failing(string page, string grid, params string[] elements)
    {
        var channel = new ChannelStats(20, 255);
        return new PageResult
        {
            Page = page,
            Settings = VisualSettings.Default,
            Failed = true,
            Baselines = [new BaselineResult { Kind = "regression", Failed = true, Metrics = new ImageComparison(0.5, new PixelMetrics(0.1, 0.1, 255, channel, channel, channel, new ChannelStats(0, 0))) }],
            Difference = new DifferenceSignature(grid, elements),
        };
    }

    // Pages with a logo at the top right and a box; pages 1 to 3 lose the logo, page 4 its box, page 5 is right.
    private sealed class Renderer : IPageRenderer
    {
        public static RgbaImage Draw(int number, bool faulty)
        {
            var image = new RgbaImage(96, 54);
            image.Pixels.AsSpan().Fill(255);
            if (!(faulty && number <= 3))
            {
                Fill(image, 80, 4, 10, 10);
            }

            if (!(faulty && number == 4))
            {
                Fill(image, 10, 20, 30, 20);
            }

            return image;
        }

        public static string List(bool faulty)
        {
            return faulty ? "page\nfill none\n" : "page\nfill logo\n";
        }

        public bool CanRender(VisualPage page)
        {
            return true;
        }

        public RgbaImage Render(VisualPage page, VisualSettings settings)
        {
            return Draw(page.PageIndex, faulty: true);
        }

        public string? GetDisplayList(VisualPage page, VisualSettings settings)
        {
            return List(page.PageIndex <= 4);
        }

        public IReadOnlyList<PageElement> GetElements(VisualPage page, VisualSettings settings)
        {
            return [new PageElement(Logo, 80, 4, 10, 10), new PageElement("slide:" + page.PageIndex + "/shape:2", 10, 20, 30, 20)];
        }

        private static void Fill(RgbaImage image, int left, int top, int width, int height)
        {
            for (int y = top; y < top + height; y++)
            {
                for (int x = left; x < left + width; x++)
                {
                    image[x, y] = (0, 80, 160, 255);
                }
            }
        }
    }
}
