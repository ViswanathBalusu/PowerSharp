using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.CorpusTool;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests;

/// <summary>
/// Tests of the license rules, the pinned SPDX list and the notices of the corpus tool (T36.02.06, FR-TST-070 to
/// FR-TST-072, FR-TST-075, FR-TST-076).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LicensingTests
{
    private const string Team = "team-authored";

    private static readonly PermissionRegistry s_noPermissions = PermissionRegistry.Empty;

    private static readonly string[] s_nonEmbeddableThenSmoke = ["license:non-embeddable", "smoke"];

    // ----- the pinned list -----

    [TestMethod]
    [Requirement("FR-TST-070")]
    public void SpdxList_Embedded_RecordsItsVersionAndTheLicensesThePolicyNeeds()
    {
        SpdxLicenseList list = SpdxLicenseList.Default;

        Assert.IsFalse(string.IsNullOrWhiteSpace(list.Version));
        foreach (string id in new[] { "MIT", "CC0-1.0", "Apache-2.0", "BSD-3-Clause", "CC-BY-4.0", "MPL-2.0", "GPL-3.0-only", "AGPL-3.0-or-later", "LGPL-2.1-or-later", "Unlicense", "OFL-1.1", "Unicode-3.0" })
        {
            Assert.IsTrue(list.Licenses.ContainsKey(id), id);
        }

        Assert.AreEqual(LicenseCategory.Permissive, list.Licenses["MIT"].Category);
        Assert.AreEqual(LicenseCategory.PublicDomain, list.Licenses["CC0-1.0"].Category);
        Assert.IsFalse(list.Licenses["CC0-1.0"].AttributionRequired);
        Assert.AreEqual(LicenseCategory.WeakCopyleft, list.Licenses["MPL-2.0"].Category);
        Assert.AreEqual(LicenseCategory.StrongCopyleft, list.Licenses["GPL-3.0-only"].Category);
        Assert.AreEqual(LicenseCategory.NetworkCopyleft, list.Licenses["AGPL-3.0-or-later"].Category);
        Assert.AreEqual(LicenseCategory.Restricted, list.Licenses["CC-BY-NC-4.0"].Category);
        Assert.IsTrue(list.Licenses["GPL-2.0"].Deprecated);
        Assert.AreEqual("GPL-2.0-only", list.Licenses["GPL-2.0"].ReplacedBy);
        Assert.Contains("Classpath-exception-2.0", list.Exceptions.ToArray());
    }

    [TestMethod]
    [Requirement("FR-TST-070")]
    public void SpdxList_File_IsSortedUniqueAndSelfConsistent()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Corpus", "spdx-licenses.json");
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        string[] ids = [.. document.RootElement.GetProperty("licenses").EnumerateArray().Select(static l => l.GetProperty("id").GetString()!)];
        string[] exceptions = [.. document.RootElement.GetProperty("exceptions").EnumerateArray().Select(static e => e.GetString()!)];

        CollectionAssert.AreEqual(ids.Order(StringComparer.Ordinal).ToArray(), ids, "licenses are in ordinal order");
        CollectionAssert.AreEqual(exceptions.Order(StringComparer.Ordinal).ToArray(), exceptions, "exceptions are in ordinal order");
        Assert.AreEqual(ids.Length, ids.Distinct(StringComparer.Ordinal).Count());
        Assert.AreEqual("subset", document.RootElement.GetProperty("completeness").GetString());
        Assert.Contains("never downloads", document.RootElement.GetProperty("updateProcedure").GetString()!);
        var parsed = SpdxLicenseList.Parse(File.ReadAllBytes(path));
        Assert.AreEqual(ids.Length, parsed.Licenses.Count);
        Assert.AreEqual(SpdxLicenseList.Default.Version, parsed.Version, "the embedded list is the committed file");
        Assert.AreEqual(ids.Length, SpdxLicenseList.Default.Licenses.Count);
        foreach (SpdxLicense license in parsed.Licenses.Values.Where(static l => l.Deprecated))
        {
            Assert.IsNotNull(license.ReplacedBy, license.Id);
            Assert.IsTrue(parsed.Licenses.ContainsKey(license.ReplacedBy), license.Id);
        }
    }

    [TestMethod]
    [Requirement("FR-TST-070")]
    public void SpdxList_Parse_RejectsBrokenLists()
    {
        const string Head = """{ "spdxLicenseListVersion": "1", "exceptions": [] """;

        Assert.Throws<InvalidDataException>(() => SpdxLicenseList.Parse(Encoding.UTF8.GetBytes("{")));
        Assert.Throws<InvalidDataException>(() => SpdxLicenseList.Parse(Encoding.UTF8.GetBytes("{}")));
        Assert.Throws<InvalidDataException>(() => SpdxLicenseList.Parse(Encoding.UTF8.GetBytes(Head + """, "licenses": [ { "id": "A", "category": "permissive", "attribution": true }, { "id": "A", "category": "permissive", "attribution": true } ] }""")));
        Assert.Throws<InvalidDataException>(() => SpdxLicenseList.Parse(Encoding.UTF8.GetBytes(Head + """, "licenses": [ { "id": "A", "category": "free", "attribution": true } ] }""")));
        Assert.Throws<InvalidDataException>(() => SpdxLicenseList.Parse(Encoding.UTF8.GetBytes(Head + """, "licenses": [ { "id": "A", "category": "permissive" } ] }""")));
        Assert.Throws<InvalidDataException>(() => SpdxLicenseList.Parse(Encoding.UTF8.GetBytes(Head + """, "licenses": [ { "id": "A", "category": "permissive", "attribution": true, "deprecated": true, "replacedBy": "B" } ] }""")));
    }

    // ----- expressions -----

    [TestMethod]
    [Requirement("FR-TST-070")]
    [DataRow("MIT")]
    [DataRow("Apache-2.0")]
    [DataRow("Apache-2.0+")]
    [DataRow("GPL-2.0-or-later WITH Classpath-exception-2.0")]
    [DataRow("MIT OR Apache-2.0")]
    [DataRow("(MIT OR Apache-2.0) AND CC0-1.0")]
    [DataRow("MIT AND (BSD-3-Clause OR Zlib)")]
    [DataRow("((MIT))")]
    [DataRow("Apache-2.0 WITH LLVM-exception OR MIT")]
    public void Expression_Valid_HasNoErrors(string license)
    {
        LicenseVerdict verdict = Evaluate(license);

        Assert.IsFalse(verdict.HasErrors, string.Join("; ", verdict.Findings.Select(static f => f.Message)));
    }

    [TestMethod]
    [Requirement("FR-TST-070")]
    [DataRow("", "empty")]
    [DataRow("   ", "empty")]
    [DataRow("MIT AND", "ends where a license id is expected")]
    [DataRow("AND MIT", "found the operator AND")]
    [DataRow("(MIT", "missing ')'")]
    [DataRow("MIT)", "unexpected ')'")]
    [DataRow("MIT OR OR Apache-2.0", "found the operator OR")]
    [DataRow("MIT WITH", "WITH needs an exception id")]
    [DataRow("(MIT) WITH Classpath-exception-2.0", "WITH needs a license id on its left")]
    [DataRow("MIT +", "'+' must directly follow a license id")]
    [DataRow("+MIT", "'+' must directly follow a license id")]
    [DataRow("MIT!", "unexpected character '!'")]
    [DataRow("MIT and Apache-2.0", "in upper case")]
    [DataRow("MIT or Apache-2.0", "in upper case")]
    [DataRow("MIT Apache-2.0", "unexpected 'Apache-2.0'")]
    [DataRow("MIT,Apache-2.0", "unexpected character ','")]
    [DataRow("MIT\tOR Apache-2.0", "unexpected character")]
    [DataRow("MIT:x", "':' is only valid in a DocumentRef")]
    public void Expression_BadSyntax_IsLic001(string license, string expected)
    {
        LicenseVerdict verdict = Evaluate(license);

        LicenseFinding finding = verdict.Findings.Single();
        Assert.AreEqual("LIC001", finding.Code);
        Assert.IsTrue(finding.IsError);
        Assert.Contains(expected, finding.Message);
        Assert.IsFalse(verdict.Embeddable);
        Assert.IsFalse(verdict.Redistributable);
    }

    [TestMethod]
    [Requirement("FR-TST-070")]
    public void Expression_LongerThanTheSchemaAllows_IsLic001()
    {
        LicenseVerdict verdict = Evaluate(string.Join(" OR ", Enumerable.Repeat("MIT", 80)));

        Assert.AreEqual("LIC001", verdict.Findings.Single().Code);
        Assert.Contains("longer than 200 characters", verdict.Findings.Single().Message);
    }

    [TestMethod]
    [Requirement("FR-TST-070")]
    public void Expression_Precedence_BindsWithBeforeAndBeforeOr()
    {
        Assert.IsTrue(SpdxExpressionParser.TryParse("MIT OR Apache-2.0 AND GPL-2.0-only WITH Classpath-exception-2.0", out SpdxNode? node, out string? error));

        Assert.IsNull(error);
        SpdxOr or = Assert.IsInstanceOfType<SpdxOr>(node);
        Assert.AreEqual(new SpdxLicenseId("MIT", false), or.Left);
        SpdxAnd and = Assert.IsInstanceOfType<SpdxAnd>(or.Right);
        Assert.AreEqual(new SpdxLicenseId("Apache-2.0", false), and.Left);
        Assert.AreEqual(new SpdxWith(new SpdxLicenseId("GPL-2.0-only", false), "Classpath-exception-2.0"), and.Right);
        Assert.IsTrue(SpdxExpressionParser.TryParse("(MIT OR Apache-2.0) AND CC0-1.0", out node, out error));
        Assert.IsInstanceOfType<SpdxAnd>(node);
        Assert.IsTrue(SpdxExpressionParser.TryParse("Apache-2.0+", out node, out error));
        Assert.AreEqual(new SpdxLicenseId("Apache-2.0", true), node);
    }

    [TestMethod]
    [Requirement("FR-TST-070")]
    public void Expression_UnknownIds_AreRejectedAgainstThePinnedList()
    {
        LicenseVerdict unknown = Evaluate("Foo-1.0 OR MIT");
        LicenseVerdict wrongCase = Evaluate("mit");
        LicenseVerdict exception = Evaluate("Apache-2.0 WITH Bogus-exception");
        LicenseVerdict exceptionAsLicense = Evaluate("Classpath-exception-2.0");

        LicenseFinding finding = unknown.Findings.Single();
        Assert.AreEqual("LIC002", finding.Code);
        Assert.IsTrue(finding.IsError);
        Assert.Contains("the license id 'Foo-1.0' is not in the pinned SPDX list (version " + SpdxLicenseList.Default.Version + ")", finding.Message);
        Assert.Contains("SPDX spells it 'MIT'", wrongCase.Findings.Single().Message);
        Assert.AreEqual("LIC002", wrongCase.Findings.Single().Code);
        Assert.AreEqual("LIC007", exception.Findings.Single().Code);
        Assert.Contains("the exception id 'Bogus-exception'", exception.Findings.Single().Message);
        Assert.AreEqual("LIC002", exceptionAsLicense.Findings.Single().Code);
    }

    [TestMethod]
    [Requirement("FR-TST-070")]
    public void Expression_DeprecatedId_IsAWarningWithTheReplacement()
    {
        LicenseVerdict verdict = Evaluate("GPL-2.0+");

        LicenseFinding finding = verdict.Findings.Single();
        Assert.AreEqual("LIC008", finding.Code);
        Assert.IsFalse(finding.IsError);
        Assert.Contains("use 'GPL-2.0-only'", finding.Message);
        Assert.IsFalse(verdict.HasErrors);
        Assert.IsFalse(verdict.Embeddable, "GPL is copyleft");
    }

    // ----- permissions -----

    [TestMethod]
    [Requirement("FR-TST-070")]
    [DataRow("LicenseRef-foo")]
    [DataRow("LicenseRef-permission-")]
    [DataRow("LicenseRef-permission-x1")]
    [DataRow("DocumentRef-spdx:LicenseRef-permission-1")]
    public void LicenseRef_NotAPermissionReference_IsLic003(string license)
    {
        LicenseVerdict verdict = Evaluate(license);

        Assert.AreEqual("LIC003", verdict.Findings.Single().Code);
        Assert.Contains("LicenseRef-permission-<n>", verdict.Findings.Single().Message);
    }

    [TestMethod]
    [Requirement("FR-TST-070")]
    public void LicenseRef_PermissionNotRecorded_IsLic004()
    {
        LicenseVerdict verdict = Evaluate("LicenseRef-permission-12");

        LicenseFinding finding = verdict.Findings.Single();
        Assert.AreEqual("LIC004", finding.Code);
        Assert.Contains("'LicenseRef-permission-12' is not recorded in corpus/permissions.json", finding.Message);
    }

    [TestMethod]
    [Requirement("FR-TST-070")]
    [Requirement("FR-TST-071")]
    public void LicenseRef_RecordedPermission_FollowsTheRecord()
    {
        using var repo = new CorpusRepo();
        repo.WriteText("corpus/permissions.json", Permissions(("LicenseRef-permission-1", false), ("LicenseRef-permission-2", true)));
        var registry = PermissionRegistry.Load(repo.Layout, out IReadOnlyList<Finding> problems);
        Assert.AreEqual(0, problems.Count);

        LicenseVerdict kept = Evaluate("LicenseRef-permission-1", registry: registry, redistributable: false);
        LicenseVerdict flagged = Evaluate("LicenseRef-permission-1", registry: registry, redistributable: true);
        LicenseVerdict allowed = Evaluate("LicenseRef-permission-2", registry: registry, redistributable: true, attribution: "Used with permission of Example Corp.");

        Assert.IsFalse(kept.HasErrors);
        Assert.IsFalse(kept.Embeddable, "a written permission is for testing only");
        Assert.IsFalse(kept.Redistributable);
        Assert.IsTrue(flagged.Findings.Any(static f => f.Code == "LIC006" && f.IsError), "only files whose license allows redistribution are marked redistributable");
        Assert.IsFalse(allowed.HasErrors, string.Join("; ", allowed.Findings.Select(static f => f.Message)));
        Assert.IsTrue(allowed.Redistributable);
        Assert.IsTrue(allowed.AttributionRequired);
    }

    [TestMethod]
    [Requirement("FR-TST-070")]
    public void Permissions_File_IsValidatedStrictly()
    {
        using var repo = new CorpusRepo();

        var missing = PermissionRegistry.Load(repo.Layout, out IReadOnlyList<Finding> none);
        Assert.AreEqual(0, none.Count, "no file, no permissions, no problem");
        Assert.IsNull(missing.Find("LicenseRef-permission-1"));

        foreach ((string json, string expected) in new[]
        {
            ("{", "the JSON is not valid"),
            ("[]", "an object with a 'permissions' array"),
            ("""{ "permissions": [ { "id": "LicenseRef-x", "grantor": "G", "date": "2026-01-01", "scope": "S", "redistributable": true } ] }""", "'id' must be LicenseRef-permission-<n>"),
            ("""{ "permissions": [ { "id": "LicenseRef-permission-1", "grantor": "", "date": "2026-01-01", "scope": "S", "redistributable": true } ] }""", "'grantor' and 'scope' must be non-empty"),
            ("""{ "permissions": [ { "id": "LicenseRef-permission-1", "grantor": "G", "date": "01/01/2026", "scope": "S", "redistributable": true } ] }""", "'date' must be a date"),
            ("""{ "permissions": [ { "id": "LicenseRef-permission-1", "grantor": "G", "date": "2026-01-01", "scope": "S" } ] }""", "'redistributable' must be true or false"),
            ("""{ "permissions": [ { "id": "LicenseRef-permission-1", "grantor": "G", "date": "2026-01-01", "scope": "S", "redistributable": true }, { "id": "LicenseRef-permission-1", "grantor": "G", "date": "2026-01-01", "scope": "S", "redistributable": true } ] }""", "duplicate id"),
            ("""{ "permissions": [ 5 ] }""", "a permission must be an object"),
        })
        {
            repo.WriteText("corpus/permissions.json", json);
            PermissionRegistry.Load(repo.Layout, out IReadOnlyList<Finding> problems);
            Assert.IsGreaterThanOrEqualTo(1, problems.Count, json);
            Assert.AreEqual("LIC050", problems[0].Code);
            Assert.Contains(expected, problems[0].Message);
            Assert.AreEqual("corpus/permissions.json", problems[0].File);
        }
    }

    // ----- team files -----

    [TestMethod]
    [Requirement("FR-TST-075")]
    [DataRow("MIT", true)]
    [DataRow("CC0-1.0", true)]
    [DataRow("MIT OR CC0-1.0", true)]
    [DataRow("MIT AND CC0-1.0", true)]
    [DataRow("Apache-2.0", false)]
    [DataRow("MIT OR Apache-2.0", false)]
    [DataRow("MIT+", false)]
    [DataRow("CC-BY-4.0", false)]
    [DataRow("GPL-3.0-only", false)]
    public void TeamFile_NeedsMitOrCc0(string license, bool allowed)
    {
        LicenseVerdict team = Evaluate(license, source: "team");
        LicenseVerdict web = Evaluate(license, source: "https://example.com/file.pptx");

        Assert.IsFalse(web.Findings.Any(static f => f.Code == "LIC005"), "only files the team authored are restricted");
        if (allowed)
        {
            Assert.IsFalse(team.HasErrors);
        }
        else
        {
            LicenseFinding finding = team.Findings.Single(static f => f.Code == "LIC005");
            Assert.IsTrue(finding.IsError);
            Assert.Contains("must be licensed MIT or CC0-1.0 (FR-TST-075)", finding.Message);
        }
    }

    [TestMethod]
    [Requirement("FR-TST-075")]
    public void TeamFile_MadeWithPowerPointOrLibreOffice_RecordsToolVersionAndPurpose()
    {
        LicenseVerdict none = Evaluate("MIT", source: "team", producer: "PowerPoint", producerVersion: "unknown", notes: null);
        LicenseVerdict versionOnly = Evaluate("MIT", source: "team", producer: "Microsoft PowerPoint", producerVersion: "16.0", notes: "  ");
        LicenseVerdict complete = Evaluate("MIT", source: "team", producer: "LibreOffice Impress", producerVersion: "24.8", notes: "Table styles", attribution: "Copyright (c) 2026 A. Author");
        LicenseVerdict other = Evaluate("MIT", source: "team", producer: "unknown", producerVersion: "unknown", notes: null);
        LicenseVerdict web = Evaluate("CC-BY-4.0", source: "https://example.com/x.pptx", producer: "PowerPoint", producerVersion: "unknown", notes: null);

        Assert.AreEqual(2, none.Findings.Count(static f => f.Code == "LIC010" && f.IsError));
        Assert.IsTrue(none.Findings.Any(static f => f.Code == "LIC010" && f.Message.Contains("tool version", StringComparison.Ordinal)));
        Assert.IsTrue(none.Findings.Any(static f => f.Code == "LIC010" && f.Message.Contains("purpose", StringComparison.Ordinal)));
        Assert.AreEqual(1, versionOnly.Findings.Count(static f => f.Code == "LIC010"));
        Assert.Contains("purpose", versionOnly.Findings.Single(static f => f.Code == "LIC010").Message);
        Assert.AreEqual(0, complete.Findings.Count, "version, purpose and author are recorded");
        Assert.AreEqual(0, other.Findings.Count, "the rule is about PowerPoint and LibreOffice");
        Assert.AreEqual(0, web.Findings.Count, "the rule is about files the team creates");
        Assert.IsTrue(none.Findings.Any(static f => f.Code == "LIC011" && !f.IsError), "the author is a warning");
    }

    // ----- copyleft, restricted, attribution -----

    [TestMethod]
    [Requirement("FR-TST-072")]
    [DataRow("MIT", true)]
    [DataRow("Apache-2.0 WITH LLVM-exception", true)]
    [DataRow("CC0-1.0", true)]
    [DataRow("CC-BY-4.0", true)]
    [DataRow("MPL-2.0", false)]
    [DataRow("LGPL-3.0-or-later", false)]
    [DataRow("GPL-3.0-only", false)]
    [DataRow("GPL-2.0-or-later WITH Classpath-exception-2.0", false)]
    [DataRow("AGPL-3.0-only", false)]
    [DataRow("CC-BY-SA-4.0", false)]
    [DataRow("CC-BY-NC-4.0", false)]
    [DataRow("MIT OR GPL-3.0-only", true)]
    [DataRow("MIT AND GPL-3.0-only", false)]
    [DataRow("(MPL-2.0 OR GPL-2.0-only) AND MIT", false)]
    public void Embeddable_DependsOnTheCategoryAndTheOperators(string license, bool embeddable)
    {
        LicenseVerdict verdict = Evaluate(license, source: "https://example.com/x.pptx");

        Assert.IsFalse(verdict.HasErrors, string.Join("; ", verdict.Findings.Select(static f => f.Message)));
        Assert.AreEqual(embeddable, verdict.Embeddable);
    }

    [TestMethod]
    [Requirement("FR-TST-071")]
    public void Redistributable_RestrictedLicenses_AreNotAllowed()
    {
        LicenseVerdict kept = Evaluate("CC-BY-NC-ND-4.0", source: "https://example.com/x.pptx", redistributable: false);
        LicenseVerdict marked = Evaluate("CC-BY-NC-ND-4.0", source: "https://example.com/x.pptx", redistributable: true, attribution: "Author");
        LicenseVerdict copyleft = Evaluate("MPL-2.0", source: "https://example.com/x.pptx", redistributable: true, attribution: "MPL notice");
        LicenseVerdict either = Evaluate("CC-BY-NC-4.0 OR CC-BY-4.0", source: "https://example.com/x.pptx", redistributable: true, attribution: "Author");

        Assert.IsFalse(kept.HasErrors);
        Assert.IsFalse(kept.Redistributable);
        LicenseFinding finding = marked.Findings.Single();
        Assert.AreEqual("LIC006", finding.Code);
        Assert.IsTrue(finding.IsError);
        Assert.Contains("does not allow redistribution (FR-TST-071)", finding.Message);
        Assert.IsFalse(copyleft.HasErrors, "copyleft files may be redistributed inside the corpus, only never embedded");
        Assert.IsFalse(either.HasErrors, "the recipient chooses CC-BY-4.0");
    }

    [TestMethod]
    [Requirement("FR-TST-076")]
    [DataRow("MIT", true)]
    [DataRow("CC0-1.0", false)]
    [DataRow("Unlicense", false)]
    [DataRow("MIT OR CC0-1.0", false)]
    [DataRow("MIT AND CC0-1.0", true)]
    [DataRow("CC-BY-4.0", true)]
    public void AttributionRequired_FollowsTheList(string license, bool required)
    {
        LicenseVerdict verdict = Evaluate(license, source: "https://example.com/x.pptx");

        Assert.AreEqual(required, verdict.AttributionRequired);
    }

    [TestMethod]
    [Requirement("FR-TST-076")]
    public void Attribution_RedistributedFileWithNone_IsAWarning()
    {
        LicenseVerdict warned = Evaluate("CC-BY-4.0", source: "https://example.com/x.pptx", redistributable: true, attribution: "none");
        LicenseVerdict given = Evaluate("CC-BY-4.0", source: "https://example.com/x.pptx", redistributable: true, attribution: "Photo by A.");
        LicenseVerdict notRedistributed = Evaluate("CC-BY-4.0", source: "https://example.com/x.pptx", redistributable: false, attribution: "none");
        LicenseVerdict none = Evaluate("CC0-1.0", source: "https://example.com/x.pptx", redistributable: true, attribution: "none");

        LicenseFinding finding = warned.Findings.Single();
        Assert.AreEqual("LIC020", finding.Code);
        Assert.IsFalse(finding.IsError);
        Assert.AreEqual(0, given.Findings.Count);
        Assert.AreEqual(0, notRedistributed.Findings.Count);
        Assert.AreEqual(0, none.Findings.Count);
    }

    [TestMethod]
    [Requirement("FR-TST-070")]
    public void Verdict_IsDeterministic_FindingsAreSortedAndUnique()
    {
        LicenseVerdict first = Evaluate("Zed-9 AND Alpha-1 AND Zed-9", source: "https://example.com/x.pptx");
        LicenseVerdict second = Evaluate("Zed-9 AND Alpha-1 AND Zed-9", source: "https://example.com/x.pptx");

        Assert.AreEqual(2, first.Findings.Count);
        Assert.Contains("'Alpha-1'", first.Findings[0].Message);
        Assert.Contains("'Zed-9'", first.Findings[1].Message);
        CollectionAssert.AreEqual(first.Findings.ToArray(), second.Findings.ToArray());
    }

    // ----- add -----

    [TestMethod]
    [Requirement("FR-TST-070")]
    public void Add_UnknownLicense_IsRejectedAndNothingIsWritten()
    {
        using var repo = new CorpusRepo();
        string file = repo.Incoming("a.pptx", CorpusFixtures.Pptx("a"));

        ToolResult result = repo.Add(file, Team, "a", "Foo-1.0", "team");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode, result.Output);
        Assert.Contains("error LIC002: the license id 'Foo-1.0' is not in the pinned SPDX list", result.Output);
        Assert.Contains("corpus add: the license check failed; nothing was added (1 errors).", result.Output);
        Assert.IsFalse(File.Exists(repo.ManifestPath(Team)));
        Assert.IsFalse(Directory.Exists(repo.StoreDirectory), "nothing is uploaded");
    }

    [TestMethod]
    [Requirement("FR-TST-070")]
    public void Add_MissingLicense_IsAUsageError()
    {
        using var repo = new CorpusRepo();
        string file = repo.Incoming("a.pptx", CorpusFixtures.Pptx("a"));

        ToolResult missing = repo.Run("--store", repo.StoreDirectory, "add", file, "--group", Team, "--source", "team");
        ToolResult blank = repo.Add(file, Team, "a", "  ", "team");

        Assert.AreEqual(Cli.UsageError, missing.ExitCode);
        Assert.Contains("add needs --license", missing.Error);
        Assert.AreEqual(Cli.ValidationFailed, blank.ExitCode, blank.Output);
        Assert.Contains("error LIC001", blank.Output);
        Assert.IsFalse(File.Exists(repo.ManifestPath(Team)));
    }

    [TestMethod]
    [Requirement("FR-TST-070")]
    public void Add_UnrecordedPermission_IsRejectedAndRecordedPermissionIsAccepted()
    {
        using var repo = new CorpusRepo();
        string file = repo.Incoming("a.pptx", CorpusFixtures.Pptx("a"));

        ToolResult unrecorded = repo.Add(file, "public-web", "a", "LicenseRef-permission-1", "https://example.com/a.pptx");
        Assert.AreEqual(Cli.ValidationFailed, unrecorded.ExitCode, unrecorded.Output);
        Assert.Contains("error LIC004: the permission 'LicenseRef-permission-1' is not recorded in corpus/permissions.json", unrecorded.Output);
        Assert.IsFalse(File.Exists(repo.ManifestPath("public-web")));

        repo.WriteText("corpus/permissions.json", Permissions(("LicenseRef-permission-1", false)));
        ToolResult recorded = repo.Add(file, "public-web", "a", "LicenseRef-permission-1", "https://example.com/a.pptx");

        Assert.AreEqual(Cli.Success, recorded.ExitCode, recorded.Output + recorded.Error);
        using JsonDocument manifest = repo.ManifestJson("public-web");
        JsonElement entry = CorpusRepo.EntryOf(manifest, "public-web/a");
        Assert.AreEqual("LicenseRef-permission-1", entry.GetProperty("license").GetString());
        Assert.IsFalse(entry.GetProperty("redistributable").GetBoolean());
        Assert.Contains("the license does not allow embedding the file in packages or samples; it is tagged 'license:non-embeddable'", recorded.Output);
    }

    [TestMethod]
    [Requirement("FR-TST-070")]
    public void Add_InvalidPermissionsFile_RefusesToAdd()
    {
        using var repo = new CorpusRepo();
        repo.WriteText("corpus/permissions.json", "{ nope");

        ToolResult result = repo.Add(repo.Incoming("a.pptx", CorpusFixtures.Pptx("a")), Team, "a", "MIT", "team");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode, result.Output);
        Assert.Contains("corpus/permissions.json: error LIC050", result.Output);
        Assert.Contains("the permissions file is not valid; nothing was added", result.Output);
        Assert.IsFalse(File.Exists(repo.ManifestPath(Team)));
    }

    [TestMethod]
    [Requirement("FR-TST-075")]
    public void Add_TeamFileWithAnotherLicense_IsRejected()
    {
        using var repo = new CorpusRepo();
        string file = repo.Incoming("a.pptx", CorpusFixtures.Pptx("a"));

        ToolResult apache = repo.Add(file, Team, "a", "Apache-2.0", "team");
        ToolResult mit = repo.Add(file, Team, "a", "MIT", "team");
        ToolResult cc0 = repo.Add(repo.Incoming("b.pptx", CorpusFixtures.Pptx("b")), Team, "b", "CC0-1.0", "team");

        Assert.AreEqual(Cli.ValidationFailed, apache.ExitCode, apache.Output);
        Assert.Contains("error LIC005: a file the PowerSharp team authored must be licensed MIT or CC0-1.0 (FR-TST-075), not 'Apache-2.0'", apache.Output);
        Assert.AreEqual(Cli.Success, mit.ExitCode, mit.Output + mit.Error);
        Assert.AreEqual(Cli.Success, cc0.ExitCode, cc0.Output + cc0.Error);
    }

    [TestMethod]
    [Requirement("FR-TST-075")]
    public void Add_TeamFileMadeWithPowerPoint_NeedsVersionAndPurpose()
    {
        using var repo = new CorpusRepo();
        string file = repo.Incoming("a.pptx", CorpusFixtures.Pptx("a"));

        ToolResult bare = repo.Add(file, Team, "a", "MIT", "team", "--producer", "PowerPoint");
        ToolResult complete = repo.Add(file, Team, "a", "MIT", "team", "--producer", "PowerPoint", "--producer-version", "16.0", "--notes", "Smoke deck", "--attribution", "Copyright (c) 2026 A. Author");

        Assert.AreEqual(Cli.ValidationFailed, bare.ExitCode, bare.Output);
        Assert.Contains("error LIC010: a file the team created with PowerPoint or LibreOffice records the tool version", bare.Output);
        Assert.Contains("error LIC010: a file the team created with PowerPoint or LibreOffice records its purpose", bare.Output);
        Assert.Contains("(2 errors)", bare.Output);
        Assert.AreEqual(Cli.Success, complete.ExitCode, complete.Output + complete.Error);
    }

    [TestMethod]
    [Requirement("FR-TST-072")]
    public void Add_CopyleftFile_IsTaggedNonEmbeddable_AndPermissiveFileIsNot()
    {
        using var repo = new CorpusRepo();

        ToolResult copyleft = repo.Add(repo.Incoming("lo.pptx", CorpusFixtures.Pptx("lo")), "libreoffice", "lo", "MPL-2.0", "https://example.com/lo.pptx", "--manual-tag", "smoke");
        ToolResult permissive = repo.Add(repo.Incoming("ok.pptx", CorpusFixtures.Pptx("ok")), "public-web", "ok", "CC-BY-4.0", "https://example.com/ok.pptx");

        Assert.AreEqual(Cli.Success, copyleft.ExitCode, copyleft.Output + copyleft.Error);
        Assert.Contains("the license does not allow embedding the file in packages or samples; it is tagged 'license:non-embeddable' (FR-TST-072)", copyleft.Output);
        Assert.AreEqual(Cli.Success, permissive.ExitCode, permissive.Output + permissive.Error);
        Assert.DoesNotContain("non-embeddable", permissive.Output);
        using JsonDocument libre = repo.ManifestJson("libreoffice");
        string[] manual = [.. CorpusRepo.EntryOf(libre, "libreoffice/lo").GetProperty("manualTags").EnumerateArray().Select(static t => t.GetString()!)];
        CollectionAssert.AreEqual(s_nonEmbeddableThenSmoke, manual, "manual tags stay sorted");
        using JsonDocument web = repo.ManifestJson("public-web");
        Assert.AreEqual(0, CorpusRepo.EntryOf(web, "public-web/ok").GetProperty("manualTags").GetArrayLength());
        Assert.AreEqual(Cli.Success, repo.Run("validate").ExitCode);
    }

    [TestMethod]
    [Requirement("FR-TST-071")]
    public void Add_RedistributableUnderARestrictedLicense_IsRejected()
    {
        using var repo = new CorpusRepo();
        string file = repo.Incoming("a.pptx", CorpusFixtures.Pptx("a"));

        ToolResult marked = repo.Add(file, "public-web", "a", "CC-BY-NC-4.0", "https://example.com/a.pptx", "--redistributable");
        ToolResult kept = repo.Add(file, "public-web", "a", "CC-BY-NC-4.0", "https://example.com/a.pptx");

        Assert.AreEqual(Cli.ValidationFailed, marked.ExitCode, marked.Output);
        Assert.Contains("error LIC006", marked.Output);
        Assert.AreEqual(Cli.Success, kept.ExitCode, kept.Output + kept.Error);
    }

    [TestMethod]
    [Requirement("FR-TST-076")]
    public void Add_RedistributedFileWithoutAttribution_PrintsAWarningAfterTheSummary()
    {
        using var repo = new CorpusRepo();

        ToolResult result = repo.Add(repo.Incoming("a.pptx", CorpusFixtures.Pptx("a")), "public-web", "a", "CC-BY-4.0", "https://example.com/a.pptx", "--redistributable");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output + result.Error);
        Assert.StartsWith("corpus add: public-web/a (pptx,", result.Output);
        Assert.Contains("warning LIC020", result.Output);
    }

    // ----- check-licenses -----

    [TestMethod]
    [Requirement("FR-TST-070")]
    [Requirement("FR-TST-072")]
    public void CheckLicenses_CleanCorpus_Succeeds()
    {
        using var repo = new CorpusRepo();
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("a.pptx", CorpusFixtures.Pptx("a")), Team, "a", "MIT", "team").ExitCode);
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("b.pptx", CorpusFixtures.Pptx("b")), "libreoffice", "b", "MPL-2.0", "https://example.com/b.pptx").ExitCode);

        ToolResult result = repo.Run("check-licenses");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output);
        Assert.AreEqual("corpus check-licenses: 2 entries, 0 errors, 0 warnings (SPDX list " + SpdxLicenseList.Default.Version + ").\n", result.Output);
    }

    [TestMethod]
    [Requirement("FR-TST-070")]
    [Requirement("FR-TST-072")]
    [Requirement("FR-TST-075")]
    public void CheckLicenses_FindsEveryKindOfProblemWithLines()
    {
        using var repo = new CorpusRepo();
        string sha = CorpusRepo.Sha256Of([1]);
        repo.WriteManifest(
            "public-web",
            CorpusRepo.Entry("public-web/copyleft", sha, "GPL-3.0-only", "https://example.com/1"),
            CorpusRepo.Entry("public-web/tagged", CorpusRepo.Sha256Of([2]), "GPL-3.0-only", "https://example.com/2"),
            CorpusRepo.Entry("public-web/unknown", CorpusRepo.Sha256Of([3]), "Nope-1.0", "https://example.com/3"),
            CorpusRepo.Entry("public-web/permission", CorpusRepo.Sha256Of([4]), "LicenseRef-permission-9", "https://example.com/4"));
        repo.WriteManifest("team-authored", CorpusRepo.Entry("team-authored/apache", CorpusRepo.Sha256Of([5]), "Apache-2.0", "team", producer: "unknown"));
        repo.WriteText("corpus/manifest/public-web.json", repo.ManifestText("public-web").Replace("\"manualTags\": []", "\"manualTags\": [\"license:non-embeddable\"]", StringComparison.Ordinal).Replace("\"id\": \"public-web/copyleft\"", "\"id\": \"public-web/copyleft\"", StringComparison.Ordinal));
        // The first entry lost its tag again so that it is the one without it.
        string text = repo.ManifestText("public-web");
        int first = text.IndexOf("\"manualTags\": [\"license:non-embeddable\"]", StringComparison.Ordinal);
        repo.WriteText("corpus/manifest/public-web.json", string.Concat(text.AsSpan(0, first), "\"manualTags\": []", text.AsSpan(first + "\"manualTags\": [\"license:non-embeddable\"]".Length)));
        Assert.AreEqual(Cli.Success, repo.Run("validate").ExitCode);

        ToolResult result = repo.Run("check-licenses");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode, result.Output);
        string[] lines = result.Output.TrimEnd().Split('\n');
        Assert.AreEqual(5, lines.Length, result.Output);
        Assert.StartsWith("corpus/manifest/public-web.json(", lines[0]);
        Assert.Contains("error LIC030: public-web/copyleft: the license is not embeddable", lines[0]);
        Assert.Contains("error LIC004: public-web/permission:", lines[1]);
        Assert.Contains("error LIC002: public-web/unknown: the license id 'Nope-1.0'", lines[2]);
        Assert.Contains("team-authored.json(", lines[3]);
        Assert.Contains("error LIC005: team-authored/apache:", lines[3]);
        Assert.AreEqual("corpus check-licenses: 5 entries, 4 errors, 0 warnings (SPDX list " + SpdxLicenseList.Default.Version + ").", lines[4]);
        Assert.IsFalse(result.Output.Contains("public-web/tagged", StringComparison.Ordinal), "an entry with the tag is fine");
        int lineOfCopyleft = int.Parse(lines[0].Split('(')[1].Split(')')[0], System.Globalization.CultureInfo.InvariantCulture);
        Assert.AreEqual("      \"license\": \"GPL-3.0-only\",", repo.ManifestText("public-web").Split('\n')[lineOfCopyleft - 1], "the line points at the license of the entry");
    }

    [TestMethod]
    [Requirement("FR-TST-070")]
    public void CheckLicenses_SkipsRetiredEntries_AndRefusesInvalidManifests()
    {
        using var repo = new CorpusRepo();
        JsonObject retired = CorpusRepo.Entry("public-web/old", CorpusRepo.Sha256Of([1]), "Nope-1.0", "https://example.com/1");
        retired["status"] = "retired";
        retired["notes"] = "gone";
        repo.WriteManifest("public-web", retired);

        ToolResult skipped = repo.Run("check-licenses");
        repo.WriteText("corpus/manifest/broken.json", "{");
        ToolResult invalid = repo.Run("check-licenses");

        Assert.AreEqual(Cli.Success, skipped.ExitCode, skipped.Output);
        Assert.Contains("0 entries, 0 errors", skipped.Output);
        Assert.AreEqual(Cli.ValidationFailed, invalid.ExitCode);
        Assert.Contains("the manifests are not valid; run 'validate' and fix them first", invalid.Output);
    }

    [TestMethod]
    [Requirement("FR-TST-070")]
    public void CheckLicenses_ReportsAnInvalidPermissionsFile()
    {
        using var repo = new CorpusRepo();
        repo.WriteText("corpus/permissions.json", "[]");

        ToolResult result = repo.Run("check-licenses");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode, result.Output);
        Assert.Contains("corpus/permissions.json: error LIC050", result.Output);
    }

    // ----- notices -----

    [TestMethod]
    [Requirement("FR-TST-076")]
    public void Notices_ListRedistributedFilesWhoseLicensesRequireAttribution_Deterministically()
    {
        using var repo = new CorpusRepo();
        AddNoticeCorpus(repo);

        ToolResult first = repo.Run("notices");
        string text = repo.ReadText("THIRD-PARTY-NOTICES.md");
        ToolResult second = repo.Run("notices");

        Assert.AreEqual(Cli.Success, first.ExitCode, first.Output);
        Assert.AreEqual("corpus notices: THIRD-PARTY-NOTICES.md updated (4 entries).\n", first.Output);
        Assert.AreEqual("corpus notices: THIRD-PARTY-NOTICES.md unchanged (4 entries).\n", second.Output);
        Assert.AreEqual(text, repo.ReadText("THIRD-PARTY-NOTICES.md"), "running twice gives identical bytes");
        Assert.AreEqual(
            "# Third-party notices\n\n"
            + NoticesCommand.BeginMarker + "\n"
            + "## Test corpus files\n\n"
            + "The test corpus files below are redistributed under licenses that require attribution (spec 36, FR-TST-076). Files that are not redistributed, and files under licenses without that requirement, are not listed. Files under copyleft licenses are only used for testing and are never embedded in packages or samples.\n\n"
            + "- `libreoffice/impress`: license `MPL-2.0`; source https://example.com/impress.pptx; attribution: see the license text\n"
            + "- `public-web/photo`: license `CC-BY-4.0`; source https://example.com/photo.pptx; attribution: Photo by A. Photographer, https://example.com/a\n"
            + "- `team-authored/mit`: license `MIT`; source the PowerSharp team; attribution: Copyright (c) 2026 PowerSharp contributors\n"
            + "- `team-authored/mit-and-cc-by`: license `MIT AND CC-BY-4.0`; source https://example.com/both.pptx; attribution: see the license text\n"
            + NoticesCommand.EndMarker + "\n",
            text);
        Assert.DoesNotContain("cc0", text, "CC0-1.0 needs no attribution");
        Assert.DoesNotContain("private", text, "a file that is not redistributed is not listed");
        Assert.DoesNotContain("retired", text, "a retired file is not listed");
    }

    [TestMethod]
    [Requirement("FR-TST-076")]
    public void Notices_KeepTheRestOfTheFile_AndFollowTheCorpus()
    {
        using var repo = new CorpusRepo();
        repo.WriteText("THIRD-PARTY-NOTICES.md", "# Third-party notices\n\nIntro text.\n\n## Other\n\nAfter.\n");
        Assert.AreEqual(Cli.Success, repo.Run("notices").ExitCode);
        string empty = repo.ReadText("THIRD-PARTY-NOTICES.md");
        Assert.StartsWith("# Third-party notices\n\nIntro text.\n\n## Other\n\nAfter.\n\n" + NoticesCommand.BeginMarker + "\n## Test corpus files\n", empty);
        Assert.Contains("No redistributed corpus file requires attribution.\n" + NoticesCommand.EndMarker + "\n", empty);

        // The block is in the middle of the file now; the text around it stays as it is.
        repo.WriteText("THIRD-PARTY-NOTICES.md", empty.Replace(NoticesCommand.EndMarker + "\n", NoticesCommand.EndMarker + "\n\n## Later section\n\nTail.\n", StringComparison.Ordinal));
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("a.pptx", CorpusFixtures.Pptx("a")), "public-web", "a", "BSD-3-Clause", "https://example.com/a.pptx", "--redistributable", "--attribution", "Copyright A").ExitCode);

        ToolResult result = repo.Run("notices");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Output);
        string text = repo.ReadText("THIRD-PARTY-NOTICES.md");
        Assert.StartsWith("# Third-party notices\n\nIntro text.\n\n## Other\n\nAfter.\n\n" + NoticesCommand.BeginMarker, text);
        Assert.Contains("- `public-web/a`: license `BSD-3-Clause`; source https://example.com/a.pptx; attribution: Copyright A\n" + NoticesCommand.EndMarker + "\n\n## Later section\n\nTail.\n", text);
        Assert.AreEqual(1, CountOf(text, NoticesCommand.BeginMarker));
    }

    [TestMethod]
    [Requirement("FR-TST-076")]
    public void Notices_Check_ReportsAnOutOfDateFileWithoutWriting()
    {
        using var repo = new CorpusRepo();
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("a.pptx", CorpusFixtures.Pptx("a")), "public-web", "a", "MIT", "https://example.com/a.pptx", "--redistributable", "--attribution", "Copyright A").ExitCode);

        ToolResult missing = repo.Run("notices", "--check");
        Assert.AreEqual(Cli.ValidationFailed, missing.ExitCode, missing.Output);
        Assert.Contains("THIRD-PARTY-NOTICES.md: error NOT001: the corpus notices are out of date; run 'powersharp-corpus notices'", missing.Output);
        Assert.IsFalse(File.Exists(Path.Combine(repo.Root, "THIRD-PARTY-NOTICES.md")), "--check never writes");

        Assert.AreEqual(Cli.Success, repo.Run("notices").ExitCode);
        ToolResult current = repo.Run("notices", "--check");
        Assert.AreEqual(Cli.Success, current.ExitCode, current.Output);
        Assert.AreEqual("corpus notices: THIRD-PARTY-NOTICES.md is up to date (1 entries).\n", current.Output);

        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("b.pptx", CorpusFixtures.Pptx("b")), "public-web", "b", "MIT", "https://example.com/b.pptx", "--redistributable", "--attribution", "Copyright B").ExitCode);
        Assert.AreEqual(Cli.ValidationFailed, repo.Run("notices", "--check").ExitCode);
    }

    [TestMethod]
    [Requirement("FR-TST-076")]
    public void Notices_KeepTheLineEndsOfTheFile()
    {
        using var repo = new CorpusRepo();
        repo.WriteText("THIRD-PARTY-NOTICES.md", "# Third-party notices\r\n\r\nIntro.\r\n");

        Assert.AreEqual(Cli.Success, repo.Run("notices").ExitCode);

        string text = repo.ReadText("THIRD-PARTY-NOTICES.md");
        Assert.Contains("\r\n" + NoticesCommand.BeginMarker + "\r\n## Test corpus files\r\n", text);
        Assert.AreEqual(text.Count(static c => c == '\n'), text.Count(static c => c == '\r'), "every line end is CRLF");
        Assert.AreEqual(Cli.Success, repo.Run("notices", "--check").ExitCode);
    }

    [TestMethod]
    [Requirement("FR-TST-076")]
    public void Notices_DamagedMarkers_AreReportedAndNothingIsWritten()
    {
        using var repo = new CorpusRepo();
        string damaged = "# Notices\n\n" + NoticesCommand.BeginMarker + "\nbody without an end\n";
        repo.WriteText("THIRD-PARTY-NOTICES.md", damaged);

        ToolResult result = repo.Run("notices");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode, result.Output);
        Assert.Contains("THIRD-PARTY-NOTICES.md: error NOT002", result.Output);
        Assert.AreEqual(damaged, repo.ReadText("THIRD-PARTY-NOTICES.md"));
    }

    [TestMethod]
    [Requirement("FR-TST-076")]
    public void Notices_WithALicenseProblem_WritesNothing()
    {
        using var repo = new CorpusRepo();
        JsonObject entry = CorpusRepo.Entry("public-web/x", CorpusRepo.Sha256Of([1]), "Nope-1.0", "https://example.com/1", redistributable: true, attribution: "A");
        repo.WriteManifest("public-web", entry);

        ToolResult result = repo.Run("notices");

        Assert.AreEqual(Cli.ValidationFailed, result.ExitCode, result.Output);
        Assert.Contains("error LIC002: public-web/x:", result.Output);
        Assert.Contains("the license check failed; nothing was written (1 errors).", result.Output);
        Assert.IsFalse(File.Exists(Path.Combine(repo.Root, "THIRD-PARTY-NOTICES.md")));
    }

    [TestMethod]
    [Requirement("FR-TST-041")]
    public void Help_ListsTheLicenseCommandsAndCodes()
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };

        int exitCode = Cli.Run(["help"], output, error, Environment.CurrentDirectory);

        Assert.AreEqual(Cli.Success, exitCode);
        foreach (string text in new[] { "  check-licenses", "  notices [--check]", "LIC001", "LIC030", "NOT001", "license:non-embeddable" })
        {
            Assert.Contains(text, output.ToString());
        }
    }

    private static void AddNoticeCorpus(CorpusRepo repo)
    {
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("mit.pptx", CorpusFixtures.Pptx("mit")), Team, "mit", "MIT", "team", "--redistributable", "--attribution", "Copyright (c) 2026 PowerSharp contributors").ExitCode);
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("cc0.pptx", CorpusFixtures.Pptx("cc0")), Team, "cc0", "CC0-1.0", "team", "--redistributable").ExitCode);
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("both.pptx", CorpusFixtures.Pptx("both")), Team, "mit-and-cc-by", "MIT AND CC-BY-4.0", "https://example.com/both.pptx", "--redistributable").ExitCode);
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("photo.pptx", CorpusFixtures.Pptx("photo")), "public-web", "photo", "CC-BY-4.0", "https://example.com/photo.pptx", "--redistributable", "--attribution", "Photo by A. Photographer,   https://example.com/a").ExitCode);
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("impress.pptx", CorpusFixtures.Pptx("impress")), "libreoffice", "impress", "MPL-2.0", "https://example.com/impress.pptx", "--redistributable").ExitCode);
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("private.pptx", CorpusFixtures.Pptx("private")), "public-web", "private", "CC-BY-4.0", "https://example.com/private.pptx").ExitCode);
        Assert.AreEqual(Cli.Success, repo.Add(repo.Incoming("retired.pptx", CorpusFixtures.Pptx("retired")), "public-web", "retired", "CC-BY-4.0", "https://example.com/retired.pptx", "--redistributable").ExitCode);
        Assert.AreEqual(Cli.Success, repo.Run("retire", "public-web/retired", "--reason", "gone").ExitCode);
    }

    private static LicenseVerdict Evaluate(
        string license,
        string source = "https://example.com/a.pptx",
        bool redistributable = false,
        string producer = "unknown",
        string producerVersion = "unknown",
        string attribution = "none",
        string? notes = null,
        PermissionRegistry? registry = null)
    {
        return LicenseChecker.Evaluate(
            new LicenseSubject(license, source, redistributable, producer, producerVersion, attribution, notes),
            SpdxLicenseList.Default,
            registry ?? s_noPermissions);
    }

    private static string Permissions(params (string Id, bool Redistributable)[] items)
    {
        IEnumerable<string> entries = items.Select(static i => $$"""{ "id": "{{i.Id}}", "grantor": "Example Corp.", "date": "2026-02-03", "scope": "Test decks for PowerSharp", "redistributable": {{(i.Redistributable ? "true" : "false")}} }""");
        return "{ \"permissions\": [ " + string.Join(", ", entries) + " ] }";
    }

    private static int CountOf(string text, string value)
    {
        int count = 0;
        for (int index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + 1, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
