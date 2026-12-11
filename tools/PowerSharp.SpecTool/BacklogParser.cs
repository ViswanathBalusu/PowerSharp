using System.Text.RegularExpressions;

namespace PowerSharp.SpecTool;

/// <summary>Parses epic files (<c>docs/backlog/ENN-*.md</c>) per the format in docs/backlog/README.md.</summary>
internal static partial class BacklogParser
{
    private static readonly string[] s_epicFields = ["Status", "Milestones", "Priority", "Spec", "Depends on", "Goal"];
    private static readonly string[] s_storyFields = ["Status", "Milestone", "Priority", "Depends on", "Spec", "Story", "Acceptance criteria"];
    private static readonly string[] s_taskFields = ["Status", "Estimate", "Depends on", "Spec", "Files", "Done when", "Tests"];
    private static readonly string[] s_taskOptionalFields = ["Milestone", "Priority"];

    /// <summary>Statuses allowed by the backlog README.</summary>
    public static readonly IReadOnlyList<string> Statuses = ["todo", "in-progress", "review", "done", "blocked", "wont-do"];

    /// <summary>Estimates allowed by the backlog README.</summary>
    public static readonly IReadOnlyList<string> Estimates = ["XS", "S", "M", "L"];

    /// <summary>Parses every epic file of the backlog, plus any extra files outside the backlog directory.</summary>
    /// <param name="layout">Repository layout.</param>
    /// <param name="extraFiles">Additional epic files to parse (absolute paths).</param>
    /// <returns>The backlog with its parse findings.</returns>
    public static Backlog Load(RepositoryLayout layout, IEnumerable<string>? extraFiles = null)
    {
        SortedSet<string> paths = new(StringComparer.Ordinal);
        if (Directory.Exists(layout.BacklogDirectory))
        {
            foreach (string path in Directory.GetFiles(layout.BacklogDirectory, "*.md"))
            {
                if (EpicFileName().IsMatch(Path.GetFileName(path)))
                {
                    paths.Add(Path.GetFullPath(path));
                }
            }
        }

        if (extraFiles is not null)
        {
            foreach (string path in extraFiles)
            {
                paths.Add(Path.GetFullPath(path));
            }
        }

        DiagnosticBag diagnostics = new();
        List<BacklogItem> items = [];
        List<string> files = [];
        foreach (string path in paths.OrderBy(p => Path.GetFileName(p), StringComparer.Ordinal).ThenBy(p => p, StringComparer.Ordinal))
        {
            string relative = layout.Relative(path);
            files.Add(relative);
            ParseFile(relative, MarkdownText.ReadLines(path), items, diagnostics);
        }

        Dictionary<string, BacklogItem> first = new(StringComparer.Ordinal);
        foreach (BacklogItem item in items)
        {
            if (!first.TryAdd(item.Id, item))
            {
                BacklogItem original = first[item.Id];
                diagnostics.Error("BL007", item.File, item.Line, FormattableString.Invariant(
                    $"duplicate ID {item.Id} (first defined at {original.File}({original.Line}))"));
            }

            Normalize(item, diagnostics);
        }

        return new Backlog(items, files, diagnostics);
    }

    /// <summary>Parses a milestone such as <c>M3</c>.</summary>
    /// <param name="text">Text.</param>
    /// <returns>The milestone number, or <see langword="null"/> when invalid.</returns>
    public static int? ParseMilestone(string text)
    {
        return text.Length == 2 && text[0] == 'M' && text[1] is >= '0' and <= '7' ? text[1] - '0' : null;
    }

    /// <summary>Parses a priority such as <c>P1</c>.</summary>
    /// <param name="text">Text.</param>
    /// <returns>The priority number, or <see langword="null"/> when invalid.</returns>
    public static int? ParsePriority(string text)
    {
        return text.Length == 2 && text[0] == 'P' && text[1] is >= '0' and <= '3' ? text[1] - '0' : null;
    }

    /// <summary>Returns whether the text is an epic, story or task ID.</summary>
    /// <param name="text">Text.</param>
    /// <returns><see langword="true"/> for <c>ENN</c>, <c>SNN.MM</c> or <c>TNN.MM.KK</c>.</returns>
    public static bool IsItemId(string text)
    {
        return ItemId().IsMatch(text);
    }

    private static void ParseFile(string file, string[] lines, List<BacklogItem> items, DiagnosticBag diagnostics)
    {
        BacklogItem? epic = null;
        BacklogItem? story = null;
        BacklogItem? current = null;
        BacklogField? lastField = null;
        bool fieldsOpen = false;
        bool inFence = false;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            int lineNumber = i + 1;
            if (MarkdownText.IsFence(line))
            {
                inFence = !inFence;
                fieldsOpen = false;
                lastField = null;
                continue;
            }

            if (inFence)
            {
                continue;
            }

            int level = MarkdownText.HeadingLevel(line);
            if (level > 0)
            {
                lastField = null;
                fieldsOpen = false;
                current = null;
                if (level is 1 or 3 or 4)
                {
                    current = ParseHeading(file, lineNumber, level, line[(level + 1)..].Trim(), ref epic, ref story, diagnostics);
                    if (current is not null)
                    {
                        items.Add(current);
                        fieldsOpen = true;
                    }
                }

                continue;
            }

            if (current is null || !fieldsOpen)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                lastField = null;
                continue;
            }

            Match field = FieldLine().Match(line);
            if (field.Success)
            {
                string name = field.Groups["name"].Value.TrimEnd();
                BacklogField parsed = new(name, field.Groups["value"].Value.Trim(), lineNumber);
                if (!IsAllowedField(current.Kind, name))
                {
                    diagnostics.Error("BL003", file, lineNumber, FormattableString.Invariant($"{current.Id}: unknown field '{name}' for a {KindName(current.Kind)}"));
                }

                if (!current.Fields.TryAdd(name, parsed))
                {
                    diagnostics.Error("BL003", file, lineNumber, FormattableString.Invariant($"{current.Id}: field '{name}' appears twice"));
                }

                lastField = ReferenceEquals(current.Fields[name], parsed) ? parsed : null;
            }
            else if (line.StartsWith("  ", StringComparison.Ordinal) && lastField is not null)
            {
                BacklogField extended = lastField with
                {
                    Value = lastField.Value.Length == 0 ? line.Trim() : lastField.Value + "\n" + line.Trim(),
                };
                current.Fields[lastField.Name] = extended;
                lastField = extended;
            }
            else
            {
                // Prose after the field list ends it.
                fieldsOpen = false;
                lastField = null;
            }
        }
    }

    private static BacklogItem? ParseHeading(string file, int line, int level, string text, ref BacklogItem? epic, ref BacklogItem? story, DiagnosticBag diagnostics)
    {
        ItemKind kind = level switch
        {
            1 => ItemKind.Epic,
            3 => ItemKind.Story,
            _ => ItemKind.Task,
        };

        string id;
        string title;
        Match match = Heading().Match(text);
        if (match.Success)
        {
            id = match.Groups["id"].Value;
            title = match.Groups["title"].Value.Trim();
        }
        else
        {
            Match loose = LooseHeading().Match(text);
            if (!loose.Success)
            {
                diagnostics.Error("BL001", file, line, FormattableString.Invariant($"heading '{text}' is not '<ID> — <title>'"));
                return null;
            }

            id = loose.Groups["id"].Value;
            title = loose.Groups["title"].Value.Trim();
            diagnostics.Error("BL001", file, line, FormattableString.Invariant($"heading '{text}' must separate the ID and the title with ' — ' (em dash)"));
        }

        Regex expected = kind switch
        {
            ItemKind.Epic => EpicId(),
            ItemKind.Story => StoryId(),
            _ => TaskId(),
        };
        if (!expected.IsMatch(id))
        {
            diagnostics.Error("BL006", file, line, FormattableString.Invariant(
                $"a level-{level} heading must name a {KindName(kind)} ID ({ExpectedPattern(kind)}), not '{id}'"));
            return null;
        }

        BacklogItem item = new(kind, id, title, file, line);
        string fileName = Path.GetFileName(file);
        switch (kind)
        {
            case ItemKind.Epic:
                if (epic is not null)
                {
                    diagnostics.Error("BL006", file, line, FormattableString.Invariant($"{id}: the file already defines epic {epic.Id}"));
                }

                if (!fileName.StartsWith(id + "-", StringComparison.Ordinal))
                {
                    diagnostics.Error("BL006", file, line, FormattableString.Invariant($"{id}: epic file name must start with '{id}-'"));
                }

                epic = item;
                story = null;
                break;

            case ItemKind.Story:
                if (epic is null)
                {
                    diagnostics.Error("BL006", file, line, FormattableString.Invariant($"{id}: story appears before the epic heading"));
                }
                else
                {
                    if (!string.Equals(id[1..3], epic.Id[1..3], StringComparison.Ordinal))
                    {
                        diagnostics.Error("BL006", file, line, FormattableString.Invariant($"{id}: story does not belong to epic {epic.Id}"));
                    }

                    item.Parent = epic;
                    epic.Children.Add(item);
                }

                story = item;
                break;

            default:
                if (story is null)
                {
                    diagnostics.Error("BL006", file, line, FormattableString.Invariant($"{id}: task appears before any story heading"));
                }
                else
                {
                    if (!id.StartsWith("T" + story.Id[1..] + ".", StringComparison.Ordinal))
                    {
                        diagnostics.Error("BL006", file, line, FormattableString.Invariant($"{id}: task does not belong to story {story.Id}"));
                    }

                    item.Parent = story;
                    story.Children.Add(item);
                }

                break;
        }

        return item;
    }

    private static void Normalize(BacklogItem item, DiagnosticBag diagnostics)
    {
        string[] required = item.Kind switch
        {
            ItemKind.Epic => s_epicFields,
            ItemKind.Story => s_storyFields,
            _ => s_taskFields,
        };
        foreach (string name in required)
        {
            if (!item.Fields.TryGetValue(name, out BacklogField? field))
            {
                diagnostics.Error("BL002", item.File, item.Line, FormattableString.Invariant($"{item.Id}: required field '{name}' is missing"));
            }
            else if (field.Value.Length == 0)
            {
                diagnostics.Error("BL002", item.File, field.Line, FormattableString.Invariant($"{item.Id}: field '{name}' is empty"));
            }
        }

        if (item.Fields.TryGetValue("Status", out BacklogField? status))
        {
            Match match = StatusValue().Match(status.Value);
            if (match.Success)
            {
                item.Status = match.Groups["keyword"].Value;
            }
            else
            {
                item.Status = status.Value;
                diagnostics.Error("BL004", item.File, status.Line, FormattableString.Invariant(
                    $"{item.Id}: status '{status.Value}' is not one of {string.Join(", ", Statuses)} (optionally followed by a note in parentheses)"));
            }
        }

        if (item.Fields.TryGetValue("Estimate", out BacklogField? estimate) && estimate.Value.Length > 0)
        {
            if (Estimates.Contains(estimate.Value, StringComparer.Ordinal))
            {
                item.Estimate = estimate.Value;
            }
            else
            {
                diagnostics.Error("BL005", item.File, estimate.Line, FormattableString.Invariant($"{item.Id}: estimate '{estimate.Value}' is not XS, S, M or L"));
            }
        }

        if (item.Fields.TryGetValue("Milestone", out BacklogField? milestone) && milestone.Value.Length > 0)
        {
            item.Milestone = ParseMilestone(milestone.Value);
            if (item.Milestone is null)
            {
                diagnostics.Error("BL008", item.File, milestone.Line, FormattableString.Invariant($"{item.Id}: milestone '{milestone.Value}' is not M0–M7"));
            }
        }

        if (item.Fields.TryGetValue("Milestones", out BacklogField? milestones) && milestones.Value.Length > 0)
        {
            List<int> values = [];
            foreach (string part in milestones.Value.Split(',', StringSplitOptions.TrimEntries))
            {
                int? value = ParseMilestone(part);
                if (value is null)
                {
                    diagnostics.Error("BL008", item.File, milestones.Line, FormattableString.Invariant($"{item.Id}: milestone '{part}' is not M0–M7"));
                }
                else if (values.Contains(value.Value))
                {
                    diagnostics.Error("BL008", item.File, milestones.Line, FormattableString.Invariant($"{item.Id}: milestone '{part}' is listed twice"));
                }
                else
                {
                    values.Add(value.Value);
                }
            }

            item.Milestones = values;
        }

        if (item.Fields.TryGetValue("Priority", out BacklogField? priority) && priority.Value.Length > 0)
        {
            item.Priority = ParsePriority(priority.Value);
            if (item.Priority is null)
            {
                diagnostics.Error("BL008", item.File, priority.Line, FormattableString.Invariant($"{item.Id}: priority '{priority.Value}' is not P0–P3"));
            }
        }

        if (item.Fields.TryGetValue("Depends on", out BacklogField? depends) && depends.Value.Length > 0)
        {
            item.DependsOnLine = depends.Line;
            if (!string.Equals(depends.Value, "none", StringComparison.Ordinal))
            {
                foreach (string part in depends.Value.Split(',', StringSplitOptions.TrimEntries))
                {
                    if (IsItemId(part))
                    {
                        item.DependsOn.Add(part);
                    }
                    else
                    {
                        diagnostics.Error("BL009", item.File, depends.Line, FormattableString.Invariant(
                            $"{item.Id}: dependency '{part}' is not an epic, story or task ID (use 'none' for no dependencies)"));
                    }
                }
            }
        }
    }

    private static bool IsAllowedField(ItemKind kind, string name)
    {
        return kind switch
        {
            ItemKind.Epic => s_epicFields.Contains(name, StringComparer.Ordinal),
            ItemKind.Story => s_storyFields.Contains(name, StringComparer.Ordinal),
            _ => s_taskFields.Contains(name, StringComparer.Ordinal) || s_taskOptionalFields.Contains(name, StringComparer.Ordinal),
        };
    }

    private static string KindName(ItemKind kind)
    {
        return kind switch
        {
            ItemKind.Epic => "epic",
            ItemKind.Story => "story",
            _ => "task",
        };
    }

    private static string ExpectedPattern(ItemKind kind)
    {
        return kind switch
        {
            ItemKind.Epic => "ENN",
            ItemKind.Story => "SNN.MM",
            _ => "TNN.MM.KK",
        };
    }

    [GeneratedRegex(@"^E\d{2}-.+\.md$")]
    private static partial Regex EpicFileName();

    [GeneratedRegex(@"^(?<id>[A-Z]\d{2}(?:\.\d{2})*) — (?<title>\S.*)$")]
    private static partial Regex Heading();

    [GeneratedRegex(@"^(?<id>[A-Z]\d{2}(?:\.\d{2})*)\s*(?:—|–|-|:)?\s*(?<title>.*)$")]
    private static partial Regex LooseHeading();

    [GeneratedRegex(@"^E\d{2}$")]
    private static partial Regex EpicId();

    [GeneratedRegex(@"^S\d{2}\.\d{2}$")]
    private static partial Regex StoryId();

    [GeneratedRegex(@"^T\d{2}\.\d{2}\.\d{2}$")]
    private static partial Regex TaskId();

    [GeneratedRegex(@"^(?:E\d{2}|S\d{2}\.\d{2}|T\d{2}\.\d{2}\.\d{2})$")]
    private static partial Regex ItemId();

    [GeneratedRegex(@"^- (?<name>[A-Z][A-Za-z ]*):(?:\s(?<value>.*))?$")]
    private static partial Regex FieldLine();

    [GeneratedRegex(@"^(?<keyword>todo|in-progress|review|done|blocked|wont-do)(?:\s+\(.+\))?$")]
    private static partial Regex StatusValue();
}
