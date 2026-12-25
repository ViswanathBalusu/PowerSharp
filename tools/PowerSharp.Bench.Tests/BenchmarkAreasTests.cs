// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;

namespace PowerSharp.Bench.Tests;

/// <summary>The choice of the benchmarks of the pull-request gate (T35.09.01, FR-NFR-070) and its map <c>eng/benchmark-areas.json</c>.</summary>
[TestClass]
public sealed class BenchmarkAreasTests
{
    private const string Map = """
        {
          "leftOut": ["render.slow*"],
          "areas": [
            { "paths": ["src/"], "benchmarks": ["*"] },
            { "paths": ["src/Render/", "src/Paint/"], "benchmarks": ["render.*"] },
            { "paths": ["src/Tool/"], "benchmarks": [] }
          ]
        }
        """;

    private static readonly string[] s_ids = ["load.S", "render.4k", "render.slow.M", "text"];

    [TestMethod]
    [DataRow("src/Core/A.cs", "load.S render.4k text", DisplayName = "everything but what takes too long")]
    [DataRow("src/Render/A.cs", "render.4k render.slow.M", DisplayName = "the longest path wins, and its own slow benchmarks run")]
    [DataRow("src/Tool/A.cs", "")]
    [DataRow("src/Tool/A.cs src/Paint/B.cs", "render.4k render.slow.M")]
    [DataRow("src/Core/A.cs src/Render/A.cs", "load.S render.4k render.slow.M text")]
    [DataRow("docs/a.md tests/A.cs", "")]
    [DataRow("src/Core/README.md src/Core/PublicAPI.Unshipped.txt", "")]
    public void Select_TakesTheBenchmarksOfTheChangedAreas(string changed, string expected)
    {
        Assert.AreEqual(expected, string.Join(' ', BenchmarkAreas.Parse(Map).Select(changed.Split(' '), s_ids)));
    }

    [TestMethod]
    public void Unknown_FindsNamesWithoutABenchmark()
    {
        CollectionAssert.AreEqual(new[] { "render.*", "render.slow*" }, BenchmarkAreas.Parse(Map).Unknown(["load.S"]).ToArray());
        Assert.IsEmpty(BenchmarkAreas.Parse(Map).Unknown(s_ids));
    }

    [TestMethod]
    [DataRow("[]")]
    [DataRow("{\"leftOut\":[]}")]
    [DataRow("{\"leftOut\":[null],\"areas\":[]}")]
    [DataRow("{\"leftOut\":[],\"areas\":[{\"paths\":[\"src/\"]}]}")]
    public void Parse_WithoutTheParts_Fails(string json)
    {
        Assert.Throws<JsonException>(() => BenchmarkAreas.Parse(json));
    }

    [TestMethod]
    public void MapOfTheRepository_NamesFoldersThatExist_AndMeasuresEveryChangeOfTheLibrary()
    {
        string root = Root();
        var areas = BenchmarkAreas.Parse(File.ReadAllText(Path.Combine(root, "eng", "benchmark-areas.json")));

        foreach (string path in areas.Areas.SelectMany(static area => area.Paths).Where(static path => path != "Directory."))
        {
            string full = Path.Combine(root, path);
            Assert.IsTrue(path.EndsWith('/') ? Directory.Exists(full) : File.Exists(full), path);
        }

        Assert.HasCount(1, areas.Select(["src/PowerSharp/Presentation.cs"], ["x"]));
        Assert.HasCount(1, areas.Select(["src/PowerSharp.NewProject/A.cs"], ["x"]));
        Assert.HasCount(1, areas.Select(["Directory.Packages.props"], ["x"]));
        Assert.IsEmpty(areas.Select(["apps/web/package.json", "docs/dev/ci.md", "tests/PowerSharp.Tests/A.cs"], ["x"]));
    }

    [TestMethod]
    public void Gate_WritesTheRegressions_ForTheSecondMeasurement()
    {
        string folder = Directory.CreateTempSubdirectory("powersharp-gate-").FullName;
        try
        {
            string before = Path.Combine(folder, "before.json");
            string after = Path.Combine(folder, "after.json");
            string regressions = Path.Combine(folder, "regressions.txt");
            double[] steady = [.. Enumerable.Repeat(1.0, 15)];
            double[] slower = [.. Enumerable.Repeat(1.2, 15)];
            File.WriteAllText(before, ResultWriter.ToJson(Run(steady, steady)));
            File.WriteAllText(after, ResultWriter.ToJson(Run(steady, slower)));
            using StringWriter output = new();

            int exitCode = BenchmarkCli.Run(["gate", before, after, "--regressions", regressions], new BenchmarkCatalog([]), output, output);

            Assert.AreEqual(1, exitCode, output.ToString());
            CollectionAssert.AreEqual(new[] { "b" }, File.ReadAllLines(regressions));
            Assert.DoesNotContain("too much", output.ToString());

            // The same median, but times that vary by a factor of three: the gate passes and tells that it saw nothing.
            double[] noisy = [.. Enumerable.Range(0, 15).Select(static i => 0.5 + (i / 14.0))];
            File.WriteAllText(after, ResultWriter.ToJson(Run(steady, noisy)));
            Assert.AreEqual(0, BenchmarkCli.Run(["gate", before, after], new BenchmarkCatalog([]), output, output), output.ToString());
            Assert.Contains("The times vary too much to exclude a regression of b.", output.ToString());
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }

        static BenchmarkRun Run(double[] first, double[] second)
        {
            return new BenchmarkRun(BenchmarkRun.CurrentSchemaVersion, [Fake.Result("a", first, 1000), Fake.Result("b", second, 1000)]);
        }
    }

    [TestMethod]
    public void Select_ThroughTheCommandLine_WritesTheIds_AndRefusesAStaleMap()
    {
        string folder = Directory.CreateTempSubdirectory("powersharp-select-").FullName;
        try
        {
            string changed = Path.Combine(folder, "changed.txt");
            string map = Path.Combine(folder, "areas.json");
            File.WriteAllText(changed, "src/Render/A.cs\ndocs/b.md\n");
            File.WriteAllText(map, Map);
            FakeClock clock = new();
            FakeBenchmark[] benchmarks = [.. s_ids.Select(id => new FakeBenchmark(clock, static _ => 1, id))];
            using StringWriter output = new();
            using StringWriter error = new();

            Assert.AreEqual(0, BenchmarkCli.Run(["select", "--changed", changed, "--areas", map], new BenchmarkCatalog(benchmarks), output, error), error.ToString());
            Assert.AreEqual("render.4k render.slow.M", string.Join(' ', output.ToString().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)));
            Assert.AreEqual(2, BenchmarkCli.Run(["select", "--changed", changed, "--areas", map], new BenchmarkCatalog(benchmarks[..1]), output, error));
            Assert.Contains("render.slow*", error.ToString());
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static string Root()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "PowerSharp.slnx")))
        {
            folder = folder.Parent;
        }

        return folder!.FullName;
    }
}
