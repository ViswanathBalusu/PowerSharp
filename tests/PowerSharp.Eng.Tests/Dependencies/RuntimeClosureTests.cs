// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Dependencies;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Dependencies;

/// <summary>
/// T02.02.02 (FR-PLT-005, TR-PLT-001): the runtime closure of a project read from <c>project.assets.json</c>. The assets
/// files are generated in the format restore writes (see <see cref="AssetsFixture"/>).
/// </summary>
[TestClass]
public sealed class RuntimeClosureTests
{
    private static RuntimeClosure Read(AssetsFixture fixture)
    {
        return AssetsFileReader.Parse(fixture.ToJson(), "fixture");
    }

    private static string[] Names(RuntimeClosure closure)
    {
        return [.. closure.Items.Select(static item => item.Display)];
    }

    [TestMethod]
    public void DirectPackage_IsInTheClosureWithTheProjectAsChain()
    {
        AssetsFixture fixture = new AssetsFixture("PowerSharp.Primitives")
            .Package("System.IO.Hashing", "11.0.1")
            .Direct("System.IO.Hashing");

        RuntimeClosure closure = Read(fixture);

        Assert.AreEqual("PowerSharp.Primitives", closure.ProjectName);
        ClosureItem item = Assert.ContainsSingle(closure.Items);
        Assert.AreEqual("System.IO.Hashing", item.Name);
        Assert.AreEqual("11.0.1", item.Version);
        Assert.AreEqual(ClosureItemKind.Package, item.Kind);
        Expect.Sequence(item.Chain.ToArray(), "PowerSharp.Primitives", "System.IO.Hashing 11.0.1");
        Assert.AreEqual("PowerSharp.Primitives → System.IO.Hashing 11.0.1", item.ChainText);
    }

    [TestMethod]
    public void TransitivePackage_RecordsTheChainThroughItsParents()
    {
        AssetsFixture fixture = new AssetsFixture("PowerSharp.Ai")
            .Package("Microsoft.Extensions.AI.Abstractions", "11.1.0", ["Contoso.Middle"])
            .Package("Contoso.Middle", "2.0.0", ["Contoso.Leaf"])
            .Package("Contoso.Leaf", "3.0.0")
            .Direct("Microsoft.Extensions.AI.Abstractions");

        RuntimeClosure closure = Read(fixture);

        Expect.Sequence(Names(closure), "Contoso.Leaf 3.0.0", "Contoso.Middle 2.0.0", "Microsoft.Extensions.AI.Abstractions 11.1.0");
        Assert.AreEqual("PowerSharp.Ai → Microsoft.Extensions.AI.Abstractions 11.1.0 → Contoso.Middle 2.0.0 → Contoso.Leaf 3.0.0", closure.Find("Contoso.Leaf")!.ChainText);
    }

    [TestMethod]
    public void PrivateAnalyzer_IsExcludedWithEverythingReachableOnlyThroughIt()
    {
        AssetsFixture fixture = new AssetsFixture("PowerSharp.Generators")
            .Package("Microsoft.CodeAnalysis.PublicApiAnalyzers", "5.6.0", ["Microsoft.CodeAnalysis.Common"])
            .Package("Microsoft.CodeAnalysis.Common", "5.0.0", ["System.Collections.Immutable"])
            .Package("System.Collections.Immutable", "9.0.0")
            .Package("System.IO.Hashing", "11.0.1")
            .PrivateDirect("Microsoft.CodeAnalysis.PublicApiAnalyzers")
            .Direct("System.IO.Hashing");

        RuntimeClosure closure = Read(fixture);

        Expect.Sequence(Names(closure), "System.IO.Hashing 11.0.1");
    }

    [TestMethod]
    public void PackageReachableBothPrivatelyAndPublicly_IsIncluded()
    {
        AssetsFixture fixture = new AssetsFixture("PowerSharp")
            .Package("Contoso.BuildTool", "1.0.0", ["Contoso.Shared", "Contoso.OnlyForTool"])
            .Package("Contoso.Public", "1.0.0", ["Contoso.Shared"])
            .Package("Contoso.Shared", "4.0.0")
            .Package("Contoso.OnlyForTool", "1.0.0")
            .PrivateDirect("Contoso.BuildTool")
            .Direct("Contoso.Public");

        RuntimeClosure closure = Read(fixture);

        Expect.Sequence(Names(closure), "Contoso.Public 1.0.0", "Contoso.Shared 4.0.0");
        Assert.AreEqual("PowerSharp → Contoso.Public 1.0.0 → Contoso.Shared 4.0.0", closure.Find("Contoso.Shared")!.ChainText);
    }

    [TestMethod]
    public void ProjectReferenceClosure_IsIncludedAndAPrivateProjectReferenceIsNot()
    {
        AssetsFixture fixture = new AssetsFixture("PowerSharp.Ai")
            .Project("PowerSharp.Primitives", ["System.IO.Hashing"])
            .Package("System.IO.Hashing", "11.0.1")
            .Project("PowerSharp.Generators", ["Microsoft.CodeAnalysis.CSharp"])
            .Package("Microsoft.CodeAnalysis.CSharp", "5.0.0")
            .Direct("PowerSharp.Primitives")
            .PrivateDirect("PowerSharp.Generators");

        RuntimeClosure closure = Read(fixture);

        Expect.Sequence(Names(closure), "PowerSharp.Primitives", "System.IO.Hashing 11.0.1");
        Assert.AreEqual(ClosureItemKind.Project, closure.Find("PowerSharp.Primitives")!.Kind);
        Assert.AreEqual("PowerSharp.Ai → PowerSharp.Primitives → System.IO.Hashing 11.0.1", closure.Find("System.IO.Hashing")!.ChainText);
        Expect.Sequence(closure.Packages.Select(static package => package.Name).ToArray(), "System.IO.Hashing");
        Expect.Sequence(closure.Projects.Select(static project => project.Name).ToArray(), "PowerSharp.Primitives");
    }

    [TestMethod]
    public void RidSpecificTarget_IsWalkedToo()
    {
        AssetsFixture fixture = new AssetsFixture("PowerSharp.Rendering.Native")
            .Targets("net10.0", "net10.0/win-x64", "net10.0/linux-x64")
            .Package("Contoso.Managed", "1.0.0", ["Contoso.runtime.win-x64", "Contoso.runtime.linux-x64"])
            .Package("Contoso.runtime.win-x64", "1.0.0", targets: ["net10.0/win-x64"])
            .Package("Contoso.runtime.linux-x64", "1.0.0", targets: ["net10.0/linux-x64"])
            .Direct("Contoso.Managed");

        RuntimeClosure closure = Read(fixture);

        Expect.Sequence(Names(closure), "Contoso.Managed 1.0.0", "Contoso.runtime.linux-x64 1.0.0", "Contoso.runtime.win-x64 1.0.0");
        Expect.Sequence(closure.Find("Contoso.runtime.win-x64")!.Targets.ToArray(), "net10.0/win-x64");
        Expect.Sequence(closure.Find("Contoso.Managed")!.Targets.ToArray(), "net10.0", "net10.0/linux-x64", "net10.0/win-x64");
    }

    [TestMethod]
    public void ApplicationProject_IsReadFromItsAssetsFile()
    {
        using TempFolder folder = new();
        AssetsFixture fixture = new AssetsFixture("PowerSharp.AgentServer")
            .Project("PowerSharp.Agents", ["Microsoft.Extensions.AI.Abstractions"])
            .Package("Microsoft.Extensions.AI.Abstractions", "11.1.0")
            .Direct("PowerSharp.Agents")
            .RootFramework("Microsoft.AspNetCore.App");
        string assetsFile = fixture.WriteTo(folder.Combine("apps", "agent-server"));

        RuntimeClosure closure = AssetsFileReader.Read(assetsFile);

        Assert.AreEqual("PowerSharp.AgentServer", closure.ProjectName);
        Assert.AreEqual(Path.GetFullPath(assetsFile), closure.AssetsFile);
        Expect.Sequence(Names(closure), "Microsoft.Extensions.AI.Abstractions 11.1.0", "PowerSharp.Agents");
        Assert.AreEqual("PowerSharp.AgentServer → PowerSharp.Agents → Microsoft.Extensions.AI.Abstractions 11.1.0", closure.Find("Microsoft.Extensions.AI.Abstractions")!.ChainText);
    }

    [TestMethod]
    public void FrameworkReferences_AreReturnedSeparatelyWithTheirChain()
    {
        AssetsFixture fixture = new AssetsFixture("PowerSharp.Agents.AgUi")
            .Project("PowerSharp.Agents", frameworkReferences: ["Microsoft.AspNetCore.App"])
            .Package("Contoso.WindowsOnly", "1.0.0", frameworkReferences: ["Microsoft.WindowsDesktop.App"])
            .Direct("PowerSharp.Agents", "Contoso.WindowsOnly");

        RuntimeClosure closure = Read(fixture);

        Expect.Sequence(closure.FrameworkReferences.Select(static reference => reference.Name).ToArray(), "Microsoft.AspNetCore.App", "Microsoft.NETCore.App", "Microsoft.WindowsDesktop.App");
        Assert.AreEqual("PowerSharp.Agents.AgUi → PowerSharp.Agents → Microsoft.AspNetCore.App", closure.FrameworkReferences[0].ChainText);
        Assert.AreEqual("PowerSharp.Agents.AgUi → Microsoft.NETCore.App", closure.FrameworkReferences[1].ChainText);
        Assert.AreEqual("PowerSharp.Agents.AgUi → Contoso.WindowsOnly 1.0.0 → Microsoft.WindowsDesktop.App", closure.FrameworkReferences[2].ChainText);
        Expect.Sequence(closure.FrameworkReferences[0].HolderKeys.ToArray(), "PowerSharp.Agents/1.0.0");
        Expect.Sequence(closure.FrameworkReferences[1].HolderKeys.ToArray(), string.Empty);
    }

    [TestMethod]
    public void FrameworkReference_OfAPrivateProjectReferenceDoesNotFlow()
    {
        AssetsFixture fixture = new AssetsFixture("PowerSharp.Ai")
            .Project("PowerSharp.Generators", frameworkReferences: ["Microsoft.WindowsDesktop.App"])
            .PrivateDirect("PowerSharp.Generators");

        RuntimeClosure closure = Read(fixture);

        Expect.Sequence(closure.FrameworkReferences.Select(static reference => reference.Name).ToArray(), "Microsoft.NETCore.App");
    }

    [TestMethod]
    public void ShortestChain_WinsWhenAPackageIsReachableOnSeveralPaths()
    {
        AssetsFixture fixture = new AssetsFixture("PowerSharp")
            .Package("Contoso.A", "1.0.0", ["Contoso.B"])
            .Package("Contoso.B", "1.0.0", ["Contoso.Leaf"])
            .Package("Contoso.C", "1.0.0", ["Contoso.Leaf"])
            .Package("Contoso.Leaf", "1.0.0")
            .Direct("Contoso.A", "Contoso.C");

        RuntimeClosure closure = Read(fixture);

        Assert.AreEqual("PowerSharp → Contoso.C 1.0.0 → Contoso.Leaf 1.0.0", closure.Find("Contoso.Leaf")!.ChainText);
    }

    [TestMethod]
    public void DependencyThatIsNotInTheTarget_IsSkipped()
    {
        // Packages that come with the shared framework are pruned from the target but still named by their parents.
        AssetsFixture fixture = new AssetsFixture("PowerSharp")
            .Package("Contoso.Parent", "1.0.0", ["System.Text.Json"])
            .Direct("Contoso.Parent");

        RuntimeClosure closure = Read(fixture);

        Expect.Sequence(Names(closure), "Contoso.Parent 1.0.0");
    }

    [TestMethod]
    public void ReachableKeys_FollowsDependenciesOfTheStartItems()
    {
        AssetsFixture fixture = new AssetsFixture("PowerSharp.Mcp")
            .Package("ModelContextProtocol", "2.4.1", ["Microsoft.Extensions.Logging.Abstractions"])
            .Package("Microsoft.Extensions.Logging.Abstractions", "10.0.14", ["Microsoft.Extensions.Primitives"])
            .Package("Microsoft.Extensions.Primitives", "10.0.14")
            .Package("Contoso.Other", "1.0.0")
            .Direct("ModelContextProtocol", "Contoso.Other");

        RuntimeClosure closure = Read(fixture);
        HashSet<string> reachable = closure.ReachableKeys([closure.Find("ModelContextProtocol")!]);

        Expect.Sequence(reachable.Order(StringComparer.Ordinal), "Microsoft.Extensions.Logging.Abstractions/10.0.14", "Microsoft.Extensions.Primitives/10.0.14");
    }

    [TestMethod]
    public void ClosureIsDeterministic()
    {
        AssetsFixture fixture = new AssetsFixture("PowerSharp")
            .Package("Contoso.Z", "1.0.0", ["Contoso.A"])
            .Package("Contoso.A", "1.0.0")
            .Package("Contoso.M", "1.0.0")
            .Direct("Contoso.Z", "Contoso.M");

        string first = string.Join("|", Read(fixture).Items.Select(static item => item.Key + ":" + item.ChainText));
        string second = string.Join("|", Read(fixture).Items.Select(static item => item.Key + ":" + item.ChainText));

        Assert.AreEqual(first, second);
        Expect.Sequence(Names(Read(fixture)), "Contoso.A 1.0.0", "Contoso.M 1.0.0", "Contoso.Z 1.0.0");
    }

    [TestMethod]
    public void MissingFile_ThrowsAssetsFileException()
    {
        AssetsFileException exception = Assert.ThrowsExactly<AssetsFileException>(() => AssetsFileReader.Read(Path.Combine(Path.GetTempPath(), "nothing-" + Guid.NewGuid().ToString("N"), "project.assets.json")));

        StringAssert.Contains(exception.Message, "restore the project first", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("{ not json", "not valid JSON")]
    [DataRow("{ \"version\": 3 }", "no \"targets\" object")]
    public void UnreadableFile_ThrowsAssetsFileException(string json, string expected)
    {
        AssetsFileException exception = Assert.ThrowsExactly<AssetsFileException>(() => AssetsFileReader.Parse(json, "broken.json"));

        StringAssert.Contains(exception.Message, "broken.json", StringComparison.Ordinal);
        StringAssert.Contains(exception.Message, expected, StringComparison.Ordinal);
    }
}
