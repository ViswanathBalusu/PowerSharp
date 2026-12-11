namespace PowerSharp.MigrationMap.Tests;

/// <summary>Tests of the Markdown pages (T37.05.04, FR-CMP-023, FR-CMP-027).</summary>
[TestClass]
public sealed class PageWriterTests
{
    [TestMethod]
    [DataRow("Core.md")]
    [DataRow("Util.md")]
    [DataRow("README.md")]
    public void Pages_MatchTheSnapshots(string page)
    {
        using var repo = TestRepository.Create();

        Assert.AreEqual(0, repo.Run("generate").ExitCode);

        string expected = File.ReadAllText(TestRepository.FixturePath("Snapshots", page)).Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.AreEqual(expected, File.ReadAllText(Path.Combine(repo.Options.OutputDirectory, page)));
    }

    [TestMethod]
    public void Generate_WritesOnePagePerNamespaceAndTheIndex()
    {
        using var repo = TestRepository.Create();

        Assert.AreEqual(0, repo.Run("generate").ExitCode);

        CollectionAssert.AreEqual(
            new[] { "Charts.md", "Core.md", "Export.md", "README.md", "Util.md", "api-map.json" },
            repo.GeneratedFiles().ToArray());
    }

    [TestMethod]
    public void EveryGeneratedFileCarriesTheNonAffiliationNotice()
    {
        using var repo = TestRepository.Create();

        Assert.AreEqual(0, repo.Run("generate").ExitCode);

        foreach (string name in repo.GeneratedFiles())
        {
            string text = File.ReadAllText(Path.Combine(repo.Options.OutputDirectory, name));
            StringAssert.Contains(text, Notice.Text, name);
            if (name.EndsWith(".md", StringComparison.Ordinal))
            {
                Assert.StartsWith(Notice.GeneratedMarker, text, name);
            }
        }
    }

    [TestMethod]
    public void PageName_UsesCoreForTheRootNamespace()
    {
        Assert.AreEqual("Core.md", PageWriter.PageName("Aspose.Slides"));
        Assert.AreEqual("Charts.md", PageWriter.PageName("Aspose.Slides.Charts"));
        Assert.AreEqual("Export.Web.md", PageWriter.PageName("Aspose.Slides.Export.Web"));
    }

    [TestMethod]
    [DataRow("plain", "plain")]
    [DataRow("a | b", "a \\| b")]
    [DataRow("`a | b`", "`a \\| b`")]
    [DataRow("List<T> and `List<T>`", "List&lt;T&gt; and `List<T>`")]
    [DataRow("two\nlines\r\nhere", "two lines  here")]
    [DataRow("see [11](11-text-model.md#6-4) and [x](adr/0007-ai-first.md)", "see [11](../../spec/11-text-model.md#6-4) and [x](../../spec/adr/0007-ai-first.md)")]
    [DataRow("[web](https://example.com/a.md) [anchor](#top) [mail](mailto:a@b.c)", "[web](https://example.com/a.md) [anchor](#top) [mail](mailto:a@b.c)")]
    public void Cell_EscapesForAPipeTableAndRebasesChapterLinks(string text, string expected)
    {
        Assert.AreEqual(expected, PageWriter.Cell(text));
    }

    [TestMethod]
    public void Pages_ListFacadeTypesOnlyWhenAPageHasAny()
    {
        using var repo = TestRepository.Create();
        repo.WriteText("docs/migration/facade-scope.md", "`Presentation`\n");

        Assert.AreEqual(0, repo.Run("generate").ExitCode);

        string core = File.ReadAllText(Path.Combine(repo.Options.OutputDirectory, "Core.md"));
        StringAssert.Contains(core, "| Chapter | Facade | Notes |");
        StringAssert.Contains(core, "| yes |");
        Assert.DoesNotContain("Facade", File.ReadAllText(Path.Combine(repo.Options.OutputDirectory, "Util.md")), StringComparison.Ordinal);
    }

    [TestMethod]
    public void Generate_RemovesStaleGeneratedPagesButKeepsHandWrittenOnes()
    {
        using var repo = TestRepository.Create();
        Assert.AreEqual(0, repo.Run("generate").ExitCode);
        string folder = repo.Options.OutputDirectory;
        File.WriteAllText(Path.Combine(folder, "Old.md"), Notice.GeneratedMarker + " from something. -->\n# Old\n");
        File.WriteAllText(Path.Combine(folder, "concepts.md"), "# Hand-written guide\n");

        CliResult drift = repo.Run("check");

        Assert.AreEqual(Cli.FindingsReported, drift.ExitCode);
        StringAssert.Contains(drift.Error, "Old.md: error MM041");
        Assert.DoesNotContain("concepts.md", drift.Error, StringComparison.Ordinal);

        Assert.AreEqual(0, repo.Run("generate").ExitCode);
        Assert.IsFalse(File.Exists(Path.Combine(folder, "Old.md")));
        Assert.IsTrue(File.Exists(Path.Combine(folder, "concepts.md")));
        Assert.AreEqual(0, repo.Run("check").ExitCode);
    }
}
