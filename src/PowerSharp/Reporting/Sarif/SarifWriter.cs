// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Diagnostics;
using PowerSharp.Diagnostics.Sarif;
using PowerSharp.Inspection;

namespace PowerSharp.Reporting.Sarif;

/// <summary>
/// Writes findings as SARIF 2.1.0 (FR-ENH-180 to FR-ENH-185): one run whose driver lists the rules that have a result, with their texts from the code catalog. The output
/// depends only on the findings and the options, not on the order of the findings, the culture or the time.
/// </summary>
public static class SarifWriter
{
    /// <summary>Writes the findings as UTF-8 without a byte order mark.</summary>
    /// <param name="findings">The findings.</param>
    /// <param name="output">The stream; it stays open.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentNullException"><paramref name="findings"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="findings"/> contains <see langword="null"/>.</exception>
    public static void WriteSarif(this IEnumerable<Finding> findings, Stream output, SarifOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        output.Write(Create(findings, options).WrittenSpan);
    }

    /// <summary>Returns the findings as a SARIF text.</summary>
    /// <param name="findings">The findings.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The JSON text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="findings"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="findings"/> contains <see langword="null"/>.</exception>
    public static string ToSarif(this IEnumerable<Finding> findings, SarifOptions? options = null)
    {
        return Encoding.UTF8.GetString(Create(findings, options).WrittenSpan);
    }

    private static ArrayBufferWriter<byte> Create(IEnumerable<Finding> findings, SarifOptions? options)
    {
        ArgumentNullException.ThrowIfNull(findings);
        options ??= new SarifOptions();
        Finding[] sorted = [.. findings.Select(static finding => finding ?? throw new ArgumentException("The findings must not contain null.", nameof(findings)))];
        Array.Sort(sorted, Compare);

        var rules = new List<SarifReportingDescriptor>();
        var results = new List<SarifResult>(sorted.Length);
        var locations = new SarifLocations(options.Presentation);
        foreach (Finding finding in sorted)
        {
            if (rules.Count == 0 || rules[^1].Id != finding.RuleId)
            {
                rules.Add(RuleOf(finding));
            }

            results.Add(new SarifResult
            {
                RuleId = finding.RuleId,
                RuleIndex = rules.Count - 1,
                Level = DiagnosticSarifMapper.ToLevel(finding.Level),
                Message = new SarifMessage { Text = Plain(finding.Message) },
                Locations = locations.Of(finding),
                Fixes = SarifFixes.Of(finding, options.Operations),
                Properties = SarifLocations.MeasuredOf(finding),
            });
        }

        var run = new SarifRun
        {
            Tool = new SarifTool
            {
                Driver = new SarifToolComponent
                {
                    Name = DiagnosticSarifMapper.ToolName,
                    Version = options.ToolVersion ?? CodeCatalog.PowerSharpVersion,
                    InformationUri = DiagnosticSarifMapper.RepositoryUrl(),
                    Rules = rules,
                },
            },
            OriginalUriBaseIds = new SortedDictionary<string, SarifArtifactLocation>(StringComparer.Ordinal) { [SarifLocations.BaseId] = SarifLocations.BaseOf(options.SourcePath) },
            ColumnKind = "utf16CodeUnits",
            Results = results,
        };
        var buffer = new ArrayBufferWriter<byte>();
        DiagnosticSarifMapper.WriteLog(buffer, new SarifLog { Runs = [run] });
        return buffer;
    }

    // A rule that is not in the code catalog, such as one of the macro scan, has its ID and the level of its first finding.
    private static SarifReportingDescriptor RuleOf(Finding finding)
    {
        SarifReportingDescriptor rule = DiagnosticSarifMapper.MapRule(finding.RuleId);
        if (rule.ShortDescription is not { } summary)
        {
            return new SarifReportingDescriptor { Id = finding.RuleId, DefaultConfiguration = new SarifReportingConfiguration { Level = DiagnosticSarifMapper.ToLevel(finding.Level) } };
        }

        return new SarifReportingDescriptor
        {
            Id = rule.Id,
            Name = rule.Name,
            ShortDescription = summary,
            FullDescription = new SarifMultiformatMessage { Text = summary.Text + " " + rule.Help?.Text },
            Help = rule.Help,
            HelpUri = rule.HelpUri,
            DefaultConfiguration = rule.DefaultConfiguration,
            Properties = rule.Properties,
        };
    }

    // SARIF reads [text](1) in a plain message as a link. A message can quote names from the file, which must not become one.
    private static string Plain(string message)
    {
        return message.Replace("](", "] (", StringComparison.Ordinal);
    }

    // By rule, then place, then everything else that a reader sees.
    private static int Compare(Finding left, Finding right)
    {
        int result = string.CompareOrdinal(left.RuleId, right.RuleId);
        result = result != 0 ? result : InspectionOrder.CompareLists(left.Refs, right.Refs, static (a, b) => InspectionOrder.CompareNatural(a.ToString(), b.ToString()));
        result = result != 0 ? result : InspectionOrder.CompareLists(left.PartNames, right.PartNames, InspectionOrder.CompareNatural);
        result = result != 0 ? result : string.CompareOrdinal(left.Message, right.Message);
        result = result != 0 ? result : left.Level.CompareTo(right.Level);
        return result != 0 ? result : InspectionOrder.CompareLists(left.Properties, right.Properties, static (a, b) => string.CompareOrdinal(Text(a), Text(b)));
    }

    private static string Text(LintValue value)
    {
        return value.Name + "=" + value;
    }
}
