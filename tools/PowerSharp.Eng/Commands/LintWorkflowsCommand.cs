// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Eng.Workflows;

namespace PowerSharp.Eng.Commands;

/// <summary>
/// <c>powersharp-eng lint-workflows [path...]</c>: checks GitHub workflow files for least-privilege permissions,
/// SHA-pinned actions and unsafe <c>pull_request_target</c> use (T02.03.03, FR-PLT-052). The default path is
/// <c>.github/workflows</c>; a directory contributes the <c>*.yml</c> and <c>*.yaml</c> files directly inside it.
/// One line per finding, <c>file:line: CODE: message</c>; exit code 1 when there is any.
/// </summary>
internal sealed class LintWorkflowsCommand : Command
{
    public const string DefaultPath = ".github/workflows";

    public override string Name => "lint-workflows";

    public override string Summary => "check GitHub workflows for permissions and pinned actions";

    public override int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        List<string> paths = [];
        foreach (string arg in args)
        {
            if (arg is "--help" or "-h")
            {
                WriteUsage(output);
                return ExitOk;
            }

            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                error.WriteLine($"powersharp-eng lint-workflows: unknown option '{arg}'");
                return ExitUsage;
            }

            paths.Add(arg);
        }

        if (paths.Count == 0)
        {
            paths.Add(DefaultPath);
        }

        WorkflowLintReport report;
        try
        {
            report = WorkflowLint.CheckPaths(paths);
        }
        catch (FileNotFoundException exception)
        {
            error.WriteLine($"powersharp-eng lint-workflows: {exception.Message}");
            return ExitUsage;
        }
        catch (IOException exception)
        {
            error.WriteLine($"powersharp-eng lint-workflows: {exception.Message}");
            return ExitUsage;
        }

        foreach (WorkflowFinding finding in report.Findings)
        {
            output.WriteLine(finding);
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"lint-workflows: {report.FilesChecked} files checked, {report.Findings.Count} findings"));
        return report.Findings.Count == 0 ? ExitOk : ExitFindings;
    }

    private static void WriteUsage(TextWriter output)
    {
        output.WriteLine("usage: powersharp-eng lint-workflows [path...]");
        output.WriteLine("  path   workflow files or directories of them (default: .github/workflows)");
        output.WriteLine();
        output.WriteLine("rules:");
        output.WriteLine("  WF001  no top-level permissions block");
        output.WriteLine("  WF002  top-level permissions are not exactly 'contents: read'");
        output.WriteLine("  WF003  job permissions are 'read-all' or 'write-all'");
        output.WriteLine("  WF004  job elevates a scope to write without a comment that says why");
        output.WriteLine("  WF010  non-local action not pinned to a 40-hex commit SHA (Docker: @sha256 digest)");
        output.WriteLine("  WF011  SHA-pinned action without a '# vX.Y.Z' comment");
        output.WriteLine("  WF020  pull_request_target workflow checks out the pull request code");
    }
}
