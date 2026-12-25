using System.Globalization;
using System.Text.Json;

namespace PowerSharp.Reports;

/// <summary>An input of the dashboard that cannot be read.</summary>
internal sealed class DashboardInputException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="DashboardInputException"/> class.</summary>
    /// <param name="message">What is wrong.</param>
    public DashboardInputException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DashboardInputException"/> class.</summary>
    /// <param name="message">What is wrong.</param>
    /// <param name="innerException">The cause.</param>
    public DashboardInputException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DashboardInputException"/> class.</summary>
    public DashboardInputException()
        : base("The dashboard input is malformed.")
    {
    }
}

/// <summary>The test results of one leg (one runner or platform of the nightly job), read from the <c>outcomes.json</c> of powersharp-flaky.</summary>
/// <param name="Leg">The leg name: the folder of the file without a <c>test-results-</c> prefix, for example the RID.</param>
/// <param name="RunId">The CI run identifier stored in the file, or <see langword="null"/>.</param>
/// <param name="Commit">The commit stored in the file, or <see langword="null"/>.</param>
/// <param name="Attempts">How many attempts the run made (2 when failed tests were retried).</param>
/// <param name="Total">Tests of the run.</param>
/// <param name="Passed">Tests that passed on the first attempt.</param>
/// <param name="Failed">Tests that failed on every attempt.</param>
/// <param name="Flaky">Tests that failed and passed on the retry.</param>
/// <param name="Skipped">Skipped tests.</param>
/// <param name="Executions">Test executions of the run: every test once, plus every retry.</param>
/// <param name="PassedOmitted">The file lists no passed tests, so the suite rows are incomplete.</param>
internal sealed record TestLeg(
    string Leg,
    string? RunId,
    string? Commit,
    int Attempts,
    int Total,
    int Passed,
    int Failed,
    int Flaky,
    int Skipped,
    int Executions,
    bool PassedOmitted);

/// <summary>The counts of one suite on one leg.</summary>
/// <param name="Leg">The leg.</param>
/// <param name="Suite">The test assembly.</param>
/// <param name="Total">Tests listed for the suite.</param>
/// <param name="Passed">Passed tests.</param>
/// <param name="Failed">Failed tests.</param>
/// <param name="Flaky">Flaky tests.</param>
/// <param name="Skipped">Skipped tests.</param>
internal sealed record SuiteRow(string Leg, string Suite, int Total, int Passed, int Failed, int Flaky, int Skipped);

/// <summary>A failed or flaky test of one leg. The failure message is not kept: a test may quote the content of a corpus file in it (FR-TST-483).</summary>
/// <param name="Leg">The leg.</param>
/// <param name="Suite">The test assembly.</param>
/// <param name="Test">Class and display name of the test.</param>
/// <param name="Outcome"><c>failed</c> or <c>flaky</c>.</param>
internal sealed record TestProblem(string Leg, string Suite, string Test, string Outcome);

/// <summary>The test results of all legs.</summary>
/// <param name="Legs">The legs, ordered by name.</param>
/// <param name="Suites">The suite rows, ordered by leg and suite.</param>
/// <param name="Problems">The failed and flaky tests, ordered by suite, test and leg.</param>
internal sealed record TestResults(IReadOnlyList<TestLeg> Legs, IReadOnlyList<SuiteRow> Suites, IReadOnlyList<TestProblem> Problems);

/// <summary>Reads <c>outcomes.json</c> files (<c>powersharp-test-outcomes/1</c>, tools/flaky).</summary>
internal static class OutcomesReader
{
    /// <summary>The file name that a directory is searched for.</summary>
    public const string FileName = "outcomes.json";

    private const string LegPrefix = "test-results-";

    /// <summary>Reads the outcomes of the given files and directories.</summary>
    /// <param name="paths">Outcome files, or directories searched recursively for <c>outcomes.json</c>.</param>
    /// <returns>The results of all legs.</returns>
    /// <exception cref="DashboardInputException">A path is missing or a file is not an outcomes file.</exception>
    public static TestResults ReadAll(IEnumerable<string> paths)
    {
        List<string> files = [];
        foreach (string path in paths)
        {
            if (File.Exists(path))
            {
                files.Add(path);
            }
            else if (Directory.Exists(path))
            {
                files.AddRange(Directory.EnumerateFiles(path, FileName, SearchOption.AllDirectories));
            }
            else
            {
                throw new DashboardInputException($"the outcomes path '{path}' does not exist");
            }
        }

        files.Sort(StringComparer.Ordinal);
        List<TestLeg> legs = [];
        List<SuiteRow> suites = [];
        List<TestProblem> problems = [];
        foreach (string file in files.Distinct(StringComparer.Ordinal))
        {
            ReadFile(file, legs, suites, problems);
        }

        return new TestResults(
            [.. legs.OrderBy(l => l.Leg, StringComparer.Ordinal)],
            [.. suites.OrderBy(s => s.Leg, StringComparer.Ordinal).ThenBy(s => s.Suite, StringComparer.Ordinal)],
            [.. problems
                .OrderBy(p => p.Suite, StringComparer.Ordinal)
                .ThenBy(p => p.Test, StringComparer.Ordinal)
                .ThenBy(p => p.Leg, StringComparer.Ordinal)]);
    }

    /// <summary>Gets the leg name of an outcomes file: the name of its folder without the <c>test-results-</c> prefix.</summary>
    /// <param name="file">The path of the file.</param>
    /// <returns>The leg name; <c>run</c> when the file has no folder name.</returns>
    public static string LegName(string file)
    {
        string? folder = Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(file)));
        if (string.IsNullOrEmpty(folder))
        {
            return "run";
        }

        return folder.StartsWith(LegPrefix, StringComparison.Ordinal) && folder.Length > LegPrefix.Length ? folder[LegPrefix.Length..] : folder;
    }

    private static void ReadFile(string file, List<TestLeg> legs, List<SuiteRow> suites, List<TestProblem> problems)
    {
        string leg = LegName(file);
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            JsonElement root = document.RootElement;
            if (GetString(root, "schema") is not "powersharp-test-outcomes/1")
            {
                throw new DashboardInputException($"'{file}' is not a powersharp-test-outcomes/1 file");
            }

            JsonElement run = Property(root, "run");
            JsonElement summary = Property(root, "summary");
            int total = GetInt(summary, "total");
            int passed = GetInt(summary, "passed");
            int failed = GetInt(summary, "failed");
            int flaky = GetInt(summary, "flaky");
            int skipped = GetInt(summary, "skipped");

            Dictionary<string, int[]> perSuite = new(StringComparer.Ordinal);
            int listed = 0;
            int extraAttempts = 0;
            if (root.TryGetProperty("tests", out JsonElement tests) && tests.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement test in tests.EnumerateArray())
                {
                    string suite = GetString(test, "suite") ?? string.Empty;
                    string name = GetString(test, "test") ?? string.Empty;
                    string outcome = GetString(test, "outcome") ?? string.Empty;
                    listed++;
                    if (test.TryGetProperty("attempts", out JsonElement attempts) && attempts.ValueKind == JsonValueKind.Array)
                    {
                        extraAttempts += Math.Max(0, attempts.GetArrayLength() - 1);
                    }

                    if (!perSuite.TryGetValue(suite, out int[]? counts))
                    {
                        counts = new int[5];
                        perSuite[suite] = counts;
                    }

                    counts[0]++;
                    switch (outcome)
                    {
                        case "passed":
                            counts[1]++;
                            break;
                        case "failed":
                            counts[2]++;
                            problems.Add(new TestProblem(leg, suite, name, "failed"));
                            break;
                        case "flaky":
                            counts[3]++;
                            problems.Add(new TestProblem(leg, suite, name, "flaky"));
                            break;
                        default:
                            counts[4]++;
                            break;
                    }
                }
            }

            foreach (KeyValuePair<string, int[]> suite in perSuite)
            {
                suites.Add(new SuiteRow(leg, suite.Key, suite.Value[0], suite.Value[1], suite.Value[2], suite.Value[3], suite.Value[4]));
            }

            legs.Add(new TestLeg(
                leg,
                GetString(run, "id"),
                GetString(run, "commit"),
                run.TryGetProperty("attempts", out JsonElement attemptCount) && attemptCount.TryGetInt32(out int attemptsValue) ? attemptsValue : 1,
                total,
                passed,
                failed,
                flaky,
                skipped,
                total + extraAttempts,
                listed < total));
        }
        catch (JsonException ex)
        {
            throw new DashboardInputException($"'{file}' is not valid JSON: {ex.Message}", ex);
        }
        catch (IOException ex)
        {
            throw new DashboardInputException($"'{file}' cannot be read: {ex.Message}", ex);
        }
    }

    private static JsonElement Property(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Object
            ? value
            : throw new DashboardInputException($"the outcomes file has no '{name}' object");
    }

    private static string? GetString(JsonElement element, string name)
    {
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static int GetInt(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out JsonElement value) && value.TryGetInt32(out int number) ? number : 0;
    }
}

/// <summary>Which section of the dashboard a harness belongs to.</summary>
internal enum HarnessKind
{
    /// <summary>A corpus harness: round trip, schema, veraPDF, determinism and others. Reported as pass rate per subset.</summary>
    Corpus,

    /// <summary>A visual or parity harness. Reported with the distribution of its metrics.</summary>
    Visual,

    /// <summary>The fuzzing harness. Reported as statistics; its findings stay private (FR-TST-503).</summary>
    Fuzz,
}

/// <summary>A finding of a harness as the dashboard shows it: rule, level and a reference by corpus ID. The message is kept only for a redistributable file.</summary>
/// <param name="RuleId">The rule ID, for example <c>PSH-RT-004</c>.</param>
/// <param name="RuleName">The rule name, or an empty string.</param>
/// <param name="Level"><c>error</c>, <c>warning</c> or <c>note</c>.</param>
/// <param name="CorpusId">The corpus ID of the file, or <see langword="null"/> when the result has no <c>corpus://</c> location.</param>
/// <param name="Part">The part inside the file; <see langword="null"/> unless the file is redistributable.</param>
/// <param name="Message">The first line of the message; <see langword="null"/> unless the file is redistributable.</param>
internal sealed record FindingRow(string RuleId, string RuleName, string Level, string? CorpusId, string? Part, string? Message);

/// <summary>The distribution of one numeric metric over the results of a harness run.</summary>
/// <param name="Name">The metric name, a property name of the results.</param>
/// <param name="Count">Number of values.</param>
/// <param name="Min">Smallest value.</param>
/// <param name="Median">Median.</param>
/// <param name="Mean">Mean.</param>
/// <param name="Max">Largest value.</param>
internal sealed record MetricDistribution(string Name, int Count, double Min, double Median, double Mean, double Max);

/// <summary>The findings of one rule.</summary>
/// <param name="RuleId">The rule ID.</param>
/// <param name="RuleName">The rule name.</param>
/// <param name="Count">Results of the rule.</param>
internal sealed record RuleCount(string RuleId, string RuleName, int Count);

/// <summary>What a rule of the round trips through other formats accepted (FR-TST-096), from the notes that have the number.</summary>
/// <param name="RuleId">The rule ID, for example <c>NR-22-02</c>.</param>
/// <param name="Description">What is lost, from the rule table of the log.</param>
/// <param name="Files">The number of files with such a loss.</param>
/// <param name="Differences">The number of differences in these files.</param>
internal sealed record AcceptedLoss(string RuleId, string Description, int Files, double Differences);

/// <summary>One run of one harness, from a SARIF log.</summary>
/// <param name="Harness">The tool name, for example <c>powersharp-roundtrip</c>.</param>
/// <param name="Subset">The corpus subset the run used, or <c>(not recorded)</c>.</param>
/// <param name="SubsetVersion">The subset version, or <see langword="null"/>.</param>
/// <param name="Kind">The section of the dashboard.</param>
/// <param name="ExecutionSuccessful">Whether the harness ran to completion.</param>
/// <param name="Counts">Numbers the harness recorded in <c>invocations[0].properties.counts</c> (files, executions, corpus size and so on).</param>
/// <param name="Errors">Results of level error.</param>
/// <param name="Warnings">Results of level warning.</param>
/// <param name="Notes">Results of level note.</param>
/// <param name="FailingFiles">Distinct corpus files with a result of level error.</param>
/// <param name="PassRate">Percentage of files without an error result, or <see langword="null"/> when the harness did not record <c>counts.files</c>.</param>
/// <param name="Rules">Results per rule, ordered by rule ID.</param>
/// <param name="Metrics">Distribution per metric, ordered by name.</param>
/// <param name="Findings">The findings that the dashboard lists, in rule and file order.</param>
/// <param name="FailingCorpusIds">The corpus IDs with an error result, ordered ordinally.</param>
/// <param name="AcceptedLosses">What each rule accepted, ordered by rule ID; these notes are neither in <paramref name="Rules"/> nor in <paramref name="Findings"/>.</param>
internal sealed record HarnessRun(
    string Harness,
    string Subset,
    string? SubsetVersion,
    HarnessKind Kind,
    bool ExecutionSuccessful,
    IReadOnlyDictionary<string, double> Counts,
    int Errors,
    int Warnings,
    int Notes,
    int FailingFiles,
    double? PassRate,
    IReadOnlyList<RuleCount> Rules,
    IReadOnlyList<MetricDistribution> Metrics,
    IReadOnlyList<FindingRow> Findings,
    IReadOnlyList<string> FailingCorpusIds,
    IReadOnlyList<AcceptedLoss> AcceptedLosses)
{
    /// <summary>Gets the key that identifies the run between two nights: harness and subset.</summary>
    public string Key => Harness + "/" + Subset;
}

/// <summary>What the corpus manifests say about the corpus files.</summary>
/// <param name="Known">Every ID of the manifests.</param>
/// <param name="Redistributable">The IDs of the entries marked <c>redistributable</c>: the only files whose part and message the dashboard may show.</param>
internal sealed record CorpusManifestIndex(IReadOnlySet<string> Known, IReadOnlySet<string> Redistributable)
{
    /// <summary>Gets an index that knows nothing: every file is referenced by its ID only.</summary>
    public static CorpusManifestIndex Empty { get; } = new(new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal));
}

/// <summary>Reads the SARIF 2.1.0 logs of the harnesses (SR-TST-005) and the corpus manifests that say which files may be shown.</summary>
internal static class HarnessReader
{
    /// <summary>The value of <c>Subset</c> of a run that did not record its subset.</summary>
    public const string SubsetNotRecorded = "(not recorded)";

    private const int MaxMessageCharacters = 200;

    /// <summary>Reads the corpus manifests: which IDs exist and which of them are redistributable.</summary>
    /// <param name="paths">Manifest files, or directories searched recursively for <c>*.json</c>.</param>
    /// <returns>The index; empty without paths.</returns>
    /// <exception cref="DashboardInputException">A path is missing or a file is not JSON.</exception>
    public static CorpusManifestIndex ReadManifests(IEnumerable<string> paths)
    {
        HashSet<string> known = new(StringComparer.Ordinal);
        HashSet<string> redistributable = new(StringComparer.Ordinal);
        foreach (string file in Expand(paths, "*.json", "manifest"))
        {
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(file));
                if (document.RootElement.ValueKind != JsonValueKind.Object
                    || !document.RootElement.TryGetProperty("entries", out JsonElement entries)
                    || entries.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (JsonElement entry in entries.EnumerateArray())
                {
                    if (!entry.TryGetProperty("id", out JsonElement id) || id.ValueKind != JsonValueKind.String)
                    {
                        continue;
                    }

                    known.Add(id.GetString()!);
                    if (entry.TryGetProperty("redistributable", out JsonElement flag) && flag.ValueKind == JsonValueKind.True)
                    {
                        redistributable.Add(id.GetString()!);
                    }
                }
            }
            catch (JsonException ex)
            {
                throw new DashboardInputException($"'{file}' is not valid JSON: {ex.Message}", ex);
            }
        }

        return new CorpusManifestIndex(known, redistributable);
    }

    /// <summary>Reads the runs of the given SARIF logs.</summary>
    /// <param name="paths">SARIF files (<c>*.sarif</c>, <c>*.sarif.json</c>), or directories searched recursively for them.</param>
    /// <param name="manifests">The corpus IDs that exist and those that may be shown with their part and message.</param>
    /// <param name="maxListedFindings">Findings kept per run.</param>
    /// <returns>The runs ordered by harness and subset.</returns>
    /// <exception cref="DashboardInputException">A path is missing or a file is not a SARIF log.</exception>
    public static IReadOnlyList<HarnessRun> ReadAll(IEnumerable<string> paths, CorpusManifestIndex manifests, int maxListedFindings)
    {
        List<HarnessRun> runs = [];
        foreach (string file in Expand(paths, "*.sarif*", "SARIF"))
        {
            if (!file.EndsWith(".sarif", StringComparison.OrdinalIgnoreCase) && !file.EndsWith(".sarif.json", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(file));
                JsonElement root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("runs", out JsonElement sarifRuns) || sarifRuns.ValueKind != JsonValueKind.Array)
                {
                    throw new DashboardInputException($"'{file}' is not a SARIF log: it has no 'runs' array");
                }

                foreach (JsonElement run in sarifRuns.EnumerateArray())
                {
                    runs.Add(ReadRun(run, manifests, maxListedFindings));
                }
            }
            catch (JsonException ex)
            {
                throw new DashboardInputException($"'{file}' is not valid JSON: {ex.Message}", ex);
            }
        }

        return [.. runs.OrderBy(r => r.Harness, StringComparer.Ordinal).ThenBy(r => r.Subset, StringComparer.Ordinal)];
    }

    /// <summary>Splits a <c>corpus://&lt;id&gt;[/&lt;part&gt;]</c> URI.</summary>
    /// <param name="uri">The artifact URI of a result.</param>
    /// <param name="knownIds">The IDs of the corpus manifests, or <see langword="null"/>. Manifest IDs have the form <c>group/name</c>, with a slash,
    /// so a URI that starts with the two segments of a known ID is read as that ID; otherwise the ID is the first segment (the form the SARIF writer builds).</param>
    /// <returns>The decoded ID and part, or <see langword="null"/> when the URI is not a corpus reference.</returns>
    public static (string Id, string? Part)? ParseCorpusUri(string? uri, IReadOnlySet<string>? knownIds = null)
    {
        const string Prefix = "corpus://";
        if (uri is null || !uri.StartsWith(Prefix, StringComparison.Ordinal) || uri.Length == Prefix.Length)
        {
            return null;
        }

        string[] segments = [.. uri[Prefix.Length..].Split('/').Select(Uri.UnescapeDataString)];
        if (segments[0].Length == 0)
        {
            return null;
        }

        int idSegments = 1;
        if (knownIds is not null && segments.Length > 1 && knownIds.Contains(segments[0] + "/" + segments[1]))
        {
            idSegments = 2;
        }

        string id = string.Join('/', segments.Take(idSegments));
        string? part = segments.Length > idSegments ? string.Join('/', segments.Skip(idSegments)) : null;
        return (id, part);
    }

    /// <summary>Gets the section a harness is reported in.</summary>
    /// <param name="harness">The tool name.</param>
    /// <returns>Visual for the visual and parity harnesses, Fuzz for the fuzzing harness, Corpus for all others.</returns>
    public static HarnessKind KindOf(string harness)
    {
        return harness switch
        {
            "powersharp-visual" or "powersharp-parity" => HarnessKind.Visual,
            "powersharp-fuzz" => HarnessKind.Fuzz,
            _ => HarnessKind.Corpus,
        };
    }

    private static IEnumerable<string> Expand(IEnumerable<string> paths, string pattern, string what)
    {
        List<string> files = [];
        foreach (string path in paths)
        {
            if (File.Exists(path))
            {
                files.Add(path);
            }
            else if (Directory.Exists(path))
            {
                files.AddRange(Directory.EnumerateFiles(path, pattern, SearchOption.AllDirectories));
            }
            else
            {
                throw new DashboardInputException($"the {what} path '{path}' does not exist");
            }
        }

        files.Sort(StringComparer.Ordinal);
        return files.Distinct(StringComparer.Ordinal);
    }

    private static HarnessRun ReadRun(JsonElement run, CorpusManifestIndex manifests, int maxListedFindings)
    {
        string harness = "(unnamed)";
        Dictionary<string, string> ruleNames = new(StringComparer.Ordinal);
        Dictionary<string, string> descriptions = new(StringComparer.Ordinal);
        if (run.TryGetProperty("tool", out JsonElement tool) && tool.TryGetProperty("driver", out JsonElement driver))
        {
            harness = StringOf(driver, "name") ?? harness;
            if (driver.TryGetProperty("rules", out JsonElement rules) && rules.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement rule in rules.EnumerateArray())
                {
                    if (StringOf(rule, "id") is { } id)
                    {
                        ruleNames[id] = StringOf(rule, "name") ?? string.Empty;
                        descriptions[id] = rule.TryGetProperty("shortDescription", out JsonElement description) ? StringOf(description, "text") ?? string.Empty : string.Empty;
                    }
                }
            }
        }

        string subset = SubsetNotRecorded;
        string? subsetVersion = null;
        bool successful = true;
        Dictionary<string, double> counts = new(StringComparer.Ordinal);
        if (run.TryGetProperty("invocations", out JsonElement invocations) && invocations.ValueKind == JsonValueKind.Array && invocations.GetArrayLength() > 0)
        {
            JsonElement invocation = invocations[0];
            if (invocation.TryGetProperty("executionSuccessful", out JsonElement ok) && ok.ValueKind == JsonValueKind.False)
            {
                successful = false;
            }

            if (invocation.TryGetProperty("properties", out JsonElement properties) && properties.ValueKind == JsonValueKind.Object)
            {
                if (properties.TryGetProperty("subset", out JsonElement subsetElement) && subsetElement.ValueKind == JsonValueKind.Object)
                {
                    subset = StringOf(subsetElement, "name") ?? subset;
                    subsetVersion = StringOf(subsetElement, "version");
                }

                if (properties.TryGetProperty("counts", out JsonElement countsElement) && countsElement.ValueKind == JsonValueKind.Object)
                {
                    foreach (JsonProperty count in countsElement.EnumerateObject())
                    {
                        if (count.Value.ValueKind == JsonValueKind.Number && count.Value.TryGetDouble(out double value) && double.IsFinite(value))
                        {
                            counts[count.Name] = value;
                        }
                    }
                }
            }
        }

        int errors = 0;
        int warnings = 0;
        int notes = 0;
        HashSet<string> failing = new(StringComparer.Ordinal);
        Dictionary<string, int> perRule = new(StringComparer.Ordinal);
        Dictionary<string, List<double>> metrics = new(StringComparer.Ordinal);
        List<FindingRow> findings = [];
        SortedDictionary<string, AcceptedLoss> losses = new(StringComparer.Ordinal);
        if (run.TryGetProperty("results", out JsonElement results) && results.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement result in results.EnumerateArray())
            {
                string ruleId = StringOf(result, "ruleId") ?? "(no rule)";
                string level = StringOf(result, "level") ?? "warning";
                if (level == "note" && AcceptedDifferences(result) is { } accepted)
                {
                    AcceptedLoss before = losses.GetValueOrDefault(ruleId) ?? new AcceptedLoss(ruleId, descriptions.GetValueOrDefault(ruleId, string.Empty), 0, 0);
                    losses[ruleId] = before with { Files = before.Files + 1, Differences = before.Differences + accepted };
                    continue;
                }

                perRule[ruleId] = perRule.GetValueOrDefault(ruleId) + 1;
                (string Id, string? Part)? file = ParseCorpusUri(FirstUri(result), manifests.Known);
                switch (level)
                {
                    case "error":
                        errors++;
                        if (file is { } failingFile)
                        {
                            failing.Add(failingFile.Id);
                        }

                        break;
                    case "note" or "none":
                        notes++;
                        break;
                    default:
                        warnings++;
                        break;
                }

                if (result.TryGetProperty("properties", out JsonElement properties) && properties.ValueKind == JsonValueKind.Object)
                {
                    foreach (JsonProperty property in properties.EnumerateObject())
                    {
                        if (property.Value.ValueKind == JsonValueKind.Number && property.Value.TryGetDouble(out double value) && double.IsFinite(value))
                        {
                            if (!metrics.TryGetValue(property.Name, out List<double>? values))
                            {
                                values = [];
                                metrics[property.Name] = values;
                            }

                            values.Add(value);
                        }
                    }
                }

                bool shown = file is { } corpusFile && manifests.Redistributable.Contains(corpusFile.Id);
                findings.Add(new FindingRow(
                    ruleId,
                    ruleNames.GetValueOrDefault(ruleId, string.Empty),
                    level,
                    file?.Id,
                    shown ? file!.Value.Part : null,
                    shown ? FirstLine(result.TryGetProperty("message", out JsonElement message) ? StringOf(message, "text") : null) : null));
            }
        }

        double? passRate = null;
        if (counts.TryGetValue("files", out double files) && files > 0)
        {
            passRate = Math.Round(Math.Clamp(100.0 * (files - failing.Count) / files, 0, 100), 4, MidpointRounding.AwayFromZero);
        }

        HarnessKind kind = KindOf(harness);
        return new HarnessRun(
            harness,
            subset,
            subsetVersion,
            kind,
            successful,
            counts.OrderBy(c => c.Key, StringComparer.Ordinal).ToDictionary(c => c.Key, c => c.Value, StringComparer.Ordinal),
            errors,
            warnings,
            notes,
            failing.Count,
            passRate,
            [.. perRule.OrderBy(r => r.Key, StringComparer.Ordinal).Select(r => new RuleCount(r.Key, ruleNames.GetValueOrDefault(r.Key, string.Empty), r.Value))],
            [.. metrics.OrderBy(m => m.Key, StringComparer.Ordinal).Select(m => Distribution(m.Key, m.Value))],
            [.. findings
                .OrderBy(f => f.RuleId, StringComparer.Ordinal)
                .ThenBy(f => f.CorpusId ?? string.Empty, StringComparer.Ordinal)
                .ThenBy(f => f.Part ?? string.Empty, StringComparer.Ordinal)
                .Take(maxListedFindings)],
            [.. failing.Order(StringComparer.Ordinal)],
            [.. losses.Values]);
    }

    // The number that the harness of the cross-format round trips writes into a note, one note for each file and rule.
    private static double? AcceptedDifferences(JsonElement result)
    {
        return result.TryGetProperty("properties", out JsonElement properties)
            && properties.ValueKind == JsonValueKind.Object
            && properties.TryGetProperty("acceptedDifferences", out JsonElement number)
            && number.ValueKind == JsonValueKind.Number
            && number.TryGetDouble(out double value)
            && double.IsFinite(value)
            ? value
            : null;
    }

    private static MetricDistribution Distribution(string name, List<double> values)
    {
        values.Sort();
        int count = values.Count;
        double median = count % 2 == 1 ? values[count / 2] : (values[(count / 2) - 1] + values[count / 2]) / 2.0;
        return new MetricDistribution(name, count, Round(values[0]), Round(median), Round(values.Sum() / count), Round(values[count - 1]));
    }

    private static double Round(double value)
    {
        return Math.Round(value, 6, MidpointRounding.AwayFromZero);
    }

    private static string? FirstUri(JsonElement result)
    {
        if (result.TryGetProperty("locations", out JsonElement locations)
            && locations.ValueKind == JsonValueKind.Array
            && locations.GetArrayLength() > 0
            && locations[0].TryGetProperty("physicalLocation", out JsonElement physical)
            && physical.TryGetProperty("artifactLocation", out JsonElement artifact))
        {
            return StringOf(artifact, "uri");
        }

        return null;
    }

    private static string? FirstLine(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        string trimmed = text.TrimStart();
        int end = trimmed.IndexOfAny(['\r', '\n']);
        string line = (end < 0 ? trimmed : trimmed[..end]).TrimEnd();
        return line.Length > MaxMessageCharacters ? line[..MaxMessageCharacters] + "..." : line;
    }

    private static string? StringOf(JsonElement element, string name)
    {
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }
}

/// <summary>One assembly of the coverage summary.</summary>
/// <param name="Name">The assembly.</param>
/// <param name="LinesCovered">Covered lines.</param>
/// <param name="LinesValid">Lines that can be covered.</param>
/// <param name="LinePercent">Percentage of covered lines, or <see langword="null"/> without lines.</param>
/// <param name="BranchPercent">Percentage of covered branches, or <see langword="null"/> without branches.</param>
/// <param name="LineTarget">The line target of the assembly, or <see langword="null"/>.</param>
internal sealed record CoverageRow(string Name, int LinesCovered, int LinesValid, double? LinePercent, double? BranchPercent, double? LineTarget);

/// <summary>The coverage of a run, from the JSON of <c>powersharp-coverage gate</c> (<c>powersharp-coverage-gate/1</c>).</summary>
/// <param name="Passed">Whether the gate passed.</param>
/// <param name="Enforced">Whether the targets are enforced at the milestone of the run.</param>
/// <param name="Errors">Findings of severity error.</param>
/// <param name="Warnings">Findings of severity warning.</param>
/// <param name="Assemblies">The assemblies ordered by name.</param>
/// <param name="Overall">The total over all assemblies, or <see langword="null"/>.</param>
/// <param name="ErrorMessages">The messages of the error findings.</param>
internal sealed record CoverageSummary(
    bool Passed,
    bool Enforced,
    int Errors,
    int Warnings,
    IReadOnlyList<CoverageRow> Assemblies,
    CoverageRow? Overall,
    IReadOnlyList<string> ErrorMessages);

/// <summary>Reads the JSON that <c>powersharp-coverage gate --json</c> writes.</summary>
internal static class CoverageReader
{
    /// <summary>Reads the coverage JSON.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The summary.</returns>
    /// <exception cref="DashboardInputException">The file is missing or is not a coverage gate result.</exception>
    public static CoverageSummary Read(string file)
    {
        if (!File.Exists(file))
        {
            throw new DashboardInputException($"the coverage file '{file}' does not exist");
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schema", out JsonElement schema) || schema.GetString() != "powersharp-coverage-gate/1")
            {
                throw new DashboardInputException($"'{file}' is not a powersharp-coverage-gate/1 file");
            }

            List<CoverageRow> assemblies = [];
            if (root.TryGetProperty("assemblies", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
            {
                assemblies.AddRange(list.EnumerateArray().Select(Row));
            }

            List<string> errorMessages = [];
            if (root.TryGetProperty("findings", out JsonElement findings) && findings.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement finding in findings.EnumerateArray())
                {
                    if (finding.TryGetProperty("severity", out JsonElement severity) && severity.GetString() == "error" && finding.TryGetProperty("message", out JsonElement message))
                    {
                        errorMessages.Add(message.GetString() ?? string.Empty);
                    }
                }
            }

            return new CoverageSummary(
                root.TryGetProperty("passed", out JsonElement passed) && passed.ValueKind == JsonValueKind.True,
                root.TryGetProperty("enforced", out JsonElement enforced) && enforced.ValueKind == JsonValueKind.True,
                Int(root, "errors"),
                Int(root, "warnings"),
                [.. assemblies.OrderBy(a => a.Name, StringComparer.Ordinal)],
                root.TryGetProperty("overall", out JsonElement overall) && overall.ValueKind == JsonValueKind.Object ? Row(overall) : null,
                errorMessages);
        }
        catch (JsonException ex)
        {
            throw new DashboardInputException($"'{file}' is not valid JSON: {ex.Message}", ex);
        }
    }

    private static CoverageRow Row(JsonElement element)
    {
        return new CoverageRow(
            element.TryGetProperty("name", out JsonElement name) ? name.GetString() ?? string.Empty : string.Empty,
            Int(element, "linesCovered"),
            Int(element, "linesValid"),
            Double(element, "linePercent"),
            Double(element, "branchPercent"),
            Double(element, "lineTarget"));
    }

    private static int Int(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out JsonElement value) && value.TryGetInt32(out int number) ? number : 0;
    }

    private static double? Double(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double number) ? number : null;
    }
}

/// <summary>What the dashboard of the previous night said, for the comparison with tonight.</summary>
/// <param name="FailedTests">The failed tests, as <c>suite|test</c>.</param>
/// <param name="PassRates">The pass rate of each harness run, by <see cref="HarnessRun.Key"/>.</param>
/// <param name="LinePercents">The line coverage of each assembly.</param>
internal sealed record PreviousDashboard(
    IReadOnlySet<string> FailedTests,
    IReadOnlyDictionary<string, double> PassRates,
    IReadOnlyDictionary<string, double> LinePercents)
{
    /// <summary>Gets a previous dashboard that knows nothing.</summary>
    public static PreviousDashboard Empty { get; } = new(
        new HashSet<string>(StringComparer.Ordinal),
        new Dictionary<string, double>(StringComparer.Ordinal),
        new Dictionary<string, double>(StringComparer.Ordinal));

    /// <summary>Reads a <c>dashboard.json</c> that this tool wrote.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The previous dashboard.</returns>
    /// <exception cref="DashboardInputException">The file is missing or is not a dashboard.</exception>
    public static PreviousDashboard Read(string file)
    {
        if (!File.Exists(file))
        {
            throw new DashboardInputException($"the previous dashboard '{file}' does not exist");
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schema", out JsonElement schema) || schema.GetString() != DashboardJson.Schema)
            {
                throw new DashboardInputException($"'{file}' is not a {DashboardJson.Schema} file");
            }

            HashSet<string> failed = new(StringComparer.Ordinal);
            if (root.TryGetProperty("tests", out JsonElement tests)
                && tests.TryGetProperty("problems", out JsonElement problems)
                && problems.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement problem in problems.EnumerateArray())
                {
                    if (problem.TryGetProperty("outcome", out JsonElement outcome) && outcome.GetString() == "failed")
                    {
                        failed.Add((problem.GetProperty("suite").GetString() ?? string.Empty) + "|" + (problem.GetProperty("test").GetString() ?? string.Empty));
                    }
                }
            }

            Dictionary<string, double> rates = new(StringComparer.Ordinal);
            if (root.TryGetProperty("harnesses", out JsonElement harnesses) && harnesses.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement harness in harnesses.EnumerateArray())
                {
                    if (harness.TryGetProperty("passRate", out JsonElement rate) && rate.ValueKind == JsonValueKind.Number)
                    {
                        rates[(harness.GetProperty("harness").GetString() ?? string.Empty) + "/" + (harness.GetProperty("subset").GetString() ?? string.Empty)] = rate.GetDouble();
                    }
                }
            }

            Dictionary<string, double> coverage = new(StringComparer.Ordinal);
            if (root.TryGetProperty("coverage", out JsonElement coverageElement)
                && coverageElement.ValueKind == JsonValueKind.Object
                && coverageElement.TryGetProperty("assemblies", out JsonElement assemblies)
                && assemblies.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement assembly in assemblies.EnumerateArray())
                {
                    if (assembly.TryGetProperty("linePercent", out JsonElement percent) && percent.ValueKind == JsonValueKind.Number)
                    {
                        coverage[assembly.GetProperty("name").GetString() ?? string.Empty] = percent.GetDouble();
                    }
                }
            }

            return new PreviousDashboard(failed, rates, coverage);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new DashboardInputException($"'{file}' is not a readable dashboard: {ex.Message}", ex);
        }
    }
}
