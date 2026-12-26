// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.Architecture.Tests.Compliance;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// PowerSharp packages ship no vendor AI client (FR-CMP-009, T37.04.03). Three rules: no package assembly references a vendor AI SDK; no
/// package assembly defines an HTTP client for an AI service, the generic client of the OpenAI-compatible wire format (FR-AGT-359) included;
/// and the application <c>PowerSharp.AgentServer</c> references no vendor AI SDK either, while that generic client may live there.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CMP-009")]
public sealed class NoVendorClientsTests
{
    private const string AgentServer = "apps/agent-server";
    private const string GenericClient = "OpenAiCompatibleChatClient";
    private const string Fixtures = "Fixture.Vendor";

    private static readonly Regex s_vendorSdk = new(
        @"^(OpenAI|Anthropic|Azure\.AI\.|Google\.(GenAI|Cloud\.AIPlatform|Apis\.GenerativeLanguage)|Mistral|Cohere|OllamaSharp|LLamaSharp|AWSSDK\.Bedrock|HuggingFace|Microsoft\.SemanticKernel|Microsoft\.Extensions\.AI\.(OpenAI|AzureOpenAI|AzureAIInference|Ollama))",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase,
        TimeSpan.FromSeconds(5));

    private static readonly Regex s_aiEndpoint = new(
        @"chat/completions|/v1/messages|:generateContent|api\.openai\.com|api\.anthropic\.com|generativelanguage\.googleapis\.com|api\.mistral\.ai|api\.cohere\.|openai\.azure\.com",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase,
        TimeSpan.FromSeconds(5));

    private static IEnumerable<string> CheckReferences(string owner, IEnumerable<string> references)
    {
        return references.Where(static name => s_vendorSdk.IsMatch(name)).Select(name => $"{owner} references the vendor AI SDK {name} (FR-CMP-009).");
    }

    /// <summary>The reasons why a package assembly holds a client of an AI service; empty when it holds none.</summary>
    private static List<string> CheckClient(ComplianceFacts facts)
    {
        List<string> violations =
        [
            .. facts.UserStrings.Where(static text => s_aiEndpoint.IsMatch(text)).Select(text => $"{facts.AssemblyName} names the endpoint of an AI service in '{text}' (FR-CMP-009)."),
            .. facts.TypeNames.Where(static name => name.EndsWith(GenericClient, StringComparison.Ordinal)).Select(name => $"{facts.AssemblyName} contains {name}; the generic client belongs to the application only (FR-AGT-359)."),
        ];

        bool http = facts.References.TypeReferences.Any(static type => type.FullName.StartsWith("System.Net.Http.", StringComparison.Ordinal));
        bool chatClient = facts.References.DefinedTypes.Any(static type => type.BaseTypes.Any(static name => name.StartsWith("Microsoft.Extensions.AI.", StringComparison.Ordinal)));
        if (http && chatClient)
        {
            violations.Add($"{facts.AssemblyName} implements an AI client interface and uses HTTP: it defines an HTTP client for an AI service (FR-CMP-009).");
        }

        return violations;
    }

    /// <summary>The package IDs that a lock file resolves, transitive ones included.</summary>
    private static IEnumerable<string> LockedPackages(string lockFile)
    {
        using var document = JsonDocument.Parse(lockFile);
        return
        [
            .. document.RootElement.GetProperty("dependencies").EnumerateObject()
                .SelectMany(static framework => framework.Value.EnumerateObject().Select(static package => package.Name))
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
    }

    private static List<CompiledAssembly> PackageAssemblies()
    {
        LayeringManifest manifest = RepositoryReader.ReadManifest();
        return [.. RepositoryReader.ReadCompiledAssemblies().Where(assembly => manifest.Assemblies.ContainsKey(assembly.Name))];
    }

    private static void AssertNone(IReadOnlyList<string> violations)
    {
        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void Packages_ReferenceNoVendorAiSdk()
    {
        List<CompiledAssembly> assemblies = PackageAssemblies();
        IReadOnlyList<ProjectFile> projects = RepositoryReader.ReadSourceProjects();
        Assert.IsNotEmpty(assemblies, "No compiled assembly was found; see layering-assemblies.txt.");

        AssertNone(
        [
            .. assemblies.SelectMany(static assembly => CheckReferences(assembly.Name, assembly.ReferencedAssemblies)),
            .. projects.SelectMany(static project => CheckReferences(project.RelativePath, project.OtherPackageReferences)),
        ]);
    }

    [TestMethod]
    public void Packages_DefineNoHttpClientOfAnAiService()
    {
        List<CompiledAssembly> assemblies = PackageAssemblies();
        Assert.IsNotEmpty(assemblies, "No compiled assembly was found; see layering-assemblies.txt.");

        AssertNone([.. assemblies.SelectMany(static assembly => CheckClient(ComplianceFacts.ReadFile(assembly.Path)))]);
    }

    [TestMethod]
    public void AgentServer_ReferencesNoVendorAiSdk_AndKeepsTheGenericClient()
    {
        string folder = Path.Combine(RepositoryReader.Root, AgentServer);
        ProjectFile project = RepositoryReader.ParseProject(AgentServer + "/PowerSharp.AgentServer.csproj", File.ReadAllText(Path.Combine(folder, "PowerSharp.AgentServer.csproj")));
        IEnumerable<string> locked = LockedPackages(File.ReadAllText(Path.Combine(folder, "packages.lock.json")));

        AssertNone([.. CheckReferences(project.RelativePath, project.OtherPackageReferences), .. CheckReferences(AgentServer + "/packages.lock.json", locked)]);

        // The one client of the wire format is in the application: were it moved into a package, the test above would fail on it.
        Assert.IsTrue(File.Exists(Path.Combine(folder, "Models", GenericClient + ".cs")), "The generic client of FR-AGT-359 has moved; this test has to follow it.");
    }

    // ------------------------------------------------------------------ the checks catch violations

    [TestMethod]
    [DataRow("OpenAI")]
    [DataRow("Anthropic.SDK")]
    [DataRow("Azure.AI.OpenAI")]
    [DataRow("Microsoft.Extensions.AI.OpenAI")]
    [DataRow("OllamaSharp")]
    public void CheckReferences_VendorSdk_Fails(string package)
    {
        Assert.HasCount(1, CheckReferences(Fixtures, ["Microsoft.Extensions.AI.Abstractions", package]).ToList());
        Assert.HasCount(1, CheckReferences(AgentServer, LockedPackages("{\"dependencies\":{\"net10.0\":{\"" + package + "\":{}}}}")).ToList());
    }

    [TestMethod]
    [DataRow("chat/completions")]
    [DataRow("https://api.anthropic.com/")]
    public void CheckClient_PackageThatNamesAnAiEndpoint_Fails(string text)
    {
        ComplianceFacts facts = new FixtureAssembly(Fixtures).WithString(text).Build();

        Assert.HasCount(1, CheckClient(facts));
    }

    [TestMethod]
    public void CheckClient_PackageWithTheGenericClient_Fails()
    {
        ComplianceFacts facts = new FixtureAssembly(Fixtures)
            .WithType("PowerSharp.Ai." + GenericClient)
            .WithCall(typeof(HttpClient).GetConstructor(Type.EmptyTypes)!)
            .Build();

        Assert.HasCount(1, CheckClient(facts));
    }
}
