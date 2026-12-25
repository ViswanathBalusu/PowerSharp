// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;
using VisualCli = PowerSharp.VisualTool.Cli;

namespace PowerSharp.Tools.Tests.Visual;

/// <summary>Tests of <c>powersharp-visual</c>: triage, approvals and the check that CI runs (T36.04.06; FR-TST-147).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-147")]
public sealed class TriageTests
{
    private const string Changed = "team/deck#slide-1";
    private const string Same = "team/deck#slide-2";
    private const string New = "team/deck#slide-3";
    private const string FarFromPowerPoint = "team/deck#slide-4";

    [TestMethod]
    public void Triage_ListsFailingPagesWithPictures()
    {
        using var fixture = new Fixture();

        (int code, string output, _) = fixture.Tool("triage", "--results", fixture.Results);

        Assert.AreEqual(VisualCli.Failed, code);
        StringAssert.Contains(output, "1 of 4 pages fail");
        StringAssert.Contains(output, Changed);
        string picture = output.Split('\n').First(static line => line.Contains("heatmap:", StringComparison.Ordinal)).Split("heatmap: ")[1];
        Assert.IsTrue(File.Exists(picture), picture);
        Assert.DoesNotContain(Same, output);
        StringAssert.Contains(output, "1 pages have no approved image yet");
        StringAssert.Contains(output, New);
    }

    [TestMethod]
    public void Approve_WritesTheBaselineAndTheNextRunPasses()
    {
        using var fixture = new Fixture();

        (int code, string output, string error) = fixture.Approve("FR-TST-147", Changed, New);

        Assert.AreEqual(VisualCli.Success, code, error);
        StringAssert.Contains(output, "corpus/.cache");
        BaselineEntry entry = BaselineStore.Open(fixture.Root).Find(VisualPage.Parse(Changed)).Regression!;
        Assert.AreEqual(new BaselineApproval("A. Maintainer", "2026-12-23", "New renderer", "FR-TST-147"), entry.Approval);
        Assert.AreEqual("1.2.3", entry.RendererVersion);
        Assert.AreEqual("the date", entry.Masks!.Single().Reason, "The masks of the old baseline are lost.");
        Assert.IsTrue(fixture.RunHarness().Passed);
        Assert.AreEqual(VisualCli.Success, fixture.Tool("triage", "--results", fixture.Results).Code);
        Assert.AreEqual(VisualCli.Success, fixture.Tool("validate").Code);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("it looks better")]
    public void Approve_WithoutJustification_IsRefused(string justification)
    {
        using var fixture = new Fixture();
        string before = fixture.Manifest;

        (int code, _, string error) = fixture.Approve(justification, Changed);

        Assert.AreEqual(VisualCli.Failed, code);
        StringAssert.Contains(error, "--justification");
        Assert.AreEqual(before, fixture.Manifest);
    }

    [TestMethod]
    [DataRow(FarFromPowerPoint, "truth baseline cannot be approved")]
    [DataRow(Same, "nothing to approve")]
    [DataRow("team/deck#slide-9", "not in the results")]
    public void Approve_PageThatCannotBeApproved_ChangesNothing(string page, string message)
    {
        using var fixture = new Fixture();
        string before = fixture.Manifest;

        (int code, _, string error) = fixture.Approve("#12", Changed, page);

        Assert.AreEqual(VisualCli.Failed, code);
        StringAssert.Contains(error, message);
        Assert.AreEqual(before, fixture.Manifest);
    }

    // What CI does with a manifest that somebody edited by hand.
    [TestMethod]
    [DataRow("\"justification\": \"T36.04.06\"", "\"justification\": \"because\"", "justification")]
    [DataRow("\"renderer\": \"powersharp\"", "\"renderer\": \"powerpoint\"", "truth baseline cannot be approved")]
    [DataRow("\"platform\": \"windows\"", "\"platform\": \"linux\"", "platform")]
    public void Validate_RejectsWhatIsAgainstTheRules(string old, string changed, string message)
    {
        using var fixture = new Fixture();
        Assert.AreEqual(VisualCli.Success, fixture.Tool("validate").Code);
        Assert.Contains(old, fixture.Manifest);
        fixture.Manifest = fixture.Manifest.Replace(old, changed, StringComparison.Ordinal);

        (int code, string output, _) = fixture.Tool("validate");

        Assert.AreEqual(VisualCli.Failed, code);
        StringAssert.Contains(output, message);
        StringAssert.Contains(output, "corpus/baselines/team.json");
    }

    [TestMethod]
    [DataRow("paint")]
    [DataRow("triage")]
    [DataRow("triage", "--results")]
    [DataRow("triage", "--pages", "x")]
    [DataRow("triage", "--results", "missing")]
    public void WrongArguments_GiveAUsageError(params string[] args)
    {
        using var fixture = new Fixture();

        (int code, _, string error) = fixture.Tool(args);

        Assert.AreEqual(VisualCli.UsageError, code);
        StringAssert.StartsWith(error, "powersharp-visual: ");
    }

    private sealed class Fixture : IPageRenderer, IDisposable
    {
        private readonly TestTempDirectory _directory = new();

        public Fixture()
        {
            var store = BaselineStore.Open(Root);
            Record(store, Changed, BaselineManifest.PowerSharp, Picture(0));
            Record(store, Same, BaselineManifest.PowerSharp, Picture(0));
            Record(store, FarFromPowerPoint, BaselineManifest.PowerSharp, Picture(0));
            Record(store, FarFromPowerPoint, BaselineManifest.PowerPoint, Picture(30));
            Record(store, Same, BaselineManifest.PowerPoint, Picture(0));
            Record(store, New, BaselineManifest.PowerPoint, Picture(0));
            _ = RunHarness();
        }

        public string Root => _directory.Path;

        public string Results => _directory.GetPath("results");

        public string Manifest
        {
            get => File.ReadAllText(_directory.GetPath("corpus", "baselines", "team.json"));
            set => File.WriteAllText(_directory.GetPath("corpus", "baselines", "team.json"), value);
        }

        public VisualResults RunHarness()
        {
            VisualHarnessOptions options = new() { OutputDirectory = Results, RendererVersion = "1.2.3", RendererBuild = "abc" };
            return new VisualHarness(BaselineStore.Open(Root), [this], options).Run(new[] { Changed, Same, New, FarFromPowerPoint }.Select(VisualPage.Parse));
        }

        public (int Code, string Output, string Error) Approve(string justification, params string[] pages)
        {
            return Tool(["approve", "--results", Results, "--approver", "A. Maintainer", "--reason", "New renderer", "--justification", justification, .. pages.SelectMany(static page => new[] { "--page", page })]);
        }

        public (int Code, string Output, string Error) Tool(params string[] args)
        {
            using var output = new StringWriter { NewLine = "\n" };
            using var error = new StringWriter { NewLine = "\n" };
            int code = VisualCli.Run(args, output, error, Root, new TestClock(new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero)), static _ => null);
            return (code, output.ToString(), error.ToString());
        }

        public bool CanRender(VisualPage page)
        {
            return true;
        }

        public RgbaImage Render(VisualPage page, VisualSettings settings)
        {
            return Picture(page.PageIndex == 1 ? 12 : 0);
        }

        public void Dispose()
        {
            _directory.Dispose();
        }

        private static RgbaImage Picture(int square)
        {
            var image = new RgbaImage(48, 48);
            for (int y = 0; y < 48; y++)
            {
                for (int x = 0; x < 48; x++)
                {
                    image[x, y] = x < square && y < square ? ((byte)200, (byte)0, (byte)0, (byte)255) : ((byte)(x * 5), (byte)(y * 5), (byte)90, (byte)255);
                }
            }

            return image;
        }

        private static void Record(BaselineStore store, string text, string renderer, RgbaImage image)
        {
            var page = VisualPage.Parse(text);
            store.Record(new BaselineEntry
            {
                Corpus = page.Corpus,
                PageKind = page.PageKind,
                PageIndex = page.PageIndex,
                Renderer = renderer,
                RendererVersion = "1",
                RendererBuild = "1",
                Settings = new VisualSettings(48, 96, "color"),
                Sha256 = store.PutImage(TestPng.Write(image)),
                Masks = [new MaskRegion(40, 40, 4, 4, "the date")],
                Approval = renderer == BaselineManifest.PowerPoint ? null : new BaselineApproval("A. Maintainer", "2026-12-01", "First", "T36.04.06"),
                Provenance = renderer == BaselineManifest.PowerPoint ? new ReferenceProvenance(ReferenceProvenance.Windows, "10.0.26100", "2026.12-1", "2026-12-01", new string('a', 64), true) : null,
            });
        }
    }
}
