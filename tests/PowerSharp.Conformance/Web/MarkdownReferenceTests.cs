// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.Web;

/// <summary>
/// The CommonMark and GitHub exports, read by cmark-gfm, the reference implementation (T30.27.03). It is inconclusive where that is not installed;
/// tests/PowerSharp.Import.Markdown.Tests/Conformance/MarkdownExportStructureTests.cs makes the same comparison everywhere with the parser of this repository.
/// </summary>
[TestClass]
[TestCategory(TestCategories.External)]
[Requirement("TR-WEB-008")]
public sealed class MarkdownReferenceTests
{
    public required TestContext TestContext { get; set; }

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void TheFixtures_HaveTheirStructure()
    {
        MarkdownStructure.CheckFixtures(Renderer());
    }

    [TestMethod]
    [Timeout(900_000, CooperativeCancellation = true)]
    public void TheCorpus_HasItsStructure()
    {
        Func<string, bool, string> renderer = Renderer();
        int decks = MarkdownStructure.CheckCorpus(renderer, TestContext.CancellationToken);
        if (decks == 0)
        {
            Assert.Inconclusive("The corpus cache is empty. Run: " + Corpus.FetchCommand);
        }
    }

    private static Func<string, bool, string> Renderer()
    {
        if (CmarkGfm.Command is not { } command)
        {
            Assert.Inconclusive("cmark-gfm is not installed. Set " + CmarkGfm.Variable + " to its path, or put it on PATH.");
            return static (_, _) => string.Empty;
        }

        return (markdown, isGitHub) => CmarkGfm.Render(command, markdown, isGitHub);
    }
}
