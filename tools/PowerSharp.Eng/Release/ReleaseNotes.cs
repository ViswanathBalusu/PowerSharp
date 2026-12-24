// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PowerSharp.Eng.Release;

/// <summary>A merged pull request; <paramref name="Number"/> is 0 when only the commit subject is known.</summary>
internal sealed record PullRequest(int Number, string Title);

/// <summary>Release notes from the merged pull requests and the API changes (FR-PLT-075, T02.08.08).</summary>
internal static partial class ReleaseNotes
{
    /// <summary>The paths whose changes can report a breaking change.</summary>
    public static readonly IReadOnlyList<string> ApiPaths = ["*PublicAPI.Shipped.txt", "*PublicAPI.Unshipped.txt", "*CompatibilitySuppressions.xml"];

    /// <summary>
    /// The breaking changes in a <c>git diff -U0</c> of <see cref="ApiPaths"/>: members gone from a shipped baseline, members marked
    /// <c>*REMOVED*</c>, and new package-validation suppressions.
    /// </summary>
    public static IReadOnlyList<string> BreakingChanges(string diff)
    {
        List<(string Project, string Member)> removed = [];
        HashSet<(string, string)> added = [];
        List<string> marked = [];
        string file = string.Empty;
        string? diagnostic = null;
        foreach (string raw in diff.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.StartsWith("diff --git ", StringComparison.Ordinal))
            {
                file = line[(line.LastIndexOf(" b/", StringComparison.Ordinal) + 3)..];
                diagnostic = null;
                continue;
            }

            if (line.StartsWith("+++", StringComparison.Ordinal) || line.StartsWith("---", StringComparison.Ordinal) || line.Length < 2)
            {
                continue;
            }

            string project = file.Contains('/', StringComparison.Ordinal) ? file.Split('/')[^2] : file;
            string text = line[1..].Trim().TrimStart('\uFEFF');
            if (file.EndsWith("PublicAPI.Shipped.txt", StringComparison.Ordinal))
            {
                if (line[0] == '-' && !text.StartsWith('#') && text.Length > 0)
                {
                    removed.Add((project, text));
                }
                else if (line[0] == '+')
                {
                    added.Add((project, text));
                }
            }
            else if (file.EndsWith("PublicAPI.Unshipped.txt", StringComparison.Ordinal))
            {
                if (line[0] == '+' && text.StartsWith("*REMOVED*", StringComparison.Ordinal))
                {
                    marked.Add($"{project}: removed `{text["*REMOVED*".Length..]}`");
                }
            }
            else if (file.EndsWith("CompatibilitySuppressions.xml", StringComparison.Ordinal) && line[0] == '+')
            {
                if (DiagnosticId().Match(text) is { Success: true } id)
                {
                    diagnostic = id.Groups[1].Value;
                }
                else if (Target().Match(text) is { Success: true } target)
                {
                    marked.Add($"{project}: suppressed package validation {diagnostic ?? "error"} for `{target.Groups[1].Value}`");
                }
            }
        }

        IEnumerable<string> gone = removed.Where(entry => !added.Contains(entry)).Select(entry => $"{entry.Project}: removed `{entry.Member}`");
        return [.. gone.Concat(marked).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    /// <summary>The notes in Markdown. A pull request goes under the epic of the first task, story or epic ID of its title.</summary>
    /// <param name="epicNames">The names of the epics by ID, for the headings.</param>
    public static string Render(IReadOnlyList<PullRequest> pullRequests, IReadOnlyList<string> breaking, bool signed, IReadOnlyDictionary<string, string> epicNames)
    {
        SortedDictionary<string, List<string>> epics = new(StringComparer.Ordinal);
        List<string> other = [];
        foreach (PullRequest request in pullRequests)
        {
            string suffix = request.Number > 0 ? string.Create(CultureInfo.InvariantCulture, $" (#{request.Number})") : string.Empty;
            string entry = "- " + Sanitize(request.Title) + suffix;
            if (Title().Match(request.Title) is { Success: true } match)
            {
                string epic = "E" + match.Groups[1].Value;
                if (!epics.TryGetValue(epic, out List<string>? entries))
                {
                    epics[epic] = entries = [];
                }

                entries.Add(entry);
            }
            else
            {
                other.Add(entry);
            }
        }

        StringBuilder notes = new();
        notes.Append(signed
            ? "Packages and binaries of this release are signed.\n"
            : "Packages and binaries of this release are **unsigned** (no code-signing certificate, decision D-005). Verify them with their build provenance attestations.\n");
        notes.Append("\n## Breaking changes\n\n");
        notes.Append(breaking.Count == 0 ? "None reported by the API baselines and package validation.\n" : string.Concat(breaking.Select(change => "- " + change + "\n")));
        foreach ((string epic, List<string> entries) in epics)
        {
            notes.Append("\n## ").Append(epic);
            if (epicNames.TryGetValue(epic, out string? name))
            {
                notes.Append(": ").Append(name);
            }

            notes.Append("\n\n").AppendJoin('\n', entries).Append('\n');
        }

        if (other.Count > 0)
        {
            notes.Append("\n## Other changes\n\n").AppendJoin('\n', other).Append('\n');
        }

        return notes.ToString();
    }

    // A title is written by a contributor and the notes are published: a mention would notify its owner.
    private static string Sanitize(string title)
    {
        return Mention().Replace(title, "`$0`");
    }

    [GeneratedRegex(@"^[TSE](\d{2})(?:\.\d{2}){0,2}(?:\s*,\s*[TSE]\d{2}(?:\.\d{2}){0,2})*\s*:")]
    private static partial Regex Title();

    [GeneratedRegex("<DiagnosticId>([^<]+)</DiagnosticId>")]
    private static partial Regex DiagnosticId();

    [GeneratedRegex("<Target>([^<]+)</Target>")]
    private static partial Regex Target();

    [GeneratedRegex(@"(?<![\w`])@[A-Za-z0-9][A-Za-z0-9/._-]*")]
    private static partial Regex Mention();
}
