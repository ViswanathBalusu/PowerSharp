using System.Globalization;
using System.Text.RegularExpressions;

namespace PowerSharp.SpecTool;

/// <summary>Semantic backlog rules (<c>backlog validate</c>) on top of the parse findings.</summary>
internal static partial class BacklogValidator
{
    /// <summary>Runs every backlog rule and returns parse plus semantic findings.</summary>
    /// <param name="layout">Repository layout.</param>
    /// <param name="backlog">Parsed backlog.</param>
    /// <param name="spec">Parsed spec (for requirement citations).</param>
    /// <returns>All findings.</returns>
    public static DiagnosticBag Validate(RepositoryLayout layout, Backlog backlog, SpecDocument spec)
    {
        DiagnosticBag diagnostics = new();
        diagnostics.AddRange(backlog.Diagnostics.Items);
        foreach (BacklogItem item in backlog.Items)
        {
            CheckDependencies(backlog, item, diagnostics);
            CheckSpecCitations(layout, spec, item, diagnostics);
            CheckOverrides(item, diagnostics);
        }

        foreach (BacklogItem epic in backlog.Epics)
        {
            CheckEpicMilestones(epic, diagnostics);
        }

        DependencyAnalysis.CheckCycles(backlog, diagnostics);
        DependencyAnalysis.CheckDeadlocks(backlog, diagnostics);
        DependencyAnalysis.CheckMilestoneInversions(backlog, diagnostics);
        return diagnostics;
    }

    private static void CheckDependencies(Backlog backlog, BacklogItem item, DiagnosticBag diagnostics)
    {
        foreach (string id in item.DependsOn)
        {
            if (string.Equals(id, item.Id, StringComparison.Ordinal))
            {
                diagnostics.Error("BL009", item.File, item.DependsOnLine, FormattableString.Invariant($"{item.Id} depends on itself"));
            }
            else if (!backlog.ById.ContainsKey(id))
            {
                diagnostics.Error("BL009", item.File, item.DependsOnLine, FormattableString.Invariant($"{item.Id} depends on {id}, which does not exist"));
            }
        }
    }

    private static void CheckSpecCitations(RepositoryLayout layout, SpecDocument spec, BacklogItem item, DiagnosticBag diagnostics)
    {
        if (!item.Fields.TryGetValue("Spec", out BacklogField? field) || field.Value.Length == 0)
        {
            return;
        }

        if (item.Kind == ItemKind.Epic)
        {
            CheckEpicSpecLink(layout, item, field, diagnostics);
            return;
        }

        foreach (string part in field.Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            Match match = RequirementReference().Match(part);
            if (!match.Success)
            {
                diagnostics.Error("BL010", item.File, field.Line, FormattableString.Invariant(
                    $"{item.Id}: '{part}' is not a requirement ID (KIND-AREA-NNN) or range (KIND-AREA-NNN..NNN)"));
                continue;
            }

            string prefix = match.Groups["prefix"].Value;
            string from = prefix + match.Groups["from"].Value;
            if (!spec.Defines(from))
            {
                diagnostics.Error("BL010", item.File, field.Line, FormattableString.Invariant($"{item.Id}: cites {from}, which is not defined in the spec"));
            }

            if (!match.Groups["to"].Success)
            {
                continue;
            }

            string to = prefix + match.Groups["to"].Value;
            if (!spec.Defines(to))
            {
                diagnostics.Error("BL010", item.File, field.Line, FormattableString.Invariant($"{item.Id}: range {part} ends at {to}, which is not defined in the spec"));
            }

            int start = int.Parse(match.Groups["from"].Value, CultureInfo.InvariantCulture);
            int end = int.Parse(match.Groups["to"].Value, CultureInfo.InvariantCulture);
            if (end <= start)
            {
                diagnostics.Error("BL010", item.File, field.Line, FormattableString.Invariant($"{item.Id}: range {part} must run from a lower to a higher number"));
            }
        }
    }

    private static void CheckEpicSpecLink(RepositoryLayout layout, BacklogItem epic, BacklogField field, DiagnosticBag diagnostics)
    {
        Match link = MarkdownLink().Match(field.Value);
        if (!link.Success)
        {
            diagnostics.Error("BL010", epic.File, field.Line, FormattableString.Invariant($"{epic.Id}: Spec must link the chapter, for example [13-tables.md](../spec/13-tables.md)"));
            return;
        }

        string target = link.Groups["target"].Value;
        string fileDirectory = Path.GetDirectoryName(Path.Combine(layout.Root, epic.File)) ?? layout.Root;
        string resolved = Path.GetFullPath(Path.Combine(fileDirectory, target));
        string chapterNumber = epic.Id[1..];
        if (!File.Exists(resolved))
        {
            diagnostics.Error("BL010", epic.File, field.Line, FormattableString.Invariant($"{epic.Id}: Spec links {target}, which does not exist"));
        }
        else if (!Path.GetFileName(resolved).StartsWith(chapterNumber + "-", StringComparison.Ordinal))
        {
            diagnostics.Error("BL010", epic.File, field.Line, FormattableString.Invariant($"{epic.Id}: Spec links {target}, but epic {epic.Id} implements chapter {chapterNumber}"));
        }
    }

    private static void CheckOverrides(BacklogItem item, DiagnosticBag diagnostics)
    {
        if (item.Kind != ItemKind.Task || item.Story is not { } story)
        {
            return;
        }

        if (item.Milestone is { } milestone && story.Milestone is { } storyMilestone && milestone < storyMilestone)
        {
            diagnostics.Error("BL011", item.File, item.Fields["Milestone"].Line, FormattableString.Invariant(
                $"{item.Id}: milestone override M{milestone} is earlier than its story's milestone M{storyMilestone}"));
        }

        if (item.Priority is { } priority && story.Priority is { } storyPriority && priority < storyPriority)
        {
            diagnostics.Error("BL012", item.File, item.Fields["Priority"].Line, FormattableString.Invariant(
                $"{item.Id}: priority override P{priority} ranks higher than its story's priority P{storyPriority}"));
        }
    }

    private static void CheckEpicMilestones(BacklogItem epic, DiagnosticBag diagnostics)
    {
        if (!epic.Fields.TryGetValue("Milestones", out BacklogField? field))
        {
            return;
        }

        SortedSet<int> used = [];
        foreach (BacklogItem story in epic.Children)
        {
            if (story.Milestone is { } value)
            {
                used.Add(value);
            }

            foreach (BacklogItem task in story.Children)
            {
                if (task.Milestone is { } overrideValue)
                {
                    used.Add(overrideValue);
                }
            }
        }

        SortedSet<int> listed = [.. epic.Milestones];
        List<int> missing = [.. used.Where(m => !listed.Contains(m))];
        List<int> extra = [.. listed.Where(m => !used.Contains(m))];
        if (missing.Count == 0 && extra.Count == 0)
        {
            return;
        }

        List<string> problems = [];
        if (missing.Count > 0)
        {
            problems.Add("missing " + string.Join(", ", missing.Select(m => "M" + m.ToString(CultureInfo.InvariantCulture))));
        }

        if (extra.Count > 0)
        {
            problems.Add("not used " + string.Join(", ", extra.Select(m => "M" + m.ToString(CultureInfo.InvariantCulture))));
        }

        string expected = string.Join(", ", used.Select(m => "M" + m.ToString(CultureInfo.InvariantCulture)));
        diagnostics.Error("BL013", epic.File, field.Line, FormattableString.Invariant(
            $"{epic.Id}: Milestones must list exactly the milestones its stories and task overrides use ({expected}): {string.Join("; ", problems)}"));
    }

    [GeneratedRegex(@"^(?<prefix>(?:FR|NFR|IR|SR|RR|TR)-[A-Z]+-)(?<from>\d{3})(?:\.\.(?<to>\d{3}))?$")]
    private static partial Regex RequirementReference();

    [GeneratedRegex(@"\[[^\]]*\]\((?<target>[^)\s]+)\)")]
    private static partial Regex MarkdownLink();
}
