// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.Fuzz.Campaign;

/// <summary>Where a finding is reported: the private security process or the public issue tracker.</summary>
public enum FindingRoute
{
    /// <summary>A draft repository security advisory, which only the maintainers can read (FR-TST-503, SECURITY.md).</summary>
    Security,

    /// <summary>A public issue.</summary>
    Public,
}

/// <summary>One report that the nightly campaign opens: the title, the text and the file that the workflow step hands to <c>gh</c>.</summary>
public sealed class FindingIssue
{
    internal FindingIssue(FindingRoute route, string target, string signature, FindingKind kind, string title, string body, string fileName, string content)
    {
        Route = route;
        Target = target;
        Signature = signature;
        Kind = kind;
        Title = title;
        Body = body;
        FileName = fileName;
        Content = content;
    }

    /// <summary>Gets the tracker that the report goes to.</summary>
    public FindingRoute Route { get; }

    /// <summary>Gets the fuzz target.</summary>
    public string Target { get; }

    /// <summary>Gets the signature hash of the finding.</summary>
    public string Signature { get; }

    /// <summary>Gets the kind of failure.</summary>
    public FindingKind Kind { get; }

    /// <summary>Gets what de-duplicates the report: <c>&lt;target&gt;/&lt;signature-hash&gt;</c>.</summary>
    public string Key => string.Concat(Target, "/", Signature);

    /// <summary>Gets the title, which carries the key so that a later night finds the report again (<see cref="FindingReporter.ReadKnown"/>).</summary>
    public string Title { get; }

    /// <summary>Gets the Markdown text of the report.</summary>
    public string Body { get; }

    /// <summary>Gets the file below the output folder that holds <see cref="Content"/>, with forward slashes.</summary>
    public string FileName { get; }

    /// <summary>Gets the content of the file: the Markdown text for a public issue, the JSON request of the draft advisory for a security report.</summary>
    public string Content { get; }
}

/// <summary>What a night's findings turn into: the reports to open and how many findings were left out and why (T36.23.02).</summary>
public sealed class FindingReportPlan
{
    /// <summary>The name of the file that lists the reports to open, one tab-separated line per report: route, file, title.</summary>
    public const string PlanFileName = "plan.tsv";

    /// <summary>The name of the file that holds the counts, for the job summary.</summary>
    public const string SummaryFileName = "summary.md";

    internal FindingReportPlan(IReadOnlyList<FindingIssue> issues, int findings, int notOpened)
    {
        Issues = issues;
        Findings = findings;
        NotOpened = notOpened;
    }

    /// <summary>Gets the reports to open, in the order of target and signature.</summary>
    public IReadOnlyList<FindingIssue> Issues { get; }

    /// <summary>Gets the findings that the store held.</summary>
    public int Findings { get; }

    /// <summary>Gets the findings that were not turned into a report because a route was at its limit for the night; the next night reports them.</summary>
    public int NotOpened { get; }

    /// <summary>Gets the findings whose signature already has an open report.</summary>
    public int AlreadyReported => Findings - Issues.Count - NotOpened;

    /// <summary>Gets the number of reports for the private security process.</summary>
    public int SecurityCount => Issues.Count(static issue => issue.Route == FindingRoute.Security);

    /// <summary>Gets the number of reports for the public tracker.</summary>
    public int PublicCount => Issues.Count(static issue => issue.Route == FindingRoute.Public);

    /// <summary>Gets the content of <see cref="PlanFileName"/>: <c>public</c> or <c>security</c>, the file and the title of each report, separated by tabs, with <c>\n</c> line ends.</summary>
    /// <returns>The text; empty when there is nothing to open.</returns>
    public string ToTsv()
    {
        var text = new StringBuilder();
        foreach (FindingIssue issue in Issues)
        {
            _ = text.Append(issue.Route == FindingRoute.Security ? "security" : "public").Append('\t').Append(issue.FileName).Append('\t').Append(issue.Title).Append('\n');
        }

        return text.ToString();
    }

    /// <summary>
    /// Gets the counts as one line. It names no target, kind or signature, so it is safe in a job summary that anyone who can read the
    /// repository can see.
    /// </summary>
    /// <returns>The line, without a line end.</returns>
    public string ToSummary()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Fuzz findings: {Findings} stored, {AlreadyReported} already reported, {Issues.Count} to open ({SecurityCount} private, {PublicCount} public), {NotOpened} left for the next night.");
    }

    /// <summary>Writes <see cref="PlanFileName"/>, <see cref="SummaryFileName"/> and the file of each report below a folder.</summary>
    /// <param name="directory">The output folder; it is created.</param>
    public void Write(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        string root = Path.GetFullPath(directory);
        _ = Directory.CreateDirectory(root);
        foreach (FindingIssue issue in Issues)
        {
            string path = Path.Combine(root, issue.FileName.Replace('/', Path.DirectorySeparatorChar));
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, issue.Content, s_utf8);
        }

        File.WriteAllText(Path.Combine(root, SummaryFileName), "### Fuzz findings\n\n" + ToSummary() + "\n", s_utf8);
        File.WriteAllText(Path.Combine(root, PlanFileName), ToTsv(), s_utf8);
    }

    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);
}

/// <summary>The settings of <see cref="FindingReporter.Plan"/>.</summary>
public sealed class ReportFindingsOptions
{
    /// <summary>The most reports per route and night: a flood of signatures (a new target with many defects) opens this many and leaves the rest for the next nights.</summary>
    public const int DefaultMaxPerRoute = 10;

    private readonly int _maxPerRoute = DefaultMaxPerRoute;
    private readonly string? _runUrl;

    /// <summary>Gets the keys that already have an open private report (<see cref="FindingReporter.ReadKnown"/>).</summary>
    public IReadOnlySet<string> KnownSecurity { get; init; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Gets the keys that already have an open public issue.</summary>
    public IReadOnlySet<string> KnownPublic { get; init; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Gets the most reports per route in one plan.</summary>
    public int MaxPerRoute
    {
        get => _maxPerRoute;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxPerRoute = value;
        }
    }

    /// <summary>Gets the address of the workflow run that found the findings, or <see langword="null"/>; an <c>https</c> address of plain characters.</summary>
    public string? RunUrl
    {
        get => _runUrl;
        init
        {
            if (value is not null && !FindingReporter.IsPlainHttpsUrl(value))
            {
                throw new ArgumentException("The run address must be an https address of letters, digits and . _ ~ % - /.", nameof(value));
            }

            _runUrl = value;
        }
    }
}

/// <summary>
/// Turns the findings of a campaign into reports (T36.23.02, FR-TST-241, FR-TST-503): a draft security advisory, which only the
/// maintainers see, for every finding that can be a vulnerability, and a public issue for the others. The code only plans; opening the
/// reports is a step of the workflow with the <c>gh</c> command line, so this tool makes no network call.
/// </summary>
/// <remarks>
/// <para>
/// Routing (FR-TST-503): the spec calls parser crashes, limit escapes and resolver sandbox escapes security relevant and does not list
/// the kinds of finding. A crash, a stack overflow, an unexpected exception, a failed assertion and a budget overrun (memory or time) are
/// all a parser fault or a limit escape on hostile input, so they go to the private process. Only a difference between two runs of one
/// input (<see cref="FindingKind.DeterminismDifference"/>) goes to the public tracker. A kind that is added later is private until it is
/// listed here: a report in the wrong private place costs a click, one in the wrong public place discloses an unfixed vulnerability.
/// </para>
/// <para>
/// Content (FR-TST-241, FR-TST-483, FR-TST-500): a report names the target, the kind, the signature hash, the exception type, the
/// normalized frames, the engine, the seed, the times, and a reference to the minimized input (its path in the finding store, its size and
/// its SHA-256). It never holds the input, and never the message of the failure, which can quote the input. The words that it takes from the
/// finding are cut down to letters, digits and a few signs, so an input cannot make a report mention a user or inject Markdown.
/// </para>
/// <para>
/// De-duplication: a report is only planned when its key (<c>&lt;target&gt;/&lt;signature-hash&gt;</c>) is not in the known set of its route. The
/// workflow reads the open reports with <c>gh</c> and hands them over with <see cref="ReadKnown"/>; a report that was closed because
/// the defect was fixed counts as new when the signature comes back (a regression).
/// </para>
/// </remarks>
public static partial class FindingReporter
{
    /// <summary>The placeholder package of the draft advisories; the maintainers set the affected packages when they triage.</summary>
    internal const string AdvisoryPackage = "PowerSharp";

    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    /// <summary>Gets the route of a kind of failure (see the remarks of the type).</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The route.</returns>
    public static FindingRoute RouteOf(FindingKind kind)
    {
        return kind switch
        {
            FindingKind.DeterminismDifference => FindingRoute.Public,
            _ => FindingRoute.Security,
        };
    }

    /// <summary>Gets the title of the report of a finding: <c>[fuzz] &lt;target&gt;: &lt;kind&gt; (&lt;signature-hash&gt;)</c>.</summary>
    /// <param name="target">The target.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="signature">The signature hash.</param>
    /// <returns>The title.</returns>
    public static string TitleOf(string target, FindingKind kind, string signature)
    {
        return string.Create(CultureInfo.InvariantCulture, $"[fuzz] {target}: {kind} ({signature})");
    }

    /// <summary>
    /// Reads the reports that exist already from the JSON that <c>gh</c> printed: an array, several arrays after each other (a paged
    /// <c>gh api</c> call) or one object per line. An object counts when its <c>title</c> (an issue) or <c>summary</c> (an advisory) is a title of
    /// <see cref="TitleOf"/>, unless its <c>state</c> says that the report is finished (<c>closed</c>, <c>published</c>, <c>withdrawn</c>).
    /// </summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The keys, <c>&lt;target&gt;/&lt;signature-hash&gt;</c>.</returns>
    /// <exception cref="FormatException">The text is not JSON.</exception>
    public static HashSet<string> ReadKnown(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        HashSet<string> keys = new(StringComparer.Ordinal);
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json), new JsonReaderOptions { AllowMultipleValues = true });
        try
        {
            while (reader.Read())
            {
                using var document = JsonDocument.ParseValue(ref reader);
                Collect(document.RootElement, keys);
            }
        }
        catch (JsonException exception)
        {
            throw new FormatException("The list of reports is not valid JSON: " + exception.Message, exception);
        }

        return keys;
    }

    /// <summary>Plans the reports of the findings in a store.</summary>
    /// <param name="findings">The findings (<see cref="FindingStore.Load"/>).</param>
    /// <param name="options">The known reports and the limits.</param>
    /// <returns>The plan.</returns>
    public static FindingReportPlan Plan(IReadOnlyList<StoredFinding> findings, ReportFindingsOptions options)
    {
        ArgumentNullException.ThrowIfNull(findings);
        ArgumentNullException.ThrowIfNull(options);
        List<FindingIssue> issues = [];
        int securityOpened = 0;
        int publicOpened = 0;
        int notOpened = 0;
        foreach (StoredFinding finding in findings)
        {
            string target = finding.Metadata.Target;
            string key = string.Concat(target, "/", finding.Signature.Hash);
            FindingRoute route = RouteOf(finding.Signature.Kind);
            bool security = route == FindingRoute.Security;
            if ((security ? options.KnownSecurity : options.KnownPublic).Contains(key))
            {
                continue;
            }

            if ((security ? securityOpened : publicOpened) >= options.MaxPerRoute)
            {
                notOpened++;
                continue;
            }

            issues.Add(Build(finding, route, options));
            if (security)
            {
                securityOpened++;
            }
            else
            {
                publicOpened++;
            }
        }

        return new FindingReportPlan(issues, findings.Count, notOpened);
    }

    internal static bool IsPlainHttpsUrl(string text)
    {
        return PlainHttpsUrl().IsMatch(text);
    }

    private static void Collect(JsonElement element, HashSet<string> keys)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in element.EnumerateArray())
            {
                Collect(item, keys);
            }

            return;
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        if (element.TryGetProperty("state", out JsonElement state) && state.ValueKind == JsonValueKind.String
            && state.GetString() is "closed" or "published" or "withdrawn")
        {
            return;
        }

        foreach (string name in (ReadOnlySpan<string>)["title", "summary"])
        {
            if (element.TryGetProperty(name, out JsonElement text) && text.ValueKind == JsonValueKind.String && text.GetString() is { } title)
            {
                Match match = ReportTitle().Match(title);
                if (match.Success)
                {
                    _ = keys.Add(string.Concat(match.Groups["target"].Value, "/", match.Groups["hash"].Value));
                }
            }
        }
    }

    private static FindingIssue Build(StoredFinding finding, FindingRoute route, ReportFindingsOptions options)
    {
        string target = finding.Metadata.Target;
        string hash = finding.Signature.Hash;
        FindingKind kind = finding.Signature.Kind;
        string title = TitleOf(target, kind, hash);
        string body = BuildBody(finding, route, options);
        if (route == FindingRoute.Public)
        {
            return new FindingIssue(route, target, hash, kind, title, body, $"public/{target}-{hash}.md", body);
        }

        return new FindingIssue(route, target, hash, kind, title, body, $"security/{target}-{hash}.json", BuildAdvisoryRequest(title, body, kind));
    }

    private static string BuildBody(StoredFinding finding, FindingRoute route, ReportFindingsOptions options)
    {
        FindingMetadata metadata = finding.Metadata;
        StackSignature signature = finding.Signature;
        ReadOnlySpan<byte> reference = finding.Minimized is { } minimized ? minimized.Span : finding.Input.Span;
        bool isMinimized = finding.Minimized is not null;
        string file = isMinimized ? FindingLayout.MinimizedFileName : FindingLayout.InputFileName;
        var text = new StringBuilder();

        _ = text.Append(route == FindingRoute.Security
            ? "A private draft. Keep the input, the message of the failure and the stack out of public issues, pull requests and commit messages until the fix is released (FR-TST-503, SECURITY.md).\n\n"
            : "The nightly fuzzing campaign found a new failure signature. This issue holds no input and no message of the failure (FR-TST-241).\n\n");

        _ = text.Append("| Field | Value |\n|---|---|\n");
        AppendRow(text, "Target", Code(metadata.Target));
        AppendRow(text, "Kind", Code(signature.Kind.ToString()));
        AppendRow(text, "Signature", Code(signature.Hash));
        AppendRow(text, "Exception", signature.ExceptionType is null ? "none" : Code(signature.ExceptionType));
        AppendRow(text, "Engine", Code(Safe(metadata.Engine) + " " + Safe(metadata.EngineVersion)));
        AppendRow(text, "Seed", Code(metadata.Seed.ToString(CultureInfo.InvariantCulture)));
        AppendRow(text, "First seen", metadata.FirstSeen.ToUniversalTime().ToString(TimeFormat, CultureInfo.InvariantCulture));
        AppendRow(text, "Last seen", metadata.LastSeen.ToUniversalTime().ToString(TimeFormat, CultureInfo.InvariantCulture));
        if (options.RunUrl is { } run)
        {
            AppendRow(text, "Run", run);
        }

        _ = text.Append("\n### Minimized input\n\n");
        _ = text.Append("The input is not attached: it can be hostile or derived from files that may not be redistributed (FR-TST-483, FR-TST-500). It stays in the private finding store of the campaign run.\n\n");
        _ = text.Append("| Field | Value |\n|---|---|\n");
        AppendRow(text, "Reference", Code(string.Concat(metadata.Target, "/", signature.Hash, "/", file)));
        AppendRow(text, "Minimized", isMinimized
            ? string.Create(CultureInfo.InvariantCulture, $"yes, from {finding.Input.Length} to {reference.Length} bytes")
            : "no, the reference is the input as found");
        AppendRow(text, "Size", string.Create(CultureInfo.InvariantCulture, $"{reference.Length} bytes"));
        AppendRow(text, "SHA-256", Code(Convert.ToHexStringLower(SHA256.HashData(reference))));

        _ = text.Append("\n### Stack signature\n\n```text\n");
        _ = text.Append("kind: ").Append(signature.Kind).Append('\n');
        _ = text.Append("exception: ").Append(signature.ExceptionType is null ? "-" : Safe(signature.ExceptionType)).Append('\n');
        foreach (string frame in signature.Frames)
        {
            _ = text.Append("at ").Append(Safe(frame)).Append('\n');
        }

        _ = text.Append("```\n\n");
        _ = text.Append(route == FindingRoute.Security
            ? "Severity is a placeholder until the finding is triaged. When the defect is fixed, add the input as a regression input with `PowerSharp.Fuzz promote` (FR-TST-215), and add the regression test that SECURITY.md asks for.\n"
            : "When the defect is fixed, add the input as a regression input with `PowerSharp.Fuzz promote` (FR-TST-215) and close this issue.\n");
        _ = text.Append("\nOpened by the nightly fuzzing campaign (T36.23.02).\n");
        return text.ToString();
    }

    private static string BuildAdvisoryRequest(string title, string body, FindingKind kind)
    {
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            writer.WriteString("summary", title);
            writer.WriteString("description", body);
            writer.WriteString("severity", kind is FindingKind.WorkerCrash or FindingKind.StackOverflow or FindingKind.MemoryBudgetExceeded or FindingKind.TimeBudgetExceeded ? "medium" : "low");
            writer.WriteStartArray("vulnerabilities");
            writer.WriteStartObject();
            writer.WriteStartObject("package");
            writer.WriteString("ecosystem", "nuget");
            writer.WriteString("name", AdvisoryPackage);
            writer.WriteEndObject();
            writer.WriteEndObject();
            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    private static void AppendRow(StringBuilder text, string field, string value)
    {
        _ = text.Append("| ").Append(field).Append(" | ").Append(value).Append(" |\n");
    }

    private static string Code(string value)
    {
        return "`" + Safe(value) + "`";
    }

    /// <summary>Cuts a word of a finding down to what cannot change the Markdown or notify anybody: ASCII letters and digits and <c>. _ - + &lt; &gt; $ / : , ( )</c> and the space; every other character becomes <c>?</c>.</summary>
    private static string Safe(string? value)
    {
        const int MaxLength = 200;
        if (string.IsNullOrEmpty(value))
        {
            return "?";
        }

        var result = new StringBuilder(Math.Min(value.Length, MaxLength));
        foreach (char c in value)
        {
            if (result.Length == MaxLength)
            {
                break;
            }

            _ = result.Append(char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or '+' or '<' or '>' or '$' or '/' or ':' or ',' or '(' or ')' or ' ' ? c : '?');
        }

        return result.ToString();
    }

    [GeneratedRegex(@"^\[fuzz\] (?<target>[A-Za-z0-9][A-Za-z0-9._-]{0,99}): [A-Za-z]+ \((?<hash>[0-9a-f]{16})\)", RegexOptions.CultureInvariant)]
    private static partial Regex ReportTitle();

    [GeneratedRegex(@"^https://[A-Za-z0-9.\-]+(?::[0-9]+)?(?:/[A-Za-z0-9._~%\-/]*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex PlainHttpsUrl();
}
