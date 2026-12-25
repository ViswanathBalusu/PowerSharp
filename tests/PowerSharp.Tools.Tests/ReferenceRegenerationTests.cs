// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Nodes;
using PowerSharp.ReferenceRenderTool;
using PowerSharp.Testing;
using PowerSharp.Testing.Visual;
using PowerSharp.Tools.Tests.Reference;

namespace PowerSharp.Tools.Tests;

/// <summary>Tests of <c>powersharp-reference-render regenerate</c>: a new build of PowerPoint, with fixture manifests (T36.15.03; FR-TST-173).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-173")]
public sealed class ReferenceRegenerationTests
{
    [TestMethod]
    public void SameBuild_RendersNothing()
    {
        using ReferenceFixture fixture = Rendered();
        FakePowerPoint session = new();

        (int code, string output, _) = fixture.Tool(session, "regenerate", "--record");

        Assert.AreEqual(Cli.Success, code);
        StringAssert.Contains(output, "16.0 (100)");
        Assert.AreEqual("start, end", string.Join(", ", session.Calls));
    }

    [TestMethod]
    public void NewBuild_ReplacesTheBaselinesAndReportsTheChange()
    {
        using ReferenceFixture fixture = Rendered();
        VisualPage page = new("team/a", "slide", 1);
        string old = BaselineStore.Open(fixture.Root).Find(page).Truth!.Sha256;

        (int code, string output, string error) = fixture.Tool(new FakePowerPoint { Build = "200", Shade = 160 }, "regenerate", "--record");

        Assert.AreEqual(Cli.Success, code, output + error);
        BaselineEntry entry = BaselineStore.Open(fixture.Root).Find(page).Truth!;
        Assert.AreEqual("200", entry.RendererBuild);
        Assert.AreNotEqual(old, entry.Sha256);
        JsonNode report = JsonNode.Parse(File.ReadAllText(Path.Combine(fixture.Output, TruthChangeReport.FileName)))!;
        Assert.AreEqual("16.0 (200)", (string?)report["newBuild"]);
        JsonArray changed = report["changed"]!.AsArray();
        Assert.HasCount(3, changed);
        Assert.AreEqual("16.0 (100)", (string?)changed[0]!["oldBuild"]);
        Assert.AreEqual(1.0, (double)changed[0]!["metrics"]!["pixels"]!["shareAbove16"]!);
        Assert.IsTrue(File.Exists(Path.Combine(fixture.Output, (string)changed[0]!["sideBySide"]!)));
        string markdown = File.ReadAllText(Path.Combine(fixture.Output, TruthChangeReport.MarkdownFileName));
        StringAssert.Contains(markdown, "not results of PowerSharp");
        StringAssert.Contains(markdown, "| team/a#slide-1 | 16.0 (100) |");
        // The results of the visual harness are another file.
        Assert.IsFalse(File.Exists(Path.Combine(fixture.Output, VisualResults.FileName)));
    }

    [TestMethod]
    public void NewBuildWithTheSamePixels_ReportsNoChange()
    {
        using ReferenceFixture fixture = Rendered();

        (_, string output, _) = fixture.Tool(new FakePowerPoint { Build = "200" }, "regenerate", "--record");

        StringAssert.Contains(output, "3 pages unchanged, 0 changed by PowerPoint, 0 new");
        Assert.AreEqual("200", BaselineStore.Open(fixture.Root).Find(new VisualPage("team/b", "slide", 1)).Truth!.RendererBuild);
    }

    [TestMethod]
    public void OldPictureThatIsGone_IsNamed()
    {
        using ReferenceFixture fixture = Rendered();
        string old = BaselineStore.Open(fixture.Root).Find(new VisualPage("team/b", "slide", 1)).Truth!.Sha256;
        File.Delete(Path.Combine(fixture.Root, "corpus", ".cache", old[..2], old));

        _ = fixture.Tool(new FakePowerPoint { Build = "200", Shade = 160 }, "regenerate", "--record");

        StringAssert.Contains(File.ReadAllText(Path.Combine(fixture.Output, TruthChangeReport.MarkdownFileName)), "the old picture is neither in the cache nor in the store");
    }

    // What the new build does not open keeps its old baseline, and the report says so.
    [TestMethod]
    public void FileThatFails_KeepsItsBaseline()
    {
        using ReferenceFixture fixture = Rendered();
        BaselineEntry entry = BaselineStore.Open(fixture.Root).Find(new VisualPage("team/a", "slide", 1)).Truth!;
        _ = fixture.With("c", "refuse");
        BaselineStore.Open(fixture.Root).Record(entry with { Corpus = "team/c" });

        (int code, _, _) = fixture.Tool(new FakePowerPoint { Build = "200" }, "regenerate", "--record");

        Assert.AreEqual(Cli.Failed, code);
        Assert.AreEqual("100", BaselineStore.Open(fixture.Root).Find(new VisualPage("team/c", "slide", 1)).Truth!.RendererBuild);
        StringAssert.Contains(File.ReadAllText(Path.Combine(fixture.Output, TruthChangeReport.MarkdownFileName)), "- team/c: ");
    }

    // The baselines of the other platform have another build, which is no change.
    [TestMethod]
    public void OtherPlatform_IsNotCompared()
    {
        using ReferenceFixture fixture = Rendered();

        (int code, string output, _) = fixture.Tool(new FakePowerPoint(ReferenceProvenance.MacOS) { Build = "200" }, "regenerate", "--record");

        Assert.AreEqual(Cli.Success, code);
        StringAssert.Contains(output, "no truth baselines of PowerPoint on macos");
    }

    private static ReferenceFixture Rendered()
    {
        ReferenceFixture fixture = new ReferenceFixture().With("a", "slides=2").With("b", "slides=1");
        Assert.AreEqual(Cli.Success, fixture.Tool(new FakePowerPoint(), "render", "--query", "format:pptx", "--record").Code);
        return fixture;
    }
}
