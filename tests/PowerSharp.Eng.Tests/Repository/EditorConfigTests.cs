// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Repository;

/// <summary>
/// T02.01.04: the .editorconfig files define the formatting and code-style rules of FR-PLT-023. The static tests read
/// the files; the format tests run <c>dotnet format --verify-no-changes</c> over Fixtures/Style/Violations.cs, which breaks
/// one rule per line, and compare the report with the table in Fixtures/Style/README.md.
/// </summary>
[TestClass]
public sealed class EditorConfigTests
{
    private const string CleanSource =
        "using System;\n"
        + "using System.Text;\n"
        + "\n"
        + "namespace PowerSharp.Eng.Tests.Clean;\n"
        + "\n"
        + "public interface IWalker\n"
        + "{\n"
        + "    void Walk();\n"
        + "}\n"
        + "\n"
        + "public class Box<TItem> : IWalker\n"
        + "{\n"
        + "    private const int MaxItems = 3;\n"
        + "    private static int s_sharedCount;\n"
        + "    private int _count;\n"
        + "\n"
        + "    public Box()\n"
        + "    {\n"
        + "        _count = MaxItems + s_sharedCount;\n"
        + "    }\n"
        + "\n"
        + "    public int Count => _count;\n"
        + "\n"
        + "    public int Total { get; set; }\n"
        + "\n"
        + "    public event EventHandler Changed;\n"
        + "\n"
        + "    public void Walk()\n"
        + "    {\n"
        + "        var builder = new StringBuilder();\n"
        + "        int number = 3;\n"
        + "        if (number > 0)\n"
        + "        {\n"
        + "            builder.Append(number);\n"
        + "        }\n"
        + "\n"
        + "        _count = builder.Length;\n"
        + "        Changed?.Invoke(this, EventArgs.Empty);\n"
        + "    }\n"
        + "}\n";

    private const string UnderscoreMethodSource =
        "namespace PowerSharp.Eng.Tests.Naming;\n"
        + "\n"
        + "public class ParserTests\n"
        + "{\n"
        + "    public void Parse_EmptyInput_ReturnsNothing()\n"
        + "    {\n"
        + "    }\n"
        + "}\n";

    private static readonly string[] s_expectedRoots = [".editorconfig"];

    private static EditorConfigFile Root => EditorConfigFile.Load(RepoPaths.Combine(".editorconfig"));

    [TestMethod]
    public void RootEditorConfig_IsTheRootAndSetsTheFormattingBasics()
    {
        EditorConfigFile root = Root;
        Assert.AreEqual("true", root.Preamble["root"]);

        IReadOnlyDictionary<string, string> all = root.Section("*");
        Assert.AreEqual("utf-8", all["charset"], "UTF-8 without BOM");
        Assert.AreEqual("lf", all["end_of_line"]);
        Assert.AreEqual("true", all["insert_final_newline"]);
        Assert.AreEqual("true", all["trim_trailing_whitespace"]);
        Assert.AreEqual("space", all["indent_style"]);
        Assert.AreEqual("4", all["indent_size"]);
    }

    [TestMethod]
    public void RootEditorConfig_UsesTwoSpacesForJsonYamlXmlAndMSBuildFiles()
    {
        EditorConfigFile root = Root;
        KeyValuePair<string, Dictionary<string, string>> section = root.Sections.First(static pair => pair.Key.Contains("csproj", StringComparison.Ordinal));
        foreach (string extension in new[] { "json", "yml", "yaml", "xml", "csproj", "props", "targets" })
        {
            Assert.IsTrue(Regex.IsMatch(section.Key, @"[{,]" + extension + @"[,}]"), $"the 2-space section [{section.Key}] must cover .{extension}");
        }

        Assert.AreEqual("2", section.Value["indent_size"]);
        Assert.AreEqual("4", root.Section("*.{cs,csx}")["indent_size"], "C# uses 4 spaces");
    }

    [TestMethod]
    public void RootEditorConfig_SetsTheCSharpStyleRulesAtWarning()
    {
        IReadOnlyDictionary<string, string> cs = Root.Section("*.{cs,csx}");

        Assert.AreEqual("file_scoped:warning", cs["csharp_style_namespace_declarations"]);
        Assert.AreEqual("outside_namespace:warning", cs["csharp_using_directive_placement"]);
        Assert.AreEqual("true", cs["dotnet_sort_system_directives_first"], "System usings first");
        Assert.AreEqual("true:warning", cs["csharp_prefer_braces"]);
        Assert.AreEqual("false:warning", cs["csharp_style_var_for_built_in_types"]);
        Assert.AreEqual("true:warning", cs["csharp_style_var_when_type_is_apparent"]);
        Assert.AreEqual("false:warning", cs["csharp_style_var_elsewhere"]);
        Assert.AreEqual("when_on_single_line:warning", cs["csharp_style_expression_bodied_properties"]);
        Assert.AreEqual("when_on_single_line:warning", cs["csharp_style_expression_bodied_accessors"]);
        Assert.AreEqual("when_on_single_line:warning", cs["csharp_style_expression_bodied_indexers"]);
        Assert.AreEqual("false:warning", cs["csharp_style_expression_bodied_methods"]);
        Assert.AreEqual("false:warning", cs["csharp_style_expression_bodied_constructors"]);
        Assert.AreEqual("false:warning", cs["csharp_style_expression_bodied_operators"]);
        Assert.AreEqual("false:warning", cs["csharp_style_expression_bodied_local_functions"]);
    }

    [TestMethod]
    public void RootEditorConfig_NamingRulesRequireTheRepositoryPrefixes()
    {
        EditorConfigFile root = Root;

        Assert.AreEqual("I", root.FindValue("dotnet_naming_style.interface_style.required_prefix"));
        Assert.AreEqual("T", root.FindValue("dotnet_naming_style.type_parameter_style.required_prefix"));
        Assert.AreEqual("_", root.FindValue("dotnet_naming_style.private_field_style.required_prefix"));
        Assert.AreEqual("s_", root.FindValue("dotnet_naming_style.private_static_field_style.required_prefix"));
        Assert.AreEqual("camel_case", root.FindValue("dotnet_naming_style.private_field_style.capitalization"));
        Assert.AreEqual("pascal_case", root.FindValue("dotnet_naming_style.pascal_case.capitalization"));

        string[] rules =
        [
            "constants_pascal_case", "interfaces_begin_with_i", "type_parameters_begin_with_t", "types_pascal_case",
            "private_static_fields_s_camel_case", "private_fields_underscore_camel_case", "non_private_fields_pascal_case",
            "members_pascal_case", "parameters_and_locals_camel_case",
        ];
        foreach (string rule in rules)
        {
            Assert.AreEqual("warning", root.FindValue($"dotnet_naming_rule.{rule}.severity"), $"naming rule {rule}");
        }
    }

    [TestMethod]
    public void SrcAndTestsEditorConfigs_InheritTheRootAndAdjustDocumentationAndNaming()
    {
        var src = EditorConfigFile.Load(RepoPaths.Combine("src", ".editorconfig"));
        var tests = EditorConfigFile.Load(RepoPaths.Combine("tests", ".editorconfig"));

        Assert.IsFalse(src.Preamble.ContainsKey("root"), "only the repository root sets root = true");
        Assert.IsFalse(tests.Preamble.ContainsKey("root"), "only the repository root sets root = true");

        Assert.AreEqual("warning", src.FindValue("dotnet_diagnostic.cs1591.severity"), "public API documentation is enforced in src");
        Assert.AreEqual("warning", src.FindValue("dotnet_diagnostic.ca1707.severity"));
        Assert.AreEqual("none", tests.FindValue("dotnet_diagnostic.cs1591.severity"), "tests need no XML documentation");
        Assert.AreEqual("none", tests.FindValue("dotnet_diagnostic.ca1707.severity"), "test names may use underscores");
    }

    [TestMethod]
    public void EveryEditorConfigInTheRepository_HasExactlyOneRoot()
    {
        List<string> roots = [];
        foreach (string file in Directory.EnumerateFiles(RepoPaths.Root, ".editorconfig", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(RepoPaths.Root, file);
            if (relative.StartsWith("Aspose.Slides", StringComparison.Ordinal) || relative.Contains("node_modules", StringComparison.Ordinal))
            {
                continue;
            }

            if (EditorConfigFile.Load(file).Preamble.TryGetValue("root", out string? value) && value == "true")
            {
                roots.Add(relative.Replace('\\', '/'));
            }
        }

        CollectionAssert.AreEqual(s_expectedRoots, roots, "only /.editorconfig sets root = true");
    }

    [TestMethod]
    [Timeout(PackableRepository.SlowTimeout)] // It runs the SDK, which takes most of the default limit on a busy machine.
    public void DotnetFormat_ReportsTheExpectedDiagnosticsForTheViolationsFixture()
    {
        string workspace = DotnetFormatRunner.CreateWorkspace();
        try
        {
            File.Copy(RepoPaths.Combine(".editorconfig"), Path.Combine(workspace, ".editorconfig"));
            File.Copy(Path.Combine(RepoPaths.Fixtures, "Style", "Violations.cs"), Path.Combine(workspace, "Violations.cs"));

            AssertMatchesReadme(DotnetFormatRunner.Run(workspace), "Violations.cs");
        }
        finally
        {
            DotnetFormatRunner.Delete(workspace);
        }
    }

    [TestMethod]
    [Timeout(PackableRepository.SlowTimeout)] // It runs the SDK, which takes most of the default limit on a busy machine.
    public void DotnetFormat_ReportsTheSameDiagnosticsWithTheTestsEditorConfigLayeredOnTop()
    {
        string workspace = DotnetFormatRunner.CreateWorkspace();
        try
        {
            File.Copy(RepoPaths.Combine(".editorconfig"), Path.Combine(workspace, ".editorconfig"));
            Directory.CreateDirectory(Path.Combine(workspace, "tests"));
            File.Copy(RepoPaths.Combine("tests", ".editorconfig"), Path.Combine(workspace, "tests", ".editorconfig"));
            File.Copy(Path.Combine(RepoPaths.Fixtures, "Style", "Violations.cs"), Path.Combine(workspace, "tests", "Violations.cs"));

            AssertMatchesReadme(DotnetFormatRunner.Run(workspace), "tests/Violations.cs");
        }
        finally
        {
            DotnetFormatRunner.Delete(workspace);
        }
    }

    [TestMethod]
    [Timeout(PackableRepository.SlowTimeout)] // It runs the SDK, which takes most of the default limit on a busy machine.
    public void DotnetFormat_ReportsTheSameDiagnosticsWithTheSrcEditorConfigLayeredOnTop()
    {
        string workspace = DotnetFormatRunner.CreateWorkspace();
        try
        {
            File.Copy(RepoPaths.Combine(".editorconfig"), Path.Combine(workspace, ".editorconfig"));
            Directory.CreateDirectory(Path.Combine(workspace, "src"));
            File.Copy(RepoPaths.Combine("src", ".editorconfig"), Path.Combine(workspace, "src", ".editorconfig"));
            File.Copy(Path.Combine(RepoPaths.Fixtures, "Style", "Violations.cs"), Path.Combine(workspace, "src", "Violations.cs"));

            // src/.editorconfig adds CA1707 (underscores in public names); the fixture has none, so the report is unchanged.
            AssertMatchesReadme(DotnetFormatRunner.Run(workspace), "src/Violations.cs");
        }
        finally
        {
            DotnetFormatRunner.Delete(workspace);
        }
    }

    [TestMethod]
    [Timeout(PackableRepository.SlowTimeout)] // It runs the SDK, which takes most of the default limit on a busy machine.
    public void DotnetFormat_AcceptsACleanFileAndReportsEndOfLineForACrlfCopy()
    {
        string workspace = DotnetFormatRunner.CreateWorkspace();
        try
        {
            File.Copy(RepoPaths.Combine(".editorconfig"), Path.Combine(workspace, ".editorconfig"));
            File.WriteAllText(Path.Combine(workspace, "Clean.cs"), CleanSource, new System.Text.UTF8Encoding(false));

            // .gitattributes normalizes the fixtures to LF, so the CRLF violation is created here.
            File.WriteAllText(Path.Combine(workspace, "Crlf.cs"), CleanSource.Replace("\n", "\r\n", StringComparison.Ordinal).Replace("namespace PowerSharp.Eng.Tests.Clean;", "namespace PowerSharp.Eng.Tests.Crlf;", StringComparison.Ordinal), new System.Text.UTF8Encoding(false));

            IReadOnlyList<FormatFinding> findings = DotnetFormatRunner.Run(workspace);

            Assert.IsEmpty(findings.Where(static finding => finding.File == "Clean.cs"), "the clean LF file must pass: " + Describe(findings.Where(static finding => finding.File == "Clean.cs")));
            List<FormatFinding> crlf = [.. findings.Where(static finding => finding.File == "Crlf.cs")];
            Assert.IsNotEmpty(crlf, "the CRLF copy must be reported");
            Assert.IsTrue(crlf.All(static finding => finding.Id == "ENDOFLINE"), "only ENDOFLINE is expected for the CRLF copy: " + Describe(crlf));
        }
        finally
        {
            DotnetFormatRunner.Delete(workspace);
        }
    }

    [TestMethod]
    [Timeout(PackableRepository.SlowTimeout)] // It runs the SDK, which takes most of the default limit on a busy machine.
    public void DotnetFormat_ReportsUnderscoreNamesInSrcButNotInTests()
    {
        string workspace = DotnetFormatRunner.CreateWorkspace();
        try
        {
            File.Copy(RepoPaths.Combine(".editorconfig"), Path.Combine(workspace, ".editorconfig"));
            foreach (string folder in new[] { "src", "tests" })
            {
                Directory.CreateDirectory(Path.Combine(workspace, folder));
                File.Copy(RepoPaths.Combine(folder, ".editorconfig"), Path.Combine(workspace, folder, ".editorconfig"));
                File.WriteAllText(Path.Combine(workspace, folder, "ParserTests.cs"), UnderscoreMethodSource.Replace("Naming", folder == "src" ? "FromSrc" : "FromTests", StringComparison.Ordinal), new System.Text.UTF8Encoding(false));
            }

            IReadOnlyList<FormatFinding> findings = DotnetFormatRunner.Run(workspace);

            List<FormatFinding> inSrc = [.. findings.Where(static finding => finding.File == "src/ParserTests.cs")];
            Assert.IsTrue(inSrc.Any(static finding => finding.Id == "CA1707"), "CA1707 is a warning in src: " + Describe(findings));
            Assert.IsEmpty(findings.Where(static finding => finding.File == "tests/ParserTests.cs"), "underscore test names are accepted under tests: " + Describe(findings));
        }
        finally
        {
            DotnetFormatRunner.Delete(workspace);
        }
    }

    private static string Describe(IEnumerable<FormatFinding> findings)
    {
        return string.Join("; ", findings.Select(static finding => $"{finding.File}({finding.Line},{finding.Character}) {finding.Id}"));
    }

    private static void AssertMatchesReadme(IReadOnlyList<FormatFinding> findings, string expectedFile)
    {
        string readme = File.ReadAllText(Path.Combine(RepoPaths.Fixtures, "Style", "README.md"));

        // Table rows: | line | ID | rule | violation |
        HashSet<string> expectedPairs = [];
        foreach (Match row in Regex.Matches(readme, @"^\|\s*(\d+)\s*\|\s*([A-Z][A-Z0-9]+)\s*\|", RegexOptions.Multiline))
        {
            expectedPairs.Add($"{row.Groups[2].Value}@{row.Groups[1].Value}");
        }

        Assert.IsGreaterThanOrEqualTo(30, expectedPairs.Count, "the README table lists one row per violation");

        // Totals paragraph: `ID` count, ...
        int totalsStart = readme.IndexOf("Totals in the report:", StringComparison.Ordinal);
        Assert.IsGreaterThanOrEqualTo(0, totalsStart, "README.md has a totals paragraph");
        string totals = readme[totalsStart..];
        totals = totals[..totals.IndexOf("\n\n", StringComparison.Ordinal)];
        Dictionary<string, int> expectedCounts = [];
        foreach (Match total in Regex.Matches(totals, @"`([A-Z][A-Z0-9]+)` (\d+)"))
        {
            expectedCounts[total.Groups[1].Value] = int.Parse(total.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
        }

        Assert.IsGreaterThanOrEqualTo(15, expectedCounts.Count);

        Assert.IsEmpty(findings.Where(finding => finding.File != expectedFile), "findings outside the fixture: " + Describe(findings.Where(finding => finding.File != expectedFile)));

        HashSet<string> actualPairs = [.. findings.Select(static finding => $"{finding.Id}@{finding.Line}")];
        CollectionAssert.AreEquivalent(expectedPairs.Order().ToList(), actualPairs.Order().ToList(), "diagnostic ID and line pairs differ from Fixtures/Style/README.md");

        var actualCounts = findings.GroupBy(static finding => finding.Id).ToDictionary(static group => group.Key, static group => group.Count());
        foreach (KeyValuePair<string, int> expected in expectedCounts)
        {
            Assert.IsTrue(actualCounts.TryGetValue(expected.Key, out int actual) && actual == expected.Value, $"{expected.Key}: expected {expected.Value} findings, report has {(actualCounts.TryGetValue(expected.Key, out int count) ? count : 0)}");
        }

        Assert.AreEqual(expectedCounts.Count, actualCounts.Count, "the report holds IDs that the README does not list: " + string.Join(", ", actualCounts.Keys.Except(expectedCounts.Keys)));
    }
}
