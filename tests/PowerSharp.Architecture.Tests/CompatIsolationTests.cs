// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// The compatibility facade and the migration analyzers stand alone (FR-CMP-043, T37.07.03): no PowerSharp package references them except the
/// facade itself, and neither is part of <c>PowerSharp.All</c>. The check is a pure function of the references of the project files, of the
/// compiled assemblies and of eng/layering.json; the fixtures below show that it catches a violation.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CMP-043")]
public sealed class CompatIsolationTests
{
    private const string CompatPrefix = "PowerSharp.Compat.";
    private const string Analyzers = "PowerSharp.Migration.Analyzers";

    private static bool IsFacade(string assembly)
    {
        return assembly.StartsWith(CompatPrefix, StringComparison.Ordinal);
    }

    private static List<string> Check(IEnumerable<ReferenceEdge> edges)
    {
        return
        [
            .. edges
                .Where(static edge => (IsFacade(edge.To) || edge.To == Analyzers) && !IsFacade(edge.From))
                .Select(static edge => $"{edge.From} -> {edge.To} ({edge.Source}): only the compatibility facade may reference the facade or the analyzers (FR-CMP-043)."),
        ];
    }

    private static IEnumerable<ReferenceEdge> ProjectEdges(ProjectFile project)
    {
        return project.ProjectReferences.Concat(project.PowerSharpPackageReferences).Select(reference => new ReferenceEdge(project.Name, reference, project.RelativePath));
    }

    private static void AssertNone(List<string> violations)
    {
        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void References_OfTheSourceProjects_ReachNeitherTheFacadeNorTheAnalyzers()
    {
        IReadOnlyList<ProjectFile> projects = RepositoryReader.ReadSourceProjects();

        Assert.IsTrue(projects.Any(static project => project.Name == Analyzers), "The analyzers project is gone; the check needs its new name.");
        AssertNone(Check(projects.SelectMany(ProjectEdges)));
    }

    [TestMethod]
    public void References_OfTheCompiledAssembliesAndTheManifest_ReachNeitherTheFacadeNorTheAnalyzers()
    {
        IEnumerable<ReferenceEdge> compiled = RepositoryReader.ReadCompiledAssemblies()
            .SelectMany(static assembly => assembly.ReferencedAssemblies.Select(reference => new ReferenceEdge(assembly.Name, reference, "AssemblyRef")));
        IEnumerable<ReferenceEdge> declared = RepositoryReader.ReadManifest().Assemblies.Values
            .SelectMany(static assembly => assembly.References.Select(reference => new ReferenceEdge(assembly.Name, reference, "eng/layering.json")));

        AssertNone(Check(compiled.Concat(declared)));
    }

    [TestMethod]
    public void MetaPackage_Closure_HoldsNeitherTheFacadeNorTheAnalyzers()
    {
        var projects = RepositoryReader.ReadSourceProjects().ToDictionary(static project => project.Name, StringComparer.Ordinal);
        HashSet<string> closure = new(StringComparer.Ordinal);
        Queue<string> open = new(["PowerSharp.All"]);
        while (open.TryDequeue(out string? name))
        {
            foreach (ReferenceEdge edge in ProjectEdges(projects[name]))
            {
                if (closure.Add(edge.To) && projects.ContainsKey(edge.To))
                {
                    open.Enqueue(edge.To);
                }
            }
        }

        Assert.Contains("PowerSharp", closure);
        Assert.DoesNotContain(Analyzers, closure);
        Assert.IsFalse(closure.Any(IsFacade), string.Join(", ", closure));
    }

    [TestMethod]
    [DataRow("PowerSharp.Conversion", Analyzers)]
    [DataRow("PowerSharp.All", Analyzers)]
    [DataRow("PowerSharp.All", CompatPrefix + "Fixture")]
    [DataRow("PowerSharp", CompatPrefix + "Fixture")]
    public void Check_AnotherPackageThatReferencesThem_Fails(string from, string to)
    {
        ProjectFile project = RepositoryReader.ParseProject($"src/{from}/{from}.csproj", $"<Project><ItemGroup><PackageReference Include=\"{to}\" /></ItemGroup></Project>");

        List<string> violations = Check(ProjectEdges(project));

        Assert.HasCount(1, violations);
        StringAssert.Contains(violations[0], from + " -> " + to, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Check_TheFacadeItself_MayReferenceBoth()
    {
        ReferenceEdge[] edges =
        [
            new(CompatPrefix + "Fixture", Analyzers, "fixture"),
            new(CompatPrefix + "Fixture", CompatPrefix + "Other", "fixture"),
        ];

        AssertNone(Check(edges));
    }
}
