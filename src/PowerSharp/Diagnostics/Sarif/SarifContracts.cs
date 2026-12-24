// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.Diagnostics.Sarif;

// The subset of the OASIS SARIF 2.1.0 object model (errata 01) that PowerSharp writes for diagnostics (spec 05 SR-DIA-005) and that the
// SARIF output of chapter 40 builds on. Property names follow the standard; a property that is null is not written; the properties that
// the standard marks as required are required here. The contracts are internal: callers use DiagnosticSarifMapper, and the CLI and chapter 40 live
// in or see this assembly. Source generation (SarifJsonContext) keeps the writer free of reflection, so it is safe for NativeAOT and trimming.

/// <summary>The SARIF <c>sarifLog</c> (SARIF 2.1.0 section 3.13): the root of a log file.</summary>
internal sealed class SarifLog
{
    /// <summary>The location of the JSON schema of SARIF 2.1.0 (errata 01) that <see cref="Schema"/> names.</summary>
    public const string SchemaUri = "https://docs.oasis-open.org/sarif/sarif/v2.1.0/errata01/os/schemas/sarif-schema-2.1.0.json";

    [JsonPropertyName("$schema")]
    public string? Schema { get; init; } = SchemaUri;

    [JsonPropertyName("version")]
    public string Version { get; init; } = "2.1.0";

    [JsonPropertyName("runs")]
    public required List<SarifRun> Runs { get; init; }
}

/// <summary>A SARIF <c>run</c> (section 3.14): one invocation of PowerSharp and its results.</summary>
internal sealed class SarifRun
{
    [JsonPropertyName("tool")]
    public required SarifTool Tool { get; init; }

    [JsonPropertyName("originalUriBaseIds")]
    public SortedDictionary<string, SarifArtifactLocation>? OriginalUriBaseIds { get; init; }

    [JsonPropertyName("columnKind")]
    public string? ColumnKind { get; init; }

    [JsonPropertyName("results")]
    public required List<SarifResult> Results { get; init; }
}

/// <summary>A SARIF <c>tool</c> (section 3.18).</summary>
internal sealed class SarifTool
{
    [JsonPropertyName("driver")]
    public required SarifToolComponent Driver { get; init; }
}

/// <summary>A SARIF <c>toolComponent</c> (section 3.19): the driver, with the rules that produced results.</summary>
internal sealed class SarifToolComponent
{
    [JsonPropertyName("name")]
    public required string Name { get; init; }

    [JsonPropertyName("version")]
    public string? Version { get; init; }

    [JsonPropertyName("informationUri")]
    public string? InformationUri { get; init; }

    [JsonPropertyName("rules")]
    public required List<SarifReportingDescriptor> Rules { get; init; }
}

/// <summary>A SARIF <c>reportingDescriptor</c> (section 3.49): the rule of a registered code (SR-DIA-005).</summary>
internal sealed class SarifReportingDescriptor
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("shortDescription")]
    public SarifMultiformatMessage? ShortDescription { get; init; }

    [JsonPropertyName("fullDescription")]
    public SarifMultiformatMessage? FullDescription { get; init; }

    [JsonPropertyName("help")]
    public SarifMultiformatMessage? Help { get; init; }

    [JsonPropertyName("helpUri")]
    public string? HelpUri { get; init; }

    [JsonPropertyName("defaultConfiguration")]
    public SarifReportingConfiguration? DefaultConfiguration { get; init; }

    [JsonPropertyName("properties")]
    public SarifRuleProperties? Properties { get; init; }
}

/// <summary>A SARIF <c>multiformatMessageString</c> (section 3.12): plain text and optional Markdown.</summary>
internal sealed class SarifMultiformatMessage
{
    [JsonPropertyName("text")]
    public required string Text { get; init; }

    [JsonPropertyName("markdown")]
    public string? Markdown { get; init; }
}

/// <summary>A SARIF <c>reportingConfiguration</c> (section 3.50); only the level is written.</summary>
internal sealed class SarifReportingConfiguration
{
    [JsonPropertyName("level")]
    public string? Level { get; init; }
}

/// <summary>The property bag of a rule (section 3.8): what the registry knows about the code besides the standard members.</summary>
internal sealed class SarifRuleProperties
{
    [JsonPropertyName("kind")]
    public required string Kind { get; init; }

    [JsonPropertyName("chapter")]
    public required int Chapter { get; init; }

    [JsonPropertyName("category")]
    public string? Category { get; init; }

    [JsonPropertyName("retired")]
    public bool? Retired { get; init; }
}

/// <summary>A SARIF <c>result</c> (section 3.27): one diagnostic.</summary>
internal sealed class SarifResult
{
    [JsonPropertyName("ruleId")]
    public required string RuleId { get; init; }

    [JsonPropertyName("ruleIndex")]
    public int? RuleIndex { get; init; }

    [JsonPropertyName("level")]
    public required string Level { get; init; }

    [JsonPropertyName("message")]
    public required SarifMessage Message { get; init; }

    [JsonPropertyName("locations")]
    public List<SarifLocation>? Locations { get; init; }

    [JsonPropertyName("fixes")]
    public List<SarifFix>? Fixes { get; init; }

    [JsonPropertyName("properties")]
    public SarifResultProperties? Properties { get; init; }
}

/// <summary>A SARIF <c>message</c> (section 3.11): plain text.</summary>
internal sealed class SarifMessage
{
    [JsonPropertyName("text")]
    public required string Text { get; init; }
}

/// <summary>A SARIF <c>location</c> (section 3.28).</summary>
internal sealed class SarifLocation
{
    [JsonPropertyName("physicalLocation")]
    public SarifPhysicalLocation? PhysicalLocation { get; init; }

    [JsonPropertyName("logicalLocations")]
    public List<SarifLogicalLocation>? LogicalLocations { get; init; }
}

/// <summary>A SARIF <c>physicalLocation</c> (section 3.29): the artifact and the region inside it.</summary>
internal sealed class SarifPhysicalLocation
{
    [JsonPropertyName("artifactLocation")]
    public required SarifArtifactLocation ArtifactLocation { get; init; }

    [JsonPropertyName("region")]
    public SarifRegion? Region { get; init; }
}

/// <summary>A SARIF <c>artifactLocation</c> (section 3.4).</summary>
internal sealed class SarifArtifactLocation
{
    [JsonPropertyName("uri")]
    public string? Uri { get; init; }

    [JsonPropertyName("uriBaseId")]
    public string? UriBaseId { get; init; }

    [JsonPropertyName("description")]
    public SarifMessage? Description { get; init; }
}

/// <summary>A SARIF <c>region</c> (section 3.30): line and column, both one-based.</summary>
internal sealed class SarifRegion
{
    [JsonPropertyName("startLine")]
    public int? StartLine { get; init; }

    [JsonPropertyName("startColumn")]
    public int? StartColumn { get; init; }

    [JsonPropertyName("byteOffset")]
    public long? ByteOffset { get; init; }

    [JsonPropertyName("byteLength")]
    public long? ByteLength { get; init; }
}

/// <summary>
/// The property bag of a result (SR-DIA-005): the category, the element reference and the number of occurrences, and the members of the
/// location that SARIF has no standard place for.
/// </summary>
internal sealed class SarifResultProperties
{
    [JsonPropertyName("category")]
    public string? Category { get; init; }

    [JsonPropertyName("elementRef")]
    public string? ElementRef { get; init; }

    [JsonPropertyName("occurrences")]
    public int? Occurrences { get; init; }

    [JsonPropertyName("xmlPath")]
    public string? XmlPath { get; init; }

    [JsonPropertyName("recordPath")]
    public string? RecordPath { get; init; }

    [JsonPropertyName("byteOffset")]
    public long? ByteOffset { get; init; }

    [JsonPropertyName("slideIndex")]
    public int? SlideIndex { get; init; }

    [JsonPropertyName("pageIndex")]
    public int? PageIndex { get; init; }

    /// <summary>Gets or sets what a finding of chapter 40 measured, under the names that the rule gives.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Measured { get; set; }
}

/// <summary>SARIF 2.1.0 section 3.33: a place in the document model, here an element ref.</summary>
internal sealed class SarifLogicalLocation
{
    [JsonPropertyName("fullyQualifiedName")]
    public required string FullyQualifiedName { get; init; }

    [JsonPropertyName("kind")]
    public required string Kind { get; init; }
}

/// <summary>SARIF 2.1.0 section 3.55: a proposed fix.</summary>
internal sealed class SarifFix
{
    [JsonPropertyName("description")]
    public required SarifMessage Description { get; init; }

    [JsonPropertyName("artifactChanges")]
    public required List<SarifArtifactChange> ArtifactChanges { get; init; }

    [JsonPropertyName("properties")]
    public required SarifFixProperties Properties { get; init; }
}

/// <summary>SARIF 2.1.0 section 3.56.</summary>
internal sealed class SarifArtifactChange
{
    [JsonPropertyName("artifactLocation")]
    public required SarifArtifactLocation ArtifactLocation { get; init; }

    [JsonPropertyName("replacements")]
    public required List<SarifReplacement> Replacements { get; init; }
}

/// <summary>SARIF 2.1.0 section 3.57.</summary>
internal sealed class SarifReplacement
{
    [JsonPropertyName("deletedRegion")]
    public required SarifRegion DeletedRegion { get; init; }
}

/// <summary>The operations of a fix, as a request to apply has them.</summary>
internal sealed class SarifFixProperties
{
    [JsonPropertyName("powersharp.operations")]
    public required JsonElement Operations { get; init; }
}

/// <summary>The source-generated JSON contract of the SARIF log: names are explicit, null members are not written.</summary>
[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SarifLog))]
internal sealed partial class SarifJsonContext : JsonSerializerContext
{
}
