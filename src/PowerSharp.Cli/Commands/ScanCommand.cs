// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Cli.Output;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Reporting;
using PowerSharp.SecurityScanning;

namespace PowerSharp.Cli.Commands;

/// <summary><c>scan</c> (FR-ENH-182, FR-ENH-200): the active content, disguised files and deceptive links that the tool <c>scanSecurity</c> reports. Nothing is run and no link is opened.</summary>
internal static class ScanCommand
{
    /// <summary>Makes the command.</summary>
    public static CommandSpec Create(OutputFormatTable formats)
    {
        return new CommandSpec(
            "scan",
            "Look for macros, active content, disguised files and deceptive links in a presentation.",
            "<input> [--sarif path]",
            1,
            1,
            FindingOutput.With(formats),
            Run);
    }

    private static int Run(CommandContext context)
    {
        string input = InputFiles.Single(context.Line.Arguments[0]);
        FindingOutput.Check(context);
        using Presentation presentation = context.Load(input);
        SecurityScanReport report = presentation.ScanSecurity(ScanOptions.Default, context.Token);
        string? json = context.Options.Json ? ScanSecurityTool.Run(presentation, cancellationToken: context.Token).Report : null;
        var findings = new InputFindings(InputFiles.Display(Path.GetFullPath(input), input), report.ToFindings(), null, presentation);
        int exitCode = FindingOutput.Write(context, new FindingReport("scan", DiagnosticSeverity.Error, [findings], json));

        // What could not be looked at and what the scan is not: without them no findings read like a safe file.
        foreach (SecurityScanGap gap in report.Gaps)
        {
            string place = gap.Refs.Select(static reference => reference.ToString()).Concat(gap.PartNames).FirstOrDefault() is { } first ? " [" + first + "]" : string.Empty;
            context.Output.Line("not checked, " + ConsoleOutput.Camel(gap.Check) + ": " + gap.Reason + place);
        }

        if (report.IsTruncated)
        {
            context.Output.Line(string.Create(CultureInfo.InvariantCulture, $"{report.TotalFindings - report.Findings.Count} more findings are left out."));
        }

        context.Output.Line(report.Notice);
        return exitCode;
    }
}
