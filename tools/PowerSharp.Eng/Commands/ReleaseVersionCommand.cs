// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Release;

namespace PowerSharp.Eng.Commands;

/// <summary>
/// <c>powersharp-eng release-version &lt;tag&gt;</c>: validates a release tag and the branch of its commit and prints <c>version=</c>,
/// <c>prerelease=</c> and <c>channel=</c> lines for <c>GITHUB_OUTPUT</c> (T02.08.02). <c>--set-baseline &lt;props&gt;</c> writes a stable
/// version into eng/ReleaseBaseline.props instead of checking the branch.
/// </summary>
internal sealed class ReleaseVersionCommand : Command
{
    private readonly GitRunner _git;

    public ReleaseVersionCommand(GitRunner? git = null)
    {
        _git = git ?? Git.Run;
    }

    public override string Name => "release-version";

    public override string Summary => "validate a release tag and print its version";

    public override int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        string? tag = null;
        string repository = ".";
        string? baseline = null;
        for (int i = 0; i < args.Count; i++)
        {
            string? value = i + 1 < args.Count ? args[i + 1] : null;
            switch (args[i])
            {
                case "--help" or "-h":
                    WriteUsage(output);
                    return ExitOk;
                case "--repository" when value is not null:
                    repository = value;
                    i++;
                    break;
                case "--set-baseline" when value is not null:
                    baseline = value;
                    i++;
                    break;
                case var argument when tag is null && !argument.StartsWith("--", StringComparison.Ordinal):
                    tag = argument;
                    break;
                default:
                    error.WriteLine($"powersharp-eng release-version: unknown argument or missing value '{args[i]}'");
                    return ExitUsage;
            }
        }

        if (tag is null)
        {
            WriteUsage(error);
            return ExitUsage;
        }

        if (ReleaseVersion.Parse(tag) is not { } version)
        {
            error.WriteLine($"powersharp-eng release-version: '{tag}' is not a release tag; use v1.2.3, v1.2.3-preview.4 or v1.2.3-rc.1");
            return ExitFindings;
        }

        try
        {
            if (baseline is not null)
            {
                if (version.Prerelease)
                {
                    error.WriteLine($"powersharp-eng release-version: '{tag}' is a prerelease and is never a baseline");
                    return ExitFindings;
                }

                File.WriteAllText(baseline, version.SetBaseline(File.ReadAllText(baseline)));
            }
            else
            {
                string references = _git(repository, ["for-each-ref", "--contains", "refs/tags/" + tag, "--format=%(refname)", "refs/heads", "refs/remotes/origin"]);
                if (!ReleaseVersion.IsOnReleaseBranch(references.Split('\n')))
                {
                    error.WriteLine($"powersharp-eng release-version: the commit of '{tag}' is not on main or a release/* branch");
                    return ExitFindings;
                }
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException)
        {
            error.WriteLine($"powersharp-eng release-version: {exception.Message}");
            return ExitUsage;
        }

        output.WriteLine("version=" + version.Version);
        output.WriteLine("prerelease=" + (version.Prerelease ? "true" : "false"));
        output.WriteLine("channel=" + version.Channel);
        return ExitOk;
    }

    private static void WriteUsage(TextWriter writer)
    {
        writer.WriteLine("usage: powersharp-eng release-version <tag> [--repository <folder>] [--set-baseline <ReleaseBaseline.props>]");
    }
}
