// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Sanitization;
using PowerSharp.Vba;
using PowerSharp.Vba.Risk;

namespace PowerSharp.SecurityScanning.Checks;

/// <summary>
/// The macro checks (T40.26.02): the findings of <see cref="MacroRiskReport"/> with the module and the line and never the source (FR-ENH-203, FR-ENH-912). A project
/// that nobody has opened is read aside, so that a damaged one does not fail a save that leaves it out.
/// </summary>
internal static class VbaChecks
{
    private const SecurityCheck Check = SecurityCheck.Macros;

    internal static void Run(ScanContext context)
    {
        Presentation presentation = context.Presentation;
        string[] parts = PartNamesOf(presentation);
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), cancellation: context.CancellationToken);
        try
        {
            if (presentation.IsVbaProjectUntouched)
            {
                using VbaProjectReader reader = presentation.OpenVbaProjectAside(scope)!;
                VbaProject? project = reader.GetProject();
                if (project is null && reader.HasSource)
                {
                    context.Gaps.Add(new SecurityScanGap(Check, "The macro part holds no VBA project that can be read.", [ElementRef.Deck], parts));
                }

                Report(context, project, parts);
            }
            else
            {
                Report(context, presentation.VbaProject, parts);
            }
        }
        catch (PowerSharpException exception)
        {
            // The macros are there, and an office application may still run what this reader refuses.
            context.Findings.Add(new SecurityFinding(
                Check,
                ScanContext.RulePrefix + "unreadableMacros",
                DiagnosticSeverity.Warning,
                "The file has a VBA project that cannot be read, so its macros were not examined.",
                [ElementRef.Deck],
                parts,
                SanitizeCategory.Macros,
                exception.Code.Value));
            context.Gaps.Add(new SecurityScanGap(Check, "The VBA project cannot be read.", [ElementRef.Deck], parts));
        }
    }

    private static void Report(ScanContext context, VbaProject? project, string[] parts)
    {
        if (project is null)
        {
            return;
        }

        var report = MacroRiskReport.Analyze(project, null, context.CancellationToken);
        foreach (MacroFinding finding in report.Findings)
        {
            string where = string.Create(CultureInfo.InvariantCulture, $"Module '{MessageText.Sanitize(finding.ModuleName)}', line {finding.Line}.");
            LintValue[] values = [new("module", finding.ModuleName), new("line", finding.Line)];
            context.Findings.Add(finding.Category == MacroCategory.AutoExec
                ? SecurityFinding.OfCode(Check, "PSL4030", where, [ElementRef.Deck], parts, SanitizeCategory.Macros, finding.RuleId, values)
                : new SecurityFinding(
                    Check, finding.RuleId, LevelOf(finding.Severity), finding.Explanation + " " + where, [ElementRef.Deck], parts, SanitizeCategory.Macros, finding.RuleId, values));
        }

        if (report.IsTruncated)
        {
            context.Gaps.Add(new SecurityScanGap(Check, "The macro scan stopped at its limit of findings; later modules and lines were not examined.", [ElementRef.Deck], parts));
        }
    }

    private static string[] PartNamesOf(Presentation presentation)
    {
        return presentation is { IsVbaProjectLoaded: true, SourcePackage: { } source }
            ? [.. source.Package.Parts.Where(static part => VbaProjectLocator.IsProjectContentType(part.ContentType)).Select(static (OpcPart part) => part.Name.Value)]
            : [];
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
}
