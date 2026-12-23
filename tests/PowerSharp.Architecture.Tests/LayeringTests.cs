// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// The layering rules of spec 01 section 3 checked against this repository: eng/layering.json, the project files
/// under src/ and the AssemblyRef tables of the compiled assemblies (T01.02.01, IR-ARC-002).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-ARC-002")]
[Requirement("TR-ARC-001")]
public sealed class LayeringTests
{
    private static readonly Lazy<LayeringManifest> s_manifest = new(RepositoryReader.ReadManifest);
    private static readonly Lazy<IReadOnlyList<ProjectFile>> s_projects = new(RepositoryReader.ReadSourceProjects);
    private static readonly Lazy<IReadOnlyList<CompiledAssembly>> s_compiled = new(RepositoryReader.ReadCompiledAssemblies);

    [TestMethod]
    public void Manifest_Repository_IsConsistent()
    {
        IReadOnlyList<string> violations = LayeringChecker.CheckManifest(s_manifest.Value);

        AssertNone(violations);
    }

    [TestMethod]
    public void Manifest_Repository_ListsEveryProjectUnderSrcAndNothingElse()
    {
        LayeringManifest manifest = s_manifest.Value;
        List<string> violations = [];

        foreach (ProjectFile project in s_projects.Value)
        {
            if (!manifest.Assemblies.TryGetValue(project.Name, out AssemblyDefinition? definition))
            {
                violations.Add($"{project.RelativePath} is not an assembly of eng/layering.json; add it with its layer and references (IR-ARC-002).");
            }
            else if (definition.Path != project.RelativePath)
            {
                violations.Add($"eng/layering.json gives {project.Name} the path {definition.Path}, but the project file is {project.RelativePath}.");
            }
        }

        foreach (AssemblyDefinition assembly in manifest.Assemblies.Values.Where(assembly => !s_projects.Value.Any(project => project.RelativePath == assembly.Path)))
        {
            violations.Add($"eng/layering.json lists {assembly.Name} at {assembly.Path}, but no such project file exists under src/.");
        }

        AssertNone(violations);
    }

    [TestMethod]
    public void ProjectReferences_Repository_MatchTheManifestExactly()
    {
        LayeringManifest manifest = s_manifest.Value;
        List<string> violations = [];

        violations.AddRange(LayeringChecker.CheckEdges(manifest, RepositoryReader.ProjectEdges(s_projects.Value)));
        violations.AddRange(LayeringChecker.CheckDeclaredReferencesPresent(manifest, RepositoryReader.ProjectReferenceEdges(s_projects.Value)));

        AssertNone(violations);
    }

    [TestMethod]
    public void FrameworkReferences_Repository_AreListedInTheManifest()
    {
        var frameworks = s_projects.Value.ToDictionary(project => project.Name, project => project.FrameworkReferences, StringComparer.Ordinal);

        IReadOnlyList<string> violations = LayeringChecker.CheckFrameworkReferences(s_manifest.Value, frameworks);

        AssertNone(violations);
    }

    [TestMethod]
    public void CompiledAssemblies_Repository_CoverEveryAssemblyOfTheManifest()
    {
        LayeringManifest manifest = s_manifest.Value;
        HashSet<string> compiled = [.. s_compiled.Value.Select(assembly => assembly.Name)];
        List<string> violations = [];

        violations.AddRange(manifest.Assemblies.Keys
            .Where(name => !compiled.Contains(name))
            .Select(name => $"No compiled assembly named {name} was found; the test project builds every project under src/ and each must produce the assembly of its manifest entry."));
        violations.AddRange(compiled
            .Where(name => !manifest.Assemblies.ContainsKey(name))
            .Select(name => $"The compiled assembly {name} is not an assembly of eng/layering.json."));

        AssertNone(violations);
    }

    [TestMethod]
    public void AssemblyRefs_Repository_AreAllowedByTheManifest()
    {
        LayeringManifest manifest = s_manifest.Value;
        List<string> violations = [];

        violations.AddRange(LayeringChecker.CheckCompiledEdges(manifest, RepositoryReader.CompiledEdges(s_compiled.Value, manifest)));
        violations.AddRange(LayeringChecker.CheckSharedFrameworkUse(manifest, RepositoryReader.AllCompiledEdges(s_compiled.Value)));

        AssertNone(violations);
    }

    [TestMethod]
    public void ReferenceGraph_Repository_HasNoCycle()
    {
        LayeringManifest manifest = s_manifest.Value;

        IReadOnlyList<string> violations = LayeringChecker.CheckCycles(ActualEdges(manifest));

        AssertNone(violations);
    }

    [TestMethod]
    public void ReferenceGraph_Repository_HasNoForbiddenPath()
    {
        LayeringManifest manifest = s_manifest.Value;

        IReadOnlyList<string> violations = LayeringChecker.CheckForbiddenPaths(manifest, ActualEdges(manifest));

        AssertNone(violations);
    }

    [TestMethod]
    [Requirement("FR-AGT-001")]
    public void AgentHost_Repository_ReferencesExactlyWhatItsSpecificationNames()
    {
        ProjectFile project = s_projects.Value.Single(project => project.Name == "PowerSharp.Agents");
        CompiledAssembly assembly = s_compiled.Value.Single(assembly => assembly.Name == "PowerSharp.Agents");

        IReadOnlyList<string> violations = LayeringChecker.CheckExactReferences(
            project, assembly.ReferencedAssemblies, ["PowerSharp.Ai", "PowerSharp.Conversion"], ["Microsoft.Extensions.AI.Abstractions"], "FR-AGT-001");

        AssertNone(violations);
    }

    private static IEnumerable<ReferenceEdge> ActualEdges(LayeringManifest manifest)
    {
        return RepositoryReader.ProjectEdges(s_projects.Value).Concat(RepositoryReader.CompiledEdges(s_compiled.Value, manifest));
    }

    private static void AssertNone(IReadOnlyList<string> violations)
    {
        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }
}
