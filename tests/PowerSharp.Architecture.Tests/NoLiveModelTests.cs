// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net.Http;
using System.Reflection;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Architecture.Tests.Security;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// No test calls a live model (TR-AIS-001, T39.16.04): the test, evaluation and fuzz projects reference no client of a model service, resolve
/// none transitively, and define no chat client or embedding generator that is written over <c>HttpClient</c> or a socket. Features are tested with the
/// <c>ScriptedChatClient</c> and <c>ScriptedEmbeddingGenerator</c> of <c>PowerSharp.Ai.TestKit</c> and with recorded responses
/// (<c>RecordingReader</c>). The checks are in <c>Security/LiveModelScans.cs</c>; the second half of this class proves that they catch each form of violation.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-AIS-001")]
[Requirement("TR-AIS-005")]
public sealed class NoLiveModelTests
{
    // The folders whose projects are tests of any kind: unit and integration tests, the offline evaluation, the fuzz targets.
    private static readonly string[] s_testFolders = ["tests", "eval", "fuzz"];

    private static readonly Lazy<IReadOnlyList<MetadataFacts>> s_testAssemblies = new(ReadTestAssemblies);

    private static void AssertNone(IReadOnlyList<string> violations)
    {
        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    private static IEnumerable<string> FilesOfTestFolders(string pattern)
    {
        string root = RepositoryReader.Root;
        foreach (string folder in s_testFolders)
        {
            string directory = Path.Combine(root, folder);
            if (!Directory.Exists(directory))
            {
                continue;
            }

            foreach (string file in Directory.EnumerateFiles(directory, pattern, SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (!SourceScans.IsBuildOutput(relative))
                {
                    yield return relative;
                }
            }
        }
    }

    private static IReadOnlyList<MetadataFacts> ReadTestAssemblies()
    {
        // The test kit is listed by the build of this project (test-assemblies.txt); every other test assembly that was built in the same
        // configuration is scanned as well. Unbuilt ones are covered by the package and source checks.
        Dictionary<string, MetadataFacts> byPath = new(StringComparer.OrdinalIgnoreCase);
        string list = Path.Combine(AppContext.BaseDirectory, "test-assemblies.txt");
        if (File.Exists(list))
        {
            foreach (string path in File.ReadAllLines(list).Where(static line => line.Length > 0))
            {
                byPath[Path.GetFullPath(path)] = MetadataFacts.ReadFile(path);
            }
        }

        string? configuration = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)).Parent?.Name;
        string testsFolder = Path.Combine(RepositoryReader.Root, "tests");
        if (configuration is not null && Directory.Exists(testsFolder))
        {
            foreach (string project in Directory.EnumerateDirectories(testsFolder).Order(StringComparer.Ordinal))
            {
                string assembly = Path.Combine(project, "bin", configuration, "net10.0", Path.GetFileName(project) + ".dll");
                if (File.Exists(assembly) && !byPath.ContainsKey(Path.GetFullPath(assembly)))
                {
                    try
                    {
                        byPath[Path.GetFullPath(assembly)] = MetadataFacts.ReadFile(assembly);
                    }
                    catch (Exception exception) when (exception is IOException or BadImageFormatException)
                    {
                        // A build in progress or a native image: not a managed test assembly we can read; the other checks still apply.
                    }
                }
            }
        }

        return [.. byPath.Values];
    }

    private static ConstructorInfo Constructor(Type type)
    {
        return type.GetConstructor(Type.EmptyTypes) ?? throw new InvalidOperationException($"{type.Name} constructor was not found.");
    }

    // ------------------------------------------------------------------ the repository

    [TestMethod]
    public void TestProjects_Repository_ReferenceNoModelServicePackage()
    {
        string[] projects = [.. FilesOfTestFolders("*.csproj"), .. FilesOfTestFolders("*.props"), "Directory.Packages.props"];
        Assert.IsGreaterThan(5, projects.Length, "Too few project files were found; the scan would pass without checking anything.");
        List<string> violations = [];

        foreach (string relative in projects)
        {
            violations.AddRange(LiveModelScans.CheckProjectFile(relative, File.ReadAllText(Path.Combine(RepositoryReader.Root, relative))));
        }

        AssertNone(violations);
    }

    [TestMethod]
    public void TestProjects_LockFiles_ResolveNoModelServicePackage()
    {
        string[] locks = [.. FilesOfTestFolders("packages.lock.json")];
        Assert.IsGreaterThan(5, locks.Length, "Too few lock files were found; the scan would pass without checking anything.");
        List<string> violations = [];

        foreach (string relative in locks)
        {
            violations.AddRange(LiveModelScans.CheckLockFile(relative, File.ReadAllText(Path.Combine(RepositoryReader.Root, relative))));
        }

        AssertNone(violations);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void TestSources_Repository_DefineNoChatClientOverTheNetwork()
    {
        string[] sources = [.. FilesOfTestFolders("*.cs")];
        Assert.IsGreaterThan(20, sources.Length, "Too few test sources were found; the scan would pass without checking anything.");
        List<string> violations = [];

        foreach (string relative in sources)
        {
            violations.AddRange(LiveModelScans.CheckSource(relative, File.ReadAllText(Path.Combine(RepositoryReader.Root, relative))));
        }

        AssertNone(violations);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void TestAssemblies_Built_DefineNoChatClientOverTheNetwork()
    {
        MetadataFacts testKit = s_testAssemblies.Value.SingleOrDefault(static facts => facts.AssemblyName == "PowerSharp.Ai.TestKit")
            ?? throw new AssertFailedException("PowerSharp.Ai.TestKit was not found among the scanned assemblies; test-assemblies.txt must list it (PowerSharp.Architecture.Tests.csproj).");
        Assert.IsTrue(
            testKit.DefinedTypes.Any(static type => type.FullName == "PowerSharp.Ai.TestKit.ScriptedChatClient" && type.BaseTypes.Contains("Microsoft.Extensions.AI.IChatClient")),
            "The scan must see the ScriptedChatClient as a chat client, or it would not recognize one that talks to the network.");

        IReadOnlyList<string> violations = [.. s_testAssemblies.Value.SelectMany(LiveModelScans.CheckAssembly)];

        AssertNone(violations);
    }

    // ------------------------------------------------------------------ the checks catch violations

    [TestMethod]
    [DataRow("OpenAI")]
    [DataRow("Azure.AI.OpenAI")]
    [DataRow("Microsoft.Extensions.AI.OpenAI")]
    [DataRow("Microsoft.Extensions.AI.AzureAIInference")]
    [DataRow("OllamaSharp")]
    [DataRow("Anthropic.SDK")]
    [DataRow("Mistral.SDK")]
    [DataRow("Google.GenerativeAI")]
    [DataRow("Microsoft.SemanticKernel.Connectors.OpenAI")]
    [DataRow("openai")]
    public void CheckProjectFile_ModelServicePackage_Fails(string package)
    {
        string project = $"<Project Sdk=\"MSTest.Sdk\"><ItemGroup><PackageReference Include=\"{package}\" /></ItemGroup></Project>";

        IReadOnlyList<string> violations = LiveModelScans.CheckProjectFile("tests/PowerSharp.X.Tests/PowerSharp.X.Tests.csproj", project);

        Assert.HasCount(1, violations);
        Assert.Contains(package, violations[0]);
        Assert.Contains("TR-AIS-001", violations[0]);
    }

    [TestMethod]
    [DataRow("Microsoft.Extensions.AI.Abstractions")]
    [DataRow("Microsoft.Extensions.AI")]
    [DataRow("Microsoft.Extensions.AI.Evaluation")]
    [DataRow("Microsoft.Extensions.AI.Evaluation.Quality")]
    [DataRow("OpenTelemetry")]
    [DataRow("DocumentFormat.OpenXml")]
    [DataRow("System.Net.Http.Json")]
    public void CheckProjectFile_AbstractionsAndUnrelatedPackages_Pass(string package)
    {
        string project = $"<Project><ItemGroup><PackageReference Include=\"{package}\" /></ItemGroup></Project>";

        Assert.IsEmpty(LiveModelScans.CheckProjectFile("p.csproj", project));
    }

    [TestMethod]
    public void CheckProjectFile_CentralPackageVersion_IsChecked()
    {
        string props = "<Project><ItemGroup><PackageVersion Include=\"OpenAI\" Version=\"2.0.0\" /></ItemGroup></Project>";

        Assert.HasCount(1, LiveModelScans.CheckProjectFile("Directory.Packages.props", props));
    }

    [TestMethod]
    public void CheckLockFile_TransitivePackage_Fails()
    {
        const string Lock = """
            {
              "version": 2,
              "dependencies": {
                "net10.0": {
                  "SomeHelper": { "type": "Direct", "requested": "[1.0.0, )", "resolved": "1.0.0", "dependencies": { "Azure.AI.OpenAI": "2.0.0" } },
                  "Azure.AI.OpenAI": { "type": "Transitive", "resolved": "2.0.0" },
                  "Microsoft.Extensions.AI.Abstractions": { "type": "Transitive", "resolved": "11.1.0" }
                }
              }
            }
            """;

        IReadOnlyList<string> violations = LiveModelScans.CheckLockFile("tests/PowerSharp.X.Tests/packages.lock.json", Lock);

        Assert.HasCount(1, violations);
        Assert.Contains("Azure.AI.OpenAI", violations[0]);
        Assert.Contains("net10.0", violations[0]);
    }

    [TestMethod]
    public void CheckSource_ChatClientOverHttpClient_Fails()
    {
        const string Source = """
            public sealed class LiveClient : IChatClient
            {
                private readonly HttpClient _http = new();
            }
            """;

        IReadOnlyList<string> violations = LiveModelScans.CheckSource("tests/PowerSharp.X.Tests/LiveClient.cs", Source);

        Assert.HasCount(1, violations);
        Assert.Contains("tests/PowerSharp.X.Tests/LiveClient.cs:1:", violations[0]);
        Assert.Contains("LiveClient", violations[0]);
        Assert.Contains("HttpClient", violations[0]);
    }

    [TestMethod]
    [DataRow("public sealed class C : DelegatingChatClient { HttpMessageHandler h; }")]
    [DataRow("public sealed class C(int x) : IEmbeddingGenerator<string, Embedding<float>> { ClientWebSocket s; }")]
    [DataRow("class C : Base, IChatClient { TcpClient t; }")]
    [DataRow("class C : IChatClient { void M() { var u = new System.Net.Http.HttpRequestMessage(); } }")]
    public void CheckSource_OtherNetworkShapes_Fail(string source)
    {
        Assert.HasCount(1, LiveModelScans.CheckSource("p.cs", source));
    }

    [TestMethod]
    public void CheckSource_ScriptedClientAndCommentsAboutHttp_Pass()
    {
        const string Source = """
            // Never an HttpClient: this fake replays a script.
            /// <summary>Not over a Socket.</summary>
            public sealed class FakeClient : IChatClient
            {
                private const string Note = "HttpClient";
            }
            """;

        Assert.IsEmpty(LiveModelScans.CheckSource("p.cs", Source));
    }

    [TestMethod]
    public void CheckSource_HttpClientWithoutAChatClient_Passes()
    {
        Assert.IsEmpty(LiveModelScans.CheckSource("p.cs", "class Downloader : IDisposable { HttpClient c; }"));
    }

    [TestMethod]
    public void CheckAssembly_ChatClientTypeThatReferencesHttpClient_Fails()
    {
        MetadataFacts facts = EmittedAssembly.ImplementingAndCalling("PowerSharp.Evil.Tests", "Microsoft.Extensions.AI.IChatClient", Constructor(typeof(HttpClient)));

        IReadOnlyList<string> violations = LiveModelScans.CheckAssembly(facts);

        Assert.HasCount(1, violations);
        Assert.Contains("Synthetic.Caller", violations[0]);
        Assert.Contains("System.Net.Http.HttpClient", violations[0]);
    }

    [TestMethod]
    public void CheckAssembly_ChatClientTypeWithoutNetworkReferences_Passes()
    {
        MetadataFacts facts = EmittedAssembly.ImplementingAndCalling("PowerSharp.Good.Tests", "Microsoft.Extensions.AI.IChatClient", Constructor(typeof(MemoryStream)));

        Assert.IsEmpty(LiveModelScans.CheckAssembly(facts));
    }

    [TestMethod]
    public void CheckAssembly_NetworkReferenceWithoutAChatClientType_Passes()
    {
        MetadataFacts facts = EmittedAssembly.Calling("PowerSharp.Other.Tests", Constructor(typeof(HttpClient)));

        Assert.IsEmpty(LiveModelScans.CheckAssembly(facts));
    }

    [TestMethod]
    public void CheckAssembly_ReferenceToAModelServiceSdk_Fails()
    {
        var facts = new MetadataFacts("PowerSharp.X.Tests", "x.dll", ["System.Runtime", "OpenAI", "Azure.AI.OpenAI"], [], [], []);

        IReadOnlyList<string> violations = LiveModelScans.CheckAssembly(facts);

        Assert.HasCount(2, violations);
        Assert.Contains("OpenAI", violations[0]);
    }
}
