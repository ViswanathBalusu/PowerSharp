// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace PowerSharp.Testing.Reporting;

// The subset of the OASIS SARIF 2.1.0 object model that the harness reports use (FR-TST-481, SR-TST-005).
// Property names follow the standard (camelCase); a property that is null is not written; the properties that
// the standard marks as required are `required` here, so a log that lacks them does not parse. Property bags
// are JsonObject values whose keys are in ordinal order (see SarifProperties), which keeps the output stable.

/// <summary>The SARIF <c>level</c> of a result or of a rule's default configuration (SARIF 2.1.0 section 3.27.10).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SarifLevel>))]
public enum SarifLevel
{
    /// <summary>No level; the result is informational only.</summary>
    [JsonStringEnumMemberName("none")]
    None,

    /// <summary>A minor problem or a suggestion.</summary>
    [JsonStringEnumMemberName("note")]
    Note,

    /// <summary>A problem that is not a failure of the harness.</summary>
    [JsonStringEnumMemberName("warning")]
    Warning,

    /// <summary>A failure.</summary>
    [JsonStringEnumMemberName("error")]
    Error,
}

/// <summary>A SARIF <c>message</c>: plain text (SARIF 2.1.0 section 3.11).</summary>
public sealed class SarifMessage
{
    /// <summary>Gets the plain-text message.</summary>
    [JsonPropertyName("text")]
    public required string Text { get; init; }
}

/// <summary>A SARIF <c>multiformatMessageString</c> that carries only plain text (section 3.12).</summary>
public sealed class SarifMultiformatMessage
{
    /// <summary>Gets the plain-text message.</summary>
    [JsonPropertyName("text")]
    public required string Text { get; init; }
}

/// <summary>A SARIF <c>reportingConfiguration</c> (section 3.50); the harness rules only set the level.</summary>
public sealed class SarifReportingConfiguration
{
    /// <summary>Gets the level that results of the rule have unless they state another one.</summary>
    [JsonPropertyName("level")]
    public SarifLevel? Level { get; init; }
}

/// <summary>A SARIF <c>reportingDescriptor</c> (section 3.49): one entry of <c>tool.driver.rules</c>.</summary>
public sealed class SarifReportingDescriptor
{
    /// <summary>Gets the stable identifier of the rule; results refer to it by <c>ruleId</c>.</summary>
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    /// <summary>Gets the short, PascalCase name of the rule.</summary>
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    /// <summary>Gets the one-sentence description.</summary>
    [JsonPropertyName("shortDescription")]
    public SarifMultiformatMessage? ShortDescription { get; init; }

    /// <summary>Gets the longer description.</summary>
    [JsonPropertyName("fullDescription")]
    public SarifMultiformatMessage? FullDescription { get; init; }

    /// <summary>Gets the default configuration (the level).</summary>
    [JsonPropertyName("defaultConfiguration")]
    public SarifReportingConfiguration? DefaultConfiguration { get; init; }

    /// <summary>Gets the property bag, for example the requirement the rule enforces.</summary>
    [JsonPropertyName("properties")]
    public JsonObject? Properties { get; init; }
}

/// <summary>A SARIF <c>toolComponent</c> (section 3.19): the driver of a run.</summary>
public sealed class SarifToolComponent
{
    /// <summary>Gets the name of the harness (SR-TST-005).</summary>
    [JsonPropertyName("name")]
    public required string Name { get; init; }

    /// <summary>Gets the version of the harness, when known.</summary>
    [JsonPropertyName("version")]
    public string? Version { get; init; }

    /// <summary>Gets the rule table of the harness, in ordinal order of the rule ID.</summary>
    [JsonPropertyName("rules")]
    public IReadOnlyList<SarifReportingDescriptor> Rules { get; init; } = [];
}

/// <summary>A SARIF <c>tool</c> (section 3.18).</summary>
public sealed class SarifTool
{
    /// <summary>Gets the driver, the component that produced the results.</summary>
    [JsonPropertyName("driver")]
    public required SarifToolComponent Driver { get; init; }
}

/// <summary>A SARIF <c>artifactLocation</c> (section 3.4); the harnesses use <c>corpus://</c> URIs.</summary>
public sealed class SarifArtifactLocation
{
    /// <summary>Gets the URI of the artifact.</summary>
    [JsonPropertyName("uri")]
    public string? Uri { get; init; }
}

/// <summary>A SARIF <c>region</c> (section 3.30): a part of an artifact, in lines and columns (1-based).</summary>
public sealed class SarifRegion
{
    /// <summary>Gets the first line.</summary>
    [JsonPropertyName("startLine")]
    public int? StartLine { get; init; }

    /// <summary>Gets the first column.</summary>
    [JsonPropertyName("startColumn")]
    public int? StartColumn { get; init; }

    /// <summary>Gets the last line.</summary>
    [JsonPropertyName("endLine")]
    public int? EndLine { get; init; }

    /// <summary>Gets the last column.</summary>
    [JsonPropertyName("endColumn")]
    public int? EndColumn { get; init; }
}

/// <summary>A SARIF <c>physicalLocation</c> (section 3.29).</summary>
public sealed class SarifPhysicalLocation
{
    /// <summary>Gets the artifact.</summary>
    [JsonPropertyName("artifactLocation")]
    public SarifArtifactLocation? ArtifactLocation { get; init; }

    /// <summary>Gets the region inside the artifact, when it is known.</summary>
    [JsonPropertyName("region")]
    public SarifRegion? Region { get; init; }
}

/// <summary>A SARIF <c>location</c> (section 3.28).</summary>
public sealed class SarifLocation
{
    /// <summary>Gets the physical location.</summary>
    [JsonPropertyName("physicalLocation")]
    public SarifPhysicalLocation? PhysicalLocation { get; init; }
}

/// <summary>A SARIF <c>result</c> (section 3.27): one finding.</summary>
public sealed class SarifResult
{
    /// <summary>Gets the ID of the rule that the finding violates.</summary>
    [JsonPropertyName("ruleId")]
    public string? RuleId { get; init; }

    /// <summary>Gets the index of the rule in <c>tool.driver.rules</c>.</summary>
    [JsonPropertyName("ruleIndex")]
    public int? RuleIndex { get; init; }

    /// <summary>Gets the level; <see langword="null"/> means the default configuration of the rule applies.</summary>
    [JsonPropertyName("level")]
    public SarifLevel? Level { get; init; }

    /// <summary>Gets the message.</summary>
    [JsonPropertyName("message")]
    public required SarifMessage Message { get; init; }

    /// <summary>Gets the locations; a harness finding has one, <c>corpus://&lt;id&gt;/&lt;part&gt;</c>.</summary>
    [JsonPropertyName("locations")]
    public IReadOnlyList<SarifLocation>? Locations { get; init; }

    /// <summary>Gets the property bag; the harnesses write their metrics here (SR-TST-005).</summary>
    [JsonPropertyName("properties")]
    public JsonObject? Properties { get; init; }
}

/// <summary>A SARIF <c>invocation</c> (section 3.20): how the harness was run.</summary>
public sealed class SarifInvocation
{
    /// <summary>Gets a value indicating whether the harness ran to completion; findings do not make it false.</summary>
    [JsonPropertyName("executionSuccessful")]
    public required bool ExecutionSuccessful { get; init; }

    /// <summary>Gets the command line, when it is worth recording.</summary>
    [JsonPropertyName("commandLine")]
    public string? CommandLine { get; init; }

    /// <summary>Gets the start time as a UTC timestamp, when recorded.</summary>
    [JsonPropertyName("startTimeUtc")]
    public string? StartTimeUtc { get; init; }

    /// <summary>Gets the end time as a UTC timestamp, when recorded.</summary>
    [JsonPropertyName("endTimeUtc")]
    public string? EndTimeUtc { get; init; }

    /// <summary>Gets the property bag; the harnesses record the subset and the tool versions here (SR-TST-005).</summary>
    [JsonPropertyName("properties")]
    public JsonObject? Properties { get; init; }
}

/// <summary>A SARIF <c>run</c> (section 3.14): the results of one harness.</summary>
public sealed class SarifRun
{
    /// <summary>Gets the tool.</summary>
    [JsonPropertyName("tool")]
    public required SarifTool Tool { get; init; }

    /// <summary>Gets the invocations; a harness run has one.</summary>
    [JsonPropertyName("invocations")]
    public IReadOnlyList<SarifInvocation>? Invocations { get; init; }

    /// <summary>Gets the results. An empty list (not an absent one) says that the harness ran and found nothing.</summary>
    [JsonPropertyName("results")]
    public IReadOnlyList<SarifResult> Results { get; init; } = [];
}
