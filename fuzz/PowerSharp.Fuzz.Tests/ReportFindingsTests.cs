// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.Fuzz.Campaign;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the automatic finding reports of T36.23.02 (FR-TST-241, FR-TST-503) with fixture findings: the route of each kind, the text of
/// the reports (no input, no message), the de-duplication against the open reports, the limit per night and the command line.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ReportFindingsTests
{
    private const string Payload = "SECRET-INPUT-PAYLOAD-4711";

    private static readonly DateTimeOffset s_first = new(2026, 12, 11, 2, 30, 15, TimeSpan.Zero);

    private static readonly DateTimeOffset s_last = new(2026, 12, 11, 3, 45, 59, TimeSpan.FromHours(1));

    // The SHA-256 of the three bytes "abc" (FIPS 180-4, appendix B.1).
    private const string AbcSha256 = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

    private static Finding Make(
        string target,
        FindingKind kind,
        string frame = "PowerSharp.Xml.Reader.Parse",
        string? exceptionType = "System.InvalidOperationException",
        string message = "plain message",
        byte[]? input = null,
        byte[]? minimized = null,
        long seed = 42)
    {
        string trace = $"   at {frame}(Int32 depth) in Reader.cs:line 12\n   at PowerSharp.Xml.Reader.Read() in Reader.cs:line 30";
        return new Finding
        {
            Target = target,
            Kind = kind,
            Signature = StackSignature.FromStackTraceText(kind, exceptionType, trace),
            Message = message,
            Input = input ?? Encoding.UTF8.GetBytes(Payload),
            // A null array would convert to a present, empty memory, so the null is typed as the nullable memory.
            Minimized = minimized is null ? default(ReadOnlyMemory<byte>?) : new ReadOnlyMemory<byte>(minimized),
            Seed = seed,
            EngineName = "PowerSharp.Fuzz",
            EngineVersion = "0.1.0",
            FirstSeen = s_first,
            LastSeen = s_last,
        };
    }

    private static IReadOnlyList<StoredFinding> Store(TestTempDirectory temp, params Finding[] findings)
    {
        var store = new FindingStore(temp.GetPath("store"));
        foreach (Finding finding in findings)
        {
            _ = store.Add(finding);
        }

        return store.Load();
    }

    private static (int ExitCode, string Output) Invoke(params string[] args)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };
        int exitCode = Program.Run(args, output, error, new TargetRegistry());
        return (exitCode, output + error.ToString());
    }

    // ----- the route -----

    [TestMethod]
    [Requirement("FR-TST-503")]
    [DataRow(FindingKind.WorkerCrash, FindingRoute.Security)]
    [DataRow(FindingKind.StackOverflow, FindingRoute.Security)]
    [DataRow(FindingKind.DebugAssertion, FindingRoute.Security)]
    [DataRow(FindingKind.UnexpectedException, FindingRoute.Security)]
    [DataRow(FindingKind.MemoryBudgetExceeded, FindingRoute.Security)]
    [DataRow(FindingKind.TimeBudgetExceeded, FindingRoute.Security)]
    [DataRow(FindingKind.DeterminismDifference, FindingRoute.Public)]
    [DataRow((FindingKind)99, FindingRoute.Security)]
    public void RouteOf_OnlyADeterminismDifferenceIsPublic_AnUnknownKindIsPrivate(FindingKind kind, FindingRoute expected)
    {
        Assert.AreEqual(expected, FindingReporter.RouteOf(kind));
    }

    [TestMethod]
    [Requirement("FR-TST-241")]
    public void Plan_NewSignatures_OpenOneReportEachInTheirRoute()
    {
        using var temp = new TestTempDirectory();
        IReadOnlyList<StoredFinding> findings = Store(
            temp,
            Make("alpha", FindingKind.UnexpectedException),
            Make("beta", FindingKind.DeterminismDifference, exceptionType: null));

        FindingReportPlan plan = FindingReporter.Plan(findings, new ReportFindingsOptions());

        Assert.HasCount(2, plan.Issues);
        FindingIssue alpha = plan.Issues[0];
        FindingIssue beta = plan.Issues[1];
        Assert.AreEqual(FindingRoute.Security, alpha.Route);
        Assert.AreEqual(FindingRoute.Public, beta.Route);
        Assert.AreEqual($"[fuzz] alpha: UnexpectedException ({findings[0].Signature.Hash})", alpha.Title);
        Assert.AreEqual($"[fuzz] beta: DeterminismDifference ({findings[1].Signature.Hash})", beta.Title);
        Assert.AreEqual($"security/alpha-{findings[0].Signature.Hash}.json", alpha.FileName);
        Assert.AreEqual($"public/beta-{findings[1].Signature.Hash}.md", beta.FileName);
        Assert.AreEqual(1, plan.SecurityCount);
        Assert.AreEqual(1, plan.PublicCount);
        Assert.AreEqual(0, plan.AlreadyReported);
        Assert.AreEqual(0, plan.NotOpened);
    }

    // ----- the text -----

    [TestMethod]
    [Requirement("FR-TST-241")]
    public void Report_HoldsTargetSignatureAndTheReferenceToTheMinimizedInput()
    {
        using var temp = new TestTempDirectory();
        Finding finding = Make("alpha", FindingKind.UnexpectedException, input: Encoding.UTF8.GetBytes("xxabcxx"), minimized: Encoding.UTF8.GetBytes("abc"));
        IReadOnlyList<StoredFinding> findings = Store(temp, finding);
        string hash = findings[0].Signature.Hash;

        FindingReportPlan plan = FindingReporter.Plan(findings, new ReportFindingsOptions { RunUrl = "https://github.com/example/repo/actions/runs/77" });

        string body = plan.Issues[0].Body;
        Assert.Contains("| Target | `alpha` |", body);
        Assert.Contains("| Kind | `UnexpectedException` |", body);
        Assert.Contains($"| Signature | `{hash}` |", body);
        Assert.Contains("| Exception | `System.InvalidOperationException` |", body);
        Assert.Contains("| Engine | `PowerSharp.Fuzz 0.1.0` |", body);
        Assert.Contains("| Seed | `42` |", body);
        Assert.Contains("| First seen | 2026-12-11T02:30:15Z |", body);
        Assert.Contains("| Last seen | 2026-12-11T02:45:59Z |", body, "Times are written in UTC (03:45:59 at +01:00).");
        Assert.Contains("| Run | https://github.com/example/repo/actions/runs/77 |", body);
        Assert.Contains($"| Reference | `alpha/{hash}/minimized.bin` |", body);
        Assert.Contains("| Minimized | yes, from 7 to 3 bytes |", body);
        Assert.Contains("| Size | 3 bytes |", body);
        Assert.Contains($"| SHA-256 | `{AbcSha256}` |", body);
        Assert.Contains("```text\nkind: UnexpectedException\nexception: System.InvalidOperationException\nat PowerSharp.Xml.Reader.Parse\nat PowerSharp.Xml.Reader.Read\n```", body);
    }

    [TestMethod]
    [Requirement("FR-TST-241")]
    public void Report_OfAFindingThatIsNotMinimized_ReferencesTheInputAsFound()
    {
        using var temp = new TestTempDirectory();
        IReadOnlyList<StoredFinding> findings = Store(temp, Make("alpha", FindingKind.WorkerCrash, exceptionType: null, input: Encoding.UTF8.GetBytes("abc")));
        string hash = findings[0].Signature.Hash;

        FindingReportPlan plan = FindingReporter.Plan(findings, new ReportFindingsOptions());

        string body = plan.Issues[0].Body;
        Assert.Contains($"| Reference | `alpha/{hash}/input.bin` |", body);
        Assert.Contains("| Minimized | no, the reference is the input as found |", body);
        Assert.Contains($"| SHA-256 | `{AbcSha256}` |", body);
        Assert.Contains("| Exception | none |", body);
        Assert.Contains("exception: -\n", body);
        Assert.DoesNotContain("| Run |", body);
    }

    [TestMethod]
    [Requirement("FR-TST-241")]
    [Requirement("FR-TST-483")]
    [DataRow(FindingKind.UnexpectedException)]
    [DataRow(FindingKind.DeterminismDifference)]
    public void Report_NeverHoldsTheInputTheMessageOrAMention(FindingKind kind)
    {
        using var temp = new TestTempDirectory();
        byte[] input = Encoding.UTF8.GetBytes(Payload);
        // The message quotes the input and mentions a person; the exception type and the frame carry odd characters.
        Finding finding = Make(
            "alpha",
            kind,
            frame: "PowerSharp.Evil@Ty|pe.Par`se",
            exceptionType: "Evil@Type|x",
            message: "bad element '" + Payload + "' @maintainer <script>",
            input: input,
            minimized: input);
        IReadOnlyList<StoredFinding> findings = Store(temp, finding);

        FindingReportPlan plan = FindingReporter.Plan(findings, new ReportFindingsOptions());

        FindingIssue issue = plan.Issues.Single();
        foreach (string text in new[] { issue.Body, issue.Content, issue.Title })
        {
            Assert.DoesNotContain(Payload, text);
            Assert.DoesNotContain(Convert.ToBase64String(input), text);
            Assert.DoesNotContain(Convert.ToHexStringLower(input), text);
            Assert.DoesNotContain("maintainer", text);
            Assert.DoesNotContain("<script>", text);
            Assert.DoesNotContain("@", text);
        }

        Assert.Contains("`Evil?Type?x`", issue.Body);
        // The signature drops the backtick of generic arity before the report sees the frame; the report keeps what is left safe.
        Assert.Contains("at PowerSharp.Evil?Ty?pe.Parse\n", issue.Body);
        foreach (string line in issue.Body.Split('\n').Where(static line => line.StartsWith('|') && !line.StartsWith("|---", StringComparison.Ordinal)))
        {
            Assert.AreEqual(3, line.Count(static c => c == '|'), "A table row has no stray separator: " + line);
        }
    }

    [TestMethod]
    [Requirement("FR-TST-503")]
    public void SecurityReport_IsTheRequestOfADraftAdvisory_WithThePrivateNotice()
    {
        using var temp = new TestTempDirectory();
        IReadOnlyList<StoredFinding> findings = Store(
            temp,
            Make("alpha", FindingKind.StackOverflow, exceptionType: null),
            Make("beta", FindingKind.UnexpectedException));

        FindingReportPlan plan = FindingReporter.Plan(findings, new ReportFindingsOptions());

        using var crash = JsonDocument.Parse(plan.Issues[0].Content);
        using var exception = JsonDocument.Parse(plan.Issues[1].Content);
        Assert.AreEqual(plan.Issues[0].Title, crash.RootElement.GetProperty("summary").GetString());
        Assert.AreEqual(plan.Issues[0].Body, crash.RootElement.GetProperty("description").GetString());
        Assert.AreEqual("medium", crash.RootElement.GetProperty("severity").GetString());
        Assert.AreEqual("low", exception.RootElement.GetProperty("severity").GetString());
        JsonElement package = crash.RootElement.GetProperty("vulnerabilities")[0].GetProperty("package");
        Assert.AreEqual("nuget", package.GetProperty("ecosystem").GetString());
        Assert.AreEqual("PowerSharp", package.GetProperty("name").GetString());
        Assert.StartsWith("A private draft.", plan.Issues[0].Body);
        Assert.IsTrue(plan.Issues[0].Content.EndsWith("}\n", StringComparison.Ordinal));
        Assert.DoesNotContain("\r", plan.Issues[0].Content);
    }

    [TestMethod]
    [Requirement("FR-TST-241")]
    public void PublicReport_IsMarkdown_AndSaysThatNothingIsAttached()
    {
        using var temp = new TestTempDirectory();
        IReadOnlyList<StoredFinding> findings = Store(temp, Make("beta", FindingKind.DeterminismDifference, exceptionType: null));

        FindingReportPlan plan = FindingReporter.Plan(findings, new ReportFindingsOptions());

        FindingIssue issue = plan.Issues.Single();
        Assert.AreEqual(issue.Body, issue.Content);
        Assert.StartsWith("The nightly fuzzing campaign found a new failure signature. This issue holds no input", issue.Body);
        Assert.Contains("The input is not attached", issue.Body);
        Assert.Contains("`PowerSharp.Fuzz promote`", issue.Body);
        Assert.DoesNotContain("\r", issue.Body);
    }

    // ----- the known reports -----

    [TestMethod]
    [Requirement("FR-TST-241")]
    public void Plan_SignaturesWithAnOpenReport_AreLeftOut_ByRoute()
    {
        using var temp = new TestTempDirectory();
        IReadOnlyList<StoredFinding> findings = Store(
            temp,
            Make("alpha", FindingKind.UnexpectedException),
            Make("beta", FindingKind.UnexpectedException, frame: "PowerSharp.Xml.Other.Parse"),
            Make("gamma", FindingKind.DeterminismDifference, exceptionType: null));
        string alpha = "alpha/" + findings[0].Signature.Hash;
        string gamma = "gamma/" + findings[2].Signature.Hash;

        // A public issue with the key of a private finding does not hide it; a private key does not hide a public finding.
        FindingReportPlan plan = FindingReporter.Plan(findings, new ReportFindingsOptions
        {
            KnownSecurity = new HashSet<string> { alpha, gamma },
            KnownPublic = new HashSet<string> { alpha },
        });

        Assert.HasCount(2, plan.Issues);
        CollectionAssert.AreEqual(new[] { "beta", "gamma" }, plan.Issues.Select(static issue => issue.Target).ToArray());
        Assert.AreEqual(1, plan.AlreadyReported);
    }

    [TestMethod]
    [Requirement("FR-TST-241")]
    public void ReadKnown_ReadsTheTitlesOfIssuesAndTheSummariesOfAdvisories()
    {
        const string Hash1 = "0123456789abcdef";
        const string Hash2 = "fedcba9876543210";
        string json = $$"""
            [
              { "title": "[fuzz] alpha: UnexpectedException ({{Hash1}})", "number": 1 },
              { "title": "Something else", "number": 2 },
              { "summary": "[fuzz] beta.v2: WorkerCrash ({{Hash2}})", "state": "draft" },
              { "summary": "[fuzz] gamma: WorkerCrash ({{Hash1}})", "state": "triage" }
            ]
            [
              { "title": "[fuzz] delta: TimeBudgetExceeded ({{Hash2}})" }
            ]
            { "title": "[fuzz] eps-1_x: DebugAssertion ({{Hash1}})" }
            """;

        HashSet<string> known = FindingReporter.ReadKnown(json);

        CollectionAssert.AreEquivalent(
            new[] { "alpha/" + Hash1, "beta.v2/" + Hash2, "gamma/" + Hash1, "delta/" + Hash2, "eps-1_x/" + Hash1 },
            known.ToArray());
    }

    [TestMethod]
    [Requirement("FR-TST-241")]
    public void ReadKnown_IgnoresFinishedAdvisoriesAndTitlesThatDoNotStartWithTheKey()
    {
        const string Hash = "0123456789abcdef";
        string json = $$"""
            [
              { "summary": "[fuzz] alpha: WorkerCrash ({{Hash}})", "state": "published" },
              { "summary": "[fuzz] beta: WorkerCrash ({{Hash}})", "state": "closed" },
              { "summary": "[fuzz] gamma: WorkerCrash ({{Hash}})", "state": "withdrawn" },
              { "title": "Re: [fuzz] delta: WorkerCrash ({{Hash}})" },
              { "title": "[fuzz] eps: WorkerCrash (0123)" },
              { "title": "[fuzz] zeta: WorkerCrash ({{Hash.ToUpperInvariant()}})" },
              { "title": 7 },
              "text",
              [ { "title": "[fuzz] nested: WorkerCrash ({{Hash}})" } ]
            ]
            """;

        HashSet<string> known = FindingReporter.ReadKnown(json);

        CollectionAssert.AreEqual(new[] { "nested/" + Hash }, known.ToArray());
    }

    [TestMethod]
    public void ReadKnown_EmptyText_NoKeys_AndInvalidJson_IsAFormatError()
    {
        Assert.AreEqual(0, FindingReporter.ReadKnown(string.Empty).Count);
        Assert.AreEqual(0, FindingReporter.ReadKnown("[]\n").Count);
        _ = Assert.ThrowsExactly<FormatException>(static () => FindingReporter.ReadKnown("[{\"title\": "));
        _ = Assert.ThrowsExactly<FormatException>(static () => FindingReporter.ReadKnown("not json"));
    }

    [TestMethod]
    [Requirement("FR-TST-241")]
    public void Plan_TitlesOfAnEarlierNight_AreRecognisedAsKnown()
    {
        using var temp = new TestTempDirectory();
        IReadOnlyList<StoredFinding> findings = Store(
            temp,
            Make("alpha", FindingKind.UnexpectedException),
            Make("beta", FindingKind.DeterminismDifference, exceptionType: null));
        FindingReportPlan first = FindingReporter.Plan(findings, new ReportFindingsOptions());
        string publicJson = JsonSerializer.Serialize(first.Issues.Where(static issue => issue.Route == FindingRoute.Public).Select(static issue => new { title = issue.Title }));
        string securityJson = JsonSerializer.Serialize(first.Issues.Where(static issue => issue.Route == FindingRoute.Security).Select(static issue => new { summary = issue.Title, state = "draft" }));

        FindingReportPlan second = FindingReporter.Plan(findings, new ReportFindingsOptions
        {
            KnownPublic = FindingReporter.ReadKnown(publicJson),
            KnownSecurity = FindingReporter.ReadKnown(securityJson),
        });

        Assert.HasCount(2, first.Issues);
        Assert.IsEmpty(second.Issues);
        Assert.AreEqual(2, second.AlreadyReported);
    }

    // ----- limits and options -----

    [TestMethod]
    [Requirement("FR-TST-241")]
    public void Plan_AtTheLimitOfARoute_LeavesTheRestForTheNextNight()
    {
        using var temp = new TestTempDirectory();
        IReadOnlyList<StoredFinding> findings = Store(
            temp,
            Make("alpha", FindingKind.UnexpectedException, frame: "PowerSharp.A.One"),
            Make("alpha", FindingKind.UnexpectedException, frame: "PowerSharp.A.Two"),
            Make("alpha", FindingKind.UnexpectedException, frame: "PowerSharp.A.Three"),
            Make("beta", FindingKind.DeterminismDifference, exceptionType: null, frame: "PowerSharp.B.One"));

        FindingReportPlan plan = FindingReporter.Plan(findings, new ReportFindingsOptions { MaxPerRoute = 2 });

        Assert.AreEqual(4, plan.Findings);
        Assert.AreEqual(2, plan.SecurityCount);
        Assert.AreEqual(1, plan.PublicCount);
        Assert.AreEqual(1, plan.NotOpened);
        Assert.AreEqual(0, plan.AlreadyReported);
    }

    [TestMethod]
    public void Options_RejectAnUnusableLimitAndAnUnsafeRunAddress()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new ReportFindingsOptions { MaxPerRoute = 0 });
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new ReportFindingsOptions { RunUrl = "http://github.com/o/r/actions/runs/1" });
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new ReportFindingsOptions { RunUrl = "https://github.com/o/r/actions/runs/1 [x](https://evil.example)" });
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new ReportFindingsOptions { RunUrl = "https://github.com/o/r?x=<b>" });
        Assert.AreEqual("https://github.com/o/r/actions/runs/1", new ReportFindingsOptions { RunUrl = "https://github.com/o/r/actions/runs/1" }.RunUrl);
    }

    // ----- the files -----

    [TestMethod]
    [Requirement("FR-TST-241")]
    public void Write_WritesThePlanTheSummaryAndTheFileOfEachReport()
    {
        using var temp = new TestTempDirectory();
        IReadOnlyList<StoredFinding> findings = Store(
            temp,
            Make("alpha", FindingKind.UnexpectedException),
            Make("beta", FindingKind.DeterminismDifference, exceptionType: null),
            Make("gamma", FindingKind.WorkerCrash, exceptionType: null));
        FindingReportPlan plan = FindingReporter.Plan(findings, new ReportFindingsOptions());
        string output = temp.GetPath("out");

        plan.Write(output);

        string alpha = findings[0].Signature.Hash;
        string beta = findings[1].Signature.Hash;
        string gamma = findings[2].Signature.Hash;
        string expectedPlan =
            $"security\tsecurity/alpha-{alpha}.json\t[fuzz] alpha: UnexpectedException ({alpha})\n"
            + $"public\tpublic/beta-{beta}.md\t[fuzz] beta: DeterminismDifference ({beta})\n"
            + $"security\tsecurity/gamma-{gamma}.json\t[fuzz] gamma: WorkerCrash ({gamma})\n";
        Assert.AreEqual(expectedPlan, File.ReadAllText(Path.Combine(output, "plan.tsv")));
        Assert.AreEqual(
            "### Fuzz findings\n\nFuzz findings: 3 stored, 0 already reported, 3 to open (2 private, 1 public), 0 left for the next night.\n",
            File.ReadAllText(Path.Combine(output, "summary.md")));
        Assert.AreEqual(plan.Issues[1].Content, File.ReadAllText(Path.Combine(output, "public", $"beta-{beta}.md")));
        Assert.AreEqual(plan.Issues[0].Content, File.ReadAllText(Path.Combine(output, "security", $"alpha-{alpha}.json")));
        Assert.IsFalse(File.ReadAllBytes(Path.Combine(output, "plan.tsv")).AsSpan().StartsWith(Encoding.UTF8.GetPreamble()));
    }

    [TestMethod]
    public void Summary_NamesNoTargetKindOrSignature()
    {
        using var temp = new TestTempDirectory();
        IReadOnlyList<StoredFinding> findings = Store(temp, Make("alpha-target", FindingKind.UnexpectedException));

        string summary = FindingReporter.Plan(findings, new ReportFindingsOptions()).ToSummary();

        Assert.DoesNotContain("alpha-target", summary);
        Assert.DoesNotContain("UnexpectedException", summary);
        Assert.DoesNotContain(findings[0].Signature.Hash, summary);
    }

    [TestMethod]
    public void Plan_NoFindings_IsEmpty()
    {
        FindingReportPlan plan = FindingReporter.Plan([], new ReportFindingsOptions());

        Assert.IsEmpty(plan.Issues);
        Assert.AreEqual(string.Empty, plan.ToTsv());
        Assert.AreEqual("Fuzz findings: 0 stored, 0 already reported, 0 to open (0 private, 0 public), 0 left for the next night.", plan.ToSummary());
    }

    // ----- the command line -----

    [TestMethod]
    [Requirement("FR-TST-241")]
    [Requirement("FR-TST-503")]
    public void Command_PlansTheReportsOfAStore_AndLeavesOutTheKnownOnes()
    {
        using var temp = new TestTempDirectory();
        IReadOnlyList<StoredFinding> findings = Store(
            temp,
            Make("alpha", FindingKind.UnexpectedException),
            Make("beta", FindingKind.DeterminismDifference, exceptionType: null),
            Make("gamma", FindingKind.WorkerCrash, exceptionType: null));
        string known = temp.GetPath("known-security.json");
        File.WriteAllText(known, $"[{{\"summary\": \"[fuzz] gamma: WorkerCrash ({findings[2].Signature.Hash})\", \"state\": \"draft\"}}]");
        string none = temp.GetPath("known-public.json");
        File.WriteAllText(none, "[]\n");

        (int exitCode, string output) = Invoke(
            "report-findings", "--findings", temp.GetPath("store"), "--out", temp.GetPath("out"), "--known-security", known, "--known-public", none, "--run-url", "https://github.com/o/r/actions/runs/9");

        Assert.AreEqual(Program.Success, exitCode, output);
        Assert.AreEqual("Fuzz findings: 3 stored, 1 already reported, 2 to open (1 private, 1 public), 0 left for the next night.\n", output);
        string[] lines = File.ReadAllLines(temp.GetPath("out", "plan.tsv"));
        CollectionAssert.AreEqual(
            new[] { "security", "public" },
            lines.Select(static line => line.Split('\t')[0]).ToArray());
        string body = File.ReadAllText(temp.GetPath("out", "public", $"beta-{findings[1].Signature.Hash}.md"));
        Assert.Contains("| Run | https://github.com/o/r/actions/runs/9 |", body);
        Assert.DoesNotContain(Payload, body);
        Assert.IsFalse(File.Exists(temp.GetPath("out", "security", $"gamma-{findings[2].Signature.Hash}.json")));
    }

    [TestMethod]
    [Requirement("FR-TST-241")]
    public void Command_AStoreWithoutFindings_WritesAnEmptyPlan()
    {
        using var temp = new TestTempDirectory();
        _ = Directory.CreateDirectory(temp.GetPath("store"));

        (int exitCode, string output) = Invoke("report-findings", "--findings", temp.GetPath("store"), "--out", temp.GetPath("out"));

        Assert.AreEqual(Program.Success, exitCode, output);
        Assert.AreEqual(string.Empty, File.ReadAllText(temp.GetPath("out", "plan.tsv")));
        Assert.Contains("0 stored", output);
    }

    [TestMethod]
    [DataRow("report-findings")]
    [DataRow("report-findings", "--findings", "s")]
    [DataRow("report-findings", "--out", "o")]
    [DataRow("report-findings", "--findings")]
    [DataRow("report-findings", "--findings", "no-such-store", "--out", "o")]
    [DataRow("report-findings", "--findings", ".", "--out", "o", "--max-issues", "0")]
    [DataRow("report-findings", "--findings", ".", "--out", "o", "--max-issues", "x")]
    [DataRow("report-findings", "--findings", ".", "--out", "o", "--run-url", "http://x.example/")]
    [DataRow("report-findings", "--findings", ".", "--out", "o", "--run-url", "https://x.example/ ![a](b)")]
    [DataRow("report-findings", "--findings", ".", "--out", "o", "--known-public", "no-such-file.json")]
    [DataRow("report-findings", "--findings", ".", "--out", "o", "--colour", "red")]
    [DataRow("report-findings", "--findings", ".", "--out", "o", "stray")]
    public void Command_BadArguments_AreUsageErrors(params string[] args)
    {
        (int exitCode, string output) = Invoke(args);

        Assert.AreEqual(Program.UsageError, exitCode);
        Assert.Contains("PowerSharp.Fuzz:", output);
    }

    [TestMethod]
    public void Command_AKnownFileThatIsNotJson_IsAUsageErrorThatNamesTheFile()
    {
        using var temp = new TestTempDirectory();
        _ = Directory.CreateDirectory(temp.GetPath("store"));
        string known = temp.GetPath("known.json");
        File.WriteAllText(known, "<html>rate limited</html>");

        (int exitCode, string output) = Invoke("report-findings", "--findings", temp.GetPath("store"), "--out", temp.GetPath("out"), "--known-public", known);

        Assert.AreEqual(Program.UsageError, exitCode);
        Assert.Contains("known.json", output);
        Assert.IsFalse(Directory.Exists(temp.GetPath("out")), "Nothing is planned when the known reports cannot be read.");
    }

    [TestMethod]
    public void Help_DescribesTheReportFindingsCommand()
    {
        (int exitCode, string output) = Invoke("help");

        Assert.AreEqual(Program.Success, exitCode);
        Assert.Contains("report-findings ", output);
        Assert.Contains("--known-security <file>", output);
    }
}
