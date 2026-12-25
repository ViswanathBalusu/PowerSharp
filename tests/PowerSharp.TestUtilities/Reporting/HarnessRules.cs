// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Nodes;

namespace PowerSharp.Testing.Reporting;

/// <summary>
/// One rule of a harness rule table (SR-TST-005): a finding of the harness always cites one. The rule IDs are
/// <c>PSH-&lt;harness&gt;-&lt;nnn&gt;</c>; they are stable, never reused, and appear in <c>corpus/known-issues.json</c>
/// (SR-TST-004) next to the harness name.
/// </summary>
/// <param name="Id">The stable rule ID.</param>
/// <param name="Name">A short PascalCase name.</param>
/// <param name="ShortDescription">One sentence that says what a finding of the rule means.</param>
/// <param name="DefaultLevel">The level of a result that does not state one.</param>
/// <param name="Requirement">The requirement of spec 36 that the rule enforces.</param>
public sealed record HarnessRule(
    string Id,
    string Name,
    string ShortDescription,
    SarifLevel DefaultLevel,
    string Requirement)
{
    /// <summary>Converts the rule to its SARIF form.</summary>
    /// <returns>The <c>reportingDescriptor</c> of the rule.</returns>
    public SarifReportingDescriptor ToDescriptor()
    {
        return new SarifReportingDescriptor
        {
            Id = Id,
            Name = Name,
            ShortDescription = new SarifMultiformatMessage { Text = ShortDescription },
            DefaultConfiguration = new SarifReportingConfiguration { Level = DefaultLevel },
            Properties = new JsonObject { ["requirement"] = Requirement },
        };
    }
}

/// <summary>
/// The rule tables of the harnesses of spec 36 section 4 (FR-TST-481): round trip, schema, visual, fuzz, veraPDF,
/// parity and determinism. Each table is a harness; <see cref="Create"/> opens a <see cref="SarifRunBuilder"/> for
/// it. Area chapters that add rules of their own pass their own table to <see cref="SarifRunBuilder"/>.
/// </summary>
public static class HarnessRules
{
    /// <summary>The name of the round-trip harness (FR-TST-090).</summary>
    public const string RoundTripHarness = "powersharp-roundtrip";

    /// <summary>The name of the schema validation harness (FR-TST-190).</summary>
    public const string SchemaHarness = "powersharp-schema";

    /// <summary>The name of the visual regression harness (FR-TST-140).</summary>
    public const string VisualHarness = "powersharp-visual";

    /// <summary>The name of the fuzzing harness (FR-TST-210).</summary>
    public const string FuzzHarness = "powersharp-fuzz";

    /// <summary>The name of the veraPDF conformance harness (FR-TST-343).</summary>
    public const string VeraPdfHarness = "powersharp-verapdf";

    /// <summary>The name of the rasterizer parity harness (FR-TST-260).</summary>
    public const string ParityHarness = "powersharp-parity";

    /// <summary>The name of the determinism harness (FR-TST-280).</summary>
    public const string DeterminismHarness = "powersharp-determinism";

    /// <summary>Gets the rules of the round-trip harness.</summary>
    public static IReadOnlyList<HarnessRule> RoundTrip { get; } =
    [
        new("PSH-RT-001", "PartSetMismatch", "The saved package has parts that the input lacks, or lacks parts that the input has.", SarifLevel.Error, "FR-TST-091"),
        new("PSH-RT-002", "ContentTypeMismatch", "A part has another resolved content type after the round trip.", SarifLevel.Error, "FR-TST-091"),
        new("PSH-RT-003", "RelationshipMismatch", "A relationship differs by source, type or target after the round trip.", SarifLevel.Error, "FR-TST-091"),
        new("PSH-RT-004", "XmlDifference", "An XML part differs semantically and no normalization rule accepts the difference.", SarifLevel.Error, "FR-TST-092"),
        new("PSH-RT-005", "BinaryPartDifference", "A part that is not XML differs byte by byte.", SarifLevel.Error, "FR-TST-090"),
        new("PSH-RT-006", "SecondSaveNotIdentical", "Load, save, load, save produced two different outputs.", SarifLevel.Error, "FR-TST-093"),
        new("PSH-RT-007", "KnownIssueExpired", "An entry of corpus/known-issues.json passed its expiry milestone.", SarifLevel.Error, "FR-TST-095"),
        new("PSH-RT-008", "SubjectFailed", "Loading or saving the file threw an exception.", SarifLevel.Error, "FR-TST-090"),
        new("PSH-RT-009", "PackageUnreadable", "The input or the output is no archive, or no package whose parts, content types and relationships can be told apart.", SarifLevel.Error, "FR-TST-091"),
        new("PSH-RT-010", "ContainerDifference", "The ZIP container differs in something that is not a part and no normalization rule accepts the difference.", SarifLevel.Error, "FR-TST-092"),
        new("PSH-RT-011", "PowerPointRepair", "PowerPoint did not open the output without a repair, or found another number of slides in it.", SarifLevel.Error, "FR-TST-097"),
    ];

    /// <summary>Gets the rules of the schema validation harness.</summary>
    public static IReadOnlyList<HarnessRule> Schema { get; } =
    [
        new("PSH-SC-001", "SchemaViolation", "An XML part is not valid against the ECMA-376 schema of its conformance class.", SarifLevel.Error, "FR-TST-190"),
        new("PSH-SC-002", "MarkupCompatibilityFailure", "Markup-compatibility pre-processing of the part failed.", SarifLevel.Error, "FR-TST-190"),
        new("PSH-SC-003", "ExtensionSchemaViolation", "Extension content is not valid against the published extension schema.", SarifLevel.Warning, "FR-TST-193"),
    ];

    /// <summary>Gets the rules of the visual regression harness.</summary>
    public static IReadOnlyList<HarnessRule> Visual { get; } =
    [
        new("PSH-VI-001", "SsimBelowThreshold", "The SSIM of a page is below its threshold.", SarifLevel.Error, "FR-TST-140"),
        new("PSH-VI-002", "PixelShareAboveTolerance", "Too large a share of the pixels of a page differs by more than the tolerance.", SarifLevel.Error, "FR-TST-140"),
        new("PSH-VI-003", "MaxChannelDifferenceExceeded", "A pixel of a page differs by more than the maximum channel difference.", SarifLevel.Error, "FR-TST-140"),
        new("PSH-VI-004", "BaselineMissing", "A page has no baseline to compare with.", SarifLevel.Warning, "FR-TST-140"),
        new("PSH-VI-005", "DisplayListChanged", "The display list of a page differs from its snapshot.", SarifLevel.Error, "FR-TST-149"),
    ];

    /// <summary>Gets the rules of the fuzzing harness.</summary>
    public static IReadOnlyList<HarnessRule> Fuzz { get; } =
    [
        new("PSH-FZ-001", "Crash", "The target crashed the process or threw an exception that is not a documented failure.", SarifLevel.Error, "FR-TST-210"),
        new("PSH-FZ-002", "Hang", "The target did not finish within the time limit.", SarifLevel.Error, "FR-TST-210"),
        new("PSH-FZ-003", "ResourceLimitExceeded", "The target used more memory or output than the limit allows.", SarifLevel.Error, "FR-TST-210"),
    ];

    /// <summary>Gets the rules of the veraPDF conformance harness.</summary>
    public static IReadOnlyList<HarnessRule> VeraPdf { get; } =
    [
        new("PSH-VP-001", "PdfConformanceFailure", "veraPDF reported a failed rule for the exported PDF; the veraPDF rule is in the properties.", SarifLevel.Error, "FR-TST-343"),
        new("PSH-VP-002", "PdfConformanceWarning", "veraPDF reported a warning for the exported PDF.", SarifLevel.Warning, "FR-TST-343"),
    ];

    /// <summary>Gets the rules of the rasterizer parity harness.</summary>
    public static IReadOnlyList<HarnessRule> Parity { get; } =
    [
        new("PSH-PA-001", "ParityPixelShare", "Less than 99.9% of the pixels of a page are within 2/255 per channel between the backends.", SarifLevel.Error, "FR-TST-260"),
        new("PSH-PA-002", "ParityMaxDifference", "A pixel of a page differs by more than 16/255 between the backends.", SarifLevel.Error, "FR-TST-260"),
        new("PSH-PA-003", "ParitySsim", "The SSIM between the backends is below 0.995.", SarifLevel.Error, "FR-TST-260"),
    ];

    /// <summary>Gets the rules of the determinism harness.</summary>
    public static IReadOnlyList<HarnessRule> Determinism { get; } =
    [
        new("PSH-DT-001", "OutputNotIdentical", "Two runs of the same operation produced different bytes.", SarifLevel.Error, "FR-TST-280"),
    ];

    /// <summary>Opens a run builder for one of the harnesses of this class.</summary>
    /// <param name="harnessName">One of the <c>...Harness</c> constants.</param>
    /// <param name="harnessVersion">The harness version, or <see langword="null"/>.</param>
    /// <returns>A builder whose rule table is that of the harness.</returns>
    /// <exception cref="ArgumentException">The name is not one of the harnesses of this class.</exception>
    public static SarifRunBuilder Create(string harnessName, string? harnessVersion = null)
    {
        ArgumentNullException.ThrowIfNull(harnessName);
        IReadOnlyList<HarnessRule> rules = harnessName switch
        {
            RoundTripHarness => RoundTrip,
            SchemaHarness => Schema,
            VisualHarness => Visual,
            FuzzHarness => Fuzz,
            VeraPdfHarness => VeraPdf,
            ParityHarness => Parity,
            DeterminismHarness => Determinism,
            _ => throw new ArgumentException($"'{harnessName}' is not a known harness; pass the rule table to SarifRunBuilder instead.", nameof(harnessName)),
        };
        return new SarifRunBuilder(harnessName, rules, harnessVersion);
    }
}
