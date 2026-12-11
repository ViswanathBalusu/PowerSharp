// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.RegularExpressions;

namespace PowerSharp.Eng.Workflows;

// The hostile-corpus rules of the workflow lint (T36.02.09, FR-TST-500, FR-TST-483). They are part of WorkflowLint so that
// they share its line scanner; the definitions of "fetch", "no network" and "public" are on CheckHostileCorpus.
internal static partial class WorkflowLint
{
    /// <summary>A job fetches hostile corpus files or fuzz findings and can read the <c>secrets</c> context.</summary>
    public const string HostileFetchWithSecrets = "WF030";

    /// <summary>A job fetches hostile corpus files or fuzz findings and has network access.</summary>
    public const string HostileFetchWithNetwork = "WF031";

    /// <summary>A step publishes hostile corpus files or fuzz findings to a public place (an Actions artifact, a release, an issue, a gist).</summary>
    public const string HostilePublicUpload = "WF032";

    /// <summary>A step stages or commits hostile corpus files or fuzz findings with <c>git add</c> or <c>git commit</c>.</summary>
    public const string HostileCommit = "WF033";

    private static readonly string[] s_inertCommands =
    [
        "echo", "printf", "mkdir", "cd", "pwd", "ls", "test", "[", "[[", "true", "false", "exit", "set", "export", "unset", ":",
        "fi", "done", "esac", "else", "then", "do", "}", ")",
    ];

    private static readonly string[] s_shellPrefixes =
    [
        "if", "then", "else", "elif", "do", "while", "until", "time", "!", "{", "(", "sudo", "exec", "command", "env",
    ];

    /// <summary>
    /// Checks that hostile corpus files and fuzz findings never leave the private store and are only processed in a job
    /// without network access and without secrets (FR-TST-500). The rules are syntactic: they read the commands and the
    /// <c>with:</c> inputs of the steps, not what a program does. A hostile file is only ever fetched, with the corpus tool,
    /// from a store that is a local directory (<c>--store &lt;dir&gt;</c>, mounted read-only) into a container without a
    /// network; a hostile fetch through other tools (<c>curl</c>, <c>azcopy</c>) is not recognised and is not allowed.
    /// <list type="bullet">
    /// <item><description>
    /// <b>Fetching hostile files</b> is any of: a <c>powersharp-corpus</c> (or <c>tools/corpus</c>) <c>fetch</c> command that
    /// names the <c>hostile</c> group, tag or subset anywhere in its arguments (<c>--group hostile</c>, <c>--subset hostile-smoke</c>,
    /// a tag query with <c>hostile</c>; a negation such as <c>not hostile</c> or <c>--exclude-group hostile</c> does not count), or that
    /// has no selection option at all (<c>--group</c>, <c>--subset</c>, <c>--tag</c>, <c>--query</c>, <c>--filter</c>, <c>--only</c>),
    /// because <c>fetch</c> then downloads every manifest entry, the <c>hostile</c> group included; an
    /// <c>actions/download-artifact</c> step, or a <c>gh run download</c> or <c>gh release download</c> command, whose name or pattern
    /// is <c>hostile</c>, <c>fuzz-findings</c> (also <c>fuzz/findings</c>, <c>fuzz_findings</c>) or <c>minimized.bin</c> (SR-TST-006).
    /// </description></item>
    /// <item><description>
    /// <b>No network</b> means one of: the job has a <c>container:</c> whose <c>options</c> end with <c>--network none</c> (or
    /// <c>--net none</c>, <c>--network=none</c>), so that every step runs in it; or the command that fetches is itself a
    /// <c>docker run</c> (also <c>docker container run</c>, <c>podman run</c>, <c>nerdctl run</c>) whose last <c>--network</c> option is
    /// <c>none</c>. In the second form every other command of the job must be a <c>docker run</c> without network too, or an inert
    /// shell command (<c>echo</c>, <c>printf</c>, <c>mkdir</c>, <c>cd</c>, <c>pwd</c>, <c>ls</c>, <c>test</c>, <c>[</c>, <c>true</c>, <c>false</c>,
    /// <c>exit</c>, <c>set</c>, <c>export</c>, <c>unset</c>); actions run by the runner (<c>actions/checkout</c>) are allowed. A <c>uses:</c>
    /// download of findings can only be accepted with the job container. The lint does not look inside the image; the
    /// <c>docker run</c> or container options are the contract.
    /// </description></item>
    /// <item><description>
    /// <b>Without secrets</b> means that no line of the job, and no line of the workflow outside <c>jobs</c> (a top-level
    /// <c>env</c>), contains <c>${{ secrets.* }}</c> (or <c>secrets[...]</c>, <c>toJSON(secrets)</c>) or <c>${{ github.token }}</c> inside an
    /// expression, and the job has no <c>secrets:</c> key.
    /// </description></item>
    /// <item><description>
    /// <b>Public</b> is any <c>actions/upload-artifact</c> or <c>softprops/action-gh-release</c> step, <c>gh issue</c>, <c>gh pr</c>,
    /// <c>gh release</c> or <c>gh gist</c> command whose <c>name</c>, <c>path</c>, <c>files</c> or arguments name hostile content: the words
    /// above, or <c>corpus/.cache</c> (the cache holds every fetched file). Actions artifacts are readable by everyone in a public repository,
    /// so only the private store (<c>corpus add</c> with the write store) is allowed. A <c>git add</c> or <c>git commit</c> of such a
    /// path is <see cref="HostileCommit"/>.
    /// </description></item>
    /// </list>
    /// </summary>
    /// <param name="path">The path shown in the findings.</param>
    /// <param name="lines">The scanned workflow.</param>
    /// <param name="findings">Receives the findings.</param>
    private static void CheckHostileCorpus(string path, List<YamlLine> lines, List<WorkflowFinding> findings)
    {
        int jobsIndex = lines.FindIndex(static l => l.IsCode && l.Indent == 0 && l.Key == "jobs");
        List<JobExtent> jobs = jobsIndex < 0 ? [] : ReadJobs(lines, jobsIndex);
        int jobsEnd = jobsIndex < 0 ? 0 : TopLevelEnd(lines, jobsIndex);
        List<int> workflowSecrets = [];
        for (int i = 0; i < lines.Count; i++)
        {
            bool inJobs = jobsIndex >= 0 && i >= jobsIndex && i < jobsEnd;
            if (!inJobs && lines[i].IsCode && SecretsExpression().IsMatch(lines[i].Code))
            {
                workflowSecrets.Add(i);
            }
        }

        HashSet<(int Line, string Code, string Message)> seen = [];
        void Add(int lineNumber, string code, string message)
        {
            if (seen.Add((lineNumber, code, message)))
            {
                findings.Add(new WorkflowFinding(path, lineNumber, code, message));
            }
        }

        foreach (JobExtent job in jobs)
        {
            List<StepRange> steps = ReadSteps(lines, job);
            List<StepCommand> commands = [];
            List<(int LineIndex, bool ViaUses)> fetches = [];
            foreach (StepRange step in steps)
            {
                CheckUploads(lines, step, Add);
                int usesIndex = FindStepKey(lines, step, "uses");
                if (usesIndex >= 0 && IsFindingsDownload(lines, step, usesIndex))
                {
                    fetches.Add((usesIndex, true));
                }

                foreach (StepCommand command in ReadCommands(lines, step))
                {
                    commands.Add(command);
                    foreach (string segment in SplitSegments(command.Text))
                    {
                        string rest = StripPrefixes(segment);
                        if (IsHostileFetchCommand(rest))
                        {
                            fetches.Add((command.LineIndex, false));
                        }

                        CheckCommitAndPublish(rest, command.LineIndex, lines, Add);
                    }
                }
            }

            if (fetches.Count == 0)
            {
                continue;
            }

            int firstFetch = lines[fetches.Min(static f => f.LineIndex)].Number;
            List<int> secretLines = [.. workflowSecrets];
            for (int i = job.Index; i < job.End; i++)
            {
                bool secretsKey = lines[i].IsCode && !lines[i].InScalar && lines[i].Key == "secrets" && lines[i].Indent == job.ChildIndent;
                if (lines[i].IsCode && (secretsKey || SecretsExpression().IsMatch(lines[i].Code)))
                {
                    secretLines.Add(i);
                }
            }

            foreach (int secretLine in secretLines)
            {
                Add(lines[secretLine].Number, HostileFetchWithSecrets, $"the job fetches hostile corpus files or fuzz findings (line {firstFetch}) and must not have the 'secrets' context or the job token (FR-TST-500); fetch them in a job without secrets and without credentials in 'env'");
            }

            if (JobContainerHasNoNetwork(lines, job))
            {
                continue;
            }

            foreach ((int lineIndex, bool viaUses) in fetches)
            {
                if (viaUses)
                {
                    Add(lines[lineIndex].Number, HostileFetchWithNetwork, "findings are downloaded with an action that runs with network access; fuzz findings belong in the private store, fetch them with 'powersharp-corpus' inside a job whose 'container:' has 'options: --network none'");
                }
            }

            foreach (StepCommand command in commands)
            {
                foreach (string segment in SplitSegments(command.Text))
                {
                    string rest = StripPrefixes(segment);
                    bool isFetch = IsHostileFetchCommand(rest);
                    bool sandboxed = IsContainerRun(rest) && LastNetworkOption(rest) == "none";
                    if (sandboxed || (!isFetch && IsInert(rest)))
                    {
                        continue;
                    }

                    string what = isFetch
                        ? "fetches hostile corpus files or fuzz findings"
                        : $"runs in a job that fetches hostile corpus files or fuzz findings (line {firstFetch})";
                    string how = IsContainerRun(rest)
                        ? "its container has network access; start it with 'docker run --network none'"
                        : "it runs on the runner with network access; run it with 'docker run --network none', or give the job a 'container:' with 'options: --network none'";
                    Add(lines[command.LineIndex].Number, HostileFetchWithNetwork, $"this command {what} and {how} (FR-TST-500)");
                }
            }
        }
    }

    private static void CheckUploads(List<YamlLine> lines, StepRange step, Action<int, string, string> add)
    {
        int usesIndex = FindStepKey(lines, step, "uses");
        if (usesIndex < 0)
        {
            return;
        }

        string uses = Unquote(lines[usesIndex].Value);
        bool upload = uses.StartsWith("actions/upload-artifact", StringComparison.OrdinalIgnoreCase)
            || uses.StartsWith("softprops/action-gh-release", StringComparison.OrdinalIgnoreCase);
        if (!upload)
        {
            return;
        }

        foreach ((int lineIndex, string key, string text) in ReadWith(lines, step))
        {
            if ((key is "name" or "path" or "files" or "body_path") && ReferencesHostileContent(text))
            {
                add(lines[lineIndex].Number, HostilePublicUpload, $"'{uses.Split('@')[0]}' would publish hostile corpus files or fuzz findings ('{text.Trim()}') to a public place; they stay in the private artifact store and are referenced by corpus ID only (FR-TST-500, FR-TST-483)");
            }
        }
    }

    private static void CheckCommitAndPublish(string rest, int lineIndex, List<YamlLine> lines, Action<int, string, string> add)
    {
        if (!ReferencesHostileContent(rest))
        {
            return;
        }

        if (GitStage().IsMatch(rest))
        {
            add(lines[lineIndex].Number, HostileCommit, "hostile corpus files and fuzz findings are never committed; they live in the private artifact store (FR-TST-500, FR-TST-040)");
        }
        else if (GhPublish().IsMatch(rest))
        {
            add(lines[lineIndex].Number, HostilePublicUpload, "this 'gh' command would publish hostile corpus files or fuzz findings to a public issue, pull request, release or gist; reference them by corpus ID only (FR-TST-241, FR-TST-483)");
        }
    }

    /// <summary>Whether a text names hostile content: the hostile words, a findings path or the corpus cache. A corpus ID such as <c>hostile/zip-bomb-01</c> is a reference, not content.</summary>
    private static bool ReferencesHostileContent(string text)
    {
        string withoutIds = CorpusId().Replace(text, string.Empty);
        return HostileName().IsMatch(withoutIds) || FindingsName().IsMatch(withoutIds) || withoutIds.Contains("corpus/.cache", StringComparison.Ordinal);
    }

    // ----- fetches -----

    private static bool IsHostileFetchCommand(string rest)
    {
        if (FindingsDownloadCommand().IsMatch(rest) && FindingsName().IsMatch(rest))
        {
            return true;
        }

        if (!CorpusFetch().IsMatch(rest))
        {
            return false;
        }

        string text = HostileNegation().Replace(rest, string.Empty);
        return HostileName().IsMatch(text) || !CorpusSelection().IsMatch(text);
    }

    private static bool IsFindingsDownload(List<YamlLine> lines, StepRange step, int usesIndex)
    {
        if (!Unquote(lines[usesIndex].Value).StartsWith("actions/download-artifact", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        foreach ((int _, string key, string text) in ReadWith(lines, step))
        {
            if ((key is "name" or "pattern") && (HostileName().IsMatch(text) || FindingsName().IsMatch(text)))
            {
                return true;
            }
        }

        return false;
    }

    // ----- jobs and steps -----

    private static List<JobExtent> ReadJobs(List<YamlLine> lines, int jobsIndex)
    {
        List<JobExtent> jobs = [];
        int end = TopLevelEnd(lines, jobsIndex);
        int jobIndent = -1;
        for (int i = jobsIndex + 1; i < end; i++)
        {
            YamlLine line = lines[i];
            if (!line.IsCode || line.InScalar)
            {
                continue;
            }

            jobIndent = jobIndent < 0 ? line.Indent : jobIndent;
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
            for (int j = i + 1; j < jobEnd && childIndent < 0; j++)
            {
                if (lines[j].IsCode && !lines[j].InScalar)
                {
                    childIndent = lines[j].Indent;
                }
            }

            jobs.Add(new JobExtent(i, jobEnd, childIndent));
            i = jobEnd - 1;
        }

        return jobs;
    }

    private static List<StepRange> ReadSteps(List<YamlLine> lines, JobExtent job)
    {
        List<StepRange> steps = [];
        int stepsIndex = -1;
        for (int i = job.Index + 1; i < job.End; i++)
        {
            if (lines[i].IsCode && !lines[i].InScalar && lines[i].Indent == job.ChildIndent && lines[i].Key == "steps")
            {
                stepsIndex = i;
                break;
            }
        }

        if (stepsIndex < 0)
        {
            return steps;
        }

        int dashIndent = -1;
        int blockEnd = stepsIndex + 1;
        while (blockEnd < job.End)
        {
            YamlLine line = lines[blockEnd];
            bool belongs = !line.IsCode || line.InScalar || line.Indent > job.ChildIndent || (line.Indent == job.ChildIndent && line.StartsWithDash);
            if (!belongs)
            {
                break;
            }

            blockEnd++;
        }

        List<int> starts = [];
        for (int i = stepsIndex + 1; i < blockEnd; i++)
        {
            YamlLine line = lines[i];
            if (!line.IsCode || line.InScalar || !line.StartsWithDash)
            {
                continue;
            }

            dashIndent = dashIndent < 0 ? line.Indent : dashIndent;
            if (line.Indent == dashIndent)
            {
                starts.Add(i);
            }
        }

        for (int s = 0; s < starts.Count; s++)
        {
            int stop = s + 1 < starts.Count ? starts[s + 1] : blockEnd;
            int keyIndent = lines[starts[s]].Indent + 2;
            for (int j = starts[s] + 1; j < stop; j++)
            {
                if (lines[j].IsCode && !lines[j].InScalar)
                {
                    keyIndent = Math.Min(keyIndent, lines[j].Indent);
                    break;
                }
            }

            steps.Add(new StepRange(starts[s], stop, keyIndent));
        }

        return steps;
    }

    /// <summary>The index of the line with the step key <paramref name="key"/> (on the dash line or at the key indentation), or -1.</summary>
    private static int FindStepKey(List<YamlLine> lines, StepRange step, string key)
    {
        for (int i = step.Start; i < step.Stop; i++)
        {
            YamlLine line = lines[i];
            bool atStepLevel = i == step.Start || line.Indent == step.KeyIndent;
            if (line.IsCode && !line.InScalar && atStepLevel && line.Key == key)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The <c>with:</c> inputs of a step as (line index, input name, text); a block scalar belongs to the input above it.</summary>
    private static List<(int LineIndex, string Key, string Text)> ReadWith(List<YamlLine> lines, StepRange step)
    {
        List<(int, string, string)> inputs = [];
        int withIndex = FindStepKey(lines, step, "with");
        if (withIndex < 0)
        {
            return inputs;
        }

        string currentKey = string.Empty;
        for (int i = withIndex + 1; i < step.Stop; i++)
        {
            YamlLine line = lines[i];
            if (line.IsBlank || line.IsComment)
            {
                continue;
            }

            if (!line.InScalar && line.Indent <= step.KeyIndent)
            {
                break;
            }

            if (line.InScalar)
            {
                inputs.Add((i, currentKey, line.Code));
            }
            else if (line.Key is not null)
            {
                currentKey = line.Key;
                inputs.Add((i, currentKey, Unquote(line.Value)));
            }
        }

        return inputs;
    }

    private static bool JobContainerHasNoNetwork(List<YamlLine> lines, JobExtent job)
    {
        StringBuilder text = new();
        bool inside = false;
        for (int i = job.Index + 1; i < job.End; i++)
        {
            YamlLine line = lines[i];
            if (!line.IsCode)
            {
                continue;
            }

            if (!line.InScalar && line.Indent == job.ChildIndent)
            {
                inside = line.Key == "container";
            }

            if (inside)
            {
                text.Append(line.Code).Append(' ');
            }
        }

        return text.Length > 0 && LastNetworkOption(text.ToString()) == "none";
    }

    // ----- commands -----

    private static List<StepCommand> ReadCommands(List<YamlLine> lines, StepRange step)
    {
        List<StepCommand> commands = [];
        int runIndex = FindStepKey(lines, step, "run");
        if (runIndex < 0)
        {
            return commands;
        }

        List<(int Index, string Text)> physical = [];
        string inline = lines[runIndex].Value;
        if (inline.Length > 0 && !ScalarIndicator().IsMatch(inline))
        {
            physical.Add((runIndex, Unquote(inline)));
        }

        for (int i = runIndex + 1; i < step.Stop && lines[i].InScalar; i++)
        {
            if (!lines[i].IsBlank)
            {
                physical.Add((i, lines[i].Code));
            }
        }

        for (int i = 0; i < physical.Count; i++)
        {
            (int index, string text) = physical[i];
            text = text.Trim();
            if (text.Length == 0 || text[0] == '#')
            {
                continue;
            }

            StringBuilder logical = new(text);
            while (logical[^1] == '\\' && i + 1 < physical.Count)
            {
                logical.Length--;
                logical.Append(' ').Append(physical[++i].Text.Trim());
            }

            commands.Add(new StepCommand(index, logical.ToString()));
        }

        return commands;
    }

    /// <summary>Splits a shell line at <c>&amp;&amp;</c>, <c>||</c>, <c>;</c>, <c>|</c> and <c>&amp;</c> outside quotes. A <c>docker run</c> keeps its quoted <c>sh -c</c> script.</summary>
    private static List<string> SplitSegments(string command)
    {
        List<string> segments = [];
        StringBuilder current = new();
        bool single = false;
        bool dbl = false;
        for (int i = 0; i < command.Length; i++)
        {
            char c = command[i];
            if (c == '\'' && !dbl)
            {
                single = !single;
            }
            else if (c == '"' && !single)
            {
                dbl = !dbl;
            }
            else if (!single && !dbl && c is ('&' or '|' or ';'))
            {
                bool redirect = c == '&' && ((i > 0 && command[i - 1] is '>' or '<') || (i + 1 < command.Length && command[i + 1] == '>'));
                if (!redirect)
                {
                    segments.Add(current.ToString());
                    current.Clear();
                    continue;
                }
            }

            current.Append(c);
        }

        segments.Add(current.ToString());
        return [.. segments.Select(static s => s.Trim()).Where(static s => s.Length > 0)];
    }

    /// <summary>Removes leading shell keywords, <c>sudo</c> and <c>VAR=value</c> assignments from a command segment.</summary>
    private static string StripPrefixes(string segment)
    {
        string rest = segment.TrimStart();
        while (rest.Length > 0)
        {
            int space = rest.IndexOfAny([' ', '\t']);
            string token = space < 0 ? rest : rest[..space];
            bool prefix = Array.IndexOf(s_shellPrefixes, token) >= 0 || EnvironmentAssignment().IsMatch(token);
            if (!prefix)
            {
                break;
            }

            rest = space < 0 ? string.Empty : rest[space..].TrimStart();
        }

        return rest;
    }

    private static bool IsContainerRun(string rest)
    {
        return ContainerRun().IsMatch(rest);
    }

    private static bool IsInert(string rest)
    {
        if (rest.Length == 0)
        {
            return true;
        }

        int space = rest.IndexOfAny([' ', '\t']);
        string name = space < 0 ? rest : rest[..space];
        return Array.IndexOf(s_inertCommands, name) >= 0;
    }

    /// <summary>The value of the last <c>--network</c> or <c>--net</c> option of a command (docker uses the last one), or <see langword="null"/>.</summary>
    private static string? LastNetworkOption(string text)
    {
        string? last = null;
        foreach (Match match in NetworkOption().Matches(text))
        {
            last = Unquote(match.Groups["value"].Value);
        }

        return last;
    }

    [GeneratedRegex(@"\$\{\{(?:(?!\}\}).)*?(?<![\w.\-])(?:secrets|github\.token)(?![\w\-])", RegexOptions.CultureInvariant)]
    private static partial Regex SecretsExpression();

    [GeneratedRegex(@"(?<![A-Za-z])hostile(?![A-Za-z])", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex HostileName();

    [GeneratedRegex(@"(?<![\w/.\\-])hostile/[\w.\-]+", RegexOptions.CultureInvariant)]
    private static partial Regex CorpusId();

    [GeneratedRegex(@"fuzz[-_/]?findings?(?![A-Za-z])|minimized\.bin", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex FindingsName();

    [GeneratedRegex(@"(?:powersharp-corpus|tools[/\\]corpus)(?![\w-]).*?(?<![\w-])fetch(?![\w-])", RegexOptions.CultureInvariant)]
    private static partial Regex CorpusFetch();

    [GeneratedRegex(@"(?<![\w-])--(?:group|subset|tag|query|filter|only)(?![\w-])", RegexOptions.CultureInvariant)]
    private static partial Regex CorpusSelection();

    [GeneratedRegex(@"(?<![\w-])not\s+(?:tag:|group:|subset:)?hostile|--exclude[\w-]*[=\s]+\S*hostile\S*|!\s*hostile", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex HostileNegation();

    [GeneratedRegex(@"^gh\s+(?:run|release|artifact)\s+download(?![\w-])", RegexOptions.CultureInvariant)]
    private static partial Regex FindingsDownloadCommand();

    [GeneratedRegex(@"^(?:docker|podman|nerdctl)(?:\s+container)?\s+run(?![\w-])", RegexOptions.CultureInvariant)]
    private static partial Regex ContainerRun();

    [GeneratedRegex(@"(?<![\w-])--(?:network|net)(?:=|\s+)(?<value>""[^""]*""|'[^']*'|[^\s""']+)", RegexOptions.CultureInvariant)]
    private static partial Regex NetworkOption();

    [GeneratedRegex(@"^git\s+(?:-\S+\s+)*(?:add|commit|stash)(?![\w-])", RegexOptions.CultureInvariant)]
    private static partial Regex GitStage();

    [GeneratedRegex(@"^gh\s+(?:issue|pr|release|gist)\s", RegexOptions.CultureInvariant)]
    private static partial Regex GhPublish();

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*=", RegexOptions.CultureInvariant)]
    private static partial Regex EnvironmentAssignment();

    [GeneratedRegex(@"^[|>][-+0-9]*$", RegexOptions.CultureInvariant)]
    private static partial Regex ScalarIndicator();

    private readonly record struct JobExtent(int Index, int End, int ChildIndent);

    private readonly record struct StepRange(int Start, int Stop, int KeyIndent);

    private readonly record struct StepCommand(int LineIndex, string Text);
}
