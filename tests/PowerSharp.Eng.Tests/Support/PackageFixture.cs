// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;

namespace PowerSharp.Eng.Tests.Support;

/// <summary>
/// A fixture NuGet package written as a zip file: a correct package of one kind of eng/package-layouts.json, which a test then
/// damages (removes a file, adds a file, drops the license expression, adds a dependency). The factory methods return a
/// package that the verifier accepts; the mutators return the same instance so a test reads as one sentence.
/// </summary>
internal sealed class PackageFixture
{
    private readonly SortedDictionary<string, byte[]> _entries = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, byte[]> _symbolEntries = new(StringComparer.Ordinal);
    private readonly List<(string Id, string Version)> _dependencies = [];
    private readonly List<string> _frameworks = [];
    private readonly List<string> _packageTypes = [];
    private string? _licenseElement = "<license type=\"expression\">MIT</license>";
    private string? _readmeElement = "<readme>README.md</readme>";
    private string? _iconElement = "<icon>package-icon.png</icon>";
    private bool _developmentDependency;
    private bool _hasSymbols;
    private bool _dependencyGroup = true;

    private PackageFixture(string id, string version)
    {
        Id = id;
        Version = version;
    }

    public string Id { get; }

    public string Version { get; }

    /// <summary>The file name of the package, <c>Id.Version.nupkg</c>.</summary>
    public string FileName => Id + "." + Version + ".nupkg";

    /// <summary>A library: assembly, documentation, the common files and a symbol package.</summary>
    public static PackageFixture Library(string id = "PowerSharp.Primitives", string version = "0.1.0-dev")
    {
        return new PackageFixture(id, version).AddCommonFiles().Add("lib/net10.0/" + id + ".dll").Add("lib/net10.0/" + id + ".xml").WithSymbols("lib/net10.0/" + id + ".pdb");
    }

    /// <summary>The native binding package: the library shape plus native assets, the notices and SBOM of their crates and a buildTransitive file.</summary>
    public static PackageFixture Native(string id = "PowerSharp.Rendering.Native", string version = "0.1.0-dev")
    {
        return Library(id, version).Add("runtimes/linux-x64/native/libpowersharp_native.so").Add("runtimes/win-x64/native/powersharp_native.dll").Add("buildTransitive/" + id + ".targets").Add("THIRD-PARTY-NOTICES.txt").Add("native.spdx.json");
    }

    /// <summary>An analyzer: the assembly under analyzers/dotnet/cs/, a development dependency, no symbol package.</summary>
    public static PackageFixture Analyzer(string id = "PowerSharp.Generators", string version = "0.1.0-dev")
    {
        PackageFixture package = new PackageFixture(id, version).AddCommonFiles().Add("analyzers/dotnet/cs/" + id + ".dll");
        package._developmentDependency = true;
        package._dependencyGroup = false;
        return package;
    }

    /// <summary>A .NET tool with the command <paramref name="command"/> and its entry point assembly.</summary>
    public static PackageFixture Tool(string id = "PowerSharp.Cli", string command = "powersharp", string version = "0.1.0-dev")
    {
        PackageFixture package = new PackageFixture(id, version).AddCommonFiles();
        package.AddText("tools/net10.0/any/DotnetToolSettings.xml", $"<DotNetCliTool Version=\"1\"><Commands><Command Name=\"{command}\" EntryPoint=\"{id}.dll\" Runner=\"dotnet\" /></Commands></DotNetCliTool>");
        package.Add("tools/net10.0/any/" + id + ".dll").Add("tools/net10.0/any/" + id + ".deps.json").Add("tools/net10.0/any/" + id + ".runtimeconfig.json").Add("tools/net10.0/any/" + id + ".xml");
        package._packageTypes.Add("DotnetTool");
        return package;
    }

    /// <summary>A meta-package: the common files and dependencies only.</summary>
    public static PackageFixture Meta(string id = "PowerSharp.All", string version = "0.1.0-dev")
    {
        PackageFixture package = new PackageFixture(id, version).AddCommonFiles();
        package.WithDependency("PowerSharp.Primitives", "[0.1.0-dev, )");
        return package;
    }

    /// <summary>Adds an entry with placeholder content.</summary>
    public PackageFixture Add(string entry)
    {
        _entries[entry] = Encoding.UTF8.GetBytes("fixture content of " + entry);
        return this;
    }

    /// <summary>Adds a text entry.</summary>
    public PackageFixture AddText(string entry, string content)
    {
        _entries[entry] = Encoding.UTF8.GetBytes(content);
        return this;
    }

    /// <summary>Removes an entry; it must exist, so a test cannot damage the wrong file.</summary>
    public PackageFixture Without(string entry)
    {
        if (!_entries.Remove(entry))
        {
            throw new InvalidOperationException($"the fixture package {Id} has no entry '{entry}'");
        }

        return this;
    }

    /// <summary>Gives the package a symbol package that contains <paramref name="files"/>.</summary>
    public PackageFixture WithSymbols(params string[] files)
    {
        _hasSymbols = true;
        _symbolEntries.Clear();
        foreach (string file in files)
        {
            _symbolEntries[file] = Encoding.UTF8.GetBytes("fixture symbols of " + file);
        }

        return this;
    }

    /// <summary>Removes the symbol package.</summary>
    public PackageFixture WithoutSymbols()
    {
        _hasSymbols = false;
        return this;
    }

    /// <summary>Replaces the license element of the nuspec; null leaves it out.</summary>
    public PackageFixture WithLicenseElement(string? element)
    {
        _licenseElement = element;
        return this;
    }

    /// <summary>Replaces the readme element of the nuspec; null leaves it out.</summary>
    public PackageFixture WithReadmeElement(string? element)
    {
        _readmeElement = element;
        return this;
    }

    /// <summary>Replaces the icon element of the nuspec; null leaves it out.</summary>
    public PackageFixture WithIconElement(string? element)
    {
        _iconElement = element;
        return this;
    }

    public PackageFixture WithDevelopmentDependency(bool value)
    {
        _developmentDependency = value;
        return this;
    }

    public PackageFixture WithPackageType(string type)
    {
        _packageTypes.Add(type);
        return this;
    }

    public PackageFixture WithDependency(string id, string version = "[1.0.0, )")
    {
        _dependencies.Add((id, version));
        return this;
    }

    public PackageFixture WithFrameworkReference(string name)
    {
        _frameworks.Add(name);
        return this;
    }

    /// <summary>Writes the nupkg (and the snupkg when the package has symbols) into <paramref name="folder"/> under the standard file names; returns the nupkg path.</summary>
    public string WriteTo(string folder, string? fileName = null)
    {
        Directory.CreateDirectory(folder);
        string baseName = Path.GetFileNameWithoutExtension(fileName ?? FileName);
        string nupkg = Path.Combine(folder, baseName + ".nupkg");

        SortedDictionary<string, byte[]> entries = new(_entries, StringComparer.Ordinal)
        {
            [Id + ".nuspec"] = Encoding.UTF8.GetBytes(Nuspec()),
            ["_rels/.rels"] = "<Relationships />"u8.ToArray(),
            ["[Content_Types].xml"] = "<Types />"u8.ToArray(),
            ["package/services/metadata/core-properties/nuget.psmdcp"] = "<coreProperties />"u8.ToArray(),
        };
        WriteZip(nupkg, entries);

        if (_hasSymbols)
        {
            SortedDictionary<string, byte[]> symbols = new(_symbolEntries, StringComparer.Ordinal)
            {
                [Id + ".nuspec"] = Encoding.UTF8.GetBytes(Nuspec()),
                ["_rels/.rels"] = "<Relationships />"u8.ToArray(),
                ["[Content_Types].xml"] = "<Types />"u8.ToArray(),
            };
            WriteZip(Path.Combine(folder, baseName + ".snupkg"), symbols);
        }

        return nupkg;
    }

    /// <summary>Writes a zip file with the given entries (also used for packages the test damages on purpose).</summary>
    public static void WriteZip(string path, IEnumerable<KeyValuePair<string, byte[]>> entries)
    {
        using FileStream stream = File.Create(path);
        using ZipArchive archive = new(stream, ZipArchiveMode.Create);
        foreach ((string name, byte[] content) in entries)
        {
            ZipArchiveEntry entry = archive.CreateEntry(name, CompressionLevel.Optimal);
            entry.LastWriteTime = new DateTimeOffset(2026, 1, 2, 3, 4, 6, TimeSpan.Zero);
            using Stream data = entry.Open();
            data.Write(content);
        }
    }

    private PackageFixture AddCommonFiles()
    {
        return AddText("README.md", "# " + Id).Add("package-icon.png").AddText("LICENSE", "MIT License").AddText("THIRD-PARTY-NOTICES.md", "# Notices")
            .Add("_manifest/spdx_2.2/manifest.spdx.json").Add("_manifest/spdx_2.2/manifest.spdx.json.sha256");
    }

    private string Nuspec()
    {
        StringBuilder text = new();
        text.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
        text.Append("<package xmlns=\"http://schemas.microsoft.com/packaging/2012/06/nuspec.xsd\"><metadata>");
        text.Append("<id>").Append(Id).Append("</id><version>").Append(Version).Append("</version>");
        text.Append("<authors>PowerSharp contributors</authors><description>A fixture package.</description>");
        if (_developmentDependency)
        {
            text.Append("<developmentDependency>true</developmentDependency>");
        }

        text.Append(_licenseElement).Append(_iconElement).Append(_readmeElement);
        if (_packageTypes.Count > 0)
        {
            text.Append("<packageTypes>");
            foreach (string type in _packageTypes)
            {
                text.Append("<packageType name=\"").Append(type).Append("\" />");
            }

            text.Append("</packageTypes>");
        }

        if (_dependencyGroup || _dependencies.Count > 0)
        {
            text.Append("<dependencies><group targetFramework=\"net10.0\">");
            foreach ((string id, string version) in _dependencies)
            {
                text.Append("<dependency id=\"").Append(id).Append("\" version=\"").Append(version).Append("\" exclude=\"Build,Analyzers\" />");
            }

            text.Append("</group></dependencies>");
        }

        if (_frameworks.Count > 0)
        {
            text.Append("<frameworkReferences><group targetFramework=\"net10.0\">");
            foreach (string framework in _frameworks)
            {
                text.Append("<frameworkReference name=\"").Append(framework).Append("\" />");
            }

            text.Append("</group></frameworkReferences>");
        }

        text.Append("</metadata></package>");
        return text.ToString();
    }
}
