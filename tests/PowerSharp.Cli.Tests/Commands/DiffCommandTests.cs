// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Cli.Tests.Commands;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-004")]
[Requirement("FR-ENH-009")]
public sealed class DiffCommandTests
{
    [TestMethod]
    public void EqualDecks_AreZero_AndOtherOnesOne()
    {
        using var cli = new CliRunner();
        (string before, string after) = Decks(cli);

        CliRun same = cli.Run("diff", before, before, "--json");
        CliRun other = cli.Run("diff", before, after);

        Assert.AreEqual(0, same.ExitCode, same.Error);
        Assert.IsEmpty(same.Json("agent/deck-diff").GetProperty("changes").EnumerateArray().ToArray());
        Assert.AreEqual(1, other.ExitCode, other.Error);
        Assert.StartsWith("#", other.Output);
        Assert.AreEqual(other.Output, cli.Run("diff", before, after, "--markdown").Output);
    }

    [TestMethod]
    public void EachFormat_IsOnTheStandardOutput()
    {
        using var cli = new CliRunner();
        (string before, string after) = Decks(cli);

        CliRun json = cli.Run("diff", before, after, "--json");
        CliRun patch = cli.Run("diff", before, after, "--patch");

        Assert.IsNotEmpty(json.Json("agent/deck-diff").GetProperty("changes").EnumerateArray().ToArray());
        Assert.AreEqual(1, patch.ExitCode, patch.Error);
        JsonElement[] operations = [.. JsonElement.Parse(patch.Output).EnumerateArray()];
        Assert.IsNotEmpty(operations);
        Assert.IsTrue(operations.All(static operation => operation.GetProperty("op").GetString() is "add" or "remove" or "replace" && operation.GetProperty("path").GetString()!.StartsWith('/')));
        foreach (string[] two in new[] { new[] { "--json", "--patch" }, ["--json", "--markdown"], ["--patch", "--markdown"] })
        {
            Assert.AreEqual(2, cli.Run(["diff", before, after, .. two]).ExitCode);
        }

        Assert.AreEqual(2, cli.Run("diff", before, after, "--threshold", "2").ExitCode);
        Assert.AreEqual(3, cli.Run("diff", before, cli["none.pptx"]).ExitCode);
    }

    [TestMethod]
    [Requirement("FR-ENH-005")]
    public void Visual_WritesAnImageOfEachChangedSlide()
    {
        using var cli = new CliRunner();
        (string before, string after) = Decks(cli);

        CliRun run = cli.Run("diff", before, after, "--visual", cli["images"]);

        Assert.AreEqual(1, run.ExitCode, run.Error);
        CliRunner.AssertList(cli.Files.Where(static file => file.StartsWith("images/", StringComparison.Ordinal)), "images/diff-0001.png");
        Assert.AreEqual(0x89, File.ReadAllBytes(cli["images/diff-0001.png"])[0]);
        Assert.AreEqual(7, cli.Run("diff", before, after, "--visual", cli["images"]).ExitCode, "The image exists.");
        Assert.AreEqual(7, cli.Run("diff", before, after, "--visual", before).ExitCode, "A file is no folder.");
    }

    private static (string Before, string After) Decks(CliRunner cli)
    {
        return (cli.Deck("before.pptx"), cli.Deck("after.pptx", change: static deck => _ = deck.Slides[0].Shapes.Shapes.AddTextBox(new Rect2D(Length.Zero, Length.Zero, Length.FromPoints(200), Length.FromPoints(50)), "New text")));
    }
}
