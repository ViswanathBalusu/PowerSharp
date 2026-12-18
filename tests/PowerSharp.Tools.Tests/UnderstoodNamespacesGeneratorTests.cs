using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.CodeGen;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests;

/// <summary>
/// Tests of tools/CodeGen/UnderstoodNamespaces.cs (T06.03.06, FR-PKG-260, FR-PKG-261, FR-PKG-263): the generated entries compared with golden
/// files for a fixture table, the milestone rule, idempotence, the <c>--check</c> mode, the rules that an invalid table breaks, and that
/// the committed table agrees with the tables of spec 06 sections 6.8 and 6.9 and the committed source with a regeneration. Set
/// <c>POWERSHARP_UPDATE_GOLDEN=1</c> to rewrite the golden files from the current output.
/// </summary>
[TestClass]
[Requirement("FR-PKG-260")]
[Requirement("FR-PKG-261")]
[Requirement("FR-PKG-263")]
public sealed partial class UnderstoodNamespacesGeneratorTests
{
    private const string OutputPath = "src/PowerSharp.Packaging/Mce/UnderstoodNamespaces.g.cs";
    private const string TablePath = "eng/data/understood-namespaces.json";

    [TestMethod]
    public void Generate_FixtureTable_MatchesTheGoldenFileOfItsDefaultMilestone()
    {
        using var tree = FixtureTree.Create();

        CliOutput result = tree.Run();

        Assert.AreEqual(0, result.ExitCode, result.Error);
        // p and its Strict name at M1, a14 at M2: three names of the fixture's four rows (six names) are understood up to M2.
        StringAssert.Contains(result.Output, "3 of 6 namespace names");
        AssertGolden(tree.Read(OutputPath), "UnderstoodNamespaces.M2.g.cs");
    }

    [TestMethod]
    public void Generate_MilestoneOption_ChoosesTheUnderstoodSet()
    {
        using var tree = FixtureTree.Create();

        CliOutput result = tree.Run("--milestone", "M4");

        Assert.AreEqual(0, result.ExitCode, result.Error);
        StringAssert.Contains(result.Output, "6 of 6 namespace names");
        AssertGolden(tree.Read(OutputPath), "UnderstoodNamespaces.M4.g.cs");
    }

    [TestMethod]
    public void Generate_MilestoneBeforeEveryRow_EmitsEmptyDefaultEntries()
    {
        const string Table = """
            {
              "version": 1,
              "defaultMilestone": "M1",
              "namespaces": [
                { "prefix": "v", "uri": "urn:schemas-microsoft-com:vml", "owners": [15], "milestone": "M4" }
              ]
            }
            """;
        using var tree = FixtureTree.Create(Table);

        CliOutput result = tree.Run();

        Assert.AreEqual(0, result.ExitCode, result.Error);
        string source = tree.Read(OutputPath);
        StringAssert.Contains(source, "internal static Entry[] CreateDefaultEntries()\n    {\n        return [];\n    }");
        StringAssert.Contains(source, "new(\"v\", \"urn:schemas-microsoft-com:vml\", false, [15], \"M4\"),");
    }

    [TestMethod]
    public void Generate_Twice_IsByteIdentical()
    {
        using var tree = FixtureTree.Create();
        tree.Run();
        string first = tree.Read(OutputPath);

        tree.Run();

        Assert.AreEqual(first, tree.Read(OutputPath));
        Assert.IsFalse(first.Contains('\r', StringComparison.Ordinal), "Line endings are LF.");
    }

    [TestMethod]
    public void Check_AfterGenerate_Succeeds()
    {
        using var tree = FixtureTree.Create();
        tree.Run();

        CliOutput result = tree.Run("--check");

        Assert.AreEqual(0, result.ExitCode, result.Error);
        StringAssert.Contains(result.Output, "is up to date");
    }

    [TestMethod]
    public void Check_StaleOrMissingFile_Fails()
    {
        using var tree = FixtureTree.Create();
        Assert.AreEqual(1, tree.Run("--check").ExitCode, "A missing file is stale.");
        tree.Run();
        tree.Write(OutputPath, tree.Read(OutputPath).Replace("\"M2\"", "\"M3\"", StringComparison.Ordinal));

        CliOutput result = tree.Run("--check");

        Assert.AreEqual(1, result.ExitCode);
        StringAssert.Contains(result.Error, "differs from a regeneration");
    }

    [TestMethod]
    public void Check_WritesNothing()
    {
        using var tree = FixtureTree.Create();

        tree.Run("--check");

        Assert.IsFalse(File.Exists(Path.Combine(tree.Root, OutputPath.Replace('/', Path.DirectorySeparatorChar))));
    }

    [TestMethod]
    public void Run_UsageErrors_ExitWithTwo()
    {
        using var tree = FixtureTree.Create();

        Assert.AreEqual(2, tree.Run("--unknown").ExitCode);
        Assert.AreEqual(2, tree.Run("--milestone").ExitCode);
        Assert.AreEqual(2, tree.Run("--milestone", "M0").ExitCode);
        Assert.AreEqual(2, tree.Run("--milestone", "M8").ExitCode);
        Assert.AreEqual(2, tree.Run("--milestone", "m1").ExitCode);
        Assert.AreEqual(2, tree.Run("--input", Path.Combine(tree.Root, "missing.json")).ExitCode);
    }

    [TestMethod]
    public void Generate_NoRepositoryRoot_ExitsWithTwo()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        string previous = Directory.GetCurrentDirectory();
        string empty = Path.Combine(Path.GetTempPath(), "powersharp-understood-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(empty);
        try
        {
            // The temporary folder has no PowerSharp.slnx above it, so without --root the tool cannot find the repository.
            Directory.SetCurrentDirectory(empty);
            Assert.AreEqual(2, UnderstoodNamespacesGenerator.Run([], output, error));
        }
        finally
        {
            Directory.SetCurrentDirectory(previous);
            Directory.Delete(empty);
        }

        StringAssert.Contains(error.ToString(), "PowerSharp.slnx");
    }

    [TestMethod]
    [DataRow("{", "not valid JSON")]
    [DataRow("[]", "must be a JSON object")]
    [DataRow("{\"version\":2,\"defaultMilestone\":\"M1\",\"namespaces\":[]}", "\"version\": 1")]
    [DataRow("{\"version\":1,\"defaultMilestone\":\"M0\",\"namespaces\":[]}", "between M1 and M7")]
    [DataRow("{\"version\":1,\"defaultMilestone\":\"M8\",\"namespaces\":[]}", "between M1 and M7")]
    [DataRow("{\"version\":1,\"defaultMilestone\":\"M1\",\"namespaces\":[]}", "lists no namespace")]
    [DataRow("{\"version\":1,\"defaultMilestone\":\"M1\",\"namespaces\":{},\"extra\":1}", "unknown key \"extra\"")]
    [DataRow("{\"version\":1,\"defaultMilestone\":\"M1\"}", "needs a \"namespaces\" array")]
    public void Parse_InvalidTable_IsRejected(string table, string expected)
    {
        using var tree = FixtureTree.Create(table);

        CliOutput result = tree.Run();

        Assert.AreEqual(2, result.ExitCode);
        StringAssert.Contains(result.Error, expected);
    }

    [TestMethod]
    [DataRow("\"prefix\":\"mc\"", "not a usable prefix")]
    [DataRow("\"prefix\":\"xml\"", "not a usable prefix")]
    [DataRow("\"prefix\":\"a:b\"", "not a usable prefix")]
    [DataRow("\"prefix\":\"1a\"", "not a usable prefix")]
    [DataRow("\"prefix\":\"a14\"", "listed twice")]
    [DataRow("\"uri\":\"urn:schemas-microsoft-com:vml\"", "listed twice")]
    [DataRow("\"uri\":\"not a uri\"", "without white space")]
    [DataRow("\"uri\":\"relative/path\"", "not an absolute URI")]
    [DataRow("\"uri\":\"urn:a\\\"b\"", "without white space")]
    [DataRow("\"strictUri\":\"urn:example:strict\",\"uri\":\"urn:example:strict\"", "strictUri equals uri")]
    [DataRow("\"strictUri\":\"\"", "must be a non-empty string")]
    [DataRow("\"owners\":[]", "at least one owning chapter")]
    [DataRow("\"owners\":[14,10]", "ascending order")]
    [DataRow("\"owners\":[10,10]", "ascending order")]
    [DataRow("\"owners\":[100]", "ascending order")]
    [DataRow("\"owners\":[\"10\"]", "ascending order")]
    [DataRow("\"owners\":10", "owners must be an array")]
    [DataRow("\"milestone\":\"M0\"", "between M1 and M7")]
    [DataRow("\"milestone\":\"1\"", "between M1 and M7")]
    [DataRow("\"milestone\":\"M9\"", "between M1 and M7")]
    [DataRow("\"note\":\"x\"", "unknown key \"note\"")]
    public void Parse_InvalidRow_IsRejected(string override_, string expected)
    {
        // The second row of the table starts as a valid row of its own and takes the override: a repeated key keeps its last value.
        string row = "{\"prefix\":\"x1\",\"uri\":\"urn:example:one\",\"owners\":[10],\"milestone\":\"M1\"," + override_ + "}";
        string table = "{\"version\":1,\"defaultMilestone\":\"M1\",\"namespaces\":["
            + "{\"prefix\":\"a14\",\"uri\":\"http://schemas.microsoft.com/office/drawing/2010/main\",\"owners\":[10],\"milestone\":\"M2\"},"
            + "{\"prefix\":\"v\",\"uri\":\"urn:schemas-microsoft-com:vml\",\"owners\":[15],\"milestone\":\"M4\"},"
            + row + "]}";
        using var tree = FixtureTree.Create(table);

        CliOutput result = tree.Run();

        Assert.AreEqual(2, result.ExitCode, "The table must be rejected: " + override_);
        StringAssert.Contains(result.Error, expected);
    }

    [TestMethod]
    public void Parse_MissingRowKeys_AreRejected()
    {
        foreach (string key in new[] { "prefix", "uri", "owners", "milestone" })
        {
            using var row = JsonDocument.Parse("{\"prefix\":\"x1\",\"uri\":\"urn:example:one\",\"owners\":[10],\"milestone\":\"M1\"}");
            string json = "{";
            foreach (JsonProperty property in row.RootElement.EnumerateObject().Where(p => p.Name != key))
            {
                json += (json.Length > 1 ? "," : string.Empty) + "\"" + property.Name + "\":" + property.Value.GetRawText();
            }

            json += "}";
            using var tree = FixtureTree.Create("{\"version\":1,\"defaultMilestone\":\"M1\",\"namespaces\":[" + json + "]}");

            CliOutput result = tree.Run();

            Assert.AreEqual(2, result.ExitCode, key);
        }
    }

    [TestMethod]
    public void CommittedTable_EveryRowHasAnOwnerAndAMilestoneAndTheNamesAreUnique()
    {
        string json = File.ReadAllText(Path.Combine(RepositoryRoot(), "eng", "data", "understood-namespaces.json"));

        var table = UnderstoodNamespaceTable.Parse(json);

        Assert.AreEqual(1, table.DefaultMilestone, "The default set is the one of milestone M1 until a milestone ships (FR-PKG-261).");
        Assert.AreEqual(41, table.Rows.Count);
        Assert.IsTrue(table.Rows.All(r => r.Owners.Count > 0));
        Assert.AreEqual(54, table.Rows.Sum(r => r.StrictUri is null ? 1 : 2), "Spec 06 sections 6.8 and 6.9: 41 prefixes, 13 of them with a Strict name.");
    }

    [TestMethod]
    public void CommittedTable_AgreesWithSpec06Sections68And69()
    {
        string spec = File.ReadAllText(Path.Combine(RepositoryRoot(), "docs", "spec", "06-packaging.md"), Encoding.UTF8).ReplaceLineEndings("\n");
        var table = UnderstoodNamespaceTable.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), "eng", "data", "understood-namespaces.json")));
        List<string[]> specRows = TableRows(spec, "### 6.8 ");
        Assert.IsTrue(specRows.Count >= 15, "Section 6.8 was not found.");

        // Every prefix of section 6.8 is a row of the table, and the other way round.
        HashSet<string> specPrefixes = [];
        foreach (string[] row in specRows)
        {
            foreach (string prefix in SpecPrefixes(row[0]))
            {
                Assert.IsTrue(specPrefixes.Add(prefix), "Section 6.8 lists " + prefix + " twice.");
            }
        }

        CollectionAssert.AreEquivalent(specPrefixes.ToArray(), table.Rows.Select(r => r.Prefix).ToArray());

        // Owners and milestone: the rows of a spec line together own what the line says, and the milestone is in the line's range.
        foreach (string[] row in specRows)
        {
            string[] prefixes = SpecPrefixes(row[0]).ToArray();
            var rows = table.Rows.Where(r => prefixes.Contains(r.Prefix)).ToList();
            int[] specOwners = SpecOwners(row[2]);
            Assert.IsTrue(rows.SelectMany(r => r.Owners).Distinct().Order().SequenceEqual(specOwners.Order()), $"Owners of {row[0]}: the table lists a different set than the spec ({row[2]}).");
            (int first, int last) = SpecMilestones(row[3]);
            Assert.IsTrue(rows.All(r => r.Milestone >= first && r.Milestone <= last), $"Milestone of {row[0]} is outside {row[3]}.");
        }

        // Every absolute name of section 6.8 is a name of the table (the rows with an ellipsis or a list of years are checked by prefix above).
        var tableNames = table.Rows.SelectMany(r => r.StrictUri is null ? [r.Uri] : new[] { r.Uri, r.StrictUri }).ToHashSet(StringComparer.Ordinal);
        foreach (Match match in BacktickedName().Matches(string.Join("\n", specRows.Select(r => r[1]))))
        {
            Assert.IsTrue(tableNames.Contains(match.Groups["name"].Value), "Section 6.8 names " + match.Groups["name"].Value + ", which the table lacks.");
        }

        // Section 6.9: the Strict name of every row that has one is the one the table gives, and the table gives a Strict name only there.
        Dictionary<string, string> pairs = [];
        foreach (string[] row in TableRows(spec, "### 6.9 "))
        {
            Match transitional = BacktickedName().Match(row[1]);
            Match strict = BacktickedName().Match(row[2]);
            if (transitional.Success && strict.Success)
            {
                pairs[transitional.Groups["name"].Value] = strict.Groups["name"].Value;
            }
        }

        Assert.IsTrue(pairs.Count >= 15, "Section 6.9 was not found.");
        foreach (UnderstoodNamespaceRow row in table.Rows)
        {
            if (pairs.TryGetValue(row.Uri, out string? strictName))
            {
                Assert.AreEqual(strictName, row.StrictUri, row.Prefix + ": the Strict name of section 6.9.");
            }
            else
            {
                Assert.IsNull(row.StrictUri, row.Prefix + ": section 6.9 gives no Strict name.");
            }
        }
    }

    [TestMethod]
    public void CommittedSource_EqualsARegeneration()
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };

        int exitCode = UnderstoodNamespacesGenerator.Run(["--check", "--root", RepositoryRoot()], output, error);

        Assert.AreEqual(0, exitCode, error.ToString());
    }

    private static void AssertGolden(string actual, string goldenName)
    {
        string goldenPath = GoldenPath(goldenName);
        if (Environment.GetEnvironmentVariable("POWERSHARP_UPDATE_GOLDEN") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(goldenPath)!);
            File.WriteAllText(goldenPath, actual, new UTF8Encoding(false));
        }

        Assert.IsTrue(File.Exists(goldenPath), "Missing golden file " + goldenPath);
        Assert.AreEqual(File.ReadAllText(goldenPath, Encoding.UTF8).ReplaceLineEndings("\n"), actual, goldenName);
    }

    private static string GoldenPath(string fileName, [CallerFilePath] string testFile = "")
    {
        // The golden files live in the source tree (next to this file), so that updating them changes the repository, not the output folder.
        string source = Path.Combine(Path.GetDirectoryName(testFile)!, "Fixtures", "UnderstoodNamespaces", "Golden", fileName + ".golden");
        return Environment.GetEnvironmentVariable("POWERSHARP_UPDATE_GOLDEN") == "1" ? source : Path.Combine(AppContext.BaseDirectory, "Fixtures", "UnderstoodNamespaces", "Golden", fileName + ".golden");
    }

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("PowerSharp.slnx was not found above " + AppContext.BaseDirectory);
    }

    // The cells of the data rows of the first table under the heading that starts with the given text.
    private static List<string[]> TableRows(string spec, string headingStart)
    {
        int start = spec.IndexOf("\n" + headingStart, StringComparison.Ordinal);
        Assert.IsGreaterThanOrEqualTo(0, start, "Heading not found: " + headingStart);
        int end = spec.IndexOf("\n### ", start + 1, StringComparison.Ordinal);
        string section = spec[start..(end < 0 ? spec.Length : end)];
        List<string[]> rows = [];
        foreach (string line in section.Split('\n').Where(l => l.StartsWith('|')))
        {
            string[] cells = line.Trim().Trim('|').Split('|').Select(c => c.Trim()).ToArray();
            if (cells.Length >= 3 && !cells[0].StartsWith("---", StringComparison.Ordinal) && cells[0] is not ("Prefix" or "Vocabulary"))
            {
                rows.Add(cells);
            }
        }

        return rows;
    }

    // "pic, c, dgm" and "cx1–cx8" (an en dash) to the prefixes they name.
    private static IEnumerable<string> SpecPrefixes(string cell)
    {
        foreach (string item in cell.Split(',').Select(c => c.Trim()))
        {
            Match range = PrefixRange().Match(item);
            if (range.Success)
            {
                for (int i = int.Parse(range.Groups["from"].Value, CultureInfo.InvariantCulture); i <= int.Parse(range.Groups["to"].Value, CultureInfo.InvariantCulture); i++)
                {
                    yield return range.Groups["stem"].Value + i.ToString(CultureInfo.InvariantCulture);
                }
            }
            else
            {
                yield return item;
            }
        }
    }

    // "14, 16, 18" and "09–11" to chapter numbers.
    private static int[] SpecOwners(string cell)
    {
        List<int> owners = [];
        foreach (string item in cell.Split(',').Select(c => c.Trim()))
        {
            string[] ends = item.Split('–');
            int from = int.Parse(ends[0], CultureInfo.InvariantCulture);
            int to = int.Parse(ends[^1], CultureInfo.InvariantCulture);
            for (int chapter = from; chapter <= to; chapter++)
            {
                owners.Add(chapter);
            }
        }

        return [.. owners.Distinct()];
    }

    // "M1" and "M1–M4" to the first and last milestone.
    private static (int First, int Last) SpecMilestones(string cell)
    {
        string[] ends = cell.Split('–');
        return (int.Parse(ends[0].TrimStart('M'), CultureInfo.InvariantCulture), int.Parse(ends[^1].TrimStart('M'), CultureInfo.InvariantCulture));
    }

    [GeneratedRegex("^(?<stem>[a-z]+)(?<from>[0-9]+)–\\k<stem>(?<to>[0-9]+)$")]
    private static partial Regex PrefixRange();

    [GeneratedRegex("`(?<name>(?:https?://|urn:)[^`…\\s]+)`")]
    private static partial Regex BacktickedName();

    private sealed record CliOutput(int ExitCode, string Output, string Error);

    /// <summary>A repository in a temporary folder that holds the table.</summary>
    private sealed class FixtureTree : IDisposable
    {
        private FixtureTree(string root)
        {
            Root = root;
        }

        public string Root { get; }

        public static FixtureTree Create(string? table = null)
        {
            string root = Path.Combine(Path.GetTempPath(), "powersharp-understood-tests", Guid.NewGuid().ToString("N"));
            var tree = new FixtureTree(root);
            tree.Write("PowerSharp.slnx", "<Solution />\n");
            tree.Write(TablePath, table ?? File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "UnderstoodNamespaces", "input.json")));
            return tree;
        }

        public CliOutput Run(params string[] args)
        {
            using var output = new StringWriter { NewLine = "\n" };
            using var error = new StringWriter { NewLine = "\n" };
            int exitCode = UnderstoodNamespacesGenerator.Run(["--root", Root, .. args], output, error);
            return new CliOutput(exitCode, output.ToString(), error.ToString());
        }

        public string Read(string relative)
        {
            return File.ReadAllText(Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar)), Encoding.UTF8);
        }

        public void Write(string relative, string content)
        {
            string path = Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content, new UTF8Encoding(false));
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (IOException)
            {
                // Best effort: a locked temp folder must not fail the test.
            }
        }
    }
}
