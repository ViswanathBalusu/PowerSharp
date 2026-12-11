using System.Text;

namespace PowerSharp.SpecTool;

/// <summary>A task-level dependency edge and the <c>Depends on</c> line that creates it.</summary>
/// <param name="From">Waiting item.</param>
/// <param name="To">Item waited on.</param>
/// <param name="Declarer">Item whose <c>Depends on</c> line creates the edge (the task itself or its story).</param>
/// <param name="DependencyId">ID written on that line (a task, story or epic).</param>
internal sealed record DependencyEdge(BacklogItem From, BacklogItem To, BacklogItem Declarer, string DependencyId)
{
    /// <summary>Describes the edge with the line that creates it.</summary>
    /// <returns>For example <c>T01.01.01 waits on T01.02.01: story S01.01 depends on S01.02 (docs/backlog/E01-x.md(30))</c>.</returns>
    public string Describe()
    {
        string declarer = Declarer.Kind switch
        {
            ItemKind.Story => "story " + Declarer.Id,
            ItemKind.Epic => "epic " + Declarer.Id,
            _ => "task " + Declarer.Id,
        };
        return FormattableString.Invariant(
            $"{From.Id} waits on {To.Id}: {declarer} depends on {DependencyId} ({Declarer.File}({Declarer.DependsOnLine}))");
    }
}

/// <summary>Readiness, cycle, deadlock and milestone-inversion analysis of the backlog dependencies.</summary>
internal static class DependencyAnalysis
{
    /// <summary>Returns whether a dependency is satisfied: every task it stands for is <c>done</c> or <c>wont-do</c>.</summary>
    /// <param name="dependency">Task, story or epic.</param>
    /// <returns><see langword="true"/> when satisfied.</returns>
    public static bool IsSatisfied(BacklogItem dependency)
    {
        return dependency.Tasks.All(t => t.IsClosed);
    }

    /// <summary>Returns the blocking dependencies of a task: its own and its story's (an epic's own line is informational).</summary>
    /// <param name="task">Task.</param>
    /// <returns>Pairs of declaring item and dependency ID.</returns>
    public static IEnumerable<(BacklogItem Declarer, string Id)> BlockingDependencies(BacklogItem task)
    {
        foreach (string id in task.DependsOn)
        {
            yield return (task, id);
        }

        if (task.Story is { } story)
        {
            foreach (string id in story.DependsOn)
            {
                yield return (story, id);
            }
        }
    }

    /// <summary>Returns whether a task is ready: status <c>todo</c> and every blocking dependency satisfied.</summary>
    /// <param name="backlog">Backlog.</param>
    /// <param name="task">Task.</param>
    /// <returns><see langword="true"/> when ready.</returns>
    public static bool IsReady(Backlog backlog, BacklogItem task)
    {
        if (!string.Equals(task.Status, "todo", StringComparison.Ordinal))
        {
            return false;
        }

        foreach ((BacklogItem _, string id) in BlockingDependencies(task))
        {
            if (!backlog.ById.TryGetValue(id, out BacklogItem? dependency) || !IsSatisfied(dependency))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Returns the ready tasks ordered by milestone, priority and ID.</summary>
    /// <param name="backlog">Backlog.</param>
    /// <returns>The ready tasks.</returns>
    public static IReadOnlyList<BacklogItem> ReadyTasks(Backlog backlog)
    {
        return [.. backlog.Tasks
            .Where(t => IsReady(backlog, t))
            .OrderBy(t => t.EffectiveMilestone ?? int.MaxValue)
            .ThenBy(t => t.EffectivePriority ?? int.MaxValue)
            .ThenBy(t => t.Id, StringComparer.Ordinal)];
    }

    /// <summary>Expands the blocking dependencies of a task to task-level edges (one per target task).</summary>
    /// <param name="backlog">Backlog.</param>
    /// <param name="task">Task.</param>
    /// <returns>The edges.</returns>
    public static IReadOnlyList<DependencyEdge> ExpandedEdges(Backlog backlog, BacklogItem task)
    {
        List<DependencyEdge> edges = [];
        HashSet<BacklogItem> targets = [];
        foreach ((BacklogItem declarer, string id) in BlockingDependencies(task))
        {
            if (!backlog.ById.TryGetValue(id, out BacklogItem? dependency))
            {
                continue;
            }

            foreach (BacklogItem target in dependency.Tasks)
            {
                if (targets.Add(target))
                {
                    edges.Add(new DependencyEdge(task, target, declarer, id));
                }
            }
        }

        return edges;
    }

    /// <summary>Reports cycles among the explicit story and task dependencies (BL014).</summary>
    /// <param name="backlog">Backlog.</param>
    /// <param name="diagnostics">Findings.</param>
    public static void CheckCycles(Backlog backlog, DiagnosticBag diagnostics)
    {
        List<BacklogItem> nodes = [.. backlog.Items.Where(i => i.Kind != ItemKind.Epic)];
        Dictionary<BacklogItem, List<DependencyEdge>> edges = [];
        foreach (BacklogItem node in nodes)
        {
            List<DependencyEdge> list = [];
            foreach (string id in node.DependsOn)
            {
                if (backlog.ById.TryGetValue(id, out BacklogItem? target) && target.Kind != ItemKind.Epic && list.All(e => e.To != target))
                {
                    list.Add(new DependencyEdge(node, target, node, id));
                }
            }

            edges[node] = list;
        }

        ReportLoops(nodes, edges, "BL014", "dependency cycle", diagnostics);
    }

    /// <summary>
    /// Simulates completing tasks, with story and epic dependencies expanded to their tasks and story dependencies inherited
    /// by tasks, and reports tasks that can never become ready (BL015) with one dependency loop per deadlock.
    /// </summary>
    /// <param name="backlog">Backlog.</param>
    /// <param name="diagnostics">Findings.</param>
    public static void CheckDeadlocks(Backlog backlog, DiagnosticBag diagnostics)
    {
        HashSet<BacklogItem> complete = [.. backlog.Tasks.Where(t => t.IsClosed)];
        Dictionary<BacklogItem, IReadOnlyList<DependencyEdge>> edges = [];
        Dictionary<BacklogItem, int> pending = [];
        Dictionary<BacklogItem, List<BacklogItem>> dependents = [];
        Queue<BacklogItem> queue = new();
        foreach (BacklogItem task in backlog.Tasks)
        {
            IReadOnlyList<DependencyEdge> taskEdges = ExpandedEdges(backlog, task);
            edges[task] = taskEdges;
            if (complete.Contains(task))
            {
                continue;
            }

            int count = 0;
            foreach (DependencyEdge edge in taskEdges)
            {
                if (complete.Contains(edge.To))
                {
                    continue;
                }

                count++;
                if (!dependents.TryGetValue(edge.To, out List<BacklogItem>? list))
                {
                    list = [];
                    dependents[edge.To] = list;
                }

                list.Add(task);
            }

            pending[task] = count;
            if (count == 0)
            {
                queue.Enqueue(task);
            }
        }

        while (queue.Count > 0)
        {
            BacklogItem task = queue.Dequeue();
            complete.Add(task);
            if (!dependents.TryGetValue(task, out List<BacklogItem>? waiting))
            {
                continue;
            }

            foreach (BacklogItem dependent in waiting)
            {
                pending[dependent]--;
                if (pending[dependent] == 0)
                {
                    queue.Enqueue(dependent);
                }
            }
        }

        List<BacklogItem> stuck = [.. backlog.Tasks.Where(t => !complete.Contains(t))];
        if (stuck.Count == 0)
        {
            return;
        }

        HashSet<BacklogItem> stuckSet = [.. stuck];
        Dictionary<BacklogItem, List<DependencyEdge>> stuckEdges = [];
        foreach (BacklogItem task in stuck)
        {
            stuckEdges[task] = [.. edges[task].Where(e => stuckSet.Contains(e.To))];
        }

        HashSet<BacklogItem> inLoops = ReportLoops(stuck, stuckEdges, "BL015", "readiness deadlock", diagnostics);
        foreach (BacklogItem task in stuck.Where(t => !inLoops.Contains(t)))
        {
            DependencyEdge blocker = stuckEdges[task][0];
            diagnostics.Error("BL015", task.File, task.Line, FormattableString.Invariant(
                $"{task.Id} can never become ready: {blocker.Describe()}, and {blocker.To.Id} can never become ready"));
        }
    }

    /// <summary>
    /// Reports stories and tasks that wait on a story, task or epic finishing in a later milestone (BL016).
    /// A story or epic finishes in the latest milestone of its tasks (wont-do tasks excluded).
    /// </summary>
    /// <param name="backlog">Backlog.</param>
    /// <param name="diagnostics">Findings.</param>
    public static void CheckMilestoneInversions(Backlog backlog, DiagnosticBag diagnostics)
    {
        foreach (BacklogItem waiter in backlog.Items)
        {
            if (waiter.Kind == ItemKind.Epic || string.Equals(waiter.Status, "wont-do", StringComparison.Ordinal))
            {
                continue;
            }

            int? milestone = waiter.EffectiveMilestone;
            if (milestone is null)
            {
                continue;
            }

            foreach (string id in waiter.DependsOn)
            {
                if (!backlog.ById.TryGetValue(id, out BacklogItem? dependency))
                {
                    continue;
                }

                int? finish = FinishMilestone(dependency);
                if (finish > milestone)
                {
                    diagnostics.Error("BL016", waiter.File, waiter.DependsOnLine, FormattableString.Invariant(
                        $"milestone inversion: {waiter.Id} (M{milestone}) waits on {dependency.Id}, which finishes in M{finish}"));
                }
            }
        }
    }

    /// <summary>Returns the milestone in which an item finishes.</summary>
    /// <param name="item">Task, story or epic.</param>
    /// <returns>The milestone, or <see langword="null"/> when unknown.</returns>
    public static int? FinishMilestone(BacklogItem item)
    {
        if (item.Kind == ItemKind.Task)
        {
            return item.EffectiveMilestone;
        }

        int? latest = null;
        foreach (BacklogItem task in item.Tasks)
        {
            if (string.Equals(task.Status, "wont-do", StringComparison.Ordinal) || task.EffectiveMilestone is not { } value)
            {
                continue;
            }

            latest = latest is null ? value : Math.Max(latest.Value, value);
        }

        if (latest is not null)
        {
            return latest;
        }

        return item.Kind == ItemKind.Story ? item.Milestone : (item.Milestones.Count > 0 ? item.Milestones.Max() : null);
    }

    private static HashSet<BacklogItem> ReportLoops(
        IReadOnlyList<BacklogItem> nodes,
        Dictionary<BacklogItem, List<DependencyEdge>> edges,
        string code,
        string title,
        DiagnosticBag diagnostics)
    {
        HashSet<BacklogItem> inLoops = [];
        Dictionary<BacklogItem, IReadOnlyList<BacklogItem>> successors = [];
        foreach (BacklogItem node in nodes)
        {
            successors[node] = [.. edges[node].Select(e => e.To)];
        }

        foreach (List<BacklogItem> component in Graph.StronglyConnectedComponents(nodes, n => successors[n]))
        {
            bool cyclic = component.Count > 1 || successors[component[0]].Contains(component[0]);
            if (!cyclic)
            {
                continue;
            }

            HashSet<BacklogItem> members = [.. component];
            inLoops.UnionWith(component);
            BacklogItem start = component.OrderBy(n => n.Id, StringComparer.Ordinal).First();
            List<BacklogItem> loop = Graph.FindLoop(start, members, n => successors[n]) ?? [start];
            StringBuilder message = new();
            message.Append(title).Append(": ");
            message.Append(string.Join(" -> ", loop.Select(n => n.Id))).Append(" -> ").Append(start.Id);
            if (component.Count > loop.Count)
            {
                message.Append(FormattableString.Invariant($" ({component.Count} items are caught in this loop)"));
            }

            for (int i = 0; i < loop.Count; i++)
            {
                BacklogItem from = loop[i];
                BacklogItem to = loop[(i + 1) % loop.Count];
                DependencyEdge edge = edges[from].First(e => e.To == to);
                message.Append("\n    ").Append(edge.Describe());
            }

            DependencyEdge firstEdge = edges[start].First(e => e.To == loop[1 % loop.Count]);
            diagnostics.Error(code, firstEdge.Declarer.File, firstEdge.Declarer.DependsOnLine, message.ToString());
        }

        return inLoops;
    }
}
