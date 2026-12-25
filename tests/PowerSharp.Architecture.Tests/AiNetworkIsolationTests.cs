// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Net.Http;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Architecture.Tests.Security;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// The features that use a model open no network connection of their own (T39.14.05, FR-AIS-204, rule SAF5 of spec 39): <c>PowerSharp.Ai</c> refers to no type below
/// <c>System.Net</c> and to no assembly with one. This is more than the ban for all libraries, which names the types that connect. What the features reach goes through the clients and
/// the resolver of the caller; <c>GenerateAsyncTests</c> of PowerSharp.Ai.Tests shows it for pictures with a URL.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-204")]
public sealed class AiNetworkIsolationTests
{
    private const string Library = "PowerSharp.Ai";

    [TestMethod]
    public void TheAiLibrary_RefersToNoNetworkApi()
    {
        MetadataFacts[] found = [.. RepositoryReader.ReadCompiledAssemblies().Where(static assembly => assembly.Name == Library).Select(static assembly => MetadataFacts.ReadFile(assembly.Path))];

        Assert.HasCount(1, found, "PowerSharp.Ai was not compiled; see layering-assemblies.txt.");
        Assert.IsNotEmpty(found[0].TypeReferences);
        Assert.IsEmpty(Check(found[0]), string.Join('\n', Check(found[0])));
    }

    [TestMethod]
    public void TheCheck_FindsAClient_AnAddressLookupAndAnExceptionOfTheNetwork()
    {
        Assert.IsNotEmpty(Check(EmittedAssembly.Calling(Library, typeof(HttpClient).GetConstructor([])!)));
        Assert.IsNotEmpty(Check(EmittedAssembly.Calling(Library, typeof(Dns).GetMethod(nameof(Dns.GetHostName))!)));
        Assert.IsNotEmpty(Check(EmittedAssembly.Calling(Library, typeof(HttpRequestException).GetConstructor([])!)));
        Assert.IsEmpty(Check(EmittedAssembly.Calling(Library, typeof(Uri).GetConstructor([typeof(string)])!)));
    }

    private static IReadOnlyList<string> Check(MetadataFacts facts)
    {
        return
        [
            .. MetadataScans.CheckNoNetworkProcessOrScriptApis(facts),
            .. facts.AssemblyReferences.Where(static name => name.StartsWith("System.Net", StringComparison.Ordinal)).Select(static name => Library + " references the assembly " + name + "."),
            .. facts.TypeReferences.Where(static type => type.FullName.StartsWith("System.Net.", StringComparison.Ordinal)).Select(static type => Library + " refers to the type " + type.FullName + "."),
        ];
    }
}
