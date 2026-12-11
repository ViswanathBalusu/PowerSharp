namespace PowerSharp.SpecTool;

/// <summary>Directed-graph helpers used by the dependency checks.</summary>
internal static class Graph
{
    /// <summary>Returns the strongly connected components (Tarjan, iterative), each in discovery order.</summary>
    /// <typeparam name="T">Node type.</typeparam>
    /// <param name="nodes">Nodes, in the order roots are tried.</param>
    /// <param name="successors">Successors of a node; must only return members of <paramref name="nodes"/>.</param>
    /// <returns>The components.</returns>
    public static List<List<T>> StronglyConnectedComponents<T>(IReadOnlyList<T> nodes, Func<T, IReadOnlyList<T>> successors)
        where T : notnull
    {
        Dictionary<T, int> index = [];
        Dictionary<T, int> low = [];
        Stack<T> stack = new();
        HashSet<T> onStack = [];
        List<List<T>> components = [];
        int counter = 0;

        foreach (T root in nodes)
        {
            if (index.ContainsKey(root))
            {
                continue;
            }

            Stack<Frame<T>> work = new();
            Visit(root);
            while (work.Count > 0)
            {
                Frame<T> frame = work.Peek();
                if (frame.Position < frame.Successors.Count)
                {
                    T next = frame.Successors[frame.Position];
                    frame.Position++;
                    if (!index.TryGetValue(next, out int nextIndex))
                    {
                        Visit(next);
                    }
                    else if (onStack.Contains(next))
                    {
                        low[frame.Node] = Math.Min(low[frame.Node], nextIndex);
                    }

                    continue;
                }

                work.Pop();
                if (work.Count > 0)
                {
                    T parent = work.Peek().Node;
                    low[parent] = Math.Min(low[parent], low[frame.Node]);
                }

                if (low[frame.Node] == index[frame.Node])
                {
                    List<T> component = [];
                    T member;
                    do
                    {
                        member = stack.Pop();
                        onStack.Remove(member);
                        component.Add(member);
                    }
                    while (!EqualityComparer<T>.Default.Equals(member, frame.Node));

                    component.Reverse();
                    components.Add(component);
                }
            }

            void Visit(T node)
            {
                index[node] = counter;
                low[node] = counter;
                counter++;
                stack.Push(node);
                onStack.Add(node);
                work.Push(new Frame<T>(node, successors(node)));
            }
        }

        return components;
    }

    /// <summary>Finds a shortest loop through <paramref name="start"/> that stays inside <paramref name="members"/>.</summary>
    /// <typeparam name="T">Node type.</typeparam>
    /// <param name="start">Node the loop starts and ends at.</param>
    /// <param name="members">Allowed nodes.</param>
    /// <param name="successors">Successors of a node.</param>
    /// <returns>The loop as <c>[start, n1, …, nk]</c> where <c>nk</c> leads back to <paramref name="start"/>, or <see langword="null"/>.</returns>
    public static List<T>? FindLoop<T>(T start, IReadOnlySet<T> members, Func<T, IReadOnlyList<T>> successors)
        where T : notnull
    {
        Dictionary<T, T> parent = [];
        Queue<T> queue = new();
        queue.Enqueue(start);
        HashSet<T> seen = [start];
        while (queue.Count > 0)
        {
            T node = queue.Dequeue();
            foreach (T next in successors(node))
            {
                if (!members.Contains(next))
                {
                    continue;
                }

                if (EqualityComparer<T>.Default.Equals(next, start))
                {
                    List<T> loop = [node];
                    T current = node;
                    while (!EqualityComparer<T>.Default.Equals(current, start))
                    {
                        current = parent[current];
                        loop.Add(current);
                    }

                    loop.Reverse();
                    return loop;
                }

                if (seen.Add(next))
                {
                    parent[next] = node;
                    queue.Enqueue(next);
                }
            }
        }

        return null;
    }

    private sealed class Frame<T>(T node, IReadOnlyList<T> successors)
    {
        public T Node { get; } = node;

        public IReadOnlyList<T> Successors { get; } = successors;

        public int Position { get; set; }
    }
}
