// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Architecture.Tests.Security;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// The security rules of spec 35 section 4.5 checked against this repository (T35.11.08): DTDs are prohibited in every
/// <c>XmlReaderSettings</c> (NFR-NFR-171), no library refers to network, process or script APIs (NFR-NFR-174, NFR-NFR-175), every parser has a
/// registered fuzz target (NFR-NFR-170) and ZIP archives are opened only by the limited factory (NFR-NFR-172). The rules are decided by the
/// pure checks of <c>Security/</c>, which <see cref="SecurityChecksTests"/> proves to catch violations on synthetic inputs; these tests apply
/// them to the sources under <c>src/</c> and to the compiled libraries that the project builds (see PowerSharp.Architecture.Tests.csproj).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-NFR-170")]
[Requirement("NFR-NFR-171")]
[Requirement("NFR-NFR-172")]
[Requirement("NFR-NFR-174")]
[Requirement("NFR-NFR-175")]
public sealed class SecurityArchitectureTests
{
    /// <summary>
    /// Parsers whose fuzz target is scheduled but does not exist yet: simple type name to the backlog task that adds the target. An entry
    /// disappears when the target lands (the test fails for a stale entry). Empty today, because the fuzz registry does not exist either
    /// (<see cref="FuzzCoverage.RegistryPath"/>, T36.06.02); the fuzz test is inconclusive until it does.
    /// </summary>
    private static readonly Dictionary<string, string> s_pendingFuzzTargets = new(StringComparer.Ordinal);

    private static readonly Lazy<IReadOnlyList<MetadataFacts>> s_libraries = new(ReadLibraries);

    private static IReadOnlyList<MetadataFacts> ReadLibraries()
    {
        LayeringManifest manifest = RepositoryReader.ReadManifest();
        HashSet<string> libraryNames = [.. manifest.Assemblies.Values.Where(static assembly => assembly.Kind is "library" or "tool").Select(static assembly => assembly.Name)];
        return
        [
            .. RepositoryReader.ReadCompiledAssemblies()
                .Where(assembly => libraryNames.Contains(assembly.Name))
                .Select(static assembly => MetadataFacts.ReadFile(assembly.Path)),
        ];
    }

    private static void AssertNone(IReadOnlyList<string> violations)
    {
        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    private static IEnumerable<(string Path, string Text)> LibrarySources()
    {
        string root = RepositoryReader.Root;
        foreach (string path in SourceScans.EnumerateCSharpFiles(root, "src"))
        {
            yield return (path, File.ReadAllText(Path.Combine(root, path)));
        }
    }

    // ------------------------------------------------------------------ NFR-NFR-171 XML

    [TestMethod]
    public void XmlReaderSettings_LibrarySources_ProhibitDtdsAndHaveNoResolver()
    {
        List<string> violations = [];
        int files = 0;

        foreach ((string path, string text) in LibrarySources())
        {
            files++;
            violations.AddRange(SourceScans.CheckXmlReaderSettings(path, text));
        }

        Assert.IsGreaterThan(0, files, "No C# file was found under src/; the scan would pass without checking anything.");
        AssertNone(violations);
    }

    [TestMethod]
    public void XmlReaders_CompiledLibraries_AreNeverCreatedWithDefaultSettings()
    {
        Assert.IsNotEmpty(s_libraries.Value, "No compiled library was found; see layering-assemblies.txt.");

        IReadOnlyList<string> violations = [.. s_libraries.Value.SelectMany(MetadataScans.CheckXmlReadersHaveSettings)];

        AssertNone(violations);
    }

    // ------------------------------------------------------------------ NFR-NFR-174, NFR-NFR-175 network, process and scripts

    [TestMethod]
    public void Apis_CompiledLibraries_DoNotReferenceNetworkProcessOrScriptApis()
    {
        Assert.IsNotEmpty(s_libraries.Value, "No compiled library was found; see layering-assemblies.txt.");

        IReadOnlyList<string> violations = [.. s_libraries.Value.SelectMany(MetadataScans.CheckNoNetworkProcessOrScriptApis)];

        AssertNone(violations);
    }

    [TestMethod]
    public void BannedSymbols_NetworkAndProcessSection_IsCoveredByTheMetadataPolicy()
    {
        // eng/BannedSymbols.txt stops the compiler from accepting the use; the policy stops it in the compiled assembly (a build
        // that bypassed the analyzer, a generated file, a package). The two must not drift apart.
        string[] entries = BannedSymbolsFile.Section(Path.Combine(RepositoryReader.Root, "eng", "BannedSymbols.txt"), "Process launching, network");
        Assert.IsNotEmpty(entries, "The section 'Process launching, network, ...' of eng/BannedSymbols.txt was not found.");
        List<string> uncovered = [];

        foreach (string id in entries)
        {
            string kind = id[..2];
            string name = id[2..];
            bool covered = kind switch
            {
                "T:" => MetadataScans.IsBannedType(name),
                "N:" => MetadataScans.BannedNamespaces.Contains(name, StringComparer.Ordinal),
                "M:" => IsBannedMethodId(name),
                _ => true,
            };
            if (!covered)
            {
                uncovered.Add($"{id} is banned in eng/BannedSymbols.txt but not by MetadataScans; add it to the metadata policy.");
            }
        }

        AssertNone(uncovered);
    }

    private static bool IsBannedMethodId(string name)
    {
        string withoutParameters = name.Contains('(', StringComparison.Ordinal) ? name[..name.IndexOf('(', StringComparison.Ordinal)] : name;
        int dot = withoutParameters.LastIndexOf('.');
        string type = withoutParameters[..dot];
        string method = withoutParameters[(dot + 1)..];
        return MetadataScans.IsBannedMethod(type, method) || MetadataScans.IsBannedType(type);
    }

    // ------------------------------------------------------------------ NFR-NFR-170 fuzz targets

    [TestMethod]
    public void Parsers_CompiledLibraries_HaveARegisteredFuzzTarget()
    {
        ParserType[] parsers = [.. s_libraries.Value.SelectMany(static facts => MetadataScans.FindParserTypes(facts).Select(name => new ParserType(facts.AssemblyName, name)))];

        FuzzGateResult result = FuzzCoverage.Evaluate(RepositoryReader.Root, parsers, s_pendingFuzzTargets);
        if (result.InconclusiveReason is { } reason)
        {
            Assert.Inconclusive(reason);
        }

        IReadOnlyList<string> violations = result.Violations;

        AssertNone(violations);
    }

    // ------------------------------------------------------------------ NFR-NFR-172 ZIP

    [TestMethod]
    public void ZipArchive_LibrarySources_AreUsedOnlyInTheLimitedFactory()
    {
        // Vacuously true while no library opens a ZIP archive. The factory that T06 adds is ZipReader (see SourceScans.ZipFactoryPattern);
        // any other use of ZipArchive, ZipFile or their extension methods fails here.
        List<string> violations = [];

        foreach ((string path, string text) in LibrarySources())
        {
            violations.AddRange(SourceScans.CheckZipUse(path, text));
        }

        AssertNone(violations);
    }

    [TestMethod]
    public void ZipArchive_CompiledLibraries_AreReferencedOnlyByThePackagingAssembly()
    {
        Assert.IsNotEmpty(s_libraries.Value, "No compiled library was found; see layering-assemblies.txt.");

        IReadOnlyList<string> violations = [.. s_libraries.Value.SelectMany(MetadataScans.CheckZipArchiveOnlyInTheFactoryAssembly)];

        AssertNone(violations);
    }
}
