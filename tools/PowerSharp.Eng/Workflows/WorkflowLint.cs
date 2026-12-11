// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;

namespace PowerSharp.Eng.Workflows;

/// <summary>One violation of a workflow rule, reported as <c>file:line: CODE: message</c>.</summary>
internal sealed class WorkflowFinding
{
    public WorkflowFinding(string path, int line, string code, string message)
    {
        Path = path;
        Line = line;
        Code = code;
        Message = message;
    }

    public string Path { get; }

    public int Line { get; }

    public string Code { get; }

    public string Message { get; }

    public override string ToString()
    {
        return $"{Path}:{Line.ToString(CultureInfo.InvariantCulture)}: {Code}: {Message}";
    }
}

/// <summary>The outcome of linting a set of workflow files.</summary>
internal sealed class WorkflowLintReport
{
    public WorkflowLintReport(int filesChecked, IReadOnlyList<WorkflowFinding> findings)
    {
        FilesChecked = filesChecked;
        Findings = findings;
    }

    public int FilesChecked { get; }

    public IReadOnlyList<WorkflowFinding> Findings { get; }
}

/// <summary>
/// Line-based lint of GitHub workflow files (T02.03.03, FR-PLT-052, TR-PLT-004). There is no YAML library: the rules
/// need only the indentation, the keys and the comments of the lines, and the text of block scalars (<c>run: |</c>) is
/// skipped. The rules:
/// <list type="bullet">
/// <item><description><c>WF001</c> the file has no top-level <c>permissions</c> block.</description></item>
/// <item><description><c>WF002</c> the top-level <c>permissions</c> are not exactly <c>contents: read</c>.</description></item>
/// <item><description><c>WF003</c> a job sets <c>permissions: write-all</c> or <c>read-all</c> instead of naming its scopes.</description></item>
/// <item><description><c>WF004</c> a job elevates a scope to <c>write</c> without saying why: a comment on the entry, directly above it, or directly above or on the <c>permissions</c> key.</description></item>
/// <item><description><c>WF010</c> a non-local <c>uses:</c> is not pinned to a 40-hex commit SHA (a Docker image needs an <c>@sha256:</c> digest).</description></item>
/// <item><description><c>WF011</c> a SHA-pinned <c>uses:</c> has no <c># vX.Y.Z</c> comment naming the release.</description></item>
/// <item><description><c>WF020</c> a workflow triggered by <c>pull_request_target</c> checks out the code of the pull request.</description></item>
/// <item><description><c>WF030</c> a job that fetches hostile corpus files or fuzz findings can read the <c>secrets</c> context (T36.02.09, FR-TST-500).</description></item>
/// <item><description><c>WF031</c> a job that fetches hostile corpus files or fuzz findings has network access: its commands do not run in a container started with <c>--network none</c>.</description></item>
/// <item><description><c>WF032</c> a step publishes hostile corpus files or fuzz findings to a public place (an Actions artifact, a release, an issue, a gist).</description></item>
/// <item><description><c>WF033</c> a step stages or commits hostile corpus files or fuzz findings.</description></item>
/// </list>
/// The definitions of "fetching hostile files", "no network" and "public" for <c>WF030</c> to <c>WF033</c> are on <c>CheckHostileCorpus</c> (HostileCorpusRules.cs) and in docs/dev/building.md.
/// A local action or reusable workflow (<c>./...</c>) is never a finding.
/// </summary>
internal static partial class WorkflowLint
{
    public const string MissingPermissions = "WF001";

    public const string WrongTopLevelPermissions = "WF002";

    public const string BroadJobPermissions = "WF003";

    public const string UnjustifiedWrite = "WF004";

    public const string UnpinnedAction = "WF010";

    public const string MissingVersionComment = "WF011";

    public const string PullRequestTargetCheckout = "WF020";

    private static readonly string[] s_workflowExtensions = [".yml", ".yaml"];

    /// <summary>Lints the files and directories. A directory contributes the <c>*.yml</c> and <c>*.yaml</c> files directly inside it.</summary>
    /// <param name="paths">Files or directories.</param>
    /// <returns>The report. Findings are ordered by file path, then line.</returns>
    /// <exception cref="FileNotFoundException">A path is neither a file nor a directory.</exception>
    public static WorkflowLintReport CheckPaths(IEnumerable<string> paths)
    {
        List<string> files = [];
        foreach (string path in paths)
        {
            if (File.Exists(path))
            {
                files.Add(path);
            }
            else if (Directory.Exists(path))
            {
                files.AddRange(Directory.EnumerateFiles(path).Where(IsWorkflowFile));
            }
            else
            {
                throw new FileNotFoundException($"'{path}' is neither a file nor a directory.", path);
            }
        }

        files.Sort(StringComparer.Ordinal);
        List<WorkflowFinding> findings = [];
        foreach (string file in files.Distinct(StringComparer.Ordinal))
        {
            findings.AddRange(CheckText(file, File.ReadAllText(file)));
        }

        return new WorkflowLintReport(files.Distinct(StringComparer.Ordinal).Count(), findings);
    }

    /// <summary>Lints the text of one workflow file.</summary>
    /// <param name="path">The path shown in the findings.</param>
    /// <param name="text">The file content.</param>
    /// <returns>The findings, ordered by line.</returns>
    public static IReadOnlyList<WorkflowFinding> CheckText(string path, string text)
    {
        string shown = path.Replace('\\', '/');
        List<YamlLine> lines = Scan(text);
        List<WorkflowFinding> findings = [];
        CheckTopLevelPermissions(shown, lines, findings);
        CheckJobPermissions(shown, lines, findings);
        CheckUses(shown, lines, findings);
        CheckPullRequestTarget(shown, lines, findings);
        CheckHostileCorpus(shown, lines, findings);
        findings.Sort(static (a, b) =>
        {
            int c = a.Line.CompareTo(b.Line);
            return c != 0 ? c : string.CompareOrdinal(a.Code, b.Code);
        });
        return findings;
    }

    private static bool IsWorkflowFile(string file)
    {
        string extension = Path.GetExtension(file);
        return s_workflowExtensions.Any(e => string.Equals(e, extension, StringComparison.OrdinalIgnoreCase));
    }

    // ----- permissions -----

    private static void CheckTopLevelPermissions(string path, List<YamlLine> lines, List<WorkflowFinding> findings)
    {
        int index = lines.FindIndex(static l => l.IsCode && l.Indent == 0 && l.Key == "permissions");
        if (index < 0)
        {
            int jobsIndex = lines.FindIndex(static l => l.IsCode && l.Indent == 0 && l.Key == "jobs");
            int line = jobsIndex >= 0 ? lines[jobsIndex].Number : 1;
            findings.Add(new WorkflowFinding(path, line, MissingPermissions, "no top-level 'permissions:' block; add 'permissions:' with 'contents: read' and elevate per job only where needed"));
            return;
        }

        PermissionBlock block = ReadPermissions(lines, index);
        bool exact = block.Entries.Count == 1 && block.Entries[0].Scope == "contents" && block.Entries[0].Level == "read" && !block.Broad;
        if (!exact)
        {
            findings.Add(new WorkflowFinding(path, lines[index].Number, WrongTopLevelPermissions, $"top-level permissions must be exactly 'contents: read' but are {block.Describe()}"));
        }
    }

    private static void CheckJobPermissions(string path, List<YamlLine> lines, List<WorkflowFinding> findings)
    {
        int jobsIndex = lines.FindIndex(static l => l.IsCode && l.Indent == 0 && l.Key == "jobs");
        if (jobsIndex < 0)
        {
            return;
        }

        int end = TopLevelEnd(lines, jobsIndex);
        int jobIndent = -1;
        for (int i = jobsIndex + 1; i < end; i++)
        {
            YamlLine line = lines[i];
            if (!line.IsCode || line.InScalar)
            {
                continue;
            }

            if (jobIndent < 0)
            {
                jobIndent = line.Indent;
            }

            // A job: a key at the job indentation. Its own keys sit one level deeper; 'permissions' is one of them.
            if (line.Indent != jobIndent || line.Key is null)
            {
                continue;
            }

            int jobEnd = i + 1;
            while (jobEnd < end && (lines[jobEnd].IsBlank || lines[jobEnd].IsComment || lines[jobEnd].Indent > jobIndent))
            {
                jobEnd++;
            }

            int childIndent = -1;
            for (int j = i + 1; j < jobEnd; j++)
            {
                YamlLine child = lines[j];
                if (!child.IsCode || child.InScalar)
                {
                    continue;
                }

                childIndent = childIndent < 0 ? child.Indent : childIndent;
                if (child.Indent == childIndent && child.Key == "permissions")
                {
                    CheckJobPermissionBlock(path, lines, j, findings);
                    break;
                }
            }

            i = jobEnd - 1;
        }
    }

    private static void CheckJobPermissionBlock(string path, List<YamlLine> lines, int index, List<WorkflowFinding> findings)
    {
        PermissionBlock block = ReadPermissions(lines, index);
        YamlLine key = lines[index];
        if (block.Broad)
        {
            findings.Add(new WorkflowFinding(path, key.Number, BroadJobPermissions, $"job permissions are {block.Describe()}; list the scopes the job needs instead"));
            return;
        }

        bool keyJustified = key.Comment is not null || (index > 0 && lines[index - 1].IsComment);
        foreach (PermissionEntry entry in block.Entries)
        {
            if (entry.Level != "write")
            {
                continue;
            }

            YamlLine entryLine = lines[entry.LineIndex];
            bool justified = keyJustified
                || entryLine.Comment is not null
                || (entry.LineIndex > 0 && lines[entry.LineIndex - 1].IsComment);
            if (!justified)
            {
                findings.Add(new WorkflowFinding(path, entryLine.Number, UnjustifiedWrite, $"job elevates '{entry.Scope}' to write without a comment that says why it is needed"));
            }
        }
    }

    /// <summary>Reads the value of the <c>permissions</c> key at <paramref name="index"/>: an inline word, a flow map or a block map.</summary>
    private static PermissionBlock ReadPermissions(List<YamlLine> lines, int index)
    {
        YamlLine key = lines[index];
        string value = key.Value;
        List<PermissionEntry> entries = [];
        if (value.Length > 0)
        {
            if (value is "read-all" or "write-all")
            {
                return new PermissionBlock(value, [], Broad: true);
            }

            string inner = value;
            if (inner.StartsWith('{') && inner.EndsWith('}'))
            {
                inner = inner[1..^1];
            }

            foreach (string part in inner.Split(','))
            {
                int colon = part.IndexOf(':', StringComparison.Ordinal);
                if (colon > 0)
                {
                    entries.Add(new PermissionEntry(Unquote(part[..colon].Trim()), Unquote(part[(colon + 1)..].Trim()), index));
                }
            }

            return new PermissionBlock(null, entries, Broad: false);
        }

        for (int i = index + 1; i < lines.Count; i++)
        {
            YamlLine line = lines[i];
            if (line.IsBlank || line.IsComment)
            {
                continue;
            }

            if (line.Indent <= key.Indent)
            {
                break;
            }

            if (line.Key is not null)
            {
                entries.Add(new PermissionEntry(line.Key, Unquote(line.Value), i));
            }
        }

        return new PermissionBlock(null, entries, Broad: false);
    }

    // ----- uses -----

    private static void CheckUses(string path, List<YamlLine> lines, List<WorkflowFinding> findings)
    {
        foreach (YamlLine line in lines)
        {
            if (!line.IsCode || line.InScalar || line.Key != "uses")
            {
                continue;
            }

            string reference = Unquote(line.Value);
            if (reference.Length == 0 || reference.StartsWith("./", StringComparison.Ordinal) || reference.StartsWith(".\\", StringComparison.Ordinal))
            {
                continue;
            }

            if (reference.StartsWith("docker://", StringComparison.Ordinal))
            {
                if (!DockerDigest().IsMatch(reference))
                {
                    findings.Add(new WorkflowFinding(path, line.Number, UnpinnedAction, $"Docker action '{reference}' is not pinned to an '@sha256:' digest"));
                }

                continue;
            }

            int at = reference.LastIndexOf('@');
            string version = at < 0 ? string.Empty : reference[(at + 1)..];
            if (!FullSha().IsMatch(version))
            {
                string shown = at < 0 ? "has no '@' reference" : $"is pinned to '{version}'";
                findings.Add(new WorkflowFinding(path, line.Number, UnpinnedAction, $"action '{reference}' {shown}; pin it to a full 40-character commit SHA and name the release in a '# vX.Y.Z' comment"));
                continue;
            }

            if (line.Comment is null || !VersionComment().IsMatch(line.Comment))
            {
                findings.Add(new WorkflowFinding(path, line.Number, MissingVersionComment, $"action '{reference}' is pinned to a SHA but has no '# vX.Y.Z' comment naming the release"));
            }
        }
    }

    // ----- pull_request_target -----

    private static void CheckPullRequestTarget(string path, List<YamlLine> lines, List<WorkflowFinding> findings)
    {
        int onIndex = lines.FindIndex(static l => l.IsCode && l.Indent == 0 && l.Key == "on");
        if (onIndex < 0)
        {
            return;
        }

        int onEnd = TopLevelEnd(lines, onIndex);
        bool triggered = false;
        for (int i = onIndex; i < onEnd && !triggered; i++)
        {
            triggered = lines[i].IsCode && !lines[i].InScalar && PullRequestTargetToken().IsMatch(lines[i].Code);
        }

        if (!triggered)
        {
            return;
        }

        for (int i = 0; i < lines.Count; i++)
        {
            YamlLine line = lines[i];
            if (!line.IsCode || line.InScalar || line.Key != "uses" || !Unquote(line.Value).StartsWith("actions/checkout", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            (int start, int stop) = StepExtent(lines, i);
            for (int j = start; j < stop; j++)
            {
                YamlLine inStep = lines[j];
                if (inStep.IsCode && !inStep.InScalar && PullRequestHead().IsMatch(inStep.Code))
                {
                    findings.Add(new WorkflowFinding(path, inStep.Number, PullRequestTargetCheckout, "a 'pull_request_target' workflow checks out the pull request code here; that code would run with the repository token and secrets. Check out the base, or use 'pull_request'"));
                }
            }
        }
    }

    /// <summary>The lines of the step that contains line <paramref name="index"/>: from its <c>- </c> line to the line before the next step.</summary>
    private static (int Start, int Stop) StepExtent(List<YamlLine> lines, int index)
    {
        int start = index;
        int dashIndent = lines[index].Indent;
        if (!lines[index].StartsWithDash)
        {
            for (int i = index - 1; i >= 0; i--)
            {
                YamlLine line = lines[i];
                if (!line.IsCode || line.InScalar || line.Indent >= lines[index].Indent)
                {
                    continue;
                }

                if (line.StartsWithDash)
                {
                    start = i;
                    dashIndent = line.Indent;
                }

                break;
            }
        }

        int stop = index + 1;
        while (stop < lines.Count && (!lines[stop].IsCode || lines[stop].InScalar || lines[stop].Indent > dashIndent))
        {
            stop++;
        }

        return (start, stop);
    }

    /// <summary>The index after the last line that belongs to the top-level key at <paramref name="index"/>.</summary>
    private static int TopLevelEnd(List<YamlLine> lines, int index)
    {
        int end = index + 1;
        while (end < lines.Count && (!lines[end].IsCode || lines[end].InScalar || lines[end].Indent > 0))
        {
            end++;
        }

        return end;
    }

    // ----- scanning -----

    private static List<YamlLine> Scan(string text)
    {
        string[] raw = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        List<YamlLine> lines = new(raw.Length);
        int scalarParent = -1;
        for (int i = 0; i < raw.Length; i++)
        {
            string line = raw[i];
            int indent = 0;
            while (indent < line.Length && line[indent] == ' ')
            {
                indent++;
            }

            string content = line[indent..];
            int number = i + 1;
            if (content.Trim().Length == 0)
            {
                lines.Add(new YamlLine(number, indent, IsBlank: true, IsComment: false, InScalar: scalarParent >= 0, string.Empty, null, null, string.Empty, StartsWithDash: false));
                continue;
            }

            if (scalarParent >= 0)
            {
                if (indent > scalarParent)
                {
                    lines.Add(new YamlLine(number, indent, IsBlank: false, IsComment: false, InScalar: true, content, null, null, string.Empty, StartsWithDash: false));
                    continue;
                }

                scalarParent = -1;
            }

            if (content[0] == '#')
            {
                lines.Add(new YamlLine(number, indent, IsBlank: false, IsComment: true, InScalar: false, string.Empty, content[1..].Trim(), null, string.Empty, StartsWithDash: false));
                continue;
            }

            (string code, string? comment) = SplitComment(content);
            code = code.TrimEnd();

            // Position of the first character after any leading "- " markers: the column of the mapping key of this line.
            int offset = 0;
            while (offset + 1 < code.Length && code[offset] == '-' && code[offset + 1] == ' ')
            {
                offset += 2;
                while (offset < code.Length && code[offset] == ' ')
                {
                    offset++;
                }
            }

            bool dash = offset > 0 || code == "-";
            string body = code[offset..];
            (string? key, string value) = SplitKey(body);
            if (BlockScalarIndicator().IsMatch(body))
            {
                scalarParent = key is not null ? indent + offset : indent;
            }

            lines.Add(new YamlLine(number, indent, IsBlank: false, IsComment: false, InScalar: false, code, comment, key, value, dash));
        }

        return lines;
    }

    private static (string Code, string? Comment) SplitComment(string content)
    {
        bool single = false;
        bool dbl = false;
        for (int i = 0; i < content.Length; i++)
        {
            char c = content[i];
            if (c == '\'' && !dbl)
            {
                single = !single;
            }
            else if (c == '"' && !single)
            {
                dbl = !dbl;
            }
            else if (c == '#' && !single && !dbl && (i == 0 || content[i - 1] is ' ' or '\t'))
            {
                return (content[..i], content[(i + 1)..].Trim());
            }
        }

        return (content, null);
    }

    private static (string? Key, string Value) SplitKey(string body)
    {
        if (body.Length == 0 || body[0] is '{' or '[')
        {
            return (null, string.Empty);
        }

        if (body[0] is '"' or '\'')
        {
            int close = body.IndexOf(body[0], 1);
            bool isKey = close > 0 && close + 1 < body.Length && body[close + 1] == ':' && (close + 2 == body.Length || body[close + 2] == ' ');
            return isKey ? (body[1..close], body[(close + 2)..].Trim()) : (null, string.Empty);
        }

        for (int i = 0; i < body.Length; i++)
        {
            if (body[i] == ':' && (i + 1 == body.Length || body[i + 1] == ' '))
            {
                return i == 0 ? (null, string.Empty) : (body[..i].Trim(), body[(i + 1)..].Trim());
            }
        }

        return (null, string.Empty);
    }

    private static string Unquote(string text)
    {
        string trimmed = text.Trim();
        if (trimmed.Length >= 2 && ((trimmed[0] == '"' && trimmed[^1] == '"') || (trimmed[0] == '\'' && trimmed[^1] == '\'')))
        {
            return trimmed[1..^1];
        }

        return trimmed;
    }

    [GeneratedRegex(@"^[0-9a-fA-F]{40}$", RegexOptions.CultureInvariant)]
    private static partial Regex FullSha();

    [GeneratedRegex(@"@sha256:[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex DockerDigest();

    [GeneratedRegex(@"^v\d+\.\d+\.\d+(?:[-+][0-9A-Za-z.+-]*)?(?:\s|$)", RegexOptions.CultureInvariant)]
    private static partial Regex VersionComment();

    [GeneratedRegex(@"(?<![A-Za-z0-9_])pull_request_target(?![A-Za-z0-9_])", RegexOptions.CultureInvariant)]
    private static partial Regex PullRequestTargetToken();

    [GeneratedRegex(@"github\.event\.pull_request\.(?:head|merge_commit_sha)|github\.head_ref|refs/pull/", RegexOptions.CultureInvariant)]
    private static partial Regex PullRequestHead();

    [GeneratedRegex(@"(?:^|[\s:])[|>](?:[1-9][+-]?|[+-][1-9]?)?$", RegexOptions.CultureInvariant)]
    private static partial Regex BlockScalarIndicator();

    private readonly record struct PermissionEntry(string Scope, string Level, int LineIndex);

    private sealed record PermissionBlock(string? Word, IReadOnlyList<PermissionEntry> Entries, bool Broad)
    {
        public string Describe()
        {
            if (Word is not null)
            {
                return $"'{Word}'";
            }

            return Entries.Count == 0
                ? "empty"
                : string.Join(", ", Entries.Select(static e => $"'{e.Scope}: {e.Level}'"));
        }
    }

    /// <summary>One scanned line. <see cref="Key"/> and <see cref="Value"/> describe a <c>key: value</c> line, also after <c>- </c>.</summary>
    private sealed record YamlLine(
        int Number,
        int Indent,
        bool IsBlank,
        bool IsComment,
        bool InScalar,
        string Code,
        string? Comment,
        string? Key,
        string Value,
        bool StartsWithDash)
    {
        public bool IsCode => !IsBlank && !IsComment;
    }
}
