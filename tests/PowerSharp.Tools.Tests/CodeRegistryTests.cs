using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using PowerSharp.CodeRegistry;

namespace PowerSharp.Tools.Tests;

/// <summary>
/// Tests of tools/CodeRegistry (T05.01.05, FR-DIA-083 to FR-DIA-085, SR-DIA-002, SR-DIA-004): the canonical registry, the
/// descriptor classes, the human catalog and the agent catalog, generated from a fixture registry and compared with golden
/// files, idempotence, the <c>--check</c> mode, and that the committed files are what the tool produces from the committed
/// registry. Set <c>POWERSHARP_UPDATE_GOLDEN=1</c> to rewrite the golden files from the current output.
/// </summary>
[TestClass]
public sealed class CodeRegistryTests
{
    private const string FixtureVersion = "1.2.3";

    private static readonly string[] s_catalogKeys = ["code", "name", "kind", "chapter", "severity", "category", "message", "remediation", "status", "helpUrl"];

    private static readonly string[] s_goldenFiles =
    [
        "eng/diagnostics/registry.json",
        "src/PowerSharp.Primitives/Diagnostics/DiagnosticDescriptors.g.cs",
        "src/PowerSharp/Diagnostics/DiagnosticDescriptors.g.cs",
        "docs/reference/codes.md",
        "src/PowerSharp/Agent/Catalog/codes.json",
    ];

    [TestMethod]
    public void Generate_FixtureRegistry_MatchesTheGoldenFiles()
    {
        using var tree = FixtureTree.Create();

        CliOutput result = tree.Run();

        Assert.AreEqual(0, result.ExitCode, result.Error);
        bool update = Environment.GetEnvironmentVariable("POWERSHARP_UPDATE_GOLDEN") == "1";
        foreach (string relative in s_goldenFiles)
        {
            string actual = tree.Read(relative);
            string goldenPath = GoldenPath(relative);
            if (update)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(goldenPath)!);
                File.WriteAllText(goldenPath, actual, new UTF8Encoding(false));
            }

            Assert.IsTrue(File.Exists(goldenPath), "Missing golden file " + goldenPath);
            Assert.AreEqual(File.ReadAllText(goldenPath, Encoding.UTF8).Replace("\r\n", "\n", StringComparison.Ordinal), actual, relative);
        }
    }

    [TestMethod]
    public void Generate_FixtureRegistry_WritesDescriptorsOnlyForAssembliesThatSeePrimitivesAndHaveCodes()
    {
        using var tree = FixtureTree.Create();

        CliOutput result = tree.Run();

        Assert.AreEqual(0, result.ExitCode, result.Error);
        string[] expectedFiles = ["src/PowerSharp.Primitives/Diagnostics/DiagnosticDescriptors.g.cs", "src/PowerSharp/Diagnostics/DiagnosticDescriptors.g.cs"];
        CollectionAssert.AreEqual(expectedFiles, RepositoryProbe.FindDescriptorFiles(tree.Root).ToArray());
        StringAssert.Contains(result.Output, "no descriptors for PowerSharp.Compat.AsposeSlides");
        StringAssert.Contains(result.Output, "no descriptors for PowerSharp.Generators");
        Assert.IsFalse(result.Output.Contains("no descriptors for PowerSharp.Primitives", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Generate_Twice_ChangesNothing()
    {
        using var tree = FixtureTree.Create();
        Assert.AreEqual(0, tree.Run().ExitCode);
        Dictionary<string, (string Text, DateTime Written)> first = tree.Snapshot();

        CliOutput second = tree.Run();

        Assert.AreEqual(0, second.ExitCode, second.Error);
        StringAssert.Contains(second.Output, "0 files changed");
        Assert.IsFalse(second.Output.Contains("wrote ", StringComparison.Ordinal), second.Output);
        Dictionary<string, (string Text, DateTime Written)> after = tree.Snapshot();
        CollectionAssert.AreEquivalent(first.Keys.ToArray(), after.Keys.ToArray());
        foreach (KeyValuePair<string, (string Text, DateTime Written)> pair in first)
        {
            Assert.AreEqual(pair.Value.Text, after[pair.Key].Text, pair.Key);
            Assert.AreEqual(pair.Value.Written, after[pair.Key].Written, pair.Key + " was rewritten although its content did not change.");
        }
    }

    [TestMethod]
    public void Check_AfterGenerate_Succeeds()
    {
        using var tree = FixtureTree.Create();
        Assert.AreEqual(0, tree.Run().ExitCode);

        CliOutput check = tree.Run("--check");

        Assert.AreEqual(0, check.ExitCode, check.Error);
        StringAssert.Contains(check.Output, "up to date");
    }

    [TestMethod]
    public void Check_BeforeGenerate_FailsListsTheStaleFilesAndWritesNothing()
    {
        using var tree = FixtureTree.Create();
        string registryBefore = tree.Read("eng/diagnostics/registry.json");

        CliOutput check = tree.Run("--check");

        Assert.AreEqual(1, check.ExitCode);
        foreach (string relative in new[] { "eng/diagnostics/registry.json", "docs/reference/codes.md", "src/PowerSharp/Agent/Catalog/codes.json", "src/PowerSharp/Diagnostics/DiagnosticDescriptors.g.cs", "src/PowerSharp.Primitives/Diagnostics/DiagnosticDescriptors.g.cs" })
        {
            StringAssert.Contains(check.Error, relative);
        }

        Assert.AreEqual(registryBefore, tree.Read("eng/diagnostics/registry.json"));
        Assert.IsFalse(File.Exists(Path.Combine(tree.Root, "docs", "reference", "codes.md")));
    }

    [TestMethod]
    [DataRow("src/PowerSharp.Primitives/Diagnostics/DiagnosticDescriptors.g.cs")]
    [DataRow("docs/reference/codes.md")]
    [DataRow("src/PowerSharp/Agent/Catalog/codes.json")]
    [DataRow("eng/diagnostics/registry.json")]
    public void Check_AfterEditingAGeneratedFile_FailsAndGenerateRestoresIt(string relative)
    {
        using var tree = FixtureTree.Create();
        Assert.AreEqual(0, tree.Run().ExitCode);
        string original = tree.Read(relative);
        tree.Write(relative, original + "\n");

        CliOutput check = tree.Run("--check");

        Assert.AreEqual(1, check.ExitCode);
        StringAssert.Contains(check.Error, relative);
        Assert.AreEqual(0, tree.Run().ExitCode);
        Assert.AreEqual(original, tree.Read(relative));
        Assert.AreEqual(0, tree.Run("--check").ExitCode);
    }

    [TestMethod]
    public void Check_ChangedRegistry_MakesTheGeneratedFilesStale()
    {
        using var tree = FixtureTree.Create();
        Assert.AreEqual(0, tree.Run().ExitCode);
        string registry = tree.Read("eng/diagnostics/registry.json");
        tree.Write("eng/diagnostics/registry.json", registry.Replace("Serialize all mutations on one thread.", "Serialize mutations.", StringComparison.Ordinal));

        CliOutput check = tree.Run("--check");

        Assert.AreEqual(1, check.ExitCode);
        StringAssert.Contains(check.Error, "docs/reference/codes.md");
        StringAssert.Contains(check.Error, "src/PowerSharp/Agent/Catalog/codes.json");
        Assert.IsFalse(check.Error.Contains("DiagnosticDescriptors", StringComparison.Ordinal), "A remediation text is not part of a descriptor.");
    }

    [TestMethod]
    public void Generate_DescriptorFileOfAnAssemblyWithoutCodes_IsRemovedAndCheckedFor()
    {
        using var tree = FixtureTree.Create();
        Assert.AreEqual(0, tree.Run().ExitCode);
        string leftover = "src/PowerSharp.Rendering/Diagnostics/DiagnosticDescriptors.g.cs";
        tree.Write(leftover, "// old\n");

        CliOutput check = tree.Run("--check");
        Assert.AreEqual(1, check.ExitCode);
        StringAssert.Contains(check.Error, leftover);
        Assert.IsTrue(File.Exists(Path.Combine(tree.Root, leftover.Replace('/', Path.DirectorySeparatorChar))));

        CliOutput generate = tree.Run();
        Assert.AreEqual(0, generate.ExitCode, generate.Error);
        StringAssert.Contains(generate.Output, "removed " + leftover);
        Assert.IsFalse(File.Exists(Path.Combine(tree.Root, leftover.Replace('/', Path.DirectorySeparatorChar))));
    }

    [TestMethod]
    public void Registry_Canonicalize_SortsBlocksAndCodesAndIsIdempotent()
    {
        string input = File.ReadAllText(FixturePath("registry.input.json"));

        string canonical = RegistryFile.Parse(input).ToCanonicalJson();
        string again = RegistryFile.Parse(canonical).ToCanonicalJson();

        Assert.AreEqual(canonical, again);
        Assert.IsFalse(canonical.Contains('\r', StringComparison.Ordinal));
        Assert.EndsWith("}\n", canonical, StringComparison.Ordinal);
        using var document = JsonDocument.Parse(canonical);
        string[] codes = [.. document.RootElement.GetProperty("codes").EnumerateArray().Select(c => c.GetProperty("code").GetString()!)];
        CollectionAssert.AreEqual(codes.Order(StringComparer.Ordinal).ToArray(), codes);
        Assert.AreEqual("PS0101", codes[0]);
        Assert.AreEqual("PSL3801", codes[^1]);
        string[] blocks = [.. document.RootElement.GetProperty("blocks").EnumerateObject().Select(b => b.Name)];
        string[] expectedBlocks = ["01", "05", "37", "38", "99"];
        CollectionAssert.AreEqual(expectedBlocks, blocks);
        string[] topLevel = [.. document.RootElement.EnumerateObject().Select(p => p.Name)];
        string[] expectedTopLevel = ["$schema", "schemaVersion", "blocks", "codes"];
        CollectionAssert.AreEqual(expectedTopLevel, topLevel);
    }

    [TestMethod]
    public void Registry_Canonicalize_UsesTheFixedKeyOrderAndTwoSpaceIndentation()
    {
        string canonical = RegistryFile.Parse(File.ReadAllText(FixturePath("registry.input.json"))).ToCanonicalJson();

        StringAssert.Contains(canonical, "    \"01\": {\n      \"chapter\": 1,\n      \"assemblies\": [\n        \"PowerSharp\",\n        \"PowerSharp.Primitives\"\n      ]\n    },");
        StringAssert.Contains(canonical, "    \"99\": {\n      \"chapter\": null,\n      \"assemblies\": []\n    }");
        int code = canonical.IndexOf("\"code\": \"PS0501\"", StringComparison.Ordinal);
        string[] keys = ["\"code\"", "\"name\"", "\"kind\"", "\"chapter\"", "\"severity\"", "\"category\"", "\"message\"", "\"remediation\"", "\"status\"", "\"since\"", "\"requirements\""];
        int previous = code - 1;
        foreach (string key in keys)
        {
            int at = canonical.IndexOf(key, previous + 1, StringComparison.Ordinal);
            Assert.IsGreaterThan(previous, at, key);
            previous = at;
        }

        StringAssert.Contains(canonical, "\"message\": \"The sink threw; it was disabled for the rest of the operation \\\"\\\\ {{braces}} × 1×1.\"");
        StringAssert.Contains(canonical, "\"retiredIn\": \"1.1.0\"");
    }

    [TestMethod]
    public void Registry_CommittedFile_IsCanonical()
    {
        string text = File.ReadAllText(Path.Combine(RepositoryRoot(), "eng", "diagnostics", "registry.json"), Encoding.UTF8);

        Assert.AreEqual(text, RegistryFile.Parse(text).ToCanonicalJson());
    }

    [TestMethod]
    public void Generate_CommittedRegistry_ProducesTheCommittedFiles()
    {
        string root = RepositoryRoot();
        var registry = RegistryFile.Parse(File.ReadAllText(Path.Combine(root, "eng", "diagnostics", "registry.json"), Encoding.UTF8));

        IReadOnlyList<GeneratedFile> files = RegistryGenerator.Generate(registry, RepositoryProbe.ReadSettings(root));

        Assert.IsGreaterThanOrEqualTo(4, files.Count);
        foreach (GeneratedFile file in files)
        {
            string path = Path.Combine(root, file.Path.Replace('/', Path.DirectorySeparatorChar));
            Assert.IsTrue(File.Exists(path), file.Path + " is missing; run 'dotnet run tools/CodeRegistry/CodeRegistry.cs -- generate'.");
            Assert.AreEqual(file.Content, File.ReadAllText(path, Encoding.UTF8), file.Path + " is stale; run 'dotnet run tools/CodeRegistry/CodeRegistry.cs -- generate'.");
        }

        CollectionAssert.AreEqual(
            files.Select(f => f.Path).Where(p => p.EndsWith("DiagnosticDescriptors.g.cs", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToArray(),
            RepositoryProbe.FindDescriptorFiles(root).ToArray(),
            "A descriptor file exists that the registry's block table no longer assigns.");
    }

    [TestMethod]
    public void Descriptors_AreAsciiAndDeclareTheSpecShape()
    {
        using var tree = FixtureTree.Create();
        Assert.AreEqual(0, tree.Run().ExitCode);

        string primitives = tree.Read("src/PowerSharp.Primitives/Diagnostics/DiagnosticDescriptors.g.cs");
        string powerSharp = tree.Read("src/PowerSharp/Diagnostics/DiagnosticDescriptors.g.cs");

        Assert.IsTrue(primitives.All(c => c < 128) && powerSharp.All(c => c < 128), "Generated C# must be ASCII.");
        StringAssert.StartsWith(primitives, "// <auto-generated/>\n");
        StringAssert.Contains(primitives, "namespace PowerSharp.Primitives.Diagnostics;\n");
        StringAssert.Contains(primitives, "internal static partial class DiagnosticDescriptors\n");
        StringAssert.Contains(primitives, "public static DiagnosticDescriptor ConcurrentMutation => field ?? Publish(ref field, new DiagnosticDescriptor(");
        StringAssert.Contains(primitives, "DiagnosticCode.Parse(\"PS0101\")");
        StringAssert.Contains(primitives, "DiagnosticSeverity.Error,\n        DiagnosticCategory.KnownIssue,");
        StringAssert.Contains(primitives, "\"ps0101\"));");
        StringAssert.Contains(powerSharp, "namespace PowerSharp.Diagnostics;\n");
        StringAssert.Contains(powerSharp, "using PowerSharp.Primitives.Diagnostics;\n");
        Assert.IsFalse(primitives.Contains("using PowerSharp.Primitives.Diagnostics;", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Descriptors_ContainOnlyTheDiagnosticsOfTheBlocksOfTheAssembly()
    {
        using var tree = FixtureTree.Create();
        Assert.AreEqual(0, tree.Run().ExitCode);

        string primitives = tree.Read("src/PowerSharp.Primitives/Diagnostics/DiagnosticDescriptors.g.cs");
        string powerSharp = tree.Read("src/PowerSharp/Diagnostics/DiagnosticDescriptors.g.cs");

        // Blocks 01 and 05 belong to Primitives, blocks 01 and 38 to PowerSharp; PSA and PSL codes have no descriptor.
        string[] primitivesCodes = ["PS0101", "PS0501", "PS0503"];
        string[] powerSharpCodes = ["PS0101", "PS3801"];
        CollectionAssert.AreEqual(primitivesCodes, CodesIn(primitives));
        CollectionAssert.AreEqual(powerSharpCodes, CodesIn(powerSharp));
        Assert.IsFalse(powerSharp.Contains("PSA3801", StringComparison.Ordinal) || powerSharp.Contains("PSL3801", StringComparison.Ordinal));
        Assert.IsFalse(powerSharp.Contains("PS3701", StringComparison.Ordinal), "The block of chapter 37 belongs to an assembly that does not exist.");
    }

    [TestMethod]
    public void Descriptors_RetiredCode_IsObsoleteAndEscapesItsText()
    {
        using var tree = FixtureTree.Create();
        Assert.AreEqual(0, tree.Run().ExitCode);

        string primitives = tree.Read("src/PowerSharp.Primitives/Diagnostics/DiagnosticDescriptors.g.cs");

        StringAssert.Contains(primitives, "[Obsolete(\"Retired in 1.1.0; the code is never reused.\")]\n    public static DiagnosticDescriptor SinkFailed");
        StringAssert.Contains(primitives, "CompositeFormatTemplate.Parse(\"The sink threw; it was disabled for the rest of the operation \\\"\\\\ {{braces}} \\u00d7 1\\u00d71.\")");
    }

    [TestMethod]
    public void AgentCatalog_HasTheFieldsOfSrDia004()
    {
        using var tree = FixtureTree.Create();
        Assert.AreEqual(0, tree.Run().ExitCode);

        using var document = JsonDocument.Parse(tree.Read("src/PowerSharp/Agent/Catalog/codes.json"));
        JsonElement root = document.RootElement;

        Assert.AreEqual(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.AreEqual(FixtureVersion, root.GetProperty("powerSharpVersion").GetString());
        JsonElement[] codes = [.. root.GetProperty("codes").EnumerateArray()];
        Assert.HasCount(7, codes);
        foreach (JsonElement code in codes)
        {
            string[] names = [.. code.EnumerateObject().Select(p => p.Name)];
            CollectionAssert.AreEqual(s_catalogKeys, names);
        }

        JsonElement operationError = codes.Single(c => c.GetProperty("code").GetString() == "PSA3801");
        Assert.AreEqual("operationError", operationError.GetProperty("kind").GetString());
        Assert.AreEqual(JsonValueKind.Null, operationError.GetProperty("severity").ValueKind);
        Assert.AreEqual(JsonValueKind.Null, operationError.GetProperty("category").ValueKind);
        Assert.AreEqual("https://example.test/PowerSharp/blob/main/docs/reference/codes.md#psa3801", operationError.GetProperty("helpUrl").GetString());
        JsonElement lint = codes.Single(c => c.GetProperty("code").GetString() == "PSL3801");
        Assert.AreEqual("warning", lint.GetProperty("severity").GetString());
        Assert.AreEqual(JsonValueKind.Null, lint.GetProperty("category").ValueKind);
        Assert.AreEqual("retired", codes.Single(c => c.GetProperty("code").GetString() == "PS0503").GetProperty("status").GetString());
    }

    [TestMethod]
    public void HumanCatalog_HasAChapterSectionAndAnAnchorPerCode()
    {
        using var tree = FixtureTree.Create();
        Assert.AreEqual(0, tree.Run().ExitCode);

        string markdown = tree.Read("docs/reference/codes.md");

        foreach (string chapter in new[] { "01", "05", "37", "38" })
        {
            StringAssert.Contains(markdown, "<a id=\"chapter-" + chapter + "\"></a>\n\n## Chapter " + chapter + "\n");
        }

        foreach (string code in new[] { "ps0101", "ps0501", "ps0503", "ps3701", "ps3801", "psa3801", "psl3801" })
        {
            Assert.AreEqual(1, Occurrences(markdown, "<a id=\"" + code + "\"></a>"), code);
        }

        StringAssert.Contains(markdown, "### PS0503 SinkFailed (retired)\n");
        StringAssert.Contains(markdown, "Diagnostic, severity error, category KnownIssue, since 1.0.0, retired in 1.1.0\n");
        StringAssert.Contains(markdown, "Arguments: `count`, `code`, `cap`\n");
        StringAssert.Contains(markdown, "Message: `` `Feature` is out of scope. ``\n", StringComparison.Ordinal);
        StringAssert.Contains(markdown, "[spec 38](../spec/38-ai-agent-interface.md)");
        StringAssert.Contains(markdown, "Remediation: _not written yet_\n");
        Assert.IsFalse(markdown.Contains('\r', StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("\"code\": \"PS0101\"", "\"code\": \"PS0501\"", "appears twice")]
    [DataRow("\"name\": \"ConcurrentMutation\"", "\"name\": \"SinkFailed\"", "appears twice")]
    [DataRow("\"code\": \"PS0101\"", "\"code\": \"PS010\"", "malformed")]
    [DataRow("\"name\": \"ConcurrentMutation\"", "\"name\": \"concurrentMutation\"", "PascalCase")]
    [DataRow("\"name\": \"ConcurrentMutation\"", "\"name\": \"ToString\"", "cannot be a member")]
    [DataRow("A presentation was mutated from two threads at the same time.", "A {Presentation} was mutated.", "malformed message template")]
    [DataRow("A presentation was mutated from two threads at the same time.", "A } was mutated.", "malformed message template")]
    [DataRow("\"kind\": \"diagnostic\", \"chapter\": 1", "\"kind\": \"warning\", \"chapter\": 1", "unknown kind")]
    [DataRow("\"status\": \"active\", \"since\": \"1.0.0\",\n         \"requirements\": [\"FR-ARC-071\"]", "\"status\": \"gone\", \"since\": \"1.0.0\",\n         \"requirements\": [\"FR-ARC-071\"]", "unknown status")]
    [DataRow("\"since\": \"1.0.0\",\n         \"requirements\": [\"FR-ARC-071\"]", "\"since\": \"1.0.0\", \"extra\": 1,\n         \"requirements\": [\"FR-ARC-071\"]", "unknown member extra")]
    [DataRow("\"remediation\": \"Serialize all mutations on one thread.\", ", "", "no member remediation")]
    [DataRow("\"schemaVersion\": 1,", "", "no member schemaVersion")]
    [DataRow("\"05\": {\"chapter\": 5, \"assemblies\": [\"PowerSharp.Primitives\"]},", "", "block 05, which the block table does not list")]
    [DataRow("\"chapter\": null", "\"chapter\": \"none\"", "must be an integer")]
    public void Generate_InvalidRegistry_FailsWithAReason(string find, string replace, string expected)
    {
        string input = File.ReadAllText(FixturePath("registry.input.json")).Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.IsTrue(input.Contains(find, StringComparison.Ordinal), "The fixture no longer contains: " + find);
        using var tree = FixtureTree.Create(input.Replace(find, replace, StringComparison.Ordinal));

        CliOutput result = tree.Run();

        Assert.AreEqual(1, result.ExitCode, result.Output);
        StringAssert.Contains(result.Error, expected);
        Assert.IsFalse(File.Exists(Path.Combine(tree.Root, "docs", "reference", "codes.md")), "Nothing is written for an invalid registry.");
    }

    [TestMethod]
    public void Run_UsageErrors_ExitWithTwo()
    {
        using var tree = FixtureTree.Create();

        Assert.AreEqual(2, tree.Run("--bogus").ExitCode);
        Assert.AreEqual(2, tree.Run("generate", "generate").ExitCode);
        Assert.AreEqual(2, tree.Run("check").ExitCode);
        CliOutput help = tree.Run("help");
        Assert.AreEqual(0, help.ExitCode);
        StringAssert.Contains(help.Output, "Usage:");
        string empty = Path.Combine(tree.Root, "docs");
        using var output = new StringWriter();
        using var error = new StringWriter();
        Assert.AreEqual(2, CodeRegistryTool.Run(["--root", empty], output, error, string.Empty));
        StringAssert.Contains(error.ToString(), "repository root not found");
    }

    [TestMethod]
    public void EligibleAssemblies_AreThoseThatReachPrimitivesThroughProjectReferences()
    {
        using var tree = FixtureTree.Create();

        IReadOnlyList<string> eligible = RepositoryProbe.EligibleAssemblies(tree.Root);

        string[] expected = ["PowerSharp", "PowerSharp.Graphics", "PowerSharp.Primitives", "PowerSharp.Rendering"];
        CollectionAssert.AreEqual(expected, eligible.ToArray());
    }

    [TestMethod]
    public void Template_Placeholders_FollowTheRulesOfCompositeFormatTemplate()
    {
        Assert.IsTrue(TemplateSyntax.TryGetPlaceholders("{a} and {b1} and {a}, {{literal}}", out IReadOnlyList<string> names, out string? error), error);
        string[] expected = ["a", "b1"];
        CollectionAssert.AreEqual(expected, names.ToArray());
        Assert.IsTrue(TemplateSyntax.TryGetPlaceholders("no placeholders", out names, out _));
        Assert.IsEmpty(names);
        foreach (string bad in new[] { "{}", "{A}", "{1a}", "{a-b}", "{a", "a}", "}{" })
        {
            Assert.IsFalse(TemplateSyntax.TryGetPlaceholders(bad, out _, out _), bad);
        }
    }

    private static string[] CodesIn(string descriptors)
    {
        var codes = new List<string>();
        int at = 0;
        while ((at = descriptors.IndexOf("DiagnosticCode.Parse(\"", at, StringComparison.Ordinal)) >= 0)
        {
            at += "DiagnosticCode.Parse(\"".Length;
            codes.Add(descriptors.Substring(at, descriptors.IndexOf('"', at) - at));
        }

        return [.. codes];
    }

    private static int Occurrences(string text, string value)
    {
        int count = 0;
        for (int at = text.IndexOf(value, StringComparison.Ordinal); at >= 0; at = text.IndexOf(value, at + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static string FixturePath(string name)
    {
        return Path.Combine(AppContext.BaseDirectory, "Fixtures", "CodeRegistry", name);
    }

    private static string GoldenPath(string relative, [CallerFilePath] string testFile = "")
    {
        // The golden files live in the source tree (next to this file), so that updating them changes the repository, not the output folder.
        string source = Path.Combine(Path.GetDirectoryName(testFile)!, "Fixtures", "CodeRegistry", "Golden", relative.Replace('/', Path.DirectorySeparatorChar) + ".golden");
        return Environment.GetEnvironmentVariable("POWERSHARP_UPDATE_GOLDEN") == "1" ? source : Path.Combine(AppContext.BaseDirectory, "Fixtures", "CodeRegistry", "Golden", relative.Replace('/', Path.DirectorySeparatorChar) + ".golden");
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

    /// <summary>A repository in a temporary folder: the fixture registry, the version and packaging props, a few projects and spec chapter files.</summary>
    private sealed class FixtureTree : IDisposable
    {
        private FixtureTree(string root)
        {
            Root = root;
        }

        public string Root { get; }

        public static FixtureTree Create(string? registry = null)
        {
            string root = Path.Combine(Path.GetTempPath(), "powersharp-coderegistry-tests", Guid.NewGuid().ToString("N"));
            var tree = new FixtureTree(root);
            tree.Write("PowerSharp.slnx", "<Solution />\n");
            tree.Write("eng/Version.props", "<Project>\n  <PropertyGroup>\n    <VersionPrefix>" + FixtureVersion + "</VersionPrefix>\n  </PropertyGroup>\n</Project>\n");
            tree.Write("eng/Packaging.props", "<Project>\n  <PropertyGroup>\n    <PowerSharpRepositoryUrl Condition=\"'$(PowerSharpRepositoryUrl)' == ''\">https://example.test/PowerSharp</PowerSharpRepositoryUrl>\n  </PropertyGroup>\n</Project>\n");
            tree.Write("eng/diagnostics/registry.json", registry ?? File.ReadAllText(FixturePath("registry.input.json")));
            tree.Write("src/PowerSharp.Primitives/PowerSharp.Primitives.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
            tree.Write("src/PowerSharp/PowerSharp.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <ItemGroup>\n    <ProjectReference Include=\"..\\PowerSharp.Primitives\\PowerSharp.Primitives.csproj\" />\n  </ItemGroup>\n</Project>\n");
            tree.Write("src/PowerSharp.Graphics/PowerSharp.Graphics.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <ItemGroup>\n    <ProjectReference Include=\"..\\PowerSharp.Primitives\\PowerSharp.Primitives.csproj\" />\n  </ItemGroup>\n</Project>\n");
            tree.Write("src/PowerSharp.Rendering/PowerSharp.Rendering.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <ItemGroup>\n    <ProjectReference Include=\"..\\PowerSharp\\PowerSharp.csproj\" />\n  </ItemGroup>\n</Project>\n");
            tree.Write("src/PowerSharp.Generators/PowerSharp.Generators.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
            tree.Write("docs/spec/01-architecture.md", "# 1\n");
            tree.Write("docs/spec/05-diagnostics-limits-resources.md", "# 5\n");
            tree.Write("docs/spec/38-ai-agent-interface.md", "# 38\n");
            tree.Write("docs/spec/README.md", "# Spec\n");
            return tree;
        }

        public CliOutput Run(params string[] args)
        {
            using var output = new StringWriter { NewLine = "\n" };
            using var error = new StringWriter { NewLine = "\n" };
            int exitCode = CodeRegistryTool.Run(["--root", Root, .. args], output, error, Root);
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

        public Dictionary<string, (string Text, DateTime Written)> Snapshot()
        {
            var files = new Dictionary<string, (string, DateTime)>(StringComparer.Ordinal);
            foreach (string path in Directory.GetFiles(Root, "*", SearchOption.AllDirectories))
            {
                files[Path.GetRelativePath(Root, path)] = (File.ReadAllText(path, Encoding.UTF8), File.GetLastWriteTimeUtc(path));
            }

            return files;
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
