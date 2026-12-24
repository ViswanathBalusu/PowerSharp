// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Reflection.Emit;
using System.Text.Json.Nodes;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// Negative tests of the layering rules on synthetic graphs and manifests: each rule must fail, with a message that
/// names the offending edge and the rule, when it is broken (T01.02.01, IR-ARC-002).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-ARC-002")]
[Requirement("TR-ARC-001")]
public sealed class LayeringRulesTests
{
    private static readonly string[] s_expectedProjectReferences = ["PowerSharp.Primitives", "PowerSharp.Graphics"];
    private static readonly string[] s_expectedPackageReferences = ["PowerSharp.Text"];
    private static readonly string[] s_expectedFrameworkReferences = ["Microsoft.AspNetCore.App"];

    [TestMethod]
    public void CheckManifest_ConsistentManifest_ReportsNothing()
    {
        LayeringManifest manifest = Manifest();

        IReadOnlyList<string> violations = LayeringChecker.CheckManifest(manifest);

        Assert.IsEmpty(violations, Join(violations));
    }

    [TestMethod]
    public void CheckManifest_DeclaredReferenceToHigherLayer_NamesEdgeAndBothLayers()
    {
        LayeringManifest manifest = Manifest(("Low", Asm("L0", "High")));

        IReadOnlyList<string> violations = LayeringChecker.CheckManifest(manifest);

        AssertContains(violations, "Low -> High is not allowed (Low is L0, High is L2)");
        AssertContains(violations, "layer rank rule");
    }

    [TestMethod]
    public void CheckManifest_DeclaredCycleInOneLayer_NamesTheCycle()
    {
        LayeringManifest manifest = Manifest(("Mid", Asm("L1", "Low", "Peer")), ("Peer", Asm("L1", "Mid")));

        IReadOnlyList<string> violations = LayeringChecker.CheckManifest(manifest);

        AssertContains(violations, "Reference cycle Mid -> Peer -> Mid");
    }

    [TestMethod]
    public void CheckManifest_ForbiddenTransitivePath_NamesThePathAndTheRule()
    {
        LayeringManifest manifest = Manifest(
            [Forbid("high-without-low", from: "High", to: "Low")],
            ("High", Asm("L2", "Mid")));

        IReadOnlyList<string> violations = LayeringChecker.CheckManifest(manifest);

        AssertContains(violations, "High -> Mid -> Low is a forbidden path (rule 'high-without-low'");
        AssertContains(violations, "High must not reach Low");
    }

    [TestMethod]
    public void CheckManifest_ReferenceToUnknownAssembly_IsReported()
    {
        LayeringManifest manifest = Manifest(("Mid", Asm("L1", "Low", "Ghost")));

        IReadOnlyList<string> violations = LayeringChecker.CheckManifest(manifest);

        AssertContains(violations, "Mid -> Ghost: Ghost is not an assembly of eng/layering.json");
    }

    [TestMethod]
    public void CheckManifest_BuildAssemblyWithReference_IsReported()
    {
        LayeringManifest manifest = Manifest(("Gen", Asm("build", "Low")));

        IReadOnlyList<string> violations = LayeringChecker.CheckManifest(manifest);

        AssertContains(violations, "Gen -> Low is not allowed (Gen is build, Low is L0)");
    }

    [TestMethod]
    public void CheckEdges_ReferenceMissingFromTheDeclaredList_NamesEdgeSourceAndList()
    {
        LayeringManifest manifest = Manifest();
        ReferenceEdge[] edges = [new("High", "Peer", "the AssemblyRef table of High.dll")];

        IReadOnlyList<string> violations = LayeringChecker.CheckEdges(manifest, edges);

        AssertContains(violations, "High -> Peer is not allowed (High is L2, Peer is L1)");
        AssertContains(violations, "Peer is not in the reference list of High");
        AssertContains(violations, "the AssemblyRef table of High.dll");
    }

    [TestMethod]
    public void CheckEdges_UndeclaredReferenceToHigherLayer_ReportsRankAndListReasons()
    {
        LayeringManifest manifest = Manifest();
        ReferenceEdge[] edges = [new("Mid", "High", "src/Mid/Mid.csproj (ProjectReference)")];

        IReadOnlyList<string> violations = LayeringChecker.CheckEdges(manifest, edges);

        Assert.HasCount(1, violations);
        AssertContains(violations, "Mid -> High is not allowed (Mid is L1, High is L2)");
        AssertContains(violations, "layer rank rule");
        AssertContains(violations, "not in the reference list");
    }

    [TestMethod]
    public void CheckEdges_DeclaredReferenceInTheSameLayer_IsAllowed()
    {
        LayeringManifest manifest = Manifest(("Peer", Asm("L1", "Mid")));
        ReferenceEdge[] edges = [new("Peer", "Mid", "test")];

        IReadOnlyList<string> violations = LayeringChecker.CheckEdges(manifest, edges);

        Assert.IsEmpty(violations, Join(violations));
    }

    [TestMethod]
    public void CheckEdges_ReferenceToBuildAssembly_IsReportedEvenWhenListed()
    {
        LayeringManifest manifest = Manifest(("High", Asm("L2", "Mid", "Gen")));
        ReferenceEdge[] edges = [new("High", "Gen", "test")];

        IReadOnlyList<string> violations = LayeringChecker.CheckEdges(manifest, edges);

        AssertContains(violations, "High -> Gen is not allowed (High is L2, Gen is build)");
        AssertContains(violations, "Gen is a build assembly and may not be referenced");
    }

    [TestMethod]
    public void CheckEdges_LibraryThatReferencesTheAgentServer_IsReported()
    {
        // The application stands on the libraries and not the other way round (T41.08.01). It is not in the manifest, so no library can have it in its list.
        ReferenceEdge[] edges = [new("PowerSharp.Agents", "PowerSharp.AgentServer", "test")];

        IReadOnlyList<string> violations = LayeringChecker.CheckEdges(RepositoryReader.ReadManifest(), edges);

        AssertContains(violations, "PowerSharp.Agents -> PowerSharp.AgentServer: PowerSharp.AgentServer is not an assembly of eng/layering.json");
    }

    [TestMethod]
    public void CheckEdges_ReferenceToMetaPackage_IsReported()
    {
        LayeringManifest manifest = Manifest(("High", Asm("L2", "Mid", "Everything")));
        ReferenceEdge[] edges = [new("High", "Everything", "test")];

        IReadOnlyList<string> violations = LayeringChecker.CheckEdges(manifest, edges);

        AssertContains(violations, "Everything is the meta-package and may not be referenced");
    }

    [TestMethod]
    public void CheckEdges_AssemblyOutsideTheManifest_IsReported()
    {
        LayeringManifest manifest = Manifest();
        ReferenceEdge[] edges = [new("High", "Stranger", "test"), new("Stranger2", "Low", "test")];

        IReadOnlyList<string> violations = LayeringChecker.CheckEdges(manifest, edges);

        AssertContains(violations, "High -> Stranger: Stranger is not an assembly of eng/layering.json");
        AssertContains(violations, "Stranger2 -> Low: Stranger2 is not an assembly of eng/layering.json");
    }

    [TestMethod]
    public void CheckCycles_ThreeAssembliesInALoop_NamesTheLoopOnce()
    {
        ReferenceEdge[] edges = [new("C", "A", "t"), new("A", "B", "t"), new("B", "C", "t"), new("A", "D", "t")];

        IReadOnlyList<string> violations = LayeringChecker.CheckCycles(edges);

        Assert.HasCount(1, violations);
        AssertContains(violations, "Reference cycle A -> B -> C -> A");
    }

    [TestMethod]
    public void CheckCycles_AssemblyThatReferencesItself_IsACycle()
    {
        ReferenceEdge[] edges = [new("A", "A", "t")];

        IReadOnlyList<string> violations = LayeringChecker.CheckCycles(edges);

        AssertContains(violations, "Reference cycle A -> A");
    }

    [TestMethod]
    public void CheckCycles_DiamondWithoutLoop_ReportsNothing()
    {
        ReferenceEdge[] edges = [new("A", "B", "t"), new("A", "C", "t"), new("B", "D", "t"), new("C", "D", "t")];

        IReadOnlyList<string> violations = LayeringChecker.CheckCycles(edges);

        Assert.IsEmpty(violations, Join(violations));
    }

    [TestMethod]
    public void CheckForbiddenPaths_PathThroughAnUndeclaredReference_IsFound()
    {
        LayeringManifest manifest = Manifest([Forbid("high-without-low", from: "High", to: "Low")]);
        ReferenceEdge[] edges = [new("High", "Peer", "t"), new("Peer", "Mid", "t"), new("Mid", "Low", "t")];

        IReadOnlyList<string> violations = LayeringChecker.CheckForbiddenPaths(manifest, edges);

        Assert.HasCount(1, violations);
        AssertContains(violations, "High -> Peer -> Mid -> Low is a forbidden path (rule 'high-without-low'");
    }

    [TestMethod]
    public void CheckForbiddenPaths_NoPath_ReportsNothing()
    {
        LayeringManifest manifest = Manifest([Forbid("low-without-high", from: "Low", to: "High")]);
        ReferenceEdge[] edges = [new("High", "Mid", "t"), new("Mid", "Low", "t")];

        IReadOnlyList<string> violations = LayeringChecker.CheckForbiddenPaths(manifest, edges);

        Assert.IsEmpty(violations, Join(violations));
    }

    [TestMethod]
    public void CheckDeclaredReferencesPresent_ProjectWithoutTheDeclaredReference_NamesTheProject()
    {
        LayeringManifest manifest = Manifest();
        ReferenceEdge[] edges =
        [
            new("Mid", "Low", "t"),
            new("Peer", "Low", "t"),
            new("High", "Mid", "t"),
            new("Everything", "Low", "t"),
            new("Everything", "Mid", "t"),
            new("Everything", "High", "t"),
        ];

        IReadOnlyList<string> violations = LayeringChecker.CheckDeclaredReferencesPresent(manifest, edges);

        AssertContains(violations, "High -> Low is declared in eng/layering.json but src/High/High.csproj has no ProjectReference to it");
        Assert.HasCount(1, violations);
    }

    [TestMethod]
    public void CheckFrameworkReferences_FrameworkMissingFromTheManifest_IsReported()
    {
        LayeringManifest manifest = Manifest();
        Dictionary<string, IReadOnlyList<string>> frameworks = new() { ["High"] = ["Microsoft.AspNetCore.App"] };

        IReadOnlyList<string> violations = LayeringChecker.CheckFrameworkReferences(manifest, frameworks);

        AssertContains(violations, "High declares FrameworkReference Microsoft.AspNetCore.App");
    }

    [TestMethod]
    public void CheckFrameworkReferences_FrameworkListedInTheManifest_ReportsNothing()
    {
        LayeringManifest manifest = Manifest(("High", Asm("L2", ["Mid", "Low"], ["Microsoft.AspNetCore.App"])));
        Dictionary<string, IReadOnlyList<string>> frameworks = new() { ["High"] = ["Microsoft.AspNetCore.App"] };

        IReadOnlyList<string> violations = LayeringChecker.CheckFrameworkReferences(manifest, frameworks);

        Assert.IsEmpty(violations, Join(violations));
    }

    [TestMethod]
    [Requirement("FR-AGT-001")]
    public void CheckExactReferences_ExactlyTheNamedOnes_ReportsNothing()
    {
        ProjectFile project = new("Host", "src/Host/Host.csproj", ["Ai", "Conversion"], [], [], ["Chat.Abstractions"]);

        Assert.IsEmpty(LayeringChecker.CheckExactReferences(
            project, ["System.Runtime", "PowerSharp", "PowerSharp.Primitives", "Chat.Abstractions"], ["Ai", "Conversion"], ["Chat.Abstractions"], "FR-X-001"));
    }

    [TestMethod]
    [Requirement("FR-AGT-001")]
    public void CheckExactReferences_AnyOther_IsReported()
    {
        ProjectFile project = new("Host", "src/Host/Host.csproj", ["Ai", "Web"], ["PowerSharp.Mcp"], ["Microsoft.AspNetCore.App"], ["Chat.Client"]);

        IReadOnlyList<string> violations = LayeringChecker.CheckExactReferences(
            project, ["System.Runtime", "Chat.Client", "Microsoft.AspNetCore.Http.Abstractions"], ["Ai", "Conversion"], ["Chat.Abstractions"], "FR-X-001");

        Assert.HasCount(8, violations, Join(violations));
        AssertContains(violations, "Host declares ProjectReference Web, which FR-X-001 does not allow.");
        AssertContains(violations, "Host declares ProjectReference PowerSharp.Mcp, which FR-X-001 does not allow.");
        AssertContains(violations, "Host does not declare ProjectReference Conversion, which FR-X-001 names.");
        AssertContains(violations, "Host declares PackageReference Chat.Client, which FR-X-001 does not allow.");
        AssertContains(violations, "Host does not declare PackageReference Chat.Abstractions, which FR-X-001 names.");
        AssertContains(violations, "Host declares FrameworkReference Microsoft.AspNetCore.App, which FR-X-001 does not allow.");
        AssertContains(violations, "Host uses the assembly Chat.Client, which FR-X-001 does not allow.");
        AssertContains(violations, "Host uses the assembly Microsoft.AspNetCore.Http.Abstractions, which FR-X-001 does not allow.");
    }

    [TestMethod]
    public void CheckSharedFrameworkUse_AspNetCoreWithoutFrameworkReference_IsReported()
    {
        LayeringManifest manifest = Manifest();
        ReferenceEdge[] edges = [new("High", "Microsoft.AspNetCore.Http.Abstractions", "the AssemblyRef table of High.dll"), new("High", "System.Runtime", "t")];

        IReadOnlyList<string> violations = LayeringChecker.CheckSharedFrameworkUse(manifest, edges);

        Assert.HasCount(1, violations);
        AssertContains(violations, "High -> Microsoft.AspNetCore.Http.Abstractions is not allowed");
    }

    [TestMethod]
    public void ReadAssembly_AssemblyThatUsesATypeOfAnotherAssembly_ListsTheAssemblyRef()
    {
        using MemoryStream image = EmitAssemblyWithFieldOf(typeof(RequirementAttribute), "PowerSharp.Synthetic");

        CompiledAssembly assembly = RepositoryReader.ReadAssembly(image, "PowerSharp.Synthetic.dll");

        Assert.AreEqual("PowerSharp.Synthetic", assembly.Name);
        CollectionAssert.Contains(assembly.ReferencedAssemblies.ToList(), "PowerSharp.TestUtilities");
    }

    [TestMethod]
    public void CompiledEdges_AssemblyThatReferencesAHigherLayerWithoutAProjectReference_IsReported()
    {
        // The reference exists only in the compiled image, as it would for a reference added by a hint path, a package or a generator.
        LayeringManifest manifest = Manifest(("PowerSharp.Synthetic", Asm("L0")), ("PowerSharp.TestUtilities", Asm("L1")));
        using MemoryStream image = EmitAssemblyWithFieldOf(typeof(RequirementAttribute), "PowerSharp.Synthetic");
        CompiledAssembly assembly = RepositoryReader.ReadAssembly(image, "PowerSharp.Synthetic.dll");

        IReadOnlyList<string> violations = LayeringChecker.CheckEdges(manifest, RepositoryReader.CompiledEdges([assembly], manifest));

        Assert.HasCount(1, violations);
        AssertContains(violations, "PowerSharp.Synthetic -> PowerSharp.TestUtilities is not allowed (PowerSharp.Synthetic is L0, PowerSharp.TestUtilities is L1)");
        AssertContains(violations, "the AssemblyRef table of PowerSharp.Synthetic.dll");
    }

    [TestMethod]
    public void ProjectReferences_RealManifestThatForbidsAnExistingReference_NamesTheEdge()
    {
        // A fixture made from the real manifest: PowerSharp.Packaging no longer lists PowerSharp.Primitives, which its project file references.
        JsonNode root = JsonNode.Parse(File.ReadAllText(Path.Combine(RepositoryReader.Root, "eng", "layering.json")))!;
        JsonArray references = root["assemblies"]!["PowerSharp.Packaging"]!["references"]!.AsArray();
        references.Clear();
        var manifest = LayeringManifest.Parse(root.ToJsonString());

        IReadOnlyList<string> violations = LayeringChecker.CheckEdges(manifest, RepositoryReader.ProjectEdges(RepositoryReader.ReadSourceProjects()));

        AssertContains(violations, "PowerSharp.Packaging -> PowerSharp.Primitives is not allowed (PowerSharp.Packaging is L1, PowerSharp.Primitives is L0)");
        AssertContains(violations, "src/PowerSharp.Packaging/PowerSharp.Packaging.csproj (ProjectReference)");
    }

    [TestMethod]
    public void ParseProject_ProjectFile_ReadsReferencesWhateverTheSeparator()
    {
        const string Xml = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <ProjectReference Include="..\PowerSharp.Primitives\PowerSharp.Primitives.csproj" />
                <ProjectReference Include="../PowerSharp.Graphics/PowerSharp.Graphics.csproj" Condition="'$(X)' == ''" />
                <PackageReference Include="PowerSharp.Text" />
                <PackageReference Include="Microsoft.Extensions.Logging" />
                <FrameworkReference Include="Microsoft.AspNetCore.App" />
              </ItemGroup>
            </Project>
            """;

        ProjectFile project = RepositoryReader.ParseProject("src/PowerSharp.X/PowerSharp.X.csproj", Xml);

        Assert.AreEqual("PowerSharp.X", project.Name);
        CollectionAssert.AreEqual(s_expectedProjectReferences, project.ProjectReferences.ToArray());
        CollectionAssert.AreEqual(s_expectedPackageReferences, project.PowerSharpPackageReferences.ToArray());
        CollectionAssert.AreEqual(s_expectedFrameworkReferences, project.FrameworkReferences.ToArray());
    }

    [TestMethod]
    public void Parse_ManifestWithoutAMember_NamesTheMember()
    {
        const string Json = """{ "layers": { "L0": { "rank": 0 } }, "assemblies": { "A": { "layer": "L0", "kind": "library", "path": "a" } } }""";

        InvalidDataException exception = Assert.Throws<InvalidDataException>(() => LayeringManifest.Parse(Json));

        StringAssert.Contains(exception.Message, "'references'");
        StringAssert.Contains(exception.Message, "assembly A");
    }

    private static MemoryStream EmitAssemblyWithFieldOf(Type fieldType, string assemblyName)
    {
        PersistedAssemblyBuilder builder = new(new AssemblyName(assemblyName), typeof(object).Assembly);
        ModuleBuilder module = builder.DefineDynamicModule(assemblyName);
        TypeBuilder type = module.DefineType(assemblyName + ".Probe", TypeAttributes.Public | TypeAttributes.Class);
        type.DefineField("Used", fieldType, FieldAttributes.Public);
        type.CreateType();

        MemoryStream image = new();
        builder.Save(image);
        image.Position = 0;
        return image;
    }

    /// <summary>
    /// A manifest with the layers L0, L1, L2, build and meta and the assemblies Low (L0), Mid (L1, to Low), Peer (L1, to
    /// Low), High (L2, to Mid and Low), Gen (build) and Everything (meta). <paramref name="overrides"/> replace or add assemblies.
    /// </summary>
    private static LayeringManifest Manifest(params (string Name, JsonObject Definition)[] overrides)
    {
        return Manifest(null, overrides);
    }

    private static LayeringManifest Manifest(JsonObject[]? forbidden, params (string Name, JsonObject Definition)[] overrides)
    {
        JsonObject assemblies = new()
        {
            ["Low"] = Asm("L0"),
            ["Mid"] = Asm("L1", "Low"),
            ["Peer"] = Asm("L1", "Low"),
            ["High"] = Asm("L2", "Mid", "Low"),
            ["Gen"] = Asm("build"),
            ["Everything"] = Asm("meta", "Low", "Mid", "High"),
        };
        foreach ((string name, JsonObject definition) in overrides)
        {
            assemblies[name] = definition;
        }

        foreach ((string name, JsonNode? definition) in assemblies.ToList())
        {
            definition!["path"] = $"src/{name}/{name}.csproj";
        }

        JsonObject root = new()
        {
            ["layers"] = new JsonObject
            {
                ["L0"] = new JsonObject { ["rank"] = 0 },
                ["L1"] = new JsonObject { ["rank"] = 1 },
                ["L2"] = new JsonObject { ["rank"] = 2 },
                ["build"] = new JsonObject { ["rank"] = null },
                ["meta"] = new JsonObject { ["rank"] = null },
            },
            ["assemblies"] = assemblies,
            ["forbidden"] = new JsonArray([.. (forbidden ?? []).Select(rule => (JsonNode?)rule)]),
        };
        return LayeringManifest.Parse(root.ToJsonString());
    }

    private static JsonObject Asm(string layer, params string[] references)
    {
        return Asm(layer, references, []);
    }

    private static JsonObject Asm(string layer, string[] references, string[] frameworks)
    {
        return new JsonObject
        {
            ["layer"] = layer,
            ["kind"] = "library",
            ["path"] = "src/" + layer + "/x.csproj",
            ["references"] = new JsonArray([.. references.Select(name => (JsonNode?)JsonValue.Create(name))]),
            ["frameworkReferences"] = new JsonArray([.. frameworks.Select(name => (JsonNode?)JsonValue.Create(name))]),
        };
    }

    private static JsonObject Forbid(string rule, string from, string to)
    {
        return new JsonObject
        {
            ["rule"] = rule,
            ["from"] = new JsonArray(JsonValue.Create(from)),
            ["to"] = new JsonArray(JsonValue.Create(to)),
            ["reason"] = $"{from} must not reach {to}.",
            ["requirements"] = new JsonArray(JsonValue.Create("IR-ARC-002")),
        };
    }

    private static void AssertContains(IReadOnlyList<string> violations, string expected)
    {
        Assert.IsTrue(violations.Any(violation => violation.Contains(expected, StringComparison.Ordinal)), $"No violation contains '{expected}'. Violations:{Environment.NewLine}{Join(violations)}");
    }

    private static string Join(IReadOnlyList<string> violations)
    {
        return Environment.NewLine + string.Join(Environment.NewLine, violations);
    }
}
