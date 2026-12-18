// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net.Http;
using System.Text.RegularExpressions;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Architecture.Tests.Security;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// PowerSharp library code contains no HTTP client (T05.04.07, FR-DIA-266, NFR-NFR-175): no compiled library refers to a type of
/// <c>System.Net.Http</c> or to the assemblies that hold it, no source file under <c>src/</c> names one, and no project file under
/// <c>src/</c> adds a package that brings one. External content reaches the library only through an <c>IResourceResolver</c> that the caller
/// supplies; the one HTTP resolver of the repository is the sample <c>samples/Resources/HttpResolver</c>, which sits outside the libraries on
/// purpose. The checks are pure functions that the tests below also run on synthetic input, so a violation cannot go unseen because the
/// scan stopped looking.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-266")]
[Requirement("NFR-NFR-175")]
public sealed class NoHttpClientTests
{
    private const string HttpNamespace = "System.Net.Http";

    private static readonly Regex s_httpIdentifier = new(
        @"\bSystem\s*\.\s*Net\s*\.\s*Http\b|\bHttp(Client|ClientHandler|MessageHandler|RequestMessage|ResponseMessage|Content|ClientFactory)\b|\bSocketsHttpHandler\b|\bIHttpClientFactory\b",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(5));

    private static readonly Regex s_httpPackage = new(
        @"Include\s*=\s*""(Microsoft\.Extensions\.Http|System\.Net\.Http[A-Za-z.]*|Flurl[A-Za-z.]*|RestSharp|Refit|Polly\.Extensions\.Http)""",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase,
        TimeSpan.FromSeconds(5));

    private static IReadOnlyList<MetadataFacts> ReadLibraries()
    {
        LayeringManifest manifest = RepositoryReader.ReadManifest();
        HashSet<string> libraryNames = [.. manifest.Assemblies.Values.Where(static assembly => assembly.Kind == "library").Select(static assembly => assembly.Name)];
        return
        [
            .. RepositoryReader.ReadCompiledAssemblies()
                .Where(assembly => libraryNames.Contains(assembly.Name))
                .Select(static assembly => MetadataFacts.ReadFile(assembly.Path)),
        ];
    }

    private static string RelativeToRoot(string path)
    {
        return Path.GetRelativePath(RepositoryReader.Root, path).Replace('\\', '/');
    }

    /// <summary>The reasons why an assembly refers to an HTTP client; empty for an assembly that does not.</summary>
    private static List<string> CheckAssembly(MetadataFacts facts)
    {
        List<string> violations = [];

        foreach (string reference in facts.AssemblyReferences.Where(static name => name.StartsWith(HttpNamespace, StringComparison.Ordinal)))
        {
            violations.Add($"{facts.AssemblyName} references the assembly {reference}; library code has no HTTP client (FR-DIA-266).");
        }

        foreach (TypeReferenceFact type in facts.TypeReferences)
        {
            if (type.FullName.StartsWith(HttpNamespace + ".", StringComparison.Ordinal) || type.Assembly?.StartsWith(HttpNamespace, StringComparison.Ordinal) == true)
            {
                violations.Add($"{facts.AssemblyName} refers to the type {type.FullName}; library code has no HTTP client (FR-DIA-266).");
            }
        }

        foreach (TypeDefinitionFact type in facts.DefinedTypes)
        {
            foreach (string baseType in type.BaseTypes.Where(static name => name.StartsWith(HttpNamespace + ".", StringComparison.Ordinal)))
            {
                violations.Add($"{facts.AssemblyName}: {type.FullName} derives from {baseType}; library code has no HTTP client (FR-DIA-266).");
            }
        }

        return violations;
    }

    /// <summary>The lines of a source file (comments and string contents masked) that name an HTTP type.</summary>
    private static List<string> CheckSource(string path, string text)
    {
        string code = CodeMasker.Mask(text);
        List<string> violations = [];
        string[] lines = code.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            Match match = s_httpIdentifier.Match(lines[i]);
            if (match.Success)
            {
                violations.Add($"{path}:{i + 1}: names {match.Value.Trim()}; library code has no HTTP client (FR-DIA-266).");
            }
        }

        return violations;
    }

    private static IReadOnlyList<string> CheckProject(string path, string text)
    {
        return [.. s_httpPackage.Matches(text).Select(match => $"{path}: adds the package {match.Groups[1].Value}, which brings an HTTP client; library code has none (FR-DIA-266).")];
    }

    private static void AssertNone(IReadOnlyList<string> violations)
    {
        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    // ------------------------------------------------------------------ The repository

    [TestMethod]
    public void CompiledLibraries_ReferenceNoSystemNetHttpAssemblyOrType()
    {
        IReadOnlyList<MetadataFacts> libraries = ReadLibraries();
        Assert.IsNotEmpty(libraries, "No compiled library was found; see layering-assemblies.txt.");

        AssertNone([.. libraries.SelectMany(CheckAssembly)]);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void LibrarySources_NameNoHttpClientType()
    {
        List<string> violations = [];
        int files = 0;

        foreach (string path in SourceScans.EnumerateCSharpFiles(RepositoryReader.Root, "src"))
        {
            files++;
            violations.AddRange(CheckSource(path, File.ReadAllText(Path.Combine(RepositoryReader.Root, path))));
        }

        Assert.IsGreaterThan(0, files, "No C# file was found under src/; the scan would pass without checking anything.");
        AssertNone(violations);
    }

    [TestMethod]
    public void LibraryProjects_AddNoHttpPackage()
    {
        IReadOnlyList<ProjectFile> projects = RepositoryReader.ReadSourceProjects();
        Assert.IsNotEmpty(projects, "No project file was found under src/.");
        List<string> violations = [];

        foreach (ProjectFile project in projects)
        {
            violations.AddRange(CheckProject(project.RelativePath, File.ReadAllText(Path.Combine(RepositoryReader.Root, project.RelativePath))));
        }

        AssertNone(violations);
    }

    [TestMethod]
    public void HttpResolverSample_IsTheOnlyHttpClientAndLivesOutsideTheLibraries()
    {
        // The rule has to look at the sample to be meaningful: the sample is where the HTTP client is, so it is outside src/ and the scan
        // of src/ does not cover it. If the sample moved under src/, or stopped using HttpClient, this test would say so.
        string sample = Path.Combine(RepositoryReader.Root, "samples", "Resources", "HttpResolver", "HttpResourceResolver.cs");
        Assert.IsTrue(File.Exists(sample), "The HTTP resolver sample was not found: " + RelativeToRoot(sample));

        List<string> found = CheckSource(RelativeToRoot(sample), File.ReadAllText(sample));

        Assert.IsNotEmpty(found, "The scan does not recognise the HTTP client of the sample, so it could not recognise one in a library.");
        Assert.IsFalse(RelativeToRoot(sample).StartsWith("src/", StringComparison.Ordinal));
        Assert.IsTrue(found.Any(static violation => violation.Contains("HttpClient", StringComparison.Ordinal)));
    }

    // ------------------------------------------------------------------ The checks catch violations

    private static System.Reflection.ConstructorInfo Constructor(Type type)
    {
        return type.GetConstructor(Type.EmptyTypes)!;
    }

    [TestMethod]
    public void CheckAssembly_NewHttpClient_Fails()
    {
        MetadataFacts facts = EmittedAssembly.Calling("PowerSharp.Evil", Constructor(typeof(HttpClient)));

        List<string> violations = CheckAssembly(facts);

        Assert.IsTrue(violations.Any(static message => message.Contains("System.Net.Http.HttpClient", StringComparison.Ordinal)));
        Assert.IsTrue(violations.Any(static message => message.Contains("references the assembly System.Net.Http", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void CheckAssembly_SocketsHttpHandler_Fails()
    {
        MetadataFacts facts = EmittedAssembly.Calling("PowerSharp.Evil", Constructor(typeof(SocketsHttpHandler)));

        Assert.IsTrue(CheckAssembly(facts).Any(static message => message.Contains("System.Net.Http.SocketsHttpHandler", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void CheckAssembly_NoNetworkCall_Passes()
    {
        MetadataFacts facts = EmittedAssembly.Calling("PowerSharp.Fine", typeof(string).GetMethod(nameof(string.IsNullOrEmpty), [typeof(string)])!);

        AssertNone(CheckAssembly(facts));
    }

    [TestMethod]
    public void CheckAssembly_TypeThatDerivesFromAnHttpHandler_Fails()
    {
        MetadataFacts facts = EmittedAssembly.ImplementingAndCalling("PowerSharp.Evil", "System.Net.Http.IHttpFake", typeof(string).GetMethod(nameof(string.IsNullOrEmpty), [typeof(string)])!);

        Assert.IsNotEmpty(CheckAssembly(facts));
    }

    [TestMethod]
    [DataRow("var client = new HttpClient();")]
    [DataRow("using System.Net.Http;")]
    [DataRow("System . Net . Http . HttpClient c;")]
    [DataRow("class H : HttpMessageHandler { }")]
    [DataRow("var h = new SocketsHttpHandler { };")]
    [DataRow("private readonly IHttpClientFactory _factory;")]
    [DataRow("HttpResponseMessage response;")]
    public void CheckSource_HttpTypes_Fail(string code)
    {
        Assert.HasCount(1, CheckSource("p.cs", code));
    }

    [TestMethod]
    [DataRow("// A resolver would use HttpClient here, but the library has none.")]
    [DataRow("/* System.Net.Http */ int x;")]
    [DataRow("string s = \"HttpClient\";")]
    [DataRow("int httpClientCount = 0;")]
    [DataRow("var reader = new XmlReader();")]
    [DataRow("IResourceResolver resolver = ResourceResolvers.DenyAll;")]
    public void CheckSource_CommentsStringsAndOtherNames_Pass(string code)
    {
        AssertNone(CheckSource("p.cs", code));
    }

    [TestMethod]
    public void CheckSource_ReportsTheLine()
    {
        List<string> violations = CheckSource("src/X/A.cs", "int a;\nint b;\nHttpClient c;\n");

        Assert.HasCount(1, violations);
        Assert.StartsWith("src/X/A.cs:3:", violations[0], StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("<PackageReference Include=\"Microsoft.Extensions.Http\" />", 1)]
    [DataRow("<PackageReference Include=\"System.Net.Http.Json\" />", 1)]
    [DataRow("<PackageReference Include=\"RestSharp\" />", 1)]
    [DataRow("<PackageReference Include=\"Microsoft.Extensions.Logging.Abstractions\" />", 0)]
    [DataRow("<ProjectReference Include=\"..\\PowerSharp.Primitives\\PowerSharp.Primitives.csproj\" />", 0)]
    public void CheckProject_HttpPackages_Fail(string project, int expected)
    {
        Assert.HasCount(expected, CheckProject("src/X/X.csproj", project));
    }
}
