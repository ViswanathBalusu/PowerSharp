// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.SourcePolicy;

namespace PowerSharp.Eng.Commands;

/// <summary>
/// <c>powersharp-eng check-sources [path...] [--policy file] [--root dir]</c>: reports <c>unsafe</c> code
/// without a <c>// SAFETY:</c> comment and OS-branch APIs outside the allowed files (FR-PLT-013, FR-PLT-027).
/// The default path is <c>src</c>. A missing or empty path is not an error.
/// </summary>
internal sealed class CheckSourcesCommand : Command
{
    public override string Name => "check-sources";

    public override string Summary => "check unsafe code for SAFETY comments and OS branches against eng/source-policy.json";

    public override int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        List<string> paths = [];
        string? policyFile = null;
        string? root = null;

        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            if (arg is "--policy" or "--root")
            {
                if (i + 1 >= args.Count)
                {
                    error.WriteLine($"powersharp-eng check-sources: {arg} needs a value");
                    return ExitUsage;
                }

                i++;
                if (arg == "--policy")
                {
                    policyFile = args[i];
                }
                else
                {
                    root = args[i];
                }
            }
            else if (arg is "--help" or "-h")
            {
                output.WriteLine("usage: powersharp-eng check-sources [path...] [--policy <file>] [--root <dir>]");
                output.WriteLine("  path      files or directories to check (default: src)");
                output.WriteLine("  --policy  policy file (default: eng/source-policy.json found from the current directory upwards)");
                output.WriteLine("  --root    repository root for relative paths (default: the parent of the policy file's folder)");
                return ExitOk;
            }
            else if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                error.WriteLine($"powersharp-eng check-sources: unknown option '{arg}'");
                return ExitUsage;
            }
            else
            {
                paths.Add(arg);
            }
        }

        if (paths.Count == 0)
        {
            paths.Add("src");
        }

        SourcePolicySettings policy;
        try
        {
            policyFile ??= SourcePolicySettings.FindPolicyFile(Directory.GetCurrentDirectory());
            if (policyFile is null)
            {
                error.WriteLine("powersharp-eng check-sources: eng/source-policy.json not found; run from the repository or pass --policy");
                return ExitUsage;
            }

            policy = SourcePolicySettings.Load(policyFile, root);
        }
        catch (SourcePolicyException exception)
        {
            error.WriteLine($"powersharp-eng check-sources: {exception.Message}");
            return ExitUsage;
        }

        foreach (string path in paths)
        {
            if (!File.Exists(path) && !Directory.Exists(path))
            {
                output.WriteLine($"note: {path} does not exist, nothing to check there");
            }
        }

        SourcePolicyReport report = new SourcePolicyChecker(policy).CheckPaths(paths);
        foreach (SourceFinding finding in report.Findings)
        {
            output.WriteLine(finding);
        }

        output.WriteLine($"check-sources: {report.FilesChecked} files checked, {report.Findings.Count} findings");
        return report.Findings.Count == 0 ? ExitOk : ExitFindings;
    }
}
