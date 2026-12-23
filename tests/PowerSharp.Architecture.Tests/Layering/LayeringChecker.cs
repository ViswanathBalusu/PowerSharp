// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Architecture.Tests.Layering;

/// <summary>A reference of one assembly to another and where it was found (a project file, an AssemblyRef table, the manifest).</summary>
internal sealed record ReferenceEdge(string From, string To, string Source);

/// <summary>
/// The layering rules of spec 01 section 3 (IR-ARC-002). Every method is a pure function of a manifest and the
/// references found elsewhere and returns one message per violation; an empty list means the rule holds.
/// A message names the offending edge, the layers and the rule.
/// </summary>
internal static class LayeringChecker
{
    private const string Rule = "IR-ARC-002, eng/layering.json";
    private const string AspNetCoreFramework = "Microsoft.AspNetCore.App";
    private const string AspNetCorePrefix = "Microsoft.AspNetCore.";

    /// <summary>Checks the manifest alone: names, the declared references against the layer rule, cycles and closure rules.</summary>
    /// <param name="manifest">The manifest.</param>
    /// <returns>The violations.</returns>
    public static IReadOnlyList<string> CheckManifest(LayeringManifest manifest)
    {
        List<string> violations = [];
        List<ReferenceEdge> declared = [];

        foreach (AssemblyDefinition assembly in manifest.Assemblies.Values)
        {
            if (!manifest.Layers.ContainsKey(assembly.Layer))
            {
                violations.Add($"{assembly.Name} names layer '{assembly.Layer}', which is not defined in 'layers' ({Rule}).");
            }

            foreach (string reference in assembly.References)
            {
                if (reference == assembly.Name)
                {
                    violations.Add($"{assembly.Name} -> {reference} is a reference to itself ({Rule}).");
                }
                else if (!manifest.Assemblies.ContainsKey(reference))
                {
                    violations.Add($"{assembly.Name} -> {reference}: {reference} is not an assembly of eng/layering.json ({Rule}).");
                }
                else
                {
                    declared.Add(new ReferenceEdge(assembly.Name, reference, "the declared references of eng/layering.json"));
                }
            }
        }

        foreach (ForbiddenRule rule in manifest.Forbidden)
        {
            foreach (string name in rule.From.Concat(rule.To))
            {
                if (!manifest.Assemblies.ContainsKey(name))
                {
                    violations.Add($"Forbidden rule '{rule.Name}' names {name}, which is not an assembly of eng/layering.json.");
                }
            }
        }

        violations.AddRange(CheckEdges(manifest, declared, requireDeclared: false));
        violations.AddRange(CheckCycles(declared));
        violations.AddRange(CheckForbiddenPaths(manifest, declared));
        return violations;
    }

    /// <summary>
    /// Checks references found in project files or compiled assemblies: each must be in the reference list of the
    /// referencing assembly and respect the layer rule (a layer references the same or a lower layer; build assemblies
    /// reference nothing and are referenced by nothing; nothing references the meta-package).
    /// </summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="edges">The references found.</param>
    /// <returns>The violations.</returns>
    public static IReadOnlyList<string> CheckEdges(LayeringManifest manifest, IEnumerable<ReferenceEdge> edges)
    {
        return CheckEdges(manifest, edges, requireDeclared: true);
    }

    /// <summary>
    /// Checks the references of compiled assemblies. The compiler writes an AssemblyRef for every assembly whose types the
    /// code uses, including assemblies reached only through a declared reference (generated diagnostics descriptors use
    /// Primitives types in every library), so a reference is allowed when it is in the transitive closure of the
    /// referencing assembly's reference list; the layer rules apply as in <see cref="CheckEdges(LayeringManifest, IEnumerable{ReferenceEdge})"/>.
    /// </summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="edges">The references found in AssemblyRef tables.</param>
    /// <returns>The violations.</returns>
    public static IReadOnlyList<string> CheckCompiledEdges(LayeringManifest manifest, IEnumerable<ReferenceEdge> edges)
    {
        return CheckEdges(manifest, edges, requireDeclared: true, transitive: true);
    }

    /// <summary>Finds reference cycles in a set of references.</summary>
    /// <param name="edges">The references.</param>
    /// <returns>One message per cycle found, naming every assembly on it.</returns>
    public static IReadOnlyList<string> CheckCycles(IEnumerable<ReferenceEdge> edges)
    {
        SortedDictionary<string, SortedSet<string>> graph = BuildGraph(edges);
        Dictionary<string, int> state = new(StringComparer.Ordinal); // 1 = on the current path, 2 = finished
        List<string> path = [];
        SortedSet<string> reported = new(StringComparer.Ordinal);
        List<string> violations = [];

        foreach (string start in graph.Keys)
        {
            Visit(start);
        }

        return violations;

        void Visit(string node)
        {
            if (state.TryGetValue(node, out int seen))
            {
                if (seen == 1)
                {
                    List<string> cycle = path.GetRange(path.IndexOf(node), path.Count - path.IndexOf(node));
                    int smallest = cycle.IndexOf(cycle.Min(StringComparer.Ordinal)!);
                    cycle = [.. cycle.Skip(smallest), .. cycle.Take(smallest)];
                    string text = string.Join(" -> ", cycle.Append(cycle[0]));
                    if (reported.Add(text))
                    {
                        violations.Add($"Reference cycle {text}: assemblies must not reference each other in a loop ({Rule}).");
                    }
                }

                return;
            }

            state[node] = 1;
            path.Add(node);
            if (graph.TryGetValue(node, out SortedSet<string>? targets))
            {
                foreach (string target in targets)
                {
                    Visit(target);
                }
            }

            path.RemoveAt(path.Count - 1);
            state[node] = 2;
        }
    }

    /// <summary>Checks the closure rules of the manifest against the transitive closure of a set of references.</summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="edges">The references.</param>
    /// <returns>One message per forbidden (from, to) pair that is reachable, with the shortest path.</returns>
    public static IReadOnlyList<string> CheckForbiddenPaths(LayeringManifest manifest, IEnumerable<ReferenceEdge> edges)
    {
        SortedDictionary<string, SortedSet<string>> graph = BuildGraph(edges);
        List<string> violations = [];

        foreach (ForbiddenRule rule in manifest.Forbidden)
        {
            string requirements = rule.Requirements.Count == 0 ? string.Empty : " (" + string.Join(", ", rule.Requirements) + ")";
            foreach (string from in rule.From)
            {
                Dictionary<string, string?> parents = new(StringComparer.Ordinal) { [from] = null };
                Queue<string> queue = new();
                queue.Enqueue(from);
                while (queue.TryDequeue(out string? node))
                {
                    if (!graph.TryGetValue(node, out SortedSet<string>? targets))
                    {
                        continue;
                    }

                    foreach (string target in targets)
                    {
                        if (parents.TryAdd(target, node))
                        {
                            queue.Enqueue(target);
                        }
                    }
                }

                foreach (string to in rule.To.Order(StringComparer.Ordinal))
                {
                    if (to != from && parents.ContainsKey(to))
                    {
                        List<string> route = [];
                        for (string? at = to; at is not null; at = parents[at])
                        {
                            route.Add(at);
                        }

                        route.Reverse();
                        violations.Add($"{string.Join(" -> ", route)} is a forbidden path (rule '{rule.Name}'{requirements}): {rule.Reason}");
                    }
                }
            }
        }

        return violations;
    }

    /// <summary>Checks that every ProjectReference declared in the manifest exists in the project files (the other direction is <see cref="CheckEdges(LayeringManifest, IEnumerable{ReferenceEdge})"/>).</summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="projectReferences">The project references found in the project files.</param>
    /// <returns>The violations.</returns>
    public static IReadOnlyList<string> CheckDeclaredReferencesPresent(LayeringManifest manifest, IEnumerable<ReferenceEdge> projectReferences)
    {
        HashSet<(string, string)> found = [.. projectReferences.Select(edge => (edge.From, edge.To))];
        List<string> violations = [];
        foreach (AssemblyDefinition assembly in manifest.Assemblies.Values)
        {
            foreach (string reference in assembly.References)
            {
                if (!found.Contains((assembly.Name, reference)))
                {
                    violations.Add($"{assembly.Name} -> {reference} is declared in eng/layering.json but {assembly.Path} has no ProjectReference to it; add the reference or remove it from the manifest ({Rule}).");
                }
            }
        }

        return violations;
    }

    /// <summary>Checks framework references: a project may declare only those its manifest entry lists.</summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="frameworkReferences">The framework references found in the project files, by assembly name.</param>
    /// <returns>The violations.</returns>
    public static IReadOnlyList<string> CheckFrameworkReferences(LayeringManifest manifest, IReadOnlyDictionary<string, IReadOnlyList<string>> frameworkReferences)
    {
        List<string> violations = [];
        foreach ((string assembly, IReadOnlyList<string> frameworks) in frameworkReferences.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (!manifest.Assemblies.TryGetValue(assembly, out AssemblyDefinition? definition))
            {
                continue;
            }

            foreach (string framework in frameworks.Where(framework => !definition.FrameworkReferences.Contains(framework, StringComparer.Ordinal)))
            {
                violations.Add($"{assembly} declares FrameworkReference {framework}, which eng/layering.json does not list for it (spec 02 section 2.1; {Rule}).");
            }
        }

        return violations;
    }

    /// <summary>
    /// Checks a package whose references its own specification names one by one: the project references these projects and these packages, no more and no fewer,
    /// and the compiled assembly uses nothing outside of them but .NET and the PowerSharp packages below them.
    /// </summary>
    /// <param name="project">What the project file declares.</param>
    /// <param name="referencedAssemblies">The names in the AssemblyRef table of the compiled assembly.</param>
    /// <param name="projects">The projects that it must reference.</param>
    /// <param name="packages">The packages that it must reference. Each has one assembly of the same name.</param>
    /// <param name="requirement">The requirement that names them.</param>
    /// <returns>The violations.</returns>
    public static IReadOnlyList<string> CheckExactReferences(
        ProjectFile project, IReadOnlyList<string> referencedAssemblies, IReadOnlyList<string> projects, IReadOnlyList<string> packages, string requirement)
    {
        List<string> violations = [];
        Compare("ProjectReference", [.. project.ProjectReferences, .. project.PowerSharpPackageReferences], projects);
        Compare("PackageReference", project.OtherPackageReferences, packages);
        Compare("FrameworkReference", project.FrameworkReferences, []);
        foreach (string assembly in referencedAssemblies.Where(assembly => !IsPlatform(assembly) && !IsPowerSharp(assembly) && !packages.Contains(assembly, StringComparer.Ordinal)))
        {
            violations.Add($"{project.Name} uses the assembly {assembly}, which {requirement} does not allow.");
        }

        return violations;

        void Compare(string kind, IReadOnlyList<string> actual, IReadOnlyList<string> expected)
        {
            violations.AddRange(actual.Except(expected, StringComparer.Ordinal).Select(name => $"{project.Name} declares {kind} {name}, which {requirement} does not allow."));
            violations.AddRange(expected.Except(actual, StringComparer.Ordinal).Select(name => $"{project.Name} does not declare {kind} {name}, which {requirement} names."));
        }

        static bool IsPlatform(string assembly)
        {
            return assembly.StartsWith("System.", StringComparison.Ordinal) || assembly is "System" or "mscorlib" or "netstandard";
        }

        static bool IsPowerSharp(string assembly)
        {
            return assembly == "PowerSharp" || assembly.StartsWith("PowerSharp.", StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Checks that a compiled assembly that references ASP.NET Core types has the framework reference in its manifest entry
    /// (a reference to a shared-framework assembly is not a project reference, so the edge rule cannot see it).
    /// </summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="edges">The assembly references of the compiled assemblies, including those outside PowerSharp.</param>
    /// <returns>The violations.</returns>
    public static IReadOnlyList<string> CheckSharedFrameworkUse(LayeringManifest manifest, IEnumerable<ReferenceEdge> edges)
    {
        List<string> violations = [];
        foreach (ReferenceEdge edge in edges)
        {
            if (edge.To.StartsWith(AspNetCorePrefix, StringComparison.Ordinal)
                && manifest.Assemblies.TryGetValue(edge.From, out AssemblyDefinition? definition)
                && !definition.FrameworkReferences.Contains(AspNetCoreFramework, StringComparer.Ordinal))
            {
                violations.Add($"{edge.From} -> {edge.To} is not allowed: {edge.From} may not use ASP.NET Core because eng/layering.json lists no {AspNetCoreFramework} framework reference for it [found in {edge.Source}] ({Rule}).");
            }
        }

        return violations;
    }

    private static SortedSet<string> ReachableFrom(LayeringManifest manifest, string start)
    {
        SortedSet<string> seen = new(StringComparer.Ordinal);
        Stack<string> pending = new();
        pending.Push(start);
        while (pending.Count > 0)
        {
            string name = pending.Pop();
            if (!manifest.Assemblies.TryGetValue(name, out AssemblyDefinition? definition))
            {
                continue;
            }

            foreach (string reference in definition.References)
            {
                if (seen.Add(reference))
                {
                    pending.Push(reference);
                }
            }
        }

        return seen;
    }

    private static List<string> CheckEdges(LayeringManifest manifest, IEnumerable<ReferenceEdge> edges, bool requireDeclared, bool transitive = false)
    {
        SortedSet<string> violations = new(StringComparer.Ordinal);
        foreach (ReferenceEdge edge in edges)
        {
            if (!manifest.Assemblies.TryGetValue(edge.From, out AssemblyDefinition? from))
            {
                violations.Add($"{edge.From} -> {edge.To}: {edge.From} is not an assembly of eng/layering.json; add it with its layer and references [found in {edge.Source}] ({Rule}).");
                continue;
            }

            if (!manifest.Assemblies.ContainsKey(edge.To))
            {
                violations.Add($"{edge.From} -> {edge.To}: {edge.To} is not an assembly of eng/layering.json; add it with its layer and references [found in {edge.Source}] ({Rule}).");
                continue;
            }

            string fromLayer = from.Layer;
            string toLayer = manifest.LayerOf(edge.To)!;
            int? fromRank = manifest.RankOf(edge.From);
            int? toRank = manifest.RankOf(edge.To);
            List<string> reasons = [];

            if (requireDeclared && !(transitive ? ReachableFrom(manifest, edge.From).Contains(edge.To) : from.References.Contains(edge.To, StringComparer.Ordinal)))
            {
                reasons.Add($"{edge.To} is not in the reference list of {edge.From} in eng/layering.json (spec 01 section 3)");
            }

            if (fromLayer == LayeringManifest.BuildLayer)
            {
                reasons.Add($"{edge.From} is a build assembly and may reference no PowerSharp assembly");
            }
            else if (toLayer == LayeringManifest.BuildLayer)
            {
                reasons.Add($"{edge.To} is a build assembly and may not be referenced");
            }
            else if (toLayer == LayeringManifest.MetaLayer)
            {
                reasons.Add($"{edge.To} is the meta-package and may not be referenced");
            }
            else if (fromRank is { } fromValue && toRank is { } toValue && toValue > fromValue)
            {
                reasons.Add($"layer rank rule: {fromLayer} (rank {fromValue.ToString(CultureInfo.InvariantCulture)}) may reference only its own or a lower layer, but {toLayer} has rank {toValue.ToString(CultureInfo.InvariantCulture)}");
            }

            if (reasons.Count > 0)
            {
                violations.Add($"{edge.From} -> {edge.To} is not allowed ({edge.From} is {fromLayer}, {edge.To} is {toLayer}): {string.Join("; ", reasons)} [found in {edge.Source}] ({Rule}).");
            }
        }

        return [.. violations];
    }

    private static SortedDictionary<string, SortedSet<string>> BuildGraph(IEnumerable<ReferenceEdge> edges)
    {
        SortedDictionary<string, SortedSet<string>> graph = new(StringComparer.Ordinal);
        foreach (ReferenceEdge edge in edges)
        {
            if (!graph.TryGetValue(edge.From, out SortedSet<string>? targets))
            {
                targets = new SortedSet<string>(StringComparer.Ordinal);
                graph.Add(edge.From, targets);
            }

            targets.Add(edge.To);
        }

        return graph;
    }
}
