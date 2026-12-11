namespace PowerSharp.MigrationMap.Tests;

/// <summary>Tests of the catalog and coverage readers (T37.05.01, FR-CMP-020) on the fixture files.</summary>
[TestClass]
public sealed class ReaderTests
{
    private static string FixtureRoot => TestRepository.FixturePath("Valid");

    [TestMethod]
    public void CatalogReader_ReadsTypesSortedAndRelativeToTheRootNamespace()
    {
        FindingBag findings = new();

        IReadOnlyList<CatalogType> catalog = CatalogReader.Read(
            Path.Combine(FixtureRoot, "docs", "research", "aspose-slides-inspection", "api-surface.json"), "api-surface.json", findings);

        Assert.AreEqual(0, findings.Count);
        Assert.HasCount(11, catalog);
        CollectionAssert.AreEqual(
            new[]
            {
                "DomObject`1", "IPresentation", "License", "Presentation",
                "Charts.ChartType", "Charts.IChart",
                "Export.MarkdownSaveOptions+MarkdownImageSavingHandler", "Export.PdfOptions", "Export.SwfOptions",
                "Util.CompatibilityHelper", "Util.ShapeUtil",
            },
            catalog.Select(t => t.Name).ToArray());
        Assert.AreEqual(new CatalogType("Charts.IChart", "Aspose.Slides.Charts", "interface"), catalog.Single(t => t.Name == "Charts.IChart"));
        Assert.AreEqual("delegate", catalog.Single(t => t.Name.Contains('+', StringComparison.Ordinal)).Kind);
    }

    [TestMethod]
    public void CatalogReader_MalformedInput_ReportsMm001()
    {
        using var repo = TestRepository.Create();
        string path = repo.FullPath("broken.json");

        foreach (string content in new[] { "{ not json", "[]", "{ \"types\": 3 }", "{ \"types\": [ { \"name\": \"Aspose.Slides.X\" } ] }" })
        {
            repo.WriteText("broken.json", content);
            FindingBag findings = new();

            IReadOnlyList<CatalogType> catalog = CatalogReader.Read(path, "broken.json", findings);

            Assert.IsEmpty(catalog, content);
            Assert.AreEqual("MM001", findings.Sorted().Single().Code, content);
        }

        FindingBag missing = new();
        CatalogReader.Read(repo.FullPath("absent.json"), "absent.json", missing);
        Assert.AreEqual("MM001", missing.Sorted().Single().Code);
    }

    [TestMethod]
    public void CatalogReader_DuplicateType_ReportsMm002()
    {
        using var repo = TestRepository.Create();
        repo.WriteText(
            "dup.json",
            """{ "types": [ { "name": "Aspose.Slides.A", "namespace": "Aspose.Slides" }, { "name": "Aspose.Slides.A", "namespace": "Aspose.Slides" } ] }""");
        FindingBag findings = new();

        IReadOnlyList<CatalogType> catalog = CatalogReader.Read(repo.FullPath("dup.json"), "dup.json", findings);

        Assert.HasCount(1, catalog);
        Assert.AreEqual("type", catalog[0].Kind);
        Assert.AreEqual("MM002", findings.Sorted().Single().Code);
    }

    [TestMethod]
    public void CoverageReader_ReadsRowsOfCoverageSectionsOnly()
    {
        FindingBag findings = new();

        IReadOnlyList<CoverageRow> rows = CoverageReader.ReadDirectory(Path.Combine(FixtureRoot, "docs", "spec"), FixtureRoot, findings);

        Assert.AreEqual(0, findings.Count, string.Join('\n', findings.Sorted()));
        Assert.HasCount(10, rows);
        CollectionAssert.AreEqual(
            new[] { "03", "03", "03", "03", "05", "05", "05", "07", "07", "07" },
            rows.Select(r => r.ChapterNumber).ToArray());
        Assert.IsFalse(rows.SelectMany(r => r.Types).Any(t => t is "NotAType" or "NotACoverageSection"), "fenced tables and tables outside coverage sections are ignored");
        Assert.IsFalse(rows.Any(r => r.File.EndsWith("README.md", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void CoverageReader_CommaSeparatedTypes_AreSplitAndNormalized()
    {
        FindingBag findings = new();

        IReadOnlyList<CoverageRow> rows = CoverageReader.ReadDirectory(Path.Combine(FixtureRoot, "docs", "spec"), FixtureRoot, findings);

        CoverageRow pair = rows[0];
        CollectionAssert.AreEqual(new[] { "Presentation", "IPresentation" }, pair.Types.ToArray());
        Assert.AreEqual("docs/spec/03-fixture-shapes.md", pair.File);
        Assert.AreEqual("03-fixture-shapes.md", pair.ChapterFile);
        Assert.AreEqual(23, pair.Line);
        CollectionAssert.AreEqual(new[] { "FR-FIX-001", "FR-FIX-010..014" }, pair.Requirements.ToArray());
        Assert.AreEqual("P0", pair.Priority);

        CollectionAssert.AreEqual(new[] { "DomObject`1" }, rows[1].Types.ToArray(), "backticks and the Aspose.Slides. prefix are stripped; the arity backtick stays");
        CollectionAssert.AreEqual(new[] { "Charts.IChart", "Charts.ChartType" }, rows[2].Types.ToArray());
        CollectionAssert.AreEqual(new[] { "FR-FIX-030..035", "SR-FIX-001" }, rows[2].Requirements.ToArray(), "backticks around IDs are stripped");
    }

    [TestMethod]
    public void CoverageReader_KeepsCellsVerbatimAndUnescapesPipes()
    {
        FindingBag findings = new();

        IReadOnlyList<CoverageRow> rows = CoverageReader.ReadDirectory(Path.Combine(FixtureRoot, "docs", "spec"), FixtureRoot, findings);

        Assert.AreEqual("`Deck` (see [11](11-text-model.md))", rows[0].Equivalent);
        Assert.AreEqual("Notes use `a | b` and a bare <tag>", rows[0].Notes);
        Assert.AreEqual(string.Empty, rows[1].Notes);
    }

    [TestMethod]
    public void CoverageReader_PowerSharpOnlyRow_NamesNoTypes()
    {
        FindingBag findings = new();

        IReadOnlyList<CoverageRow> rows = CoverageReader.ReadDirectory(Path.Combine(FixtureRoot, "docs", "spec"), FixtureRoot, findings);

        CoverageRow only = rows[3];
        Assert.IsTrue(only.PowerSharpOnly);
        Assert.IsEmpty(only.Types);
        Assert.AreEqual("`PowerSharpOnlyThing`", only.Equivalent);
        Assert.IsFalse(rows.Where(r => !ReferenceEquals(r, only)).Any(r => r.PowerSharpOnly));
    }

    [TestMethod]
    public void CoverageReader_RowWithoutRequirements_HasAnEmptyList()
    {
        FindingBag findings = new();

        IReadOnlyList<CoverageRow> rows = CoverageReader.ReadDirectory(Path.Combine(FixtureRoot, "docs", "spec"), FixtureRoot, findings);

        CoverageRow helper = rows.Single(r => r.Types.Contains("Util.CompatibilityHelper"));
        Assert.IsEmpty(helper.Requirements);
    }

    [TestMethod]
    public void CoverageReader_MalformedMatrices_ReportEachRule()
    {
        using var repo = TestRepository.Create();
        repo.WriteText(
            "docs/spec/09-broken.md",
            """
            # 9. Broken

            ## 11. Feature coverage matrix

            | Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
            |---|---|---|---|---|
            | `A` | `A` | FR-FIX-001 | P0 |
            | `B` | `B` | FIX-1 | P1 | bad requirement |
            | `C` | `C` | FR-FIX-003 | P9 | bad priority |
            | `D`, , `E` | `D` | FR-FIX-004 | P1 | empty name |

            ## 12. Coverage of something else

            | Type | Equivalent |
            |---|---|
            | `F` | `F` |
            """);
        FindingBag findings = new();

        IReadOnlyList<CoverageRow> rows = CoverageReader.ReadChapter(repo.FullPath("docs/spec/09-broken.md"), "09-broken.md", "docs/spec/09-broken.md", findings);

        Assert.IsEmpty(rows);
        CollectionAssert.AreEqual(
            new[] { "MM012", "MM014", "MM015", "MM013", "MM011" },
            findings.Sorted().Select(f => f.Code).ToArray());
        Assert.AreEqual(7, findings.Sorted()[0].Line);
        Assert.AreEqual("docs/spec/09-broken.md(7): error MM012: coverage row has 4 columns; expected 5", findings.Sorted()[0].ToString());
    }

    [TestMethod]
    public void CoverageReader_MissingSpecDirectory_ReportsMm010()
    {
        FindingBag findings = new();

        IReadOnlyList<CoverageRow> rows = CoverageReader.ReadDirectory(Path.Combine(FixtureRoot, "no-such-dir"), FixtureRoot, findings);

        Assert.IsEmpty(rows);
        Assert.AreEqual("MM010", findings.Sorted().Single().Code);
    }

    [TestMethod]
    public void CoverageReader_CrLfAndByteOrderMark_AreAccepted()
    {
        using var repo = TestRepository.Create();
        string text = repo.ReadText("docs/spec/05-fixture-export.md").Replace("\n", "\r\n", StringComparison.Ordinal);
        File.WriteAllText(repo.FullPath("docs/spec/05-fixture-export.md"), text, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        FindingBag findings = new();

        IReadOnlyList<CoverageRow> rows = CoverageReader.ReadChapter(
            repo.FullPath("docs/spec/05-fixture-export.md"), "05-fixture-export.md", "docs/spec/05-fixture-export.md", findings);

        Assert.AreEqual(0, findings.Count);
        Assert.HasCount(3, rows);
    }
}
