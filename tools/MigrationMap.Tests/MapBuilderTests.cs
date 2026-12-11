namespace PowerSharp.MigrationMap.Tests;

/// <summary>Tests of the join and the status derivation (T37.05.02, FR-CMP-021, FR-CMP-022).</summary>
[TestClass]
public sealed class MapBuilderTests
{
    private static readonly IReadOnlySet<string> s_noFacade = new HashSet<string>(StringComparer.Ordinal);

    [TestMethod]
    [DataRow("`PdfExportOptions`", "", "Mapped")]
    [DataRow("Out of scope: SWF export", "", "OutOfScope")]
    [DataRow("out of scope here: use constructors", "", "OutOfScope")]
    [DataRow("`Out of scope`", "", "OutOfScope")]
    [DataRow("Out of scope", "Partial support is mentioned but out of scope wins", "OutOfScope")]
    [DataRow("Not applicable: the model has no such type", "", "NotApplicable")]
    [DataRow("No counterpart by design", "", "NotApplicable")]
    [DataRow("No equivalent needed: model edits never fail for format reasons", "", "NotApplicable")]
    [DataRow("n/a", "", "NotApplicable")]
    [DataRow("`Chart`", "Partially implemented in M3", "Partial")]
    [DataRow("`Chart`", "Only a partial subset of the options", "Partial")]
    [DataRow("`Chart`", "the stored password is never readable, by design", "Mapped")]
    [DataRow("Replaces the old API; nothing is out of scope", "", "Mapped")]
    [DataRow("`Chart`", "an impartial helper", "Mapped")]
    public void DeriveStatus_FollowsFrCmp021(string equivalent, string notes, string expected)
    {
        Assert.AreEqual(expected, MapBuilder.DeriveStatus(equivalent, notes).ToString());
    }

    [TestMethod]
    public void Build_JoinsTypesAndRows_AndDerivesEachStatus()
    {
        FindingBag findings = new();
        (IReadOnlyList<CatalogType> catalog, IReadOnlyList<CoverageRow> rows) = ReadFixture(findings);

        MapResult map = MapBuilder.Build(catalog, rows, s_noFacade, "api-surface.json", findings);

        Assert.AreEqual(0, findings.Count, string.Join('\n', findings.Sorted()));
        Assert.HasCount(11, map.Entries);
        var status = map.Entries.ToDictionary(e => e.Type, e => e.Status, StringComparer.Ordinal);
        Assert.AreEqual(MappingStatus.Mapped, status["Presentation"]);
        Assert.AreEqual(MappingStatus.Mapped, status["IPresentation"]);
        Assert.AreEqual(MappingStatus.Mapped, status["DomObject`1"]);
        Assert.AreEqual(MappingStatus.OutOfScope, status["License"]);
        Assert.AreEqual(MappingStatus.OutOfScope, status["Export.SwfOptions"]);
        Assert.AreEqual(MappingStatus.Partial, status["Charts.IChart"]);
        Assert.AreEqual(MappingStatus.Partial, status["Charts.ChartType"]);
        Assert.AreEqual(MappingStatus.Partial, status["Util.ShapeUtil"]);
        Assert.AreEqual(MappingStatus.NotApplicable, status["Util.CompatibilityHelper"]);
        Assert.AreEqual(MappingStatus.Mapped, status["Export.PdfOptions"]);
        Assert.AreEqual(MappingStatus.Mapped, status["Export.MarkdownSaveOptions+MarkdownImageSavingHandler"]);
    }

    [TestMethod]
    public void Build_EntryCarriesTheRowFields()
    {
        FindingBag findings = new();
        (IReadOnlyList<CatalogType> catalog, IReadOnlyList<CoverageRow> rows) = ReadFixture(findings);

        MapResult map = MapBuilder.Build(catalog, rows, s_noFacade, "api-surface.json", findings);

        MapEntry entry = map.Entries.Single(e => e.Type == "Charts.IChart");
        Assert.AreEqual("Aspose.Slides.Charts", entry.Namespace);
        Assert.AreEqual("interface", entry.TypeKind);
        Assert.AreEqual("`Chart` and `ChartKind`", entry.PowerSharp);
        CollectionAssert.AreEqual(new[] { "FR-FIX-030..035", "SR-FIX-001" }, entry.Requirements.ToArray());
        Assert.AreEqual("03", entry.Chapter);
        Assert.AreEqual("P1", entry.Priority);
        Assert.AreEqual("Partially implemented in M3", entry.Notes);
        Assert.IsFalse(entry.Facade);
        Assert.AreEqual("03-fixture-shapes.md", map.ChapterFiles["03"]);
        CollectionAssert.AreEqual(new[] { "03", "05", "07" }, map.ChapterFiles.Keys.ToArray());
    }

    [TestMethod]
    public void Build_SortsByNamespaceThenTypeOrdinally()
    {
        FindingBag findings = new();
        (IReadOnlyList<CatalogType> catalog, IReadOnlyList<CoverageRow> rows) = ReadFixture(findings);

        MapResult map = MapBuilder.Build([.. catalog.Reverse()], [.. rows.Reverse()], s_noFacade, "api-surface.json", findings);

        CollectionAssert.AreEqual(
            new[]
            {
                "DomObject`1", "IPresentation", "License", "Presentation",
                "Charts.ChartType", "Charts.IChart",
                "Export.MarkdownSaveOptions+MarkdownImageSavingHandler", "Export.PdfOptions", "Export.SwfOptions",
                "Util.CompatibilityHelper", "Util.ShapeUtil",
            },
            map.Entries.Select(e => e.Type).ToArray());
    }

    [TestMethod]
    public void Build_MarksTypesInTheFacadeScope()
    {
        FindingBag findings = new();
        (IReadOnlyList<CatalogType> catalog, IReadOnlyList<CoverageRow> rows) = ReadFixture(findings);
        HashSet<string> facade = new(StringComparer.Ordinal) { "Presentation", "Export.PdfOptions" };

        MapResult map = MapBuilder.Build(catalog, rows, facade, "api-surface.json", findings);

        CollectionAssert.AreEqual(
            new[] { "Presentation", "Export.PdfOptions" }.Order(StringComparer.Ordinal).ToArray(),
            map.Entries.Where(e => e.Facade).Select(e => e.Type).Order(StringComparer.Ordinal).ToArray());
    }

    [TestMethod]
    public void Build_CatalogTypeWithoutRow_FailsWithMm020()
    {
        FindingBag findings = new();
        (IReadOnlyList<CatalogType> catalog, IReadOnlyList<CoverageRow> rows) = ReadFixture(findings);
        List<CatalogType> extended = [.. catalog, new CatalogType("Charts.IBrandNew", "Aspose.Slides.Charts", "interface")];

        MapResult map = MapBuilder.Build(extended, rows, s_noFacade, "docs/research/api-surface.json", findings);

        Finding finding = findings.Sorted().Single();
        Assert.AreEqual("MM020", finding.Code);
        Assert.AreEqual("docs/research/api-surface.json", finding.File);
        StringAssert.Contains(finding.Message, "'Charts.IBrandNew'");
        Assert.HasCount(11, map.Entries, "types that have a row still join");
    }

    [TestMethod]
    public void Build_RowNamingATypeAbsentFromTheCatalog_FailsWithMm021()
    {
        FindingBag findings = new();
        (IReadOnlyList<CatalogType> catalog, IReadOnlyList<CoverageRow> rows) = ReadFixture(findings);
        List<CatalogType> reduced = [.. catalog.Where(t => t.Name != "Export.PdfOptions")];

        MapBuilder.Build(reduced, rows, s_noFacade, "api-surface.json", findings);

        Finding finding = findings.Sorted().Single();
        Assert.AreEqual("MM021", finding.Code);
        Assert.AreEqual("docs/spec/05-fixture-export.md", finding.File);
        Assert.AreEqual(7, finding.Line);
        StringAssert.Contains(finding.Message, "'Export.PdfOptions'");
    }

    [TestMethod]
    public void Build_PowerSharpOnlyRowsNeverFailTheJoin()
    {
        FindingBag findings = new();
        (IReadOnlyList<CatalogType> catalog, IReadOnlyList<CoverageRow> rows) = ReadFixture(findings);
        Assert.IsTrue(rows.Any(r => r.PowerSharpOnly), "the fixture has a PowerSharp-only row");

        MapBuilder.Build(catalog, rows, s_noFacade, "api-surface.json", findings);

        Assert.AreEqual(0, findings.Count);
    }

    [TestMethod]
    public void Build_TypeNamedByTwoRows_FailsWithMm022()
    {
        FindingBag findings = new();
        (IReadOnlyList<CatalogType> catalog, IReadOnlyList<CoverageRow> rows) = ReadFixture(findings);
        CoverageRow copy = rows.Single(r => r.Types.Contains("Export.PdfOptions")) with { File = "docs/spec/09-copy.md", Line = 5 };

        MapResult map = MapBuilder.Build(catalog, [.. rows, copy], s_noFacade, "api-surface.json", findings);

        Finding finding = findings.Sorted().Single();
        Assert.AreEqual("MM022", finding.Code);
        Assert.AreEqual("docs/spec/09-copy.md", finding.File);
        StringAssert.Contains(finding.Message, "docs/spec/05-fixture-export.md(7)");
        Assert.HasCount(11, map.Entries);
    }

    [TestMethod]
    public void Build_ReportsEveryMissingTypeNotJustTheFirst()
    {
        FindingBag findings = new();
        (IReadOnlyList<CatalogType> catalog, _) = ReadFixture(findings);

        MapBuilder.Build(catalog, [], s_noFacade, "api-surface.json", findings);

        Assert.AreEqual(11, findings.Count);
        Assert.IsTrue(findings.Sorted().All(f => f.Code == "MM020"));
    }

    [TestMethod]
    public void FacadeScopeReader_ReadsBackticksThatNameCatalogTypes()
    {
        using var repo = TestRepository.Create();
        repo.WriteText(
            "docs/migration/facade-scope.md",
            "# Facade scope\n\n- `Presentation` and `Aspose.Slides.Export.PdfOptions`\n- `NotInTheCatalog`, plain Charts.IChart\n- `DomObject`1`\n");
        FindingBag findings = new();
        (IReadOnlyList<CatalogType> catalog, _) = ReadFixture(findings);

        IReadOnlySet<string> scope = FacadeScopeReader.Read(repo.Options.FacadeScopePath, catalog);

        CollectionAssert.AreEquivalent(new[] { "Presentation", "Export.PdfOptions" }, scope.ToArray());
        Assert.IsEmpty(FacadeScopeReader.Read(repo.FullPath("docs/migration/absent.md"), catalog));
    }

    [TestMethod]
    public void Generate_FacadeScopeFileMarksEntries()
    {
        using var repo = TestRepository.Create();
        repo.WriteText("docs/migration/facade-scope.md", "In scope: `Presentation`, `Export.PdfOptions`.\n");

        GenerationResult result = Generator.Generate(repo.Options);

        Assert.IsEmpty(result.Findings);
        CollectionAssert.AreEqual(
            new[] { "Presentation", "Export.PdfOptions" }.Order(StringComparer.Ordinal).ToArray(),
            result.Map!.Entries.Where(e => e.Facade).Select(e => e.Type).Order(StringComparer.Ordinal).ToArray());
    }

    private static (IReadOnlyList<CatalogType> Catalog, IReadOnlyList<CoverageRow> Rows) ReadFixture(FindingBag findings)
    {
        string root = TestRepository.FixturePath("Valid");
        IReadOnlyList<CatalogType> catalog = CatalogReader.Read(
            Path.Combine(root, "docs", "research", "aspose-slides-inspection", "api-surface.json"), "api-surface.json", findings);
        IReadOnlyList<CoverageRow> rows = CoverageReader.ReadDirectory(Path.Combine(root, "docs", "spec"), root, findings);
        Assert.AreEqual(0, findings.Count, "the fixture reads cleanly");
        return (catalog, rows);
    }
}
