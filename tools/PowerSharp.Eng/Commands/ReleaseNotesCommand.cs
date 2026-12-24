// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Eng.Release;

namespace PowerSharp.Eng.Commands;

/// <summary>
/// <c>powersharp-eng release-notes &lt;from-tag&gt; &lt;to-tag&gt;</c> (T02.08.08). Without <c>--pull-requests</c> (a JSON array of
/// <c>{"number":1,"title":"..."}</c>, as <c>gh pr list --json number,title</c> writes it) the commit subjects between the tags are the titles:
/// the repository merges by squashing or keeps a linear history. Without <c>--api-diff</c> the diff comes from Git.
/// </summary>
internal sealed class ReleaseNotesCommand : Command
{
    private readonly GitRunner _git;

    public ReleaseNotesCommand(GitRunner? git = null)
    {
        _git = git ?? Git.Run;
    }

    public override string Name => "release-notes";

    public override string Summary => "write release notes from pull requests and API changes";

    public override int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        List<string> tags = [];
        Dictionary<string, string> options = new(StringComparer.Ordinal);
        bool signed = false;
        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            if (arg is "--help" or "-h")
            {
                WriteUsage(output);
                return ExitOk;
            }

            if (arg == "--signed")
            {
                signed = true;
            }
            else if (arg is "--repository" or "--pull-requests" or "--api-diff" or "--output" && i + 1 < args.Count)
            {
                options[arg] = args[++i];
            }
            else if (!arg.StartsWith('-'))
            {
                tags.Add(arg);
            }
            else
            {
                error.WriteLine($"powersharp-eng release-notes: unknown option or missing value '{arg}'");
                return ExitUsage;
            }
        }

        if (tags.Count != 2)
        {
            WriteUsage(error);
            return ExitUsage;
        }

        string repository = options.GetValueOrDefault("--repository", ".");
        string range = tags[0] + ".." + tags[1];
        try
        {
            IReadOnlyList<PullRequest> requests = options.TryGetValue("--pull-requests", out string? file)
                ? ReadPullRequests(File.ReadAllText(file))
                : [.. _git(repository, ["log", "--format=%s", range]).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(subject => new PullRequest(0, subject))];
            string diff = options.TryGetValue("--api-diff", out string? diffFile)
                ? File.ReadAllText(diffFile)
                : _git(repository, ["diff", "-U0", tags[0], tags[1], "--", .. ReleaseNotes.ApiPaths]);
            string notes = ReleaseNotes.Render(requests, ReleaseNotes.BreakingChanges(diff), signed, EpicNames(repository));
            if (options.TryGetValue("--output", out string? target))
            {
                File.WriteAllText(target, notes);
            }
            else
            {
                output.Write(notes);
            }

            return ExitOk;
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or JsonException or KeyNotFoundException)
        {
            error.WriteLine($"powersharp-eng release-notes: {exception.Message}");
            return ExitUsage;
        }
    }

    private static List<PullRequest> ReadPullRequests(string json)
    {
        using var document = JsonDocument.Parse(json);
        return [.. document.RootElement.EnumerateArray().Select(item => new PullRequest(item.GetProperty("number").GetInt32(), item.GetProperty("title").GetString() ?? string.Empty))];
    }

    // "# E13 — Name" is the first line of docs/backlog/E13-*.md.
    private static Dictionary<string, string> EpicNames(string repository)
    {
        Dictionary<string, string> names = new(StringComparer.Ordinal);
        string backlog = Path.Combine(repository, "docs", "backlog");
        if (Directory.Exists(backlog))
        {
            foreach (string file in Directory.EnumerateFiles(backlog, "E*-*.md"))
            {
                string heading = File.ReadLines(file).FirstOrDefault() ?? string.Empty;
                int dash = heading.IndexOf('—', StringComparison.Ordinal);
                if (dash >= 0)
                {
                    names[Path.GetFileName(file).Split('-')[0]] = heading[(dash + 1)..].Trim();
                }
            }
        }

        return names;
    }

    private static void WriteUsage(TextWriter writer)
    {
        writer.WriteLine("usage: powersharp-eng release-notes <from-tag> <to-tag> [--repository <folder>] [--pull-requests <json>] [--api-diff <file>] [--signed] [--output <file>]");
    }
}
