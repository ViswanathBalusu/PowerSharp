using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.CodeGen;

namespace PowerSharp.Tools.Tests;

/// <summary>
/// Tests of tools/CodeGen/Limits.cs (T05.02.01 and T05.02.02, FR-DIA-130, FR-DIA-131, FR-DIA-135, FR-DIA-136, SR-DIA-007): the generated <c>ResourceLimits</c> members, presets and
/// <c>LimitIds</c> compared with golden files for a fixture catalog, idempotence, the <c>--check</c> mode, the rules that an invalid
/// catalog breaks, and that the committed catalog agrees with the limit tables of spec chapter 05 and the committed files with a
/// regeneration. Set <c>POWERSHARP_UPDATE_GOLDEN=1</c> to rewrite the golden files from the current output.
/// </summary>
[TestClass]
public sealed partial class LimitsGeneratorTests
{
    private const string LimitsPath = "src/PowerSharp.Primitives/Limits/ResourceLimits.g.cs";
    private const string IdsPath = "src/PowerSharp.Primitives/Limits/LimitIds.g.cs";
    private const string PresetsPath = "src/PowerSharp.Primitives/Limits/ResourceLimits.Presets.g.cs";

    private static readonly string[] s_goldenFiles = [LimitsPath, IdsPath, PresetsPath];

    private static readonly string[] s_clampThenFail = ["Clamp", "Fail"];

    private static readonly string[] s_clamp = ["Clamp"];

    [TestMethod]
    public void Generate_FixtureCatalog_MatchesTheGoldenFiles()
    {
        using var tree = FixtureTree.Create();

        CliOutput result = tree.Run();

        Assert.AreEqual(0, result.ExitCode, result.Error);
        StringAssert.Contains(result.Output, "12 limits");
        bool update = Environment.GetEnvironmentVariable("POWERSHARP_UPDATE_GOLDEN") == "1";
        foreach (string relative in s_goldenFiles)
        {
            string actual = tree.Read(relative);
            string goldenPath = GoldenPath(Path.GetFileName(relative));
            if (update)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(goldenPath)!);
                File.WriteAllText(goldenPath, actual, new UTF8Encoding(false));
            }

            Assert.IsTrue(File.Exists(goldenPath), "Missing golden file " + goldenPath);
            Assert.AreEqual(File.ReadAllText(goldenPath, Encoding.UTF8).ReplaceLineEndings("\n"), actual, relative);
        }
    }

    [TestMethod]
    public void Generate_FixtureCatalog_UsesLfLineEndsAndNoByteOrderMark()
    {
        using var tree = FixtureTree.Create();
        Assert.AreEqual(0, tree.Run().ExitCode);

        foreach (string relative in s_goldenFiles)
        {
            byte[] bytes = File.ReadAllBytes(Path.Combine(tree.Root, relative.Replace('/', Path.DirectorySeparatorChar)));

            Assert.IsFalse(bytes.Contains((byte)'\r'), relative + " has a CR.");
            Assert.AreNotEqual(0xEF, bytes[0], relative + " starts with a byte order mark.");
        }
    }

    [TestMethod]
    public void Generate_Twice_GivesTheSameFiles()
    {
        using var tree = FixtureTree.Create();
        Assert.AreEqual(0, tree.Run().ExitCode);
        string[] first = [.. s_goldenFiles.Select(tree.Read)];

        Assert.AreEqual(0, tree.Run().ExitCode);

        CollectionAssert.AreEqual(first, s_goldenFiles.Select(tree.Read).ToArray());
    }

    [TestMethod]
    public void Check_AfterGenerate_Succeeds()
    {
        using var tree = FixtureTree.Create();
        Assert.AreEqual(0, tree.Run().ExitCode);

        CliOutput result = tree.Run("--check");

        Assert.AreEqual(0, result.ExitCode, result.Error);
        StringAssert.Contains(result.Output, "up to date");
    }

    [TestMethod]
    public void Check_WithAChangedFile_FailsAndWritesNothing()
    {
        using var tree = FixtureTree.Create();
        Assert.AreEqual(0, tree.Run().ExitCode);
        string stale = tree.Read(LimitsPath).Replace("2_147_483_648L", "1L", StringComparison.Ordinal);
        tree.Write(LimitsPath, stale);

        CliOutput result = tree.Run("--check");

        Assert.AreEqual(1, result.ExitCode);
        StringAssert.Contains(result.Error, "ResourceLimits.g.cs differs from a regeneration");
        Assert.AreEqual(stale, tree.Read(LimitsPath), "--check must not write.");
    }

    [TestMethod]
    public void Check_WithAMissingFile_Fails()
    {
        using var tree = FixtureTree.Create();

        CliOutput result = tree.Run("--check");

        Assert.AreEqual(1, result.ExitCode);
        StringAssert.Contains(result.Error, "LimitIds.g.cs differs from a regeneration");
        Assert.IsFalse(File.Exists(Path.Combine(tree.Root, "src", "PowerSharp.Primitives", "Limits", "LimitIds.g.cs")));
    }

    [TestMethod]
    public void Check_AcceptsCrLfLineEndsInTheCommittedFiles()
    {
        using var tree = FixtureTree.Create();
        Assert.AreEqual(0, tree.Run().ExitCode);
        foreach (string relative in s_goldenFiles)
        {
            tree.Write(relative, tree.Read(relative).ReplaceLineEndings("\r\n"));
        }

        Assert.AreEqual(0, tree.Run("--check").ExitCode);
    }

    [TestMethod]
    public void Run_UnknownArgument_IsAUsageError()
    {
        using var tree = FixtureTree.Create();

        CliOutput result = tree.Run("--frobnicate");

        Assert.AreEqual(2, result.ExitCode);
        StringAssert.Contains(result.Error, "Unknown or incomplete argument: --frobnicate");
    }

    [TestMethod]
    public void Run_MissingCatalog_IsAnInputError()
    {
        using var tree = FixtureTree.Create();
        File.Delete(Path.Combine(tree.Root, "eng", "limits", "limits.json"));

        CliOutput result = tree.Run();

        Assert.AreEqual(2, result.ExitCode);
        StringAssert.Contains(result.Error, "does not exist");
    }

    [TestMethod]
    public void Parse_FixtureCatalog_ReadsTheValuesInBaseUnits()
    {
        var catalog = LimitCatalog.Parse(File.ReadAllText(FixturePath("limits.input.json")));

        var byName = catalog.Limits.ToDictionary(l => l.Name, StringComparer.Ordinal);
        Assert.AreEqual(12, catalog.Limits.Count);
        Assert.AreEqual(8d * 1024 * 1024 * 1024, byName["MaxTotalUncompressedBytes"].Server!.Number);
        Assert.AreEqual(10_000.5, byName["MaxCompressionRatio"].TrustedDesktop!.Number);
        Assert.AreEqual(10_000_000d, byName["MaxMetafileRecords"].Server!.Number);
        Assert.AreEqual(60_000d, byName["MaxDuration"].Untrusted!.Number);
        Assert.IsNull(byName["MaxDuration"].Server);
        Assert.AreEqual(250d, byName["MaxShortDuration"].Untrusted!.Number);
        Assert.AreEqual(2000d, byName["MaxShortDuration"].TrustedDesktop!.Number);
        Assert.AreEqual("MaxSlides", byName["MaxPerSlideOutputs"].DerivedFrom);
        CollectionAssert.AreEqual(s_clampThenFail, byName["MaxImagePixels"].Actions.ToArray());
        CollectionAssert.AreEqual(s_clamp, byName["MaxRasterIslandPixels"].Actions.ToArray());
    }

    [TestMethod]
    [DataRow("\"name\": \"MaxXmlDepth\"", "\"name\": \"MaxSlides\"", "listed twice", DisplayName = "Duplicate name")]
    [DataRow("\"name\": \"MaxXmlDepth\"", "\"name\": \"maxXmlDepth\"", "is not a limit name", DisplayName = "Name starts in lower case")]
    [DataRow("\"unit\": \"levels\",", "\"unit\": \"levels\", \"extra\": 1,", "unknown key 'extra'", DisplayName = "Unknown key")]
    [DataRow("\"version\": 1", "\"version\": 2", "\"version\": 1", DisplayName = "Version")]
    [DataRow("\"type\": \"int\"", "\"type\": \"short\"", "must be int, long, double or duration", DisplayName = "Unknown type")]
    [DataRow("The deepest nesting of XML elements.", "The deepest nesting of XML elements", "ends with a period", DisplayName = "Description without period")]
    [DataRow("\"untrusted\": 128", "\"untrusted\": 0", "must be positive", DisplayName = "Zero value")]
    [DataRow("\"untrusted\": 128", "\"untrusted\": -5", "must be positive", DisplayName = "Negative value")]
    [DataRow("\"untrusted\": 128", "\"untrusted\": 1.5", "must be an integer", DisplayName = "Fraction in an integer limit")]
    [DataRow("\"untrusted\": 128", "\"untrusted\": null", "only a duration can have no limit", DisplayName = "Null in a count")]
    [DataRow("\"trustedDesktop\": 1024", "\"trustedDesktop\": 4294967296", "does not fit an int", DisplayName = "Int overflow")]
    [DataRow("\"untrusted\": 128", "\"untrusted\": 512", "untrusted value must not exceed the server value", DisplayName = "Untrusted above Server")]
    [DataRow("\"server\": 256,", "\"server\": 2048,", "server value must not exceed the trustedDesktop value", DisplayName = "Server above TrustedDesktop")]
    [DataRow("\"untrusted\": \"1 GiB\"", "\"untrusted\": \"1 GB\"", "is not an integer with an optional unit", DisplayName = "Unknown unit")]
    [DataRow("\"untrusted\": \"1 GiB\"", "\"untrusted\": \"1 s\"", "belongs to durations", DisplayName = "Seconds on a long")]
    [DataRow("\"untrusted\": \"60 s\"", "\"untrusted\": \"60\"", "belongs to durations", DisplayName = "Duration string without unit")]
    [DataRow("\"untrusted\": \"1 GiB\"", "\"untrusted\": true", "must be a number, a string or null", DisplayName = "Boolean value")]
    [DataRow("\"actions\": [\"Clamp\", \"Fail\"]", "\"actions\": [\"Fail\"]", "'Clamp' is not one of the allowed actions", DisplayName = "Default action not allowed")]
    [DataRow("\"actions\": [\"Clamp\", \"Fail\"]", "\"actions\": [\"Clamp\", \"Clamp\"]", "at most once", DisplayName = "Repeated action")]
    [DataRow("\"actions\": [\"Clamp\", \"Fail\"]", "\"actions\": []", "at least one action", DisplayName = "No action")]
    [DataRow("\"actions\": [\"Clamp\", \"Fail\"]", "\"actions\": [\"Ignore\"]", "at most once", DisplayName = "Unknown action")]
    [DataRow("\"owner\": 34,", "\"owner\": 42,", "owner must be a chapter number", DisplayName = "Owner out of range")]
    [DataRow("\"enforcedIn\": [14, 25]", "\"enforcedIn\": []", "needs an enforcing chapter", DisplayName = "No enforcing chapter")]
    [DataRow("\"enforcedIn\": [14, 25]", "\"enforcedIn\": [14, 14]", "distinct chapter numbers", DisplayName = "Repeated chapter")]
    [DataRow("\"derivedFrom\": \"MaxSlides\"", "\"derivedFrom\": \"MaxNothing\"", "must name another limit", DisplayName = "Unknown derivedFrom")]
    [DataRow("\"derivedFrom\": \"MaxSlides\"", "\"derivedFrom\": \"MaxPerSlideOutputs\"", "must name another limit", DisplayName = "Self derivedFrom")]
    [DataRow("\"derivedFrom\": \"MaxSlides\"", "\"derivedFrom\": \"MaxDuration\"", "of the same type", DisplayName = "derivedFrom of another type")]
    [DataRow("\"derivedFrom\": \"MaxSlides\"", "\"derivedFrom\": \"MaxSlides\", \"server\": 5", "has no preset values", DisplayName = "Derived limit with a value")]
    [DataRow("\"server\": \"512 MiB\",\n      \"trustedDesktop\": \"2 GiB\"", "\"server\": \"3 GiB\",\n      \"trustedDesktop\": \"3 GiB\"", "MaxXmlPartBytes must not exceed the server value of MaxEntryUncompressedBytes", DisplayName = "XML part above entry (FR-DIA-133)")]
    [DataRow("\"server\": \"2 GiB\",\n      \"trustedDesktop\": \"8 GiB\"", "\"server\": \"16 GiB\",\n      \"trustedDesktop\": \"16 GiB\"", "MaxEntryUncompressedBytes must not exceed the server value of MaxTotalUncompressedBytes", DisplayName = "Entry above total (FR-DIA-133)")]
    [DataRow("\"untrusted\": 100,", "\"untrusted\": 0.5,", "MaxCompressionRatio must be at least 1", DisplayName = "Ratio below 1 (FR-DIA-133)")]
    public void Run_InvalidCatalog_IsAnInputErrorNamingTheProblem(string find, string replace, string expected)
    {
        string text = File.ReadAllText(FixturePath("limits.input.json")).ReplaceLineEndings("\n");
        Assert.IsTrue(text.Contains(find, StringComparison.Ordinal), "The fixture does not contain: " + find);
        using var tree = FixtureTree.Create(text.Replace(find, replace, StringComparison.Ordinal));

        CliOutput result = tree.Run();

        Assert.AreEqual(2, result.ExitCode, result.Output);
        StringAssert.Contains(result.Error, expected);
        Assert.IsFalse(File.Exists(Path.Combine(tree.Root, LimitsPath.Replace('/', Path.DirectorySeparatorChar))), "Nothing may be written for an invalid catalog.");
    }

    [TestMethod]
    [DataRow("{", "not valid JSON")]
    [DataRow("[]", "must be a JSON object")]
    [DataRow("{\"version\": 1, \"limits\": []}", "lists no limit")]
    [DataRow("{\"version\": 1, \"limits\": {}}", "needs a \"limits\" array")]
    public void Run_BrokenDocument_IsAnInputError(string text, string expected)
    {
        using var tree = FixtureTree.Create(text);

        CliOutput result = tree.Run();

        Assert.AreEqual(2, result.ExitCode, result.Output);
        StringAssert.Contains(result.Error, expected);
    }

    [TestMethod]
    public void Run_CatalogWithoutTheLimitsOfFrDia133_IsAnInputError()
    {
        string text = """
            {"version": 1, "limits": [
              {"name": "MaxSlides", "type": "long", "unit": "slides", "description": "The most slides.", "untrusted": 1, "server": 2, "trustedDesktop": 3, "actions": ["Fail"], "defaultAction": "Fail", "owner": 5, "enforcedIn": [7]}
            ]}
            """;
        using var tree = FixtureTree.Create(text);

        CliOutput result = tree.Run();

        Assert.AreEqual(2, result.ExitCode, result.Output);
        StringAssert.Contains(result.Error, "must list MaxEntryUncompressedBytes and MaxTotalUncompressedBytes");
    }

    [TestMethod]
    public void CommittedCatalog_IsValidAndListsEveryLimitOfSection81()
    {
        var catalog = LimitCatalog.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), "eng", "limits", "limits.json")));

        Assert.IsNotEmpty(catalog.Limits); // CommittedCatalog_AgreesWithTheLimitTablesOfSpecChapter05 checks the number.
        foreach (string chapter in new[] { "MaxLayoutsPerMaster", "MaxScriptFontsPerCollection", "MaxPreservedBytesPerPart", "MaxMergeSources", "MaxPerSlideOutputs", "MaxDuration", "MemoryBudgetBytes" })
        {
            Assert.IsTrue(catalog.Limits.Any(l => l.Name == chapter), chapter + " is missing from the committed catalog.");
        }
    }

    [TestMethod]
    public void CommittedCatalog_AgreesWithTheLimitTablesOfSpecChapter05()
    {
        string root = RepositoryRoot();
        var catalog = LimitCatalog.Parse(File.ReadAllText(Path.Combine(root, "eng", "limits", "limits.json")));
        string spec = File.ReadAllText(Path.Combine(root, "docs", "spec", "05-diagnostics-limits-resources.md")).ReplaceLineEndings("\n");
        int start = spec.IndexOf("### 8.1 Limit catalog", StringComparison.Ordinal);
        int end = spec.IndexOf("### 8.2 ", StringComparison.Ordinal);
        Assert.IsTrue(start >= 0 && end > start, "Section 8.1 of the spec was not found.");

        var rows = new List<(string Name, string[] Cells, bool Owner)>();
        bool ownerTable = false;
        foreach (string line in spec[start..end].Split('\n'))
        {
            if (line.StartsWith("| Limit |", StringComparison.Ordinal))
            {
                ownerTable = line.EndsWith("| Owner |", StringComparison.Ordinal);
            }
            else if (line.StartsWith("| Max", StringComparison.Ordinal) || line.StartsWith("| SmartArtMax", StringComparison.Ordinal) || line.StartsWith("| MathMax", StringComparison.Ordinal) || line.StartsWith("| MemoryBudgetBytes", StringComparison.Ordinal))
            {
                string[] cells = [.. line.Trim().Trim('|').Split('|').Select(c => c.Trim())];
                rows.Add((cells[0], cells, ownerTable));
            }
        }

        Assert.AreEqual(catalog.Limits.Count, rows.Count, "The catalog and the spec tables list a different number of limits.");
        for (int i = 0; i < rows.Count; i++)
        {
            LimitDefinition limit = catalog.Limits[i];
            (string name, string[] cells, bool owner) = rows[i];
            Assert.AreEqual(name, limit.Name, "Catalog order differs from the spec tables at row " + i.ToString(CultureInfo.InvariantCulture));
            if (cells[2].StartsWith("equals ", StringComparison.Ordinal))
            {
                Assert.AreEqual("MaxSlides", limit.DerivedFrom, name);
            }
            else
            {
                Assert.AreEqual(SpecNumber(cells[2]), limit.Untrusted?.Number, name + " Untrusted");
                Assert.AreEqual(SpecNumber(cells[3]), limit.Server?.Number, name + " Server");
                Assert.AreEqual(SpecNumber(cells[4]), limit.TrustedDesktop?.Number, name + " TrustedDesktop");
            }

            CollectionAssert.AreEqual(cells[5].Split('/'), limit.Actions.ToArray(), name + " actions");
            int[] chapters = [.. ChapterNumber().Matches(cells[6]).Select(m => int.Parse(m.Value, CultureInfo.InvariantCulture))];
            if (owner)
            {
                Assert.AreEqual(chapters[0], limit.Owner, name + " owner");
                CollectionAssert.AreEquivalent(chapters, limit.EnforcedIn.ToArray(), name + " chapters");
            }
            else
            {
                CollectionAssert.AreEquivalent(chapters, limit.EnforcedIn.ToArray(), name + " enforced in");
            }
        }
    }

    [TestMethod]
    public void CommittedFiles_AreWhatTheToolGeneratesFromTheCommittedCatalog()
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };

        int exitCode = LimitsGenerator.Run(["--check", "--root", RepositoryRoot()], output, error);

        Assert.AreEqual(0, exitCode, error.ToString());
        int count = LimitCatalog.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), "eng", "limits", "limits.json"))).Limits.Count;
        StringAssert.Contains(output.ToString(), count.ToString(CultureInfo.InvariantCulture) + " limits");
    }

    // The numbers of the spec tables: "2,048", "256 MiB", "4 Mi", "1 M", "60 s" (seconds become milliseconds), "none".
    private static double? SpecNumber(string cell)
    {
        if (cell == "none")
        {
            return null;
        }

        Match match = SpecQuantity().Match(cell);
        Assert.IsTrue(match.Success, "Unexpected cell: " + cell);
        double number = double.Parse(match.Groups["n"].Value.Replace(",", string.Empty, StringComparison.Ordinal), CultureInfo.InvariantCulture);
        return number * match.Groups["u"].Value switch
        {
            "Ki" or "KiB" => 1024d,
            "Mi" or "MiB" => 1024d * 1024,
            "Gi" or "GiB" => 1024d * 1024 * 1024,
            "M" => 1_000_000d,
            "s" => 1000d,
            _ => 1d,
        };
    }

    [GeneratedRegex(@"^(?<n>[0-9][0-9,]*)(?: (?<u>KiB|MiB|GiB|Ki|Mi|Gi|M|s))?$")]
    private static partial Regex SpecQuantity();

    [GeneratedRegex("[0-9]+")]
    private static partial Regex ChapterNumber();

    private static string FixturePath(string name)
    {
        return Path.Combine(AppContext.BaseDirectory, "Fixtures", "Limits", name);
    }

    private static string GoldenPath(string fileName, [CallerFilePath] string testFile = "")
    {
        // The golden files live in the source tree (next to this file), so that updating them changes the repository, not the output folder.
        string source = Path.Combine(Path.GetDirectoryName(testFile)!, "Fixtures", "Limits", "Golden", fileName + ".golden");
        return Environment.GetEnvironmentVariable("POWERSHARP_UPDATE_GOLDEN") == "1" ? source : Path.Combine(AppContext.BaseDirectory, "Fixtures", "Limits", "Golden", fileName + ".golden");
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

    private sealed record CliOutput(int ExitCode, string Output, string Error);

    /// <summary>A repository in a temporary folder that holds the catalog.</summary>
    private sealed class FixtureTree : IDisposable
    {
        private FixtureTree(string root)
        {
            Root = root;
        }

        public string Root { get; }

        public static FixtureTree Create(string? catalog = null)
        {
            string root = Path.Combine(Path.GetTempPath(), "powersharp-limits-tests", Guid.NewGuid().ToString("N"));
            var tree = new FixtureTree(root);
            tree.Write("PowerSharp.slnx", "<Solution />\n");
            tree.Write("eng/limits/limits.json", catalog ?? File.ReadAllText(FixturePath("limits.input.json")));
            return tree;
        }

        public CliOutput Run(params string[] args)
        {
            using var output = new StringWriter { NewLine = "\n" };
            using var error = new StringWriter { NewLine = "\n" };
            int exitCode = LimitsGenerator.Run(["--root", Root, .. args], output, error);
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
