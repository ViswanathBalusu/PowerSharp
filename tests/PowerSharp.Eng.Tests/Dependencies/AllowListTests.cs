// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Eng.Dependencies;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Dependencies;

/// <summary>
/// T02.02.01 (FR-PLT-004, FR-PLT-007, FR-PLT-009): the machine-readable allow-list. The real file is loaded and
/// compared with spec 02 section 2 and with Directory.Packages.props; fixtures cover the rejected inputs
/// (duplicate ID, missing approval, schema violations) and the warning for a pending owner decision.
/// </summary>
[TestClass]
public sealed class AllowListTests
{
    private const string Approval = "02-platform-build-packaging.md#21-runtime-shipped-dependencies";

    private static string Entry(string id = "Foo", string extra = "", string approval = $"\"approval\": \"{Approval}\",")
    {
        return $$"""
            { "id": "{{id}}", "kind": "package", "scope": "runtime", "allowedIn": ["*"], "license": "MIT", {{approval}} {{extra}} "notes": "fixture" }
            """;
    }

    private static string Document(params string[] entries)
    {
        return "{ \"version\": 1, \"entries\": [" + string.Join(",", entries) + "] }";
    }

    private static AllowList Parse(string json, DecisionRegistry? decisions = null)
    {
        return AllowList.Parse(json, "allowlist.json", decisions);
    }

    private static AllowListException ParseFails(string json, DecisionRegistry? decisions = null)
    {
        return Assert.ThrowsExactly<AllowListException>(() => Parse(json, decisions));
    }

    private static AllowList LoadRealAllowList(out DecisionRegistry decisions)
    {
        decisions = DecisionRegistry.Load(RepoPaths.Combine("docs", "decisions.md"));
        return AllowList.Load(RepoPaths.Combine("eng", "dependency-allowlist.json"), decisions);
    }

    // ----- the real file -----

    [TestMethod]
    public void RealAllowList_LoadsAndMatchesSpecSection21()
    {
        AllowList allowList = LoadRealAllowList(out _);

        foreach (string id in new[] { "System.Security.Cryptography.Xml", "System.Security.Cryptography.Pkcs", "System.IO.Hashing", "System.Numerics.Tensors" })
        {
            AllowListEntry entry = allowList.Find(AllowListKind.Package, id) ?? throw new AssertFailedException($"{id} is missing");
            Assert.AreEqual(AllowListScope.Runtime, entry.Scope, id);
            Assert.IsTrue(entry.IsAllowedEverywhere, id);
        }

        AllowListEntry netCore = allowList.Find(AllowListKind.Framework, "Microsoft.NETCore.App")!;
        Assert.IsTrue(netCore.IsAllowedEverywhere);

        AssertScoped(allowList, AllowListKind.Package, "Microsoft.Extensions.AI.Abstractions", AllowListScope.Runtime, "PowerSharp.Ai", "PowerSharp.Agents");
        AssertScoped(allowList, AllowListKind.Package, "Microsoft.ML.Tokenizers", AllowListScope.Runtime, "PowerSharp.Ai.Tokenizers");
        AssertScoped(allowList, AllowListKind.Package, "ModelContextProtocol", AllowListScope.Runtime, "PowerSharp.Mcp", "PowerSharp.Mcp.Tool");
        AssertScoped(allowList, AllowListKind.Package, "System.Formats.Cbor", AllowListScope.Runtime, "PowerSharp.Provenance");
        AssertScoped(allowList, AllowListKind.Package, "Microsoft.Extensions.Logging.Abstractions", AllowListScope.Runtime, "PowerSharp.Extensions.Logging", "PowerSharp.Mcp", "PowerSharp.Mcp.Tool");
        AssertScoped(
            allowList,
            AllowListKind.Framework,
            "Microsoft.AspNetCore.App",
            AllowListScope.Runtime,
            "PowerSharp.Mcp",
            "PowerSharp.Mcp.Tool",
            "PowerSharp.Agents.AgUi",
            "PowerSharp.Agents.A2A",
            "PowerSharp.AgentServer");
        AssertScoped(allowList, AllowListKind.Package, "Microsoft.CodeAnalysis.CSharp", AllowListScope.Build, "PowerSharp.Generators", "PowerSharp.Migration.Analyzers", "PowerSharp.Analyzers", "PowerSharp.Analyzers.Tests");
    }

    [TestMethod]
    public void RealAllowList_ListsTheBuildTimePackagesOfSection22WithScopeBuild()
    {
        AllowList allowList = LoadRealAllowList(out _);

        foreach (string id in new[]
        {
            "Microsoft.CodeAnalysis.PublicApiAnalyzers", "Microsoft.SourceLink.GitHub", "Microsoft.Sbom.Targets", "MSTest.Sdk", "Microsoft.Testing.Platform",
            "Microsoft.Testing.Extensions.CodeCoverage", "Microsoft.Testing.Extensions.TrxReport", "Microsoft.Testing.Extensions.CrashDump", "Microsoft.Testing.Extensions.HangDump",
            "Microsoft.DotNet.ApiCompat.Task", "Microsoft.CodeAnalysis.BannedApiAnalyzers", "Microsoft.CodeAnalysis.CSharp", "Microsoft.CodeAnalysis.Analyzer.Testing",
            "Microsoft.CodeAnalysis.CSharp.Analyzer.Testing", "Microsoft.CodeAnalysis.CSharp.CodeFix.Testing", "Microsoft.CodeAnalysis.CSharp.SourceGenerators.Testing",
            "Microsoft.NET.ILLink.Tasks",
        })
        {
            AllowListEntry entry = allowList.Find(AllowListKind.Package, id) ?? throw new AssertFailedException($"{id} is missing");
            Assert.AreEqual(AllowListScope.Build, entry.Scope, id);
        }

        // Packages that wait for an owner decision stay out (spec 02 section 2.2).
        Assert.IsNull(allowList.Find(AllowListKind.Package, "BenchmarkDotNet"));
        Assert.IsNull(allowList.Find(AllowListKind.Package, "SharpFuzz"));
    }

    [TestMethod]
    public void RealAllowList_ListsEveryPackageVersionOfDirectoryPackagesProps()
    {
        AllowList allowList = LoadRealAllowList(out _);
        var props = XDocument.Load(RepoPaths.Combine("Directory.Packages.props"));

        List<string> missing = [.. props.Descendants("PackageVersion").Select(static element => (string?)element.Attribute("Include") ?? string.Empty).Where(id => allowList.Find(AllowListKind.Package, id) is null)];

        Assert.IsEmpty(missing, "Directory.Packages.props declares packages without an allow-list entry: " + string.Join(", ", missing));
    }

    [TestMethod]
    public void RealAllowList_EveryEntryHasLicenseApprovalAndAnExistingApprovalTarget()
    {
        AllowList allowList = LoadRealAllowList(out _);
        string specFolder = RepoPaths.Combine("docs", "spec");

        Assert.IsNotEmpty(allowList.Entries);
        foreach (AllowListEntry entry in allowList.Entries)
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(entry.License), entry.Id);

            string[] parts = entry.Approval.Split('#');
            string file = Path.Combine(specFolder, parts[0].Replace('/', Path.DirectorySeparatorChar));
            Assert.IsTrue(File.Exists(file), $"{entry.Id}: approval file {entry.Approval} does not exist");
            if (parts.Length > 1)
            {
                Assert.Contains(parts[1], HeadingAnchors(file), $"{entry.Id}: approval anchor #{parts[1]} is not a heading of {parts[0]}");
            }
        }
    }

    [TestMethod]
    public void RealAllowList_WarnsForEveryEntryWhoseDecisionIsStillPending()
    {
        AllowList allowList = LoadRealAllowList(out DecisionRegistry decisions);

        List<AllowListEntry> waiting = [.. allowList.Entries.Where(entry => entry.Decision is not null && decisions.IsPending(entry.Decision))];

        Assert.HasCount(waiting.Count, allowList.Warnings);
        foreach (AllowListEntry entry in waiting)
        {
            Assert.IsTrue(allowList.Warnings.Any(warning => warning.Contains($"'{entry.Id}'", StringComparison.Ordinal) && warning.Contains(entry.Decision!, StringComparison.Ordinal)), entry.Id);
        }

        // D-012 (MCP SDK), D-016 (CBOR) and D-108 (ASP.NET Core for the AG-UI and A2A adapters) are the decisions the allow-list waits for.
        foreach ((string id, AllowListKind kind, string decision) in new[]
        {
            ("ModelContextProtocol", AllowListKind.Package, "D-012"),
            ("System.Formats.Cbor", AllowListKind.Package, "D-016"),
            ("Microsoft.AspNetCore.App", AllowListKind.Framework, "D-108"),
        })
        {
            Assert.AreEqual(decision, allowList.Find(kind, id)!.Decision, id);
        }
    }

    // ----- fixtures: accepted -----

    [TestMethod]
    public void Parse_ReadsEveryFieldOfAnEntry()
    {
        AllowList allowList = Parse(Document(
            """
            { "id": "Contoso.Tool", "kind": "package", "scope": "build", "allowedIn": ["PowerSharp.*", "Other"], "license": "MIT OR Apache-2.0",
              "approval": "adr/0004-test-and-benchmark-tooling.md", "decision": "D-012",
              "licenseException": { "reviewer": "owner", "date": "2026-12-11", "reason": "fixture" }, "notes": "n" }
            """));

        AllowListEntry entry = allowList.Find(AllowListKind.Package, "contoso.tool")!;
        Assert.AreEqual("Contoso.Tool", entry.Id);
        Assert.AreEqual(AllowListScope.Build, entry.Scope);
        Expect.Sequence(entry.AllowedIn.ToArray(), "PowerSharp.*", "Other");
        Assert.AreEqual("MIT OR Apache-2.0", entry.License);
        Assert.AreEqual("D-012", entry.Decision);
        Assert.AreEqual("owner", entry.LicenseException!.Reviewer);
        Assert.AreEqual("2026-12-11", entry.LicenseException.Date);
        Assert.IsTrue(entry.IsAllowedIn("PowerSharp.Ai"));
        Assert.IsTrue(entry.IsAllowedIn("other"));
        Assert.IsFalse(entry.IsAllowedIn("PowerSharpAi"));
        Assert.IsFalse(entry.IsAllowedEverywhere);
    }

    [TestMethod]
    public void Find_IsCaseInsensitiveAndKeepsPackagesAndFrameworksApart()
    {
        AllowList allowList = Parse(Document(
            Entry("Microsoft.AspNetCore.App"),
            """
            { "id": "Microsoft.AspNetCore.App", "kind": "framework", "scope": "runtime", "allowedIn": ["PowerSharp.Mcp"], "license": "MIT", "approval": "02-platform-build-packaging.md#21-runtime-shipped-dependencies" }
            """));

        Assert.AreEqual(AllowListKind.Package, allowList.Find(AllowListKind.Package, "microsoft.aspnetcore.app")!.Kind);
        Assert.AreEqual(AllowListKind.Framework, allowList.Find(AllowListKind.Framework, "MICROSOFT.ASPNETCORE.APP")!.Kind);
        Assert.IsNull(allowList.Find(AllowListKind.Package, "Other"));
    }

    // ----- fixtures: duplicate, missing approval, pending decision -----

    [TestMethod]
    public void Duplicate_IsRejectedWithTheIdOfTheSecondEntry()
    {
        AllowListException exception = ParseFails(Document(Entry("Foo"), Entry("Bar"), Entry("foo")));

        Assert.HasCount(1, exception.Errors);
        StringAssert.Contains(exception.Message, "allowlist.json: entries[2] (foo): duplicate entry for package 'foo'", StringComparison.Ordinal);
    }

    [TestMethod]
    public void MissingApproval_IsRejectedAndNamesTheRequirement()
    {
        AllowListException exception = ParseFails(Document(Entry("Foo", approval: string.Empty)));

        Assert.HasCount(1, exception.Errors);
        StringAssert.Contains(exception.Message, "allowlist.json: entries[0] (Foo): missing \"approval\"", StringComparison.Ordinal);
        StringAssert.Contains(exception.Message, "FR-PLT-009", StringComparison.Ordinal);
    }

    [TestMethod]
    public void PendingDecision_PrintsAWarningAndStillLoads()
    {
        var decisions = DecisionRegistry.Create(["D-012"], ["D-001"]);

        AllowList allowList = Parse(
            Document(Entry("ModelContextProtocol", "\"decision\": \"D-012\","), Entry("Bar", "\"decision\": \"D-001\",")),
            decisions);

        Assert.HasCount(2, allowList.Entries);
        Assert.HasCount(1, allowList.Warnings);
        Assert.AreEqual(
            "warning: allow-list entry 'ModelContextProtocol' depends on decision D-012, which is still pending in docs/decisions.md; the entry stays allowed until the owner decides",
            allowList.Warnings[0]);
    }

    [TestMethod]
    public void DecisionThatIsNotInTheDecisionsFile_IsRejected()
    {
        AllowListException exception = ParseFails(Document(Entry("Foo", "\"decision\": \"D-999\",")), DecisionRegistry.Create(["D-012"]));

        StringAssert.Contains(exception.Message, "D-999 is not a decision of docs/decisions.md", StringComparison.Ordinal);
    }

    [TestMethod]
    public void DecisionsFile_IsReadFromTheTableRows()
    {
        const string Markdown = """
            | ID | Topic | Options | Default assumed | Status | Target | Date |
            |---|---|---|---|---|---|---|
            | D-001 | License | MIT | MIT | decided: MIT | — | 2026-11-07 |
            | D-012 | MCP | official | official | pending | 2026-12-31 | |
            | D-108 | [41] ref | AG-UI | in-house. | pending | 2026-12-31 (needed in M0) |
            """;

        var decisions = DecisionRegistry.FromMarkdown(Markdown);

        Assert.IsFalse(decisions.IsPending("D-001"));
        Assert.IsTrue(decisions.Contains("D-001"));
        Assert.IsTrue(decisions.IsPending("D-012"));
        Assert.IsTrue(decisions.IsPending("D-108"));
        Assert.IsFalse(decisions.Contains("D-002"));
    }

    // ----- fixtures: schema violations -----

    [TestMethod]
    [DataRow("""{ "entries": [] }""", "\"version\" must be the number 1")]
    [DataRow("""{ "version": 1 }""", "\"entries\" must be an array")]
    [DataRow("""{ "version": 1, "entries": [], "extra": true }""", "unknown property \"extra\"")]
    [DataRow("""[]""", "the top-level value must be an object")]
    [DataRow("""{ "version": 1, "entries": [ 5 ] }""", "every entry must be an object")]
    [DataRow("""{ "version": 1, "entries": [ { "id": "Foo", "kind": "package", "scope": "runtime", "allowedIn": ["*"], "license": "MIT", "approval": "adr/0004-test-and-benchmark-tooling.md", "colour": "red" } ] }""", "entries[0] (Foo): unknown property \"colour\"")]
    [DataRow("""{ "version": 1, "entries": [ { "kind": "package", "scope": "runtime", "allowedIn": ["*"], "license": "MIT", "approval": "adr/0004-test-and-benchmark-tooling.md" } ] }""", "missing \"id\"")]
    [DataRow("""{ "version": 1, "entries": [ { "id": "Foo", "kind": "library", "scope": "runtime", "allowedIn": ["*"], "license": "MIT", "approval": "adr/0004-test-and-benchmark-tooling.md" } ] }""", "\"kind\" must be \"package\" or \"framework\"")]
    [DataRow("""{ "version": 1, "entries": [ { "id": "Foo", "kind": "package", "scope": "test", "allowedIn": ["*"], "license": "MIT", "approval": "adr/0004-test-and-benchmark-tooling.md" } ] }""", "\"scope\" must be \"runtime\" or \"build\"")]
    [DataRow("""{ "version": 1, "entries": [ { "id": "Foo", "kind": "framework", "scope": "build", "allowedIn": ["*"], "license": "MIT", "approval": "adr/0004-test-and-benchmark-tooling.md" } ] }""", "a shared framework cannot have scope \"build\"")]
    [DataRow("""{ "version": 1, "entries": [ { "id": "Foo", "kind": "package", "scope": "runtime", "allowedIn": [], "license": "MIT", "approval": "adr/0004-test-and-benchmark-tooling.md" } ] }""", "\"allowedIn\" must not be empty")]
    [DataRow("""{ "version": 1, "entries": [ { "id": "Foo", "kind": "package", "scope": "runtime", "allowedIn": ["*", "PowerSharp.Ai"], "license": "MIT", "approval": "adr/0004-test-and-benchmark-tooling.md" } ] }""", "must be [\"*\"] alone")]
    [DataRow("""{ "version": 1, "entries": [ { "id": "Foo", "kind": "package", "scope": "runtime", "allowedIn": ["PowerSharp.Ai", "powersharp.ai"], "license": "MIT", "approval": "adr/0004-test-and-benchmark-tooling.md" } ] }""", "lists 'powersharp.ai' twice")]
    [DataRow("""{ "version": 1, "entries": [ { "id": "Foo", "kind": "package", "scope": "runtime", "allowedIn": ["*"], "license": "MIT AND", "approval": "adr/0004-test-and-benchmark-tooling.md" } ] }""", "'MIT AND' is not an SPDX license expression")]
    [DataRow("""{ "version": 1, "entries": [ { "id": "Foo", "kind": "package", "scope": "runtime", "allowedIn": ["*"], "license": "MIT", "approval": "see the spec" } ] }""", "\"approval\" 'see the spec' must name an ADR")]
    [DataRow("""{ "version": 1, "entries": [ { "id": "Foo", "kind": "package", "scope": "runtime", "allowedIn": ["*"], "license": "MIT", "approval": "adr/0004-test-and-benchmark-tooling.md", "decision": "12" } ] }""", "\"decision\" '12' must look like D-012")]
    [DataRow("""{ "version": 1, "entries": [ { "id": "Foo", "kind": "package", "scope": "runtime", "allowedIn": ["*"], "license": "MIT", "approval": "adr/0004-test-and-benchmark-tooling.md", "licenseException": { "date": "2026-12-11" } } ] }""", "licenseException: missing \"reviewer\"")]
    [DataRow("""{ "version": 1, "entries": [ { "id": "Foo", "kind": "package", "scope": "runtime", "allowedIn": ["*"], "license": "MIT", "approval": "adr/0004-test-and-benchmark-tooling.md", "licenseException": { "reviewer": "r", "date": "11.12.2026" } } ] }""", "\"date\" '11.12.2026' must be a date as yyyy-MM-dd")]
    public void SchemaViolation_IsRejectedWithAMessageThatNamesIt(string json, string expectedText)
    {
        AllowListException exception = ParseFails(json);

        StringAssert.Contains(exception.Message, expectedText, StringComparison.Ordinal);
        foreach (string error in exception.Errors)
        {
            StringAssert.StartsWith(error, "allowlist.json:", StringComparison.Ordinal);
        }
    }

    [TestMethod]
    public void InvalidJson_IsRejected()
    {
        AllowListException exception = ParseFails("{ \"version\": ");

        StringAssert.Contains(exception.Message, "not valid JSON", StringComparison.Ordinal);
    }

    [TestMethod]
    public void DuplicateJsonProperty_IsRejected()
    {
        AllowListException exception = ParseFails("{ \"version\": 1, \"version\": 1, \"entries\": [] }");

        StringAssert.Contains(exception.Message, "not valid JSON", StringComparison.Ordinal);
    }

    [TestMethod]
    public void MissingFile_IsReported()
    {
        AllowListException exception = Assert.ThrowsExactly<AllowListException>(() => AllowList.Load(Path.Combine(Path.GetTempPath(), "missing-" + Guid.NewGuid().ToString("N") + ".json")));

        StringAssert.Contains(exception.Message, "allow-list file not found", StringComparison.Ordinal);
    }

    // ----- helpers -----

    private static void AssertScoped(AllowList allowList, AllowListKind kind, string id, AllowListScope scope, params string[] allowedIn)
    {
        AllowListEntry entry = allowList.Find(kind, id) ?? throw new AssertFailedException($"{id} is missing");
        Assert.AreEqual(scope, entry.Scope, id);
        CollectionAssert.AreEquivalent(allowedIn, entry.AllowedIn.ToArray(), id);
    }

    /// <summary>The GitHub-style anchors of the headings of a Markdown file.</summary>
    private static HashSet<string> HeadingAnchors(string markdownFile)
    {
        HashSet<string> anchors = [];
        foreach (string line in File.ReadLines(markdownFile))
        {
            if (!line.StartsWith('#'))
            {
                continue;
            }

            string title = line.TrimStart('#').Trim().ToLowerInvariant();
            StringBuilder slug = new();
            foreach (char c in title)
            {
                if (char.IsLetterOrDigit(c) || c == '-' || c == '_')
                {
                    slug.Append(c);
                }
                else if (c == ' ')
                {
                    slug.Append('-');
                }
            }

            anchors.Add(slug.ToString());
        }

        return anchors;
    }
}
