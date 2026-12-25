// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Eng.Dependencies;

namespace PowerSharp.Eng.Packaging;

/// <summary>What kind of defect a <see cref="PackageFinding"/> reports.</summary>
internal enum PackageFindingKind
{
    /// <summary>The package ID has no entry in <c>eng/package-layouts.json</c>, or the package cannot be read.</summary>
    UnknownPackage,

    /// <summary>The file name does not match the ID and version of the nuspec.</summary>
    PackageName,

    /// <summary>A file the layout requires is missing.</summary>
    MissingFile,

    /// <summary>A file is not in the layout.</summary>
    UnexpectedFile,

    /// <summary>A nuspec property is missing or wrong (readme, icon, development dependency, package type).</summary>
    Metadata,

    /// <summary>The nuspec does not declare the license expression <c>MIT</c>.</summary>
    License,

    /// <summary>The symbol package is missing, unexpected or incomplete.</summary>
    Symbols,

    /// <summary>A nuspec dependency is not allowed by the allow-list.</summary>
    Dependency,

    /// <summary>A nuspec shared-framework reference is not allowed by the allow-list.</summary>
    Framework,

    /// <summary>The tool settings do not match the command of the layout.</summary>
    Tool,
}

/// <summary>One defect found by <see cref="PackageVerifier"/>. It prints as <c>Package.1.0.0.nupkg: code: message</c>.</summary>
/// <param name="Package">The file name of the package.</param>
/// <param name="Kind">What kind of defect it is.</param>
/// <param name="Message">What is wrong, naming the file or property.</param>
internal sealed record PackageFinding(string Package, PackageFindingKind Kind, string Message)
{
    /// <summary>The short name of <see cref="Kind"/> that the command prints.</summary>
    public string Code => Kind switch
    {
        PackageFindingKind.UnknownPackage => "unknown-package",
        PackageFindingKind.PackageName => "package-name",
        PackageFindingKind.MissingFile => "missing-file",
        PackageFindingKind.UnexpectedFile => "unexpected-file",
        PackageFindingKind.Metadata => "metadata",
        PackageFindingKind.License => "license",
        PackageFindingKind.Symbols => "symbols",
        PackageFindingKind.Dependency => "dependency",
        PackageFindingKind.Framework => "framework",
        PackageFindingKind.Tool => "tool",
        _ => Kind.ToString(),
    };

    public override string ToString()
    {
        return $"{Package}: {Code}: {Message}";
    }
}

/// <summary>The outcome of verifying a folder of packages.</summary>
internal sealed class PackageVerification
{
    public PackageVerification(int packagesVerified, IReadOnlyList<string> skipped, IReadOnlyList<PackageFinding> findings)
    {
        PackagesVerified = packagesVerified;
        Skipped = skipped;
        Findings = findings;
    }

    /// <summary>The number of <c>.nupkg</c> files that were checked against a layout.</summary>
    public int PackagesVerified { get; }

    /// <summary>The file names of the packages that were not checked because they are never published.</summary>
    public IReadOnlyList<string> Skipped { get; }

    /// <summary>Every defect, ordered by package and then in the order of the checks.</summary>
    public IReadOnlyList<PackageFinding> Findings { get; }

    public bool Passed => Findings.Count == 0;
}

/// <summary>
/// Checks the packages of a pack run against the layout of their kind (FR-PLT-048, TR-PLT-003, T02.06.06): every required
/// file is there (README, icon, <c>LICENSE</c>, <c>THIRD-PARTY-NOTICES.md</c> and the files of the kind: <c>lib/net10.0/&lt;id&gt;.dll</c>
/// with its XML documentation for a library, <c>analyzers/dotnet/cs/</c> for an analyzer, <c>tools/net10.0/any/</c> for a tool,
/// <c>runtimes/&lt;rid&gt;/native/</c> and <c>buildTransitive/</c> for the native package, nothing but dependencies for the meta-package),
/// no other file exists, the nuspec declares the license expression <c>MIT</c>, its readme and icon, a library has its
/// <c>.snupkg</c>, and every dependency and shared-framework reference of the nuspec passes the allow-list of T02.02.01. Each
/// defect is reported once, so a fixture with one defect yields one finding.
/// </summary>
internal sealed class PackageVerifier
{
    // The file names of PackageReadmeFile and PackageIcon in eng/Packaging.props.
    private const string ReadmeFile = "README.md";
    private const string IconFile = "package-icon.png";
    private const string ToolSettingsFile = "tools/net10.0/any/DotnetToolSettings.xml";
    private const string ToolFolder = "tools/net10.0/any/";

    private readonly PackageLayouts _layouts;
    private readonly AllowList _allowList;

    public PackageVerifier(PackageLayouts layouts, AllowList allowList)
    {
        _layouts = layouts;
        _allowList = allowList;
    }

    /// <summary>Verifies every <c>.nupkg</c> of a folder (not its subfolders) together with the <c>.snupkg</c> files next to them.</summary>
    public PackageVerification VerifyFolder(string folder)
    {
        if (!Directory.Exists(folder))
        {
            throw new DirectoryNotFoundException($"package folder not found: {folder}");
        }

        SortedDictionary<string, string> packages = new(StringComparer.Ordinal);
        SortedDictionary<string, string> symbols = new(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly))
        {
            string extension = Path.GetExtension(file);
            if (string.Equals(extension, ".nupkg", StringComparison.OrdinalIgnoreCase))
            {
                packages.Add(Path.GetFileName(file), file);
            }
            else if (string.Equals(extension, ".snupkg", StringComparison.OrdinalIgnoreCase))
            {
                symbols.Add(Path.GetFileName(file), file);
            }
        }

        Dictionary<string, HashSet<string>> graph = ReadDependencyGraph(packages.Values);
        List<PackageFinding> findings = [];
        List<string> skipped = [];
        int verified = 0;
        foreach ((string name, string file) in packages)
        {
            if (VerifyPackage(name, file, folder, graph, findings))
            {
                verified++;
            }
            else
            {
                skipped.Add(name);
            }
        }

        foreach (string symbolName in symbols.Keys)
        {
            string packageName = symbolName[..^".snupkg".Length] + ".nupkg";
            if (!packages.ContainsKey(packageName))
            {
                findings.Add(new PackageFinding(symbolName, PackageFindingKind.Symbols, $"symbol package without a matching {packageName} in the folder"));
            }
        }

        return new PackageVerification(verified, skipped, findings);
    }

    /// <summary>Verifies one package file. Returns false when the package is one that is never published and so was not checked.</summary>
    private bool VerifyPackage(string name, string file, string folder, Dictionary<string, HashSet<string>> graph, List<PackageFinding> findings)
    {
        ZipArchive archive;
        try
        {
            archive = ZipFile.OpenRead(file);
        }
        catch (InvalidDataException exception)
        {
            findings.Add(new PackageFinding(name, PackageFindingKind.UnknownPackage, "not a readable package: " + exception.Message));
            return true;
        }

        using (archive)
        {
            List<string> entries = [];
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                // NuGet stores entry names percent-encoded; the layouts are written in plain paths.
                string entryName = Uri.UnescapeDataString(entry.FullName);
                if (!entryName.EndsWith('/'))
                {
                    entries.Add(entryName);
                }
            }

            List<string> nuspecNames = [.. entries.Where(static e => !e.Contains('/', StringComparison.Ordinal) && e.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase))];
            if (nuspecNames.Count != 1)
            {
                findings.Add(new PackageFinding(name, PackageFindingKind.Metadata, $"expected exactly one .nuspec at the root of the package, found {nuspecNames.Count.ToString(CultureInfo.InvariantCulture)}"));
                return true;
            }

            Nuspec? nuspec = ReadNuspec(archive, nuspecNames[0], name, findings);
            if (nuspec is null)
            {
                return true;
            }

            if (_layouts.IsUnpublished(nuspec.Id))
            {
                return false;
            }

            PackageLayoutEntry? layout = _layouts.Find(nuspec.Id);
            if (layout is null)
            {
                findings.Add(new PackageFinding(name, PackageFindingKind.UnknownPackage, $"package ID '{nuspec.Id}' has no entry in {PackageLayouts.DefaultRelativePath}; add it with its kind, or list it as unpublished"));
                return true;
            }

            string expectedName = nuspec.Id + "." + nuspec.Version + ".nupkg";
            if (!string.Equals(name, expectedName, StringComparison.OrdinalIgnoreCase))
            {
                findings.Add(new PackageFinding(name, PackageFindingKind.PackageName, $"the file name does not match the nuspec: expected {expectedName}"));
            }

            CheckFiles(name, nuspec, layout, entries, findings);
            CheckMetadata(name, nuspec, layout, entries, findings);
            CheckTool(name, archive, layout, entries, findings);
            CheckSymbols(name, folder, nuspec, layout, findings);
            CheckDependencies(name, nuspec, graph, findings);
        }

        return true;
    }

    private void CheckFiles(string name, Nuspec nuspec, PackageLayoutEntry layout, List<string> entries, List<PackageFinding> findings)
    {
        PackageKindLayout kind = layout.Kind;
        HashSet<string> present = new(entries, StringComparer.Ordinal);
        foreach (string pattern in _layouts.CommonRequired.Concat(kind.Required))
        {
            string required = pattern.Replace("{id}", nuspec.Id, StringComparison.Ordinal);
            if (!present.Contains(required))
            {
                findings.Add(new PackageFinding(name, PackageFindingKind.MissingFile, $"required file '{required}' is missing (layout of kind '{kind.Name}')"));
            }
        }

        IEnumerable<string> further = kind.RequiredWith
            .Where(condition => entries.Exists(PackageLayouts.CompilePattern(condition.Key, nuspec.Id).IsMatch))
            .SelectMany(static condition => condition.Value);
        foreach (string required in further.Select(pattern => pattern.Replace("{id}", nuspec.Id, StringComparison.Ordinal)).Where(required => !present.Contains(required)))
        {
            findings.Add(new PackageFinding(name, PackageFindingKind.MissingFile, $"required file '{required}' is missing (layout of kind '{kind.Name}', for the other files of the package)"));
        }

        List<Regex> allowed =
        [
            .. _layouts.CommonRequired.Concat(_layouts.CommonAllowed).Concat(kind.Required).Concat(kind.Allowed).Concat(kind.RequiredWith.Values.SelectMany(static files => files)).Select(pattern => PackageLayouts.CompilePattern(pattern, nuspec.Id)),
        ];
        foreach (string entry in entries.Order(StringComparer.Ordinal))
        {
            if (!allowed.Exists(expression => expression.IsMatch(entry)))
            {
                findings.Add(new PackageFinding(name, PackageFindingKind.UnexpectedFile, $"unexpected file '{entry}': the layout of kind '{kind.Name}' does not list it"));
            }
        }
    }

    private void CheckMetadata(string name, Nuspec nuspec, PackageLayoutEntry layout, List<string> entries, List<PackageFinding> findings)
    {
        PackageKindLayout kind = layout.Kind;
        if (nuspec.LicenseType != "expression" || !string.Equals(nuspec.License, _layouts.License, StringComparison.Ordinal))
        {
            string found = nuspec.License is null
                ? "none"
                : $"{nuspec.LicenseType ?? "text"} '{nuspec.License}'";
            findings.Add(new PackageFinding(name, PackageFindingKind.License, $"the nuspec must declare the license expression {_layouts.License} (FR-PLT-042), found {found}"));
        }

        // A missing file is reported by CheckFiles; the nuspec element is only compared when the file is there.
        if (entries.Contains(ReadmeFile, StringComparer.Ordinal) && !string.Equals(nuspec.Readme, ReadmeFile, StringComparison.Ordinal))
        {
            findings.Add(new PackageFinding(name, PackageFindingKind.Metadata, $"the nuspec must name {ReadmeFile} in <readme>, found {Quote(nuspec.Readme)}"));
        }

        if (entries.Contains(IconFile, StringComparer.Ordinal) && !string.Equals(nuspec.Icon, IconFile, StringComparison.Ordinal))
        {
            findings.Add(new PackageFinding(name, PackageFindingKind.Metadata, $"the nuspec must name {IconFile} in <icon>, found {Quote(nuspec.Icon)}"));
        }

        if (kind.DevelopmentDependency && !nuspec.DevelopmentDependency)
        {
            findings.Add(new PackageFinding(name, PackageFindingKind.Metadata, $"a package of kind '{kind.Name}' must be a development dependency (<developmentDependency>true</developmentDependency>, FR-PLT-046)"));
        }

        string[] foreignTypes = [.. nuspec.PackageTypes.Where(type => !string.Equals(type, "Dependency", StringComparison.OrdinalIgnoreCase) && !string.Equals(type, kind.PackageType, StringComparison.OrdinalIgnoreCase))];
        if (kind.PackageType is not null && !nuspec.PackageTypes.Contains(kind.PackageType, StringComparer.OrdinalIgnoreCase))
        {
            findings.Add(new PackageFinding(name, PackageFindingKind.Metadata, $"a package of kind '{kind.Name}' must have the package type {kind.PackageType}"));
        }

        foreach (string type in foreignTypes)
        {
            findings.Add(new PackageFinding(name, PackageFindingKind.Metadata, $"package type {type} does not belong to kind '{kind.Name}'"));
        }
    }

    private static void CheckTool(string name, ZipArchive archive, PackageLayoutEntry layout, List<string> entries, List<PackageFinding> findings)
    {
        if (layout.Command is null || !entries.Contains(ToolSettingsFile, StringComparer.Ordinal))
        {
            return;
        }

        XDocument settings;
        try
        {
            ZipArchiveEntry entry = archive.Entries.First(e => string.Equals(Uri.UnescapeDataString(e.FullName), ToolSettingsFile, StringComparison.Ordinal));
            using Stream stream = entry.Open();
            settings = XDocument.Load(stream);
        }
        catch (XmlException exception)
        {
            findings.Add(new PackageFinding(name, PackageFindingKind.Tool, $"{ToolSettingsFile} is not valid XML: {exception.Message}"));
            return;
        }

        XElement? command = settings.Descendants().FirstOrDefault(static e => e.Name.LocalName == "Command");
        string? commandName = command?.Attribute("Name")?.Value;
        if (!string.Equals(commandName, layout.Command, StringComparison.Ordinal))
        {
            findings.Add(new PackageFinding(name, PackageFindingKind.Tool, $"the tool command must be '{layout.Command}' (FR-PLT-046), found {Quote(commandName)}"));
            return;
        }

        string? entryPoint = command?.Attribute("EntryPoint")?.Value;
        if (string.IsNullOrEmpty(entryPoint) || !entries.Contains(ToolFolder + entryPoint, StringComparer.Ordinal))
        {
            findings.Add(new PackageFinding(name, PackageFindingKind.Tool, $"the entry point {Quote(entryPoint)} of the tool command is not in {ToolFolder}"));
        }
    }

    private static void CheckSymbols(string name, string folder, Nuspec nuspec, PackageLayoutEntry layout, List<PackageFinding> findings)
    {
        PackageKindLayout kind = layout.Kind;
        string symbolName = name[..^".nupkg".Length] + ".snupkg";
        string symbolFile = Path.Combine(folder, symbolName);
        bool exists = File.Exists(symbolFile);
        if (!exists)
        {
            if (kind.Symbols == SymbolRequirement.Required)
            {
                findings.Add(new PackageFinding(name, PackageFindingKind.Symbols, $"no symbol package {symbolName} next to the package (a package of kind '{kind.Name}' has one, FR-PLT-043)"));
            }

            return;
        }

        if (kind.Symbols == SymbolRequirement.None)
        {
            findings.Add(new PackageFinding(name, PackageFindingKind.Symbols, $"unexpected symbol package {symbolName}: a package of kind '{kind.Name}' has none"));
            return;
        }

        try
        {
            using ZipArchive symbols = ZipFile.OpenRead(symbolFile);
            HashSet<string> present = new(symbols.Entries.Select(static e => Uri.UnescapeDataString(e.FullName)), StringComparer.Ordinal);
            foreach (string pattern in kind.SymbolFiles)
            {
                string required = pattern.Replace("{id}", nuspec.Id, StringComparison.Ordinal);
                if (!present.Contains(required))
                {
                    findings.Add(new PackageFinding(name, PackageFindingKind.Symbols, $"the symbol package {symbolName} does not contain '{required}'"));
                }
            }
        }
        catch (InvalidDataException exception)
        {
            findings.Add(new PackageFinding(name, PackageFindingKind.Symbols, $"the symbol package {symbolName} is not a readable package: {exception.Message}"));
        }
    }

    /// <summary>
    /// The dependencies between the PowerSharp packages of the folder, from their nuspec files: package ID to the IDs of the
    /// PowerSharp packages it depends on. A package that cannot be read is left out; it has its own finding.
    /// </summary>
    private Dictionary<string, HashSet<string>> ReadDependencyGraph(IEnumerable<string> files)
    {
        Dictionary<string, HashSet<string>> graph = new(StringComparer.OrdinalIgnoreCase);
        foreach (string file in files)
        {
            try
            {
                using ZipArchive archive = ZipFile.OpenRead(file);
                string[] names = [.. archive.Entries.Select(static e => Uri.UnescapeDataString(e.FullName)).Where(static e => !e.Contains('/', StringComparison.Ordinal) && e.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase))];
                if (names.Length == 1 && ReadNuspec(archive, names[0], Path.GetFileName(file), []) is Nuspec nuspec)
                {
                    graph[nuspec.Id] = [.. nuspec.Dependencies.Keys.Where(id => _layouts.Find(id) is not null)];
                }
            }
            catch (InvalidDataException)
            {
                // Reported by the verification of the package itself.
            }
        }

        return graph;
    }

    /// <summary>
    /// True when the allow-list entry allows <paramref name="packageId"/> to declare its dependency: the package is named by the
    /// entry, or it reaches a named package through its dependencies on other PowerSharp packages. The second case is the rule of
    /// the closure audit ("a project that references the named package inherits what it brings in", spec 02 section 2.1), and it
    /// is also what NuGet writes: with central transitive pinning the nuspec of a package lists the packages that its
    /// PowerSharp dependencies bring in.
    /// </summary>
    private static bool IsAllowedFor(AllowListEntry entry, string packageId, Dictionary<string, HashSet<string>> graph)
    {
        if (entry.IsAllowedIn(packageId))
        {
            return true;
        }

        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase) { packageId };
        Queue<string> queue = new();
        queue.Enqueue(packageId);
        while (queue.Count > 0)
        {
            if (!graph.TryGetValue(queue.Dequeue(), out HashSet<string>? dependencies))
            {
                continue;
            }

            foreach (string dependency in dependencies)
            {
                if (seen.Add(dependency))
                {
                    if (entry.IsAllowedIn(dependency))
                    {
                        return true;
                    }

                    queue.Enqueue(dependency);
                }
            }
        }

        return false;
    }

    private void CheckDependencies(string name, Nuspec nuspec, Dictionary<string, HashSet<string>> graph, List<PackageFinding> findings)
    {
        foreach ((string id, string version) in nuspec.Dependencies)
        {
            // Another package of the same release (a project reference of the library): it has its own layout and is verified itself.
            if (_layouts.Find(id) is not null)
            {
                continue;
            }

            string display = version.Length == 0 ? id : $"{id} {version}";
            AllowListEntry? entry = _allowList.Find(AllowListKind.Package, id);
            if (entry is null)
            {
                findings.Add(new PackageFinding(name, PackageFindingKind.Dependency, $"dependency {display} is not in the allow-list ({AllowList.DefaultRelativePath}, FR-PLT-001)"));
            }
            else if (entry.Scope == AllowListScope.Build)
            {
                findings.Add(new PackageFinding(name, PackageFindingKind.Dependency, $"dependency {display} is a build-time package and must not be a runtime dependency (FR-PLT-007)"));
            }
            else if (!IsAllowedFor(entry, nuspec.Id, graph))
            {
                findings.Add(new PackageFinding(name, PackageFindingKind.Dependency, $"dependency {display} is allowed only in {entry.DescribeAllowedIn()} and the packages that depend on them"));
            }
        }

        foreach (string framework in nuspec.FrameworkReferences)
        {
            AllowListEntry? entry = _allowList.Find(AllowListKind.Framework, framework);
            if (entry is null)
            {
                findings.Add(new PackageFinding(name, PackageFindingKind.Framework, $"framework reference {framework} is not in the allow-list ({AllowList.DefaultRelativePath}, FR-PLT-006)"));
            }
            else if (!IsAllowedFor(entry, nuspec.Id, graph))
            {
                findings.Add(new PackageFinding(name, PackageFindingKind.Framework, $"framework reference {framework} is allowed only in {entry.DescribeAllowedIn()} and the packages that depend on them"));
            }
        }
    }

    private static Nuspec? ReadNuspec(ZipArchive archive, string entryName, string name, List<PackageFinding> findings)
    {
        try
        {
            ZipArchiveEntry entry = archive.Entries.First(e => string.Equals(Uri.UnescapeDataString(e.FullName), entryName, StringComparison.Ordinal));
            using Stream stream = entry.Open();
            var document = XDocument.Load(stream);
            XElement? metadata = document.Root?.Elements().FirstOrDefault(static e => e.Name.LocalName == "metadata");
            string? id = metadata?.Elements().FirstOrDefault(static e => e.Name.LocalName == "id")?.Value.Trim();
            string? version = metadata?.Elements().FirstOrDefault(static e => e.Name.LocalName == "version")?.Value.Trim();
            if (metadata is null || string.IsNullOrEmpty(id) || string.IsNullOrEmpty(version))
            {
                findings.Add(new PackageFinding(name, PackageFindingKind.Metadata, $"{entryName} has no package id and version"));
                return null;
            }

            return Nuspec.From(metadata, id, version);
        }
        catch (XmlException exception)
        {
            findings.Add(new PackageFinding(name, PackageFindingKind.Metadata, $"{entryName} is not valid XML: {exception.Message}"));
            return null;
        }
    }

    private static string Quote(string? value)
    {
        return value is null ? "none" : $"'{value}'";
    }

    /// <summary>The parts of a nuspec the verifier compares.</summary>
    private sealed class Nuspec
    {
        private Nuspec(string id, string version)
        {
            Id = id;
            Version = version;
        }

        public string Id { get; }

        public string Version { get; }

        public string? License { get; private set; }

        public string? LicenseType { get; private set; }

        public string? Readme { get; private set; }

        public string? Icon { get; private set; }

        public bool DevelopmentDependency { get; private set; }

        public List<string> PackageTypes { get; } = [];

        /// <summary>The distinct dependencies of every target framework group, as ID and version range.</summary>
        public SortedDictionary<string, string> Dependencies { get; } = new(StringComparer.OrdinalIgnoreCase);

        public SortedSet<string> FrameworkReferences { get; } = new(StringComparer.OrdinalIgnoreCase);

        public static Nuspec From(XElement metadata, string id, string version)
        {
            var nuspec = new Nuspec(id, version);
            foreach (XElement element in metadata.Elements())
            {
                switch (element.Name.LocalName)
                {
                    case "license":
                        nuspec.License = element.Value.Trim();
                        nuspec.LicenseType = (string?)element.Attribute("type");
                        break;
                    case "readme":
                        nuspec.Readme = element.Value.Trim();
                        break;
                    case "icon":
                        nuspec.Icon = element.Value.Trim();
                        break;
                    case "developmentDependency":
                        nuspec.DevelopmentDependency = string.Equals(element.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase);
                        break;
                    case "packageTypes":
                        nuspec.PackageTypes.AddRange(element.Elements().Where(static e => e.Name.LocalName == "packageType").Select(static e => (string?)e.Attribute("name") ?? string.Empty));
                        break;
                    case "dependencies":
                        foreach (XElement dependency in element.Descendants().Where(static e => e.Name.LocalName == "dependency"))
                        {
                            string? dependencyId = (string?)dependency.Attribute("id");
                            if (!string.IsNullOrEmpty(dependencyId))
                            {
                                nuspec.Dependencies.TryAdd(dependencyId, (string?)dependency.Attribute("version") ?? string.Empty);
                            }
                        }

                        break;
                    case "frameworkReferences":
                        foreach (XElement reference in element.Descendants().Where(static e => e.Name.LocalName == "frameworkReference"))
                        {
                            string? referenceName = (string?)reference.Attribute("name");
                            if (!string.IsNullOrEmpty(referenceName))
                            {
                                nuspec.FrameworkReferences.Add(referenceName);
                            }
                        }

                        break;
                    default:
                        break;
                }
            }

            return nuspec;
        }
    }
}
