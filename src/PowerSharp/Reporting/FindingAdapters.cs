// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Diagnostics;
using PowerSharp.Inspection;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.SecurityScanning;
using PowerSharp.Vba.Risk;

namespace PowerSharp.Reporting;

/// <summary>
/// Makes the common <see cref="Finding"/> from the findings of lint, document inspection, security scans and conformance checks (spec 40 FR-ENH-180). Each
/// adapter keeps the order of its source.
/// </summary>
public static class FindingAdapters
{
    /// <summary>What the rule ID of an inspection finding starts with when no code of the catalog stands for its category.</summary>
    internal const string InspectionRulePrefix = "inspection.";

    private const string MacroAutoRunRule = "PSL4030";

    /// <summary>Gives a lint finding in the common shape: its values and then its thresholds are the properties.</summary>
    /// <param name="finding">The lint finding.</param>
    /// <returns>The finding.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="finding"/> is <see langword="null"/>.</exception>
    public static Finding ToFinding(this LintFinding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);
        var properties = new PropertyList();
        properties.AddRange(finding.Values);
        properties.AddRange(finding.Thresholds);
        return new Finding(finding.RuleId, finding.Severity, finding.Message, [finding.Ref], null, properties.Items, finding.SuggestedOps);
    }

    /// <summary>
    /// Gives an inspection finding in the common shape. The rule is <c>PSL4040</c> to <c>PSL4043</c> or <c>PSL4020</c> with its default severity where a code
    /// stands for the category, and otherwise <c>inspection.</c> with the name of the category, as information. The properties are the category, the count, the
    /// size and the sanitize category that removes the data.
    /// </summary>
    /// <param name="finding">The inspection finding.</param>
    /// <returns>The finding.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="finding"/> is <see langword="null"/>.</exception>
    public static Finding ToFinding(this InspectionFinding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);
        string category = CamelCase(finding.Category.ToString());
        string? code = CodeOf(finding.Category);
        CodeInfo? info = code is null ? null : InfoOf(code);

        var properties = new PropertyList();
        properties.Add("category", category);
        properties.Add("count", finding.Count);
        if (finding.Bytes is { } bytes)
        {
            properties.Add("bytes", bytes);
        }

        properties.Add("sanitizeCategory", CamelCase(finding.SanitizeCategory.ToString()));
        string what = info?.MessageTemplate ?? "The document has data of the category " + category + ".";
        string detail = finding.Detail ?? "Items: " + finding.Count.ToString(CultureInfo.InvariantCulture);
        return new Finding(
            code ?? InspectionRulePrefix + category,
            info?.Severity ?? DiagnosticSeverity.Info,
            what + " " + detail + ".",
            finding.Refs,
            finding.PartNames,
            properties.Items);
    }

    /// <summary>
    /// Gives a finding of the security scan in the common shape. The properties are the check, the code of the report that it comes from as <c>sourceRule</c>, the sanitize
    /// category that removes what was found, and what was measured.
    /// </summary>
    /// <param name="finding">The security finding.</param>
    /// <returns>The finding.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="finding"/> is <see langword="null"/>.</exception>
    public static Finding ToFinding(this SecurityFinding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);
        var properties = new PropertyList();
        properties.Add("category", CamelCase(finding.Check.ToString()));
        properties.Add("sourceRule", finding.SourceCode);
        properties.Add("sanitizeCategory", finding.SanitizeCategory is { } sanitize ? CamelCase(sanitize.ToString()) : null);
        properties.AddRange(finding.Values);
        return new Finding(finding.RuleId, finding.Severity, finding.Message, finding.Refs, finding.PartNames, properties.Items);
    }

    /// <summary>
    /// Gives a finding of the macro scan in the common shape. An auto-run entry point is <c>PSL4030</c>; the other
    /// findings keep the ID of their rule. The property <c>sourceRule</c> always has that ID (FR-ENH-203).
    /// </summary>
    /// <param name="finding">The macro finding.</param>
    /// <param name="partName">The name of the part that holds the macros, or <see langword="null"/> when it is not known.</param>
    /// <returns>The finding, which never holds macro source (FR-ENH-912): only the name of the module and the line.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="finding"/> is <see langword="null"/>.</exception>
    public static Finding ToFinding(this MacroFinding finding, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(finding);
        bool isAutoRun = finding.Category == MacroCategory.AutoExec;
        string line = finding.Line.ToString(CultureInfo.InvariantCulture);
        var properties = new PropertyList();
        properties.Add("sourceRule", finding.RuleId);
        properties.Add("category", CamelCase(finding.Category.ToString()));
        properties.Add("module", finding.ModuleName);
        properties.Add("line", finding.Line);
        return new Finding(
            isAutoRun ? MacroAutoRunRule : finding.RuleId,
            isAutoRun ? InfoOf(MacroAutoRunRule)?.Severity ?? DiagnosticSeverity.Error : LevelOf(finding.Severity),
            finding.Explanation + " Module '" + MessageText.Sanitize(finding.ModuleName) + "', line " + line + ".",
            [ElementRef.Deck],
            partName is null ? null : [partName],
            properties.Items);
    }

    /// <summary>
    /// Gives a diagnostic, the result of the conformance checks of a load or a save, in the common shape. The properties are the arguments of the message, the
    /// position in the part and the number of occurrences when it is more than one.
    /// </summary>
    /// <param name="diagnostic">The diagnostic.</param>
    /// <returns>The finding.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="diagnostic"/> is <see langword="null"/>.</exception>
    public static Finding ToFinding(this Diagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        DiagnosticLocation? location = diagnostic.Location;
        var properties = new PropertyList();
        properties.Add("category", CamelCase(diagnostic.Category.ToString()));
        properties.Add("line", location?.Line);
        properties.Add("column", location?.Column);
        properties.Add("byteOffset", location?.ByteOffset);
        properties.Add("xmlPath", location?.XmlPath);
        properties.Add("recordPath", location?.RecordPath);
        properties.Add("slideIndex", location?.SlideIndex);
        properties.Add("pageIndex", location?.PageIndex);
        properties.Add("occurrences", diagnostic.Occurrences > 1 ? diagnostic.Occurrences : null);
        if (!diagnostic.Arguments.IsDefault)
        {
            foreach (KeyValuePair<string, string> argument in diagnostic.Arguments)
            {
                properties.Add(argument.Key, argument.Value);
            }
        }

        return new Finding(
            diagnostic.Code.Value,
            diagnostic.Severity,
            string.IsNullOrWhiteSpace(diagnostic.Message) ? diagnostic.Code.Value : diagnostic.Message,
            ElementRef.TryParse(diagnostic.ElementRef, out ElementRef? reference) ? [reference] : null,
            string.IsNullOrEmpty(location?.PartName) ? null : [location.PartName],
            properties.Items);
    }

    /// <summary>Gives a broken invariant of the document model, a conformance result, in the common shape: the rule is the invariant and the level is an error.</summary>
    /// <param name="finding">The broken invariant.</param>
    /// <returns>The finding.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="finding"/> is <see langword="null"/>.</exception>
    public static Finding ToFinding(this ModelFinding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);
        return new Finding(finding.Invariant, DiagnosticSeverity.Error, finding.Message + " " + finding.SuggestedFix, finding.Refs);
    }

    /// <summary>Gives the findings of a lint report in the common shape. The notes of the report, which are no findings, are left out.</summary>
    /// <param name="report">The report.</param>
    /// <returns>The findings in the order of the report.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<Finding> ToFindings(this LintReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return Convert(report.Findings, static finding => finding.ToFinding());
    }

    /// <summary>Gives the findings of an inspection report in the common shape.</summary>
    /// <param name="report">The report.</param>
    /// <returns>The findings in the order of the report.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<Finding> ToFindings(this InspectionReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return Convert(report.Findings, static finding => finding.ToFinding());
    }

    /// <summary>Gives the findings of a macro risk report in the common shape.</summary>
    /// <param name="report">The report.</param>
    /// <param name="partName">The name of the part that holds the macros, or <see langword="null"/> when it is not known.</param>
    /// <returns>The findings in the order of the report.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<Finding> ToFindings(this MacroRiskReport report, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        return Convert(report.Findings, finding => finding.ToFinding(partName));
    }

    /// <summary>Gives the findings of a security scan in the common shape. What the scan could not look at (<see cref="SecurityScanReport.Gaps"/>) is not among them.</summary>
    /// <param name="report">The report.</param>
    /// <returns>The findings in the order of the report.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<Finding> ToFindings(this SecurityScanReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return Convert(report.Findings, static finding => finding.ToFinding());
    }

    /// <summary>Gives diagnostics, for example those of a load, in the common shape.</summary>
    /// <param name="diagnostics">The diagnostics.</param>
    /// <returns>The findings in the same order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="diagnostics"/> or one of its entries is <see langword="null"/>.</exception>
    public static IReadOnlyList<Finding> ToFindings(this IEnumerable<Diagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        return Convert(diagnostics, static diagnostic => diagnostic.ToFinding());
    }

    /// <summary>Gives broken invariants of the document model (<see cref="Presentation.ValidateModel"/>) in the common shape.</summary>
    /// <param name="findings">The broken invariants.</param>
    /// <returns>The findings in the same order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="findings"/> or one of its entries is <see langword="null"/>.</exception>
    public static IReadOnlyList<Finding> ToFindings(this IEnumerable<ModelFinding> findings)
    {
        ArgumentNullException.ThrowIfNull(findings);
        return Convert(findings, static finding => finding.ToFinding());
    }

    /// <summary>Returns the lint code that reports a category of the inspection (spec 40 section 12), or <see langword="null"/> when there is none.</summary>
    /// <param name="category">The category.</param>
    /// <returns>The code.</returns>
    internal static string? CodeOf(InspectionCategory category)
    {
        return category switch
        {
            InspectionCategory.HiddenSlides or InspectionCategory.HiddenShapes => "PSL4040",
            InspectionCategory.OffSlideContent => "PSL4041",
            InspectionCategory.PersonalDocumentProperties => "PSL4042",
            InspectionCategory.Comments => "PSL4043",
            InspectionCategory.AiContentWithoutDisclosure => "PSL4020",
            _ => null,
        };
    }

    private static CodeInfo? InfoOf(string code)
    {
        return CodeCatalog.TryGet(DiagnosticCode.Parse(code, CultureInfo.InvariantCulture), out CodeInfo? info) ? info : null;
    }

    private static DiagnosticSeverity LevelOf(MacroSeverity severity)
    {
        return severity switch
        {
            MacroSeverity.High => DiagnosticSeverity.Error,
            MacroSeverity.Medium => DiagnosticSeverity.Warning,
            _ => DiagnosticSeverity.Info,
        };
    }

    private static string CamelCase(string name)
    {
        return JsonNamingPolicy.CamelCase.ConvertName(name);
    }

    private static Finding[] Convert<T>(IEnumerable<T> items, Func<T, Finding> convert)
    {
        var result = new List<Finding>();
        foreach (T item in items)
        {
            result.Add(convert(item));
        }

        return [.. result];
    }

    // The first value of a name counts; a name that a report cannot write is left out.
    private sealed class PropertyList
    {
        private readonly HashSet<string> _names = new(StringComparer.Ordinal);

        public List<LintValue> Items { get; } = [];

        public void AddRange(IEnumerable<LintValue> values)
        {
            foreach (LintValue value in values)
            {
                if (_names.Add(value.Name))
                {
                    Items.Add(value);
                }
            }
        }

        public void Add(string name, long? number)
        {
            if (number is { } known && _names.Add(name))
            {
                Items.Add(new LintValue(name, (double)known));
            }
        }

        public void Add(string name, string? text)
        {
            if (text is not null && OperationDescriptor.IsValidName(name) && _names.Add(name))
            {
                Items.Add(new LintValue(name, text));
            }
        }
    }
}
