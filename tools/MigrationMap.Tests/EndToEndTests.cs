using System.Diagnostics;
using System.Text.Json;

namespace PowerSharp.MigrationMap.Tests;

/// <summary>
/// End-to-end tests of the generator on the fixture repository and on the real spec (T37.05.06, TR-CMP-001,
/// NFR-CMP-004). The real-spec tests fail the build of the repository as soon as a catalog type loses its coverage
/// row, which is also what the CI job of TR-CMP-002 checks.
/// </summary>
[TestClass]
public sealed class EndToEndTests
{
    private static readonly TimeSpan s_budget = TimeSpan.FromSeconds(10);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Fixtures_GenerateThenCheck_Succeed()
    {
        using var repo = TestRepository.Create();

        CliResult generate = repo.Run("generate");
        CliResult check = repo.Run("check");

        Assert.AreEqual(Cli.Success, generate.ExitCode, generate.Error);
        Assert.AreEqual("api-map written: 11 types (mapped 5, partial 3, outOfScope 2, notApplicable 1); 6 files\n", generate.Output);
        Assert.AreEqual(Cli.Success, check.ExitCode, check.Error);
        Assert.AreEqual("api-map up to date: 11 types (mapped 5, partial 3, outOfScope 2, notApplicable 1); 6 files\n", check.Output);
        Assert.AreEqual(string.Empty, generate.Error);
    }

    [TestMethod]
    public void Fixtures_CatalogTypeWithoutRow_FailsTheRunAndWritesNothing()
    {
        using var repo = TestRepository.Create();
        repo.Replace(
            "docs/research/aspose-slides-inspection/api-surface.json",
            "{ \"name\": \"Aspose.Slides.Util.ShapeUtil\"",
            "{ \"name\": \"Aspose.Slides.Util.NewTool\", \"namespace\": \"Aspose.Slides.Util\", \"kind\": \"class\" },\n    { \"name\": \"Aspose.Slides.Util.ShapeUtil\"");

        CliResult result = repo.Run("generate");

        Assert.AreEqual(Cli.FindingsReported, result.ExitCode);
        StringAssert.Contains(result.Error, "docs/research/aspose-slides-inspection/api-surface.json: error MM020: catalog type 'Util.NewTool' has no coverage row");
        Assert.IsFalse(Directory.Exists(repo.Options.OutputDirectory), "a failing run writes nothing");
        Assert.AreEqual(string.Empty, result.Output);
    }

    [TestMethod]
    public void Fixtures_RemovedCoverageRow_FailsTheRunNamingTheType()
    {
        using var repo = TestRepository.Create();
        repo.Replace(
            "docs/spec/05-fixture-export.md",
            "| `Export.PdfOptions` | `PdfExportOptions` | FR-FIX-050 | P1 | |\n",
            string.Empty);

        CliResult result = repo.Run("generate");

        Assert.AreEqual(Cli.FindingsReported, result.ExitCode);
        StringAssert.Contains(result.Error, "error MM020: catalog type 'Export.PdfOptions' has no coverage row");
        Assert.AreEqual("docs/research/aspose-slides-inspection/api-surface.json: error MM020: catalog type 'Export.PdfOptions' has no coverage row in any chapter's section 11\n1 finding(s).\n", result.Error);
    }

    [TestMethod]
    public void Fixtures_RowNamingAnUnknownType_FailsTheRunWithTheRowLocation()
    {
        using var repo = TestRepository.Create();
        repo.Replace("docs/spec/05-fixture-export.md", "`Export.PdfOptions` |", "`Export.PdfOptions`, `Export.PdfOptionz` |");

        CliResult result = repo.Run("generate");

        Assert.AreEqual(Cli.FindingsReported, result.ExitCode);
        Assert.AreEqual(
            "docs/spec/05-fixture-export.md(7): error MM021: coverage row names 'Export.PdfOptionz', which is not in the catalog (use '—' in the first column for PowerSharp-only rows)\n1 finding(s).\n",
            result.Error);
        Assert.IsFalse(Directory.Exists(repo.Options.OutputDirectory));
    }

    [TestMethod]
    public void Fixtures_AllFindingsAreReportedTogetherInOrder()
    {
        using var repo = TestRepository.Create();
        repo.Replace("docs/spec/05-fixture-export.md", "| `Export.PdfOptions` | `PdfExportOptions` | FR-FIX-050 | P1 | |\n", "| `Export.Ghost` | `Ghost` | FR-FIX-050 | P1 | |\n");

        CliResult result = repo.Run("generate");

        Assert.AreEqual(Cli.FindingsReported, result.ExitCode);
        string[] lines = result.Error.TrimEnd('\n').Split('\n');
        Assert.HasCount(3, lines);
        StringAssert.Contains(lines[0], "api-surface.json: error MM020");
        StringAssert.Contains(lines[1], "05-fixture-export.md(7): error MM021");
        Assert.AreEqual("2 finding(s).", lines[2]);
    }

    [TestMethod]
    public void Fixtures_Check_DetectsDriftAndMissingFiles()
    {
        using var repo = TestRepository.Create();
        Assert.AreEqual(Cli.Success, repo.Run("generate").ExitCode);
        repo.Replace("docs/spec/07-fixture-util.md", "`ShapeQueries` extension methods", "`ShapeQueries` and `ShapeFinder`");
        File.Delete(Path.Combine(repo.Options.OutputDirectory, "Charts.md"));

        CliResult result = repo.Run("check");

        Assert.AreEqual(Cli.FindingsReported, result.ExitCode);
        StringAssert.Contains(result.Error, "docs/migration/aspose-slides/Charts.md: error MM040: the generated file is missing");
        StringAssert.Contains(result.Error, "docs/migration/aspose-slides/Util.md: error MM040: the generated file is out of date");
        StringAssert.Contains(result.Error, "docs/migration/aspose-slides/api-map.json: error MM040: the generated file is out of date");
        Assert.IsFalse(File.Exists(Path.Combine(repo.Options.OutputDirectory, "Charts.md")), "check never writes");
        Assert.AreEqual(Cli.Success, repo.Run("generate").ExitCode);
        Assert.AreEqual(Cli.Success, repo.Run("check").ExitCode);
    }

    [TestMethod]
    public void Cli_UsageErrors_ReturnExitCodeTwo()
    {
        using var repo = TestRepository.Create();

        Assert.AreEqual(Cli.UsageError, Cli.Run([], TextWriter.Null, TextWriter.Null, repo.Root));
        Assert.AreEqual(Cli.UsageError, Cli.Run(["publish"], TextWriter.Null, TextWriter.Null, repo.Root));
        Assert.AreEqual(Cli.UsageError, Cli.Run(["generate", "--bogus"], TextWriter.Null, TextWriter.Null, repo.Root));
        Assert.AreEqual(Cli.UsageError, Cli.Run(["generate", "--out"], TextWriter.Null, TextWriter.Null, repo.Root));
        Assert.AreEqual(Cli.Success, Cli.Run(["help"], TextWriter.Null, TextWriter.Null, repo.Root));
    }

    [TestMethod]
    public void Cli_WithoutRoot_DiscoversTheRepositoryFromAnyFolderBelow()
    {
        using var repo = TestRepository.Create();
        string nested = Path.Combine(repo.Root, "docs", "spec");
        using var output = new StringWriter { NewLine = "\n" };

        int exitCode = Cli.Run(["check", "--out", Path.Combine(repo.Root, "none")], output, TextWriter.Null, nested);

        Assert.AreEqual(Cli.FindingsReported, exitCode, "the root was found (the output files are missing), not a usage error");
        Assert.AreEqual(Cli.UsageError, Cli.Run(["check"], TextWriter.Null, TextWriter.Null, Path.GetTempPath()), "no docs/spec above the temp folder");
    }

    [TestMethod]
    public void RealSpec_GeneratesTheCompleteMapWithoutFindingsWithinTenSeconds()
    {
        string root = TestRepository.RealRoot();
        var options = GeneratorOptions.ForRoot(root);
        int catalogCount = CountCatalogTypes(options.CatalogPath);

        var stopwatch = Stopwatch.StartNew();
        GenerationResult result = Generator.Generate(options);
        stopwatch.Stop();

        TestContext.WriteLine("real spec, in-process Generate: " + stopwatch.ElapsedMilliseconds + " ms");
        Assert.IsEmpty(result.Findings, string.Join('\n', result.Findings));
        Assert.IsLessThan(s_budget, stopwatch.Elapsed, "NFR-CMP-004: at most 10 seconds");
        Assert.AreEqual(1193, catalogCount, "the research catalog inventories 1,193 public types");
        Assert.HasCount(catalogCount, result.Map!.Entries, "FR-CMP-020: one entry per inventoried type");
        Assert.AreEqual(catalogCount, result.Map.Entries.Select(e => e.Type).Distinct(StringComparer.Ordinal).Count());
        Assert.IsTrue(result.Map.Entries.All(e => e.PowerSharp.Length > 0 && e.Priority.Length == 2 && e.Chapter.Length == 2));
    }

    [TestMethod]
    public void RealSpec_StatusOfTheOutOfScopeRegisterItems()
    {
        GenerationResult result = Generator.Generate(GeneratorOptions.ForRoot(TestRepository.RealRoot()));
        Assert.IsEmpty(result.Findings, string.Join('\n', result.Findings));
        var status = result.Map!.Entries.ToDictionary(e => e.Type, e => e.Status, StringComparer.Ordinal);

        foreach (string type in new[]
        {
            "BuildVersionInfo", "ILicense", "License", "IMetered", "Metered", "Export.ISwfOptions", "Export.SwfOptions",
            "AI.OpenAIWebClient", "AI.OpenAICompatibleWebClient", "AI.AsposeAIWebClient",
        })
        {
            Assert.AreEqual(MappingStatus.OutOfScope, status[type], type);
        }

        Assert.AreEqual(MappingStatus.Mapped, status["Presentation"]);
        Assert.AreEqual(MappingStatus.Mapped, status["Charts.IChartSeries"]);
        Assert.AreEqual(MappingStatus.NotApplicable, status["PptEditException"]);
        Assert.IsTrue(status.ContainsKey("DomObject`1"));
        Assert.IsTrue(status.ContainsKey("LowCode.ForEach+ForEachSlideCallback"));
    }

    [TestMethod]
    public void RealSpec_FullRunIsDeterministicAndSchemaValid()
    {
        string root = TestRepository.RealRoot();
        string firstOut = Path.Combine(Path.GetTempPath(), "powersharp-migration-map-tests", Guid.NewGuid().ToString("N"));
        string secondOut = Path.Combine(Path.GetTempPath(), "powersharp-migration-map-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var stopwatch = Stopwatch.StartNew();
            int first = Cli.Run(["generate", "--root", root, "--out", firstOut], TextWriter.Null, TextWriter.Null, root);
            stopwatch.Stop();
            int second = Cli.Run(["generate", "--root", root, "--out", secondOut], TextWriter.Null, TextWriter.Null, root);

            TestContext.WriteLine("real spec, in-process Cli.Run generate (read, join, schema validation, write 23 files): " + stopwatch.ElapsedMilliseconds + " ms");
            Assert.AreEqual(Cli.Success, first);
            Assert.AreEqual(Cli.Success, second);
            Assert.IsLessThan(s_budget, stopwatch.Elapsed);
            string[] names = [.. Directory.GetFiles(firstOut).Select(p => Path.GetFileName(p)!).Order(StringComparer.Ordinal)];
            Assert.HasCount(23, names, "api-map.json, the index and one page for each of the 21 namespaces");
            foreach (string name in names)
            {
                CollectionAssert.AreEqual(File.ReadAllBytes(Path.Combine(firstOut, name)), File.ReadAllBytes(Path.Combine(secondOut, name)), name);
            }
        }
        finally
        {
            Directory.Delete(firstOut, recursive: true);
            Directory.Delete(secondOut, recursive: true);
        }
    }

    [TestMethod]
    public void RealSpec_ToolProcessFinishesWithinTenSeconds()
    {
        string root = TestRepository.RealRoot();
        string toolDll = Path.Combine(AppContext.BaseDirectory, "powersharp-migration-map.dll");
        Assert.IsTrue(File.Exists(toolDll), "the tool is a project reference of the tests: " + toolDll);
        string output = Path.Combine(Path.GetTempPath(), "powersharp-migration-map-tests", Guid.NewGuid().ToString("N"));
        try
        {
            ProcessStartInfo start = new(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                WorkingDirectory = root,
            };
            start.ArgumentList.Add(toolDll);
            start.ArgumentList.Add("generate");
            start.ArgumentList.Add("--out");
            start.ArgumentList.Add(output);

            var stopwatch = Stopwatch.StartNew();
            using Process process = Process.Start(start)!;
            string stdout = process.StandardOutput.ReadToEnd();
            string stderr = process.StandardError.ReadToEnd();
            process.WaitForExit();
            stopwatch.Stop();

            TestContext.WriteLine("real spec, separate process (runtime start included): " + stopwatch.ElapsedMilliseconds + " ms");
            Assert.AreEqual(0, process.ExitCode, stderr);
            StringAssert.StartsWith(stdout, "api-map written: 1193 types");
            Assert.IsLessThan(s_budget, stopwatch.Elapsed, "NFR-CMP-004: at most 10 seconds");
        }
        finally
        {
            if (Directory.Exists(output))
            {
                Directory.Delete(output, recursive: true);
            }
        }
    }

    private static int CountCatalogTypes(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        return document.RootElement.GetProperty("types").GetArrayLength();
    }
}
