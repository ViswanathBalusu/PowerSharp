// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PowerSharp.Conformance.RoundTrip;

/// <summary>A difference that is known and accepted for a while (FR-TST-095, SR-TST-004).</summary>
/// <param name="Id">The corpus ID of the file.</param>
/// <param name="Harness">The harness, for example <c>roundtrip-pptx</c>.</param>
/// <param name="Rule">The harness rule of the difference, which accepts every finding of the rule in the file; <see langword="null"/> when <paramref name="Signature"/> is given.</param>
/// <param name="Signature">The signature of one difference (<see cref="KnownIssueList.Signature"/>), or <see langword="null"/>.</param>
/// <param name="Issue">The link to the issue.</param>
/// <param name="Expires">The last milestone the entry holds in, for example <c>M2</c>.</param>
public sealed record KnownIssue(string Id, string Harness, string? Rule, string? Signature, string Issue, string Expires);

/// <summary>The entries of <c>corpus/known-issues.json</c> and the milestone the repository is in.</summary>
/// <param name="CurrentMilestone">The milestone in work, for example <c>M1</c>.</param>
/// <param name="Issues">The entries.</param>
public sealed record KnownIssueList(string CurrentMilestone, IReadOnlyList<KnownIssue> Issues)
{
    /// <summary>Gives the signature of a finding: rule, part, kind and path. It has no values, so that it holds no content of the file.</summary>
    /// <param name="finding">The finding.</param>
    /// <returns>The text.</returns>
    public static string Signature(RoundTripFinding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);
        return finding.RuleId + " " + finding.Part + " " + finding.Kind + (finding.Path is null ? string.Empty : " " + finding.Path);
    }

    /// <summary>Reads the list of the repository.</summary>
    /// <param name="repositoryRoot">The directory that holds <c>corpus/</c>.</param>
    /// <returns>The list.</returns>
    public static KnownIssueList Load(string repositoryRoot)
    {
        return Parse(File.ReadAllText(Path.Combine(repositoryRoot, "corpus", "known-issues.json")));
    }

    /// <summary>Reads a list from text.</summary>
    /// <param name="json">The content of the file.</param>
    /// <returns>The list.</returns>
    /// <exception cref="FormatException">A member is missing, a milestone is not <c>M</c> and a number, or an entry has neither rule nor signature.</exception>
    public static KnownIssueList Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        string current = Required(root, "currentMilestone");
        _ = Number(current);
        List<KnownIssue> issues = [];
        foreach (JsonElement entry in root.GetProperty("issues").EnumerateArray())
        {
            KnownIssue issue = new(
                Required(entry, "id"),
                Required(entry, "harness"),
                Optional(entry, "rule"),
                Optional(entry, "signature"),
                Required(entry, "issue"),
                Required(entry, "expires"));
            _ = Number(issue.Expires);
            if (issue.Rule is null && issue.Signature is null)
            {
                throw new FormatException("The known issue of '" + issue.Id + "' has neither a rule nor a signature.");
            }

            issues.Add(issue);
        }

        return new KnownIssueList(current, issues);
    }

    /// <summary>Gets the entries of a harness whose milestone is over; each of them fails the run.</summary>
    /// <param name="harness">The harness.</param>
    /// <returns>The entries.</returns>
    public IReadOnlyList<KnownIssue> Expired(string harness)
    {
        return [.. Issues.Where(i => string.Equals(i.Harness, harness, StringComparison.Ordinal) && IsExpired(i))];
    }

    /// <summary>Tells whether every failure of a file is a known issue that has not expired.</summary>
    /// <param name="harness">The harness.</param>
    /// <param name="result">The result of the file.</param>
    /// <returns><see langword="true"/> only for a failed file.</returns>
    public bool Suppresses(string harness, RoundTripFileResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        KnownIssue[] entries =
        [
            .. Issues.Where(i => string.Equals(i.Harness, harness, StringComparison.Ordinal) && string.Equals(i.Id, result.Id, StringComparison.Ordinal) && !IsExpired(i)),
        ];
        return result.Outcome == RoundTripOutcome.Failed && result.Failures.All(f => entries.Any(e =>
            (e.Rule is null || string.Equals(e.Rule, f.RuleId, StringComparison.Ordinal))
            && (e.Signature is null || string.Equals(e.Signature, Signature(f), StringComparison.Ordinal))));
    }

    private bool IsExpired(KnownIssue issue)
    {
        return Number(CurrentMilestone) > Number(issue.Expires);
    }

    private static int Number(string milestone)
    {
        return milestone.StartsWith('M') && int.TryParse(milestone.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int number)
            ? number
            : throw new FormatException("'" + milestone + "' is not a milestone.");
    }

    private static string Required(JsonElement element, string name)
    {
        return Optional(element, name) ?? throw new FormatException("The known issues lack the member '" + name + "'.");
    }

    private static string? Optional(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out JsonElement value) ? value.GetString() : null;
    }
}

/// <summary>What the comparison of a run with the previous one and with the known issues found.</summary>
/// <param name="Regressions">The files that passed before and do not now.</param>
/// <param name="NewPasses">The files that pass now and did not before.</param>
/// <param name="Failures">The files that failed and no known issue suppresses, regressions among them.</param>
/// <param name="KnownFailures">The files whose failures are all known.</param>
/// <param name="Expired">The known issues whose milestone is over.</param>
public sealed record HistoryVerdict(
    IReadOnlyList<string> Regressions,
    IReadOnlyList<string> NewPasses,
    IReadOnlyList<string> Failures,
    IReadOnlyList<string> KnownFailures,
    IReadOnlyList<KnownIssue> Expired)
{
    /// <summary>Gets whether the run may pass.</summary>
    public bool IsSuccess => Regressions.Count == 0 && Failures.Count == 0 && Expired.Count == 0;

    /// <summary>Gives the lists as lines.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        StringBuilder text = new();
        Line("Regressions", Regressions);
        Line("New passes", NewPasses);
        Line("Failures", Failures);
        Line("Known failures", KnownFailures);
        Line("Expired known issues", [.. Expired.Select(static i => i.Id + " (" + i.Expires + ", " + i.Issue + ")")]);
        return text.ToString();

        void Line(string name, IReadOnlyList<string> items)
        {
            text.Append(name).Append(": ").Append(items.Count == 0 ? "none" : string.Join(", ", items)).Append('\n');
        }
    }
}

/// <summary>
/// The results of the runs of a harness (T36.03.05, FR-TST-094), one JSON file for each run in a folder of the artifact store. A file that a run does not compare (not
/// selected or not cached) keeps its last status. A file that passed and is now not supported keeps the status of passed, so that it stays a regression until it passes again.
/// </summary>
public sealed class ResultHistory
{
    private const string Passed = "passed";
    private const string Failed = "failed";
    private const string Known = "known-issue";
    private const string NotSupported = "not-supported";

    private readonly string _store;

    /// <summary>Initializes a history.</summary>
    /// <param name="storeDirectory">The folder of the artifact store that holds the runs.</param>
    public ResultHistory(string storeDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(storeDirectory);
        _store = storeDirectory;
    }

    /// <summary>Gives a run ID that sorts by time.</summary>
    /// <param name="time">The clock.</param>
    /// <returns>The ID.</returns>
    public static string NewRunId(TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        return time.GetUtcNow().ToString("yyyyMMdd'T'HHmmssfff'Z'", CultureInfo.InvariantCulture);
    }

    /// <summary>Stores a run and compares it with the run before it.</summary>
    /// <param name="harness">The harness, for example <c>roundtrip-pptx</c>; it names the folder.</param>
    /// <param name="runId">The ID of the run; runs are ordered by the ordinal order of their IDs.</param>
    /// <param name="results">The results.</param>
    /// <param name="known">The known issues.</param>
    /// <returns>The verdict.</returns>
    public HistoryVerdict Record(string harness, string runId, IReadOnlyList<RoundTripFileResult> results, KnownIssueList known)
    {
        ArgumentException.ThrowIfNullOrEmpty(harness);
        ArgumentException.ThrowIfNullOrEmpty(runId);
        ArgumentNullException.ThrowIfNull(results);
        ArgumentNullException.ThrowIfNull(known);
        string folder = Path.Combine(_store, harness);
        SortedDictionary<string, (string Status, string[] Signatures)> files = Previous(folder, runId);
        List<string> regressions = [];
        List<string> newPasses = [];
        List<string> failures = [];
        List<string> knownFailures = [];
        foreach (RoundTripFileResult result in results.OrderBy(static r => r.Id, StringComparer.Ordinal))
        {
            string? status = result.Outcome switch
            {
                RoundTripOutcome.Passed => Passed,
                RoundTripOutcome.Failed => known.Suppresses(harness, result) ? Known : Failed,
                RoundTripOutcome.NotSupported => NotSupported,
                _ => null,
            };
            if (status is null)
            {
                continue;
            }

            string? before = files.TryGetValue(result.Id, out (string Status, string[] Signatures) entry) ? entry.Status : null;
            if (status == Passed && before is not null and not Passed)
            {
                newPasses.Add(result.Id);
            }
            else if (before == Passed && status is Failed or NotSupported)
            {
                regressions.Add(result.Id);
            }

            if (status == Failed)
            {
                failures.Add(result.Id);
            }
            else if (status == Known)
            {
                knownFailures.Add(result.Id);
            }

            files[result.Id] = (before == Passed && status == NotSupported ? Passed : status, [.. result.Failures.Select(KnownIssueList.Signature)]);
        }

        Write(folder, runId, harness, files);
        return new HistoryVerdict(regressions, newPasses, failures, knownFailures, known.Expired(harness));
    }

    private static SortedDictionary<string, (string Status, string[] Signatures)> Previous(string folder, string runId)
    {
        SortedDictionary<string, (string, string[])> files = new(StringComparer.Ordinal);
        string? last = Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*.json")
                .Where(p => string.CompareOrdinal(Path.GetFileNameWithoutExtension(p), runId) < 0)
                .MaxBy(static p => Path.GetFileNameWithoutExtension(p), StringComparer.Ordinal)
            : null;
        if (last is not null)
        {
            using var document = JsonDocument.Parse(File.ReadAllText(last));
            foreach (JsonProperty file in document.RootElement.GetProperty("files").EnumerateObject())
            {
                files.Add(
                    file.Name,
                    (file.Value.GetProperty("status").GetString()!, [.. file.Value.GetProperty("signatures").EnumerateArray().Select(static s => s.GetString()!)]));
            }
        }

        return files;
    }

    private static void Write(string folder, string runId, string harness, SortedDictionary<string, (string Status, string[] Signatures)> files)
    {
        Directory.CreateDirectory(folder);
        using FileStream stream = File.Create(Path.Combine(folder, runId + ".json"));
        using Utf8JsonWriter writer = new(stream, new JsonWriterOptions { Indented = true, NewLine = "\n" });
        writer.WriteStartObject();
        writer.WriteString("harness", harness);
        writer.WriteString("run", runId);
        writer.WriteStartObject("files");
        foreach ((string id, (string status, string[] signatures)) in files)
        {
            writer.WriteStartObject(id);
            writer.WriteString("status", status);
            writer.WriteStartArray("signatures");
            foreach (string signature in signatures)
            {
                writer.WriteStringValue(signature);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
    }
}
