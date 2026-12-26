// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Web;
using PowerSharp.Import.Markdown.Parsing;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Import.Markdown.Tests.Conformance;

/// <summary>The structure of the CommonMark and GitHub exports, read by the parser that passes every example of both specifications (T30.27.03). The reference implementation reads the same decks in PowerSharp.Conformance.</summary>
[TestClass]
[Requirement("TR-WEB-008")]
public sealed class MarkdownExportStructureTests
{
    public required TestContext TestContext { get; set; }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void TheFixtures_HaveTheirStructure()
    {
        MarkdownStructure.CheckFixtures(Render);
    }

    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void TheCorpus_HasItsStructure()
    {
        int decks = MarkdownStructure.CheckCorpus(Render, TestContext.CancellationToken);
        if (decks == 0)
        {
            Assert.Inconclusive("The corpus cache is empty. Run: " + Corpus.FetchCommand);
        }

        TestContext.WriteLine(decks + " decks");
    }

    private static string Render(string markdown, bool isGitHub)
    {
        return TestHtmlRenderer.Render(MarkdownParser.Parse(markdown, extensions: isGitHub ? InlineExtensions.All : InlineExtensions.None).Document);
    }
}
