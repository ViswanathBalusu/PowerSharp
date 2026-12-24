// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Conversion;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests.Commands;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-153")]
public sealed class MergeCompressCommandTests
{
    [TestMethod]
    public void Merge_WritesTheSlidesOfAllInputs()
    {
        using var cli = new CliRunner();
        string first = cli.Deck("first.pptx");
        string second = cli.Deck("second.pptx", slides: 3, change: static presentation => presentation.SetSlideSize(SlideSize.FromPreset(SlideSizePreset.Screen4x3)));
        CliRun run = cli.Run("merge", first, second, "-o", cli["all.pptx"], "--section-per-source", "--formatting", "first-design", "--json");
        Assert.AreEqual(0, run.ExitCode, run.Error);
        JsonElement result = run.Json("cli/merge-result");
        Assert.AreEqual(5, result.GetProperty("slideCount").GetInt32());
        JsonElement source = result.GetProperty("sources")[1];
        Assert.AreEqual("second", source.GetProperty("name").GetString());
        Assert.IsTrue(source.GetProperty("isScaled").GetBoolean());
        using var merged = Presentation.Load(cli["all.pptx"]);
        Assert.HasCount(5, PresentationText.Extract(merged).Slides);
        CliRunner.AssertList(merged.Sections.Select(static section => section.Name), "first", "second");
    }

    [TestMethod]
    public void Merge_CanReplaceOneOfItsInputs()
    {
        using var cli = new CliRunner();
        string first = cli.Deck("first.pptx");
        string second = cli.Deck("second.pptx");
        CliRun run = cli.Run("merge", first, second, "-o", first, "--overwrite");
        Assert.AreEqual(0, run.ExitCode, run.Error);
        Assert.Contains("4 slides -> ", run.Output);
        using var merged = Presentation.Load(first);
        Assert.HasCount(4, PresentationText.Extract(merged).Slides);
        CliRunner.AssertList(cli.Files, "first.pptx", "second.pptx");
    }

    [TestMethod]
    public void Merge_WithATemplate_NeedsTheFile()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        Assert.AreEqual(2, cli.Run("merge", deck).ExitCode, "The output is missing.");
        Assert.AreEqual(2, cli.Run("merge", deck, "-o", cli["out.pptx"], "--formatting", "template").ExitCode);
        Assert.AreEqual(2, cli.Run("merge", deck, "-o", cli["out.pptx"], "--template", deck).ExitCode);
        Assert.AreEqual(2, cli.Run("merge", deck, "-o", cli["out.pdf"]).ExitCode);
        CliRun run = cli.Run("merge", deck, "-o", cli["out.pptx"], "--formatting", "template", "--template", cli.Deck("design.pptx", slides: 1));
        Assert.AreEqual(0, run.ExitCode, run.Error);
    }

    [TestMethod]
    public void Compress_WritesASmallerCopyAndItsReport()
    {
        using var cli = new CliRunner();
        string deck = cli.Deck();
        CliRun run = cli.Run("compress", deck, "-o", cli["small.pptx"], "--dpi", "96", "--quality", "70", "--json");
        Assert.AreEqual(0, run.ExitCode, run.Error);
        JsonElement result = run.Json("cli/compress-result");
        Assert.IsGreaterThan(0, result.GetProperty("removedLayouts").GetInt32());
        Assert.AreEqual(new FileInfo(deck).Length, result.GetProperty("fileBytesBefore").GetInt64());
        Assert.AreEqual(new FileInfo(cli["small.pptx"]).Length, result.GetProperty("fileBytesAfter").GetInt64());
        Assert.IsLessThan(result.GetProperty("fileBytesBefore").GetInt64(), result.GetProperty("fileBytesAfter").GetInt64());
        CliRun text = cli.Run("compress", deck, "-o", cli["other.pptx"], "--keep-masters");
        Assert.Contains("removed: 0 masters, 0 layouts", text.Output);
        Assert.AreEqual(2, cli.Run("compress", deck, "-o", cli["x.pptx"], "--quality", "0").ExitCode);
        Assert.AreEqual(2, cli.Run("compress", deck).ExitCode);
    }
}
