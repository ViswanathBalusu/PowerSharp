// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace PowerSharp.Testing.Reporting;

/// <summary>
/// A SARIF 2.1.0 log (OASIS, 2020) of harness findings (FR-TST-481, SR-TST-005, TR-TST-011): one run per harness,
/// each with the tool and its rule table, the results with <c>corpus://</c> locations and metric properties, and
/// the invocation with the subset and the tool versions. Build runs with <see cref="SarifRunBuilder"/>.
/// </summary>
/// <remarks>
/// The log is serialized with a source-generated JSON context, so no reflection is used (NativeAOT-safe). The
/// output is deterministic: the property order is the declaration order of the model, property bags are in
/// ordinal key order, numbers use the invariant culture, indentation is two spaces, line ends are LF and the
/// text ends with one line end. UTF-8 files carry no byte order mark.
/// </remarks>
public sealed class SarifLog
{
    /// <summary>The SARIF version written to <see cref="Version"/>.</summary>
    public const string CurrentVersion = "2.1.0";

    /// <summary>The location of the JSON schema of SARIF 2.1.0 (errata 01) that <see cref="Schema"/> names.</summary>
    public const string SchemaUri = "https://docs.oasis-open.org/sarif/sarif/v2.1.0/errata01/os/schemas/sarif-schema-2.1.0.json";

    /// <summary>Gets the URI of the JSON schema of the log.</summary>
    [JsonPropertyName("$schema")]
    public string? Schema { get; init; }

    /// <summary>Gets the SARIF version; always <see cref="CurrentVersion"/> for logs written here.</summary>
    [JsonPropertyName("version")]
    public required string Version { get; init; }

    /// <summary>Gets the runs, one per harness.</summary>
    [JsonPropertyName("runs")]
    public required IReadOnlyList<SarifRun> Runs { get; init; }

    /// <summary>Creates a log of the given runs.</summary>
    /// <param name="runs">The runs, usually one built by <see cref="SarifRunBuilder.Build"/>.</param>
    /// <returns>A log with the schema URI and version 2.1.0.</returns>
    public static SarifLog Create(IEnumerable<SarifRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        return new SarifLog
        {
            Schema = SchemaUri,
            Version = CurrentVersion,
            Runs = [.. runs],
        };
    }

    /// <summary>Creates a log of one run.</summary>
    /// <param name="run">The run.</param>
    /// <returns>A log with the schema URI and version 2.1.0.</returns>
    public static SarifLog Create(SarifRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return Create([run]);
    }

    /// <summary>Reads a log.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The log.</returns>
    /// <exception cref="JsonException">The text is not JSON or lacks a property that SARIF requires.</exception>
    public static SarifLog Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return JsonSerializer.Deserialize(json, SarifJsonContext.Default.SarifLog)
            ?? throw new JsonException("The SARIF text is the JSON value null.");
    }

    /// <summary>Serializes the log.</summary>
    /// <returns>Indented JSON with LF line ends and a final line end.</returns>
    public string ToJson()
    {
        string json = JsonSerializer.Serialize(this, SarifJsonContext.Default.SarifLog);
        return json.Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
    }

    /// <summary>Writes the log to a file as UTF-8 without a byte order mark, creating the folder when needed.</summary>
    /// <param name="path">The file to write.</param>
    public void WriteTo(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, ToJson(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }
}

/// <summary>The source-generated JSON contract of <see cref="SarifLog"/>; there is no reflection-based serialization.</summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    IndentSize = 2,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(SarifLog))]
internal sealed partial class SarifJsonContext : JsonSerializerContext
{
}

/// <summary>Helpers for the property bags of SARIF objects: ordinal key order and finite numbers only.</summary>
public static class SarifProperties
{
    /// <summary>Builds a property bag from named numbers and strings.</summary>
    /// <param name="metrics">Numeric properties (the metrics); every value must be finite.</param>
    /// <param name="details">String properties.</param>
    /// <returns>An object whose keys are in ordinal order, or <see langword="null"/> when both inputs are empty.</returns>
    /// <exception cref="ArgumentException">A key occurs in both inputs, is empty, or a metric is not finite.</exception>
    public static JsonObject? Create(
        IReadOnlyDictionary<string, double>? metrics,
        IReadOnlyDictionary<string, string>? details = null)
    {
        SortedDictionary<string, JsonNode> entries = new(StringComparer.Ordinal);
        if (metrics is not null)
        {
            foreach (KeyValuePair<string, double> metric in metrics)
            {
                if (string.IsNullOrEmpty(metric.Key))
                {
                    throw new ArgumentException("A metric name must not be empty.", nameof(metrics));
                }

                if (!double.IsFinite(metric.Value))
                {
                    throw new ArgumentException(
                        $"The metric '{metric.Key}' is {metric.Value.ToString(CultureInfo.InvariantCulture)}; SARIF numbers must be finite.",
                        nameof(metrics));
                }

                entries.Add(metric.Key, JsonValue.Create(metric.Value));
            }
        }

        if (details is not null)
        {
            foreach (KeyValuePair<string, string> detail in details)
            {
                if (string.IsNullOrEmpty(detail.Key))
                {
                    throw new ArgumentException("A property name must not be empty.", nameof(details));
                }

                if (!entries.TryAdd(detail.Key, JsonValue.Create(detail.Value)))
                {
                    throw new ArgumentException($"The property '{detail.Key}' is both a metric and a detail.", nameof(details));
                }
            }
        }

        if (entries.Count == 0)
        {
            return null;
        }

        JsonObject bag = [];
        foreach (KeyValuePair<string, JsonNode> entry in entries)
        {
            bag.Add(entry.Key, entry.Value);
        }

        return bag;
    }

    /// <summary>Copies a property bag with the keys of every object, at every depth, in ordinal order.</summary>
    /// <param name="bag">The bag to copy.</param>
    /// <returns>The sorted copy, or <see langword="null"/> when <paramref name="bag"/> is <see langword="null"/>.</returns>
    public static JsonObject? Sorted(JsonObject? bag)
    {
        return bag is null ? null : SortObject(bag);
    }

    private static JsonObject SortObject(JsonObject source)
    {
        JsonObject result = [];
        foreach (KeyValuePair<string, JsonNode?> entry in source.OrderBy(static e => e.Key, StringComparer.Ordinal))
        {
            result.Add(entry.Key, SortNode(entry.Value));
        }

        return result;
    }

    private static JsonNode? SortNode(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject nested:
                return SortObject(nested);
            case JsonArray array:
                JsonArray copy = [];
                foreach (JsonNode? item in array)
                {
                    copy.Add(SortNode(item));
                }

                return copy;
            default:
                return node?.DeepClone();
        }
    }
}

/// <summary>Builds the <c>corpus://</c> artifact URIs of SR-TST-005.</summary>
public static class CorpusUri
{
    /// <summary>The URI scheme of corpus files.</summary>
    public const string Scheme = "corpus";

    /// <summary>Builds <c>corpus://&lt;id&gt;</c> or <c>corpus://&lt;id&gt;/&lt;part&gt;</c>.</summary>
    /// <param name="corpusId">The corpus ID of the file; it is never a file name or path.</param>
    /// <param name="part">The part inside the file, such as <c>ppt/slides/slide1.xml</c>; <see langword="null"/> for the whole file.</param>
    /// <returns>The URI; the ID and every segment of the part are percent-encoded.</returns>
    /// <exception cref="ArgumentException">The ID is empty or contains a slash, or a segment of the part is empty.</exception>
    public static string Create(string corpusId, string? part = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(corpusId);
        if (corpusId.Contains('/', StringComparison.Ordinal) || corpusId.Contains('\\', StringComparison.Ordinal))
        {
            throw new ArgumentException($"The corpus ID '{corpusId}' must not contain a slash.", nameof(corpusId));
        }

        StringBuilder uri = new();
        uri.Append(Scheme).Append("://").Append(Uri.EscapeDataString(corpusId));
        if (!string.IsNullOrEmpty(part))
        {
            foreach (string segment in part.Split('/'))
            {
                if (segment.Length == 0)
                {
                    throw new ArgumentException($"The part '{part}' has an empty path segment.", nameof(part));
                }

                uri.Append('/').Append(Uri.EscapeDataString(segment));
            }
        }

        return uri.ToString();
    }
}

/// <summary>One finding of a harness (see the glossary of spec 36 section 3.5), the input of <see cref="SarifRunBuilder.AddFinding"/>.</summary>
/// <param name="RuleId">The ID of a rule in the harness rule table.</param>
/// <param name="Message">What is wrong, as plain text.</param>
/// <param name="CorpusId">The corpus ID of the file; the finding never carries a file name or content.</param>
/// <param name="Part">The part inside the file, or <see langword="null"/>.</param>
/// <param name="Region">The region of the part, when known.</param>
/// <param name="Level">The level; <see langword="null"/> takes the default level of the rule.</param>
/// <param name="Metrics">Numeric metrics such as the SSIM of a page; written to the property bag.</param>
/// <param name="Details">String properties such as a veraPDF rule; written to the property bag.</param>
public sealed record HarnessFinding(
    string RuleId,
    string Message,
    string CorpusId,
    string? Part = null,
    SarifRegion? Region = null,
    SarifLevel? Level = null,
    IReadOnlyDictionary<string, double>? Metrics = null,
    IReadOnlyDictionary<string, string>? Details = null);

/// <summary>How a harness was run, the input of <see cref="SarifRunBuilder.WithInvocation"/> (SR-TST-005).</summary>
/// <param name="Subset">The name of the corpus subset (or tag query) the harness ran on.</param>
/// <param name="SubsetVersion">The version of the subset, when it is versioned.</param>
/// <param name="ToolVersions">The versions of the tools involved, by tool name (for example PowerSharp, veraPDF).</param>
/// <param name="ExecutionSuccessful">Whether the harness ran to completion; findings do not make this false.</param>
/// <param name="CommandLine">The command line, when it is worth recording.</param>
/// <param name="StartTimeUtc">The start time, when recorded.</param>
/// <param name="EndTimeUtc">The end time, when recorded.</param>
public sealed record HarnessInvocation(
    string Subset,
    IReadOnlyDictionary<string, string> ToolVersions,
    string? SubsetVersion = null,
    bool ExecutionSuccessful = true,
    string? CommandLine = null,
    DateTimeOffset? StartTimeUtc = null,
    DateTimeOffset? EndTimeUtc = null)
{
    /// <summary>
    /// Gets the numbers that the harness recorded, such as <c>files</c>, the number of files that were checked, from which the dashboard computes the pass rate (FR-TST-482);
    /// <see langword="null"/> when there are none. Every number must be finite.
    /// </summary>
    public IReadOnlyDictionary<string, double>? Counts { get; init; }
}

/// <summary>
/// Builds the <see cref="SarifRun"/> of one harness (SR-TST-005): the driver carries the harness name and the whole
/// rule table; results carry <c>ruleId</c>, <c>ruleIndex</c>, <c>level</c>, a <c>corpus://</c> location and the
/// metric properties; the invocation records the subset and tool versions. Rules are written sorted by ID and
/// results sorted by rule, location, region and message, so the order in which the harness found things (which
/// may depend on parallelism) does not change the output.
/// </summary>
public sealed class SarifRunBuilder
{
    private readonly string _harnessName;
    private readonly string? _harnessVersion;
    private readonly List<HarnessRule> _rules;
    private readonly Dictionary<string, int> _ruleIndex = new(StringComparer.Ordinal);
    private readonly List<(HarnessFinding Finding, HarnessRule Rule)> _findings = [];
    private HarnessInvocation? _invocation;

    /// <summary>Initializes a builder.</summary>
    /// <param name="harnessName">The harness name written to <c>tool.driver.name</c>.</param>
    /// <param name="rules">The rule table of the harness; it is written in full, whether or not a rule has results.</param>
    /// <param name="harnessVersion">The harness version, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException">A rule ID occurs twice.</exception>
    public SarifRunBuilder(string harnessName, IEnumerable<HarnessRule> rules, string? harnessVersion = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(harnessName);
        ArgumentNullException.ThrowIfNull(rules);
        _harnessName = harnessName;
        _harnessVersion = harnessVersion;
        _rules = [.. rules.OrderBy(static r => r.Id, StringComparer.Ordinal)];
        for (int i = 0; i < _rules.Count; i++)
        {
            if (!_ruleIndex.TryAdd(_rules[i].Id, i))
            {
                throw new ArgumentException($"The rule '{_rules[i].Id}' is listed twice.", nameof(rules));
            }
        }
    }

    /// <summary>Adds a finding.</summary>
    /// <param name="finding">The finding.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentException">The rule of the finding is not in the rule table, or a metric is not finite.</exception>
    public SarifRunBuilder AddFinding(HarnessFinding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);
        if (!_ruleIndex.TryGetValue(finding.RuleId, out int index))
        {
            throw new ArgumentException($"The rule '{finding.RuleId}' is not in the rule table of '{_harnessName}'.", nameof(finding));
        }

        // Validate now so that the error points at the caller that added the finding, not at Build.
        _ = CorpusUri.Create(finding.CorpusId, finding.Part);
        _ = SarifProperties.Create(finding.Metrics, finding.Details);
        _findings.Add((finding, _rules[index]));
        return this;
    }

    /// <summary>Sets the invocation data.</summary>
    /// <param name="invocation">How the harness was run.</param>
    /// <returns>This builder.</returns>
    public SarifRunBuilder WithInvocation(HarnessInvocation invocation)
    {
        ArgumentNullException.ThrowIfNull(invocation);
        ArgumentException.ThrowIfNullOrWhiteSpace(invocation.Subset);
        ArgumentNullException.ThrowIfNull(invocation.ToolVersions);
        _invocation = invocation;
        return this;
    }

    /// <summary>Builds the run.</summary>
    /// <returns>The run.</returns>
    /// <exception cref="InvalidOperationException">No invocation was set; SR-TST-005 requires one.</exception>
    public SarifRun Build()
    {
        HarnessInvocation invocation = _invocation
            ?? throw new InvalidOperationException("SR-TST-005 requires the invocation (subset and tool versions); call WithInvocation first.");

        List<SarifResult> results = [];
        foreach ((HarnessFinding finding, HarnessRule rule) in _findings
            .OrderBy(static f => f.Finding.RuleId, StringComparer.Ordinal)
            .ThenBy(static f => f.Finding.CorpusId, StringComparer.Ordinal)
            .ThenBy(static f => f.Finding.Part ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(static f => f.Finding.Region?.StartLine ?? 0)
            .ThenBy(static f => f.Finding.Region?.StartColumn ?? 0)
            .ThenBy(static f => f.Finding.Message, StringComparer.Ordinal))
        {
            results.Add(new SarifResult
            {
                RuleId = rule.Id,
                RuleIndex = _ruleIndex[rule.Id],
                Level = finding.Level ?? rule.DefaultLevel,
                Message = new SarifMessage { Text = finding.Message },
                Locations =
                [
                    new SarifLocation
                    {
                        PhysicalLocation = new SarifPhysicalLocation
                        {
                            ArtifactLocation = new SarifArtifactLocation { Uri = CorpusUri.Create(finding.CorpusId, finding.Part) },
                            Region = finding.Region,
                        },
                    },
                ],
                Properties = SarifProperties.Create(finding.Metrics, finding.Details),
            });
        }

        return new SarifRun
        {
            Tool = new SarifTool
            {
                Driver = new SarifToolComponent
                {
                    Name = _harnessName,
                    Version = _harnessVersion,
                    Rules = [.. _rules.Select(static r => r.ToDescriptor())],
                },
            },
            Invocations = [CreateInvocation(invocation)],
            Results = results,
        };
    }

    private static SarifInvocation CreateInvocation(HarnessInvocation invocation)
    {
        JsonObject subset = new() { ["name"] = invocation.Subset };
        if (invocation.SubsetVersion is not null)
        {
            subset["version"] = invocation.SubsetVersion;
        }

        JsonObject toolVersions = [];
        foreach (KeyValuePair<string, string> tool in invocation.ToolVersions.OrderBy(static t => t.Key, StringComparer.Ordinal))
        {
            toolVersions.Add(tool.Key, tool.Value);
        }

        JsonObject properties = new() { ["subset"] = subset, ["toolVersions"] = toolVersions };
        if (SarifProperties.Create(invocation.Counts) is { } counts)
        {
            properties["counts"] = counts;
        }

        return new SarifInvocation
        {
            ExecutionSuccessful = invocation.ExecutionSuccessful,
            CommandLine = invocation.CommandLine,
            StartTimeUtc = FormatTimestamp(invocation.StartTimeUtc),
            EndTimeUtc = FormatTimestamp(invocation.EndTimeUtc),
            Properties = SarifProperties.Sorted(properties),
        };
    }

    private static string? FormatTimestamp(DateTimeOffset? value)
    {
        return value?.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
    }
}
