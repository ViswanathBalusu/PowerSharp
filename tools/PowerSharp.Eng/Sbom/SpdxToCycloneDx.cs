// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PowerSharp.Eng.Sbom;

/// <summary>
/// Derives a CycloneDX 1.6 JSON SBOM from an SPDX 2.2 manifest of Microsoft.Sbom.Targets (FR-PLT-044, T02.06.04). The described
/// package becomes <c>metadata.component</c> with its files as sub-components, every other package a <c>pkg:nuget</c> component, and
/// the <c>DEPENDS_ON</c> relationships the dependency graph. The manifest of the tool carries no licenses and leaves out project
/// references, so licenses and package hashes come from the NuGet package folder (offline) and the dependencies declared by the
/// nuspec of the package (and, for a tool, the libraries it bundles) are added. A dependency that the folder does not hold, such as a
/// PowerSharp package of the same pack run, takes them from <see cref="AddSibling"/>. The result depends on the inputs alone.
/// </summary>
internal sealed class SpdxToCycloneDx
{
    private const string PurlPrefix = "pkg:nuget/";

    private readonly string? _packageFolder;
    private readonly Dictionary<string, (NuspecInfo Nuspec, string Sha256)> _siblings = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates a converter; <paramref name="packageFolder"/> is a NuGet global packages folder, or null.</summary>
    public SpdxToCycloneDx(string? packageFolder)
    {
        _packageFolder = packageFolder;
    }

    /// <summary>Makes the license, the hash and the dependencies of a package of the same pack run known to later conversions.</summary>
    public void AddSibling(string name, string version, NuspecInfo nuspec, string sha256)
    {
        _siblings[Purl(name, version)] = (nuspec, sha256);
    }

    /// <summary>
    /// Converts one manifest. <paramref name="nuspec"/> is the nuspec of the described package and
    /// <paramref name="packageSha256"/> the hash of its <c>.nupkg</c>; both may be null. <paramref name="bundled"/> are the
    /// libraries a tool package carries inside it.
    /// </summary>
    /// <exception cref="InvalidDataException">The manifest does not describe one package.</exception>
    public byte[] Convert(JsonElement spdx, NuspecInfo? nuspec, string? packageSha256, IReadOnlyList<PackageDependency>? bundled = null)
    {
        Dictionary<string, JsonElement> packages = new(StringComparer.Ordinal);
        foreach (JsonElement package in Array(spdx, "packages"))
        {
            packages[Text(package, "SPDXID")] = package;
        }

        string rootId = Array(spdx, "documentDescribes").Select(static e => e.GetString()!).FirstOrDefault() ?? string.Empty;
        if (!packages.TryGetValue(rootId, out JsonElement root))
        {
            throw new InvalidDataException("the SPDX document describes no package");
        }

        string rootName = Text(root, "name");
        string rootVersion = Text(root, "versionInfo");
        string rootRef = Purl(rootName, rootVersion);

        // The tool lists the package itself a second time as a detected component; both are the root.
        Dictionary<string, string> references = new(StringComparer.Ordinal) { [rootId] = rootRef };
        SortedDictionary<string, JsonObject> components = new(StringComparer.Ordinal);
        foreach ((string id, JsonElement package) in packages)
        {
            if (id == rootId)
            {
                continue;
            }

            string purl = Array(package, "externalRefs")
                .Where(static r => Text(r, "referenceType") == "purl")
                .Select(static r => Text(r, "referenceLocator"))
                .FirstOrDefault(static p => p.StartsWith(PurlPrefix, StringComparison.Ordinal)) ?? Purl(Text(package, "name"), Text(package, "versionInfo"));
            if (string.Equals(purl, rootRef, StringComparison.OrdinalIgnoreCase))
            {
                references[id] = rootRef;
                continue;
            }

            references[id] = purl;
            components[purl] = Component(Text(package, "name"), Text(package, "versionInfo"), purl, package);
        }

        SortedDictionary<string, SortedSet<string>> graph = new(StringComparer.Ordinal) { [rootRef] = new(StringComparer.Ordinal) };
        foreach (string reference in components.Keys)
        {
            graph[reference] = new(StringComparer.Ordinal);
        }

        foreach (JsonElement relationship in Array(spdx, "relationships"))
        {
            if (Text(relationship, "relationshipType") == "DEPENDS_ON"
                && references.TryGetValue(Text(relationship, "spdxElementId"), out string? from)
                && references.TryGetValue(Text(relationship, "relatedSpdxElement"), out string? to)
                && from != to)
            {
                graph[from].Add(to);
            }
        }

        foreach (PackageDependency dependency in (nuspec?.Dependencies ?? []).Concat(bundled ?? []))
        {
            string purl = Purl(dependency.Id, dependency.Version);
            string? listed = components.Keys.FirstOrDefault(k => string.Equals(k, purl, StringComparison.OrdinalIgnoreCase));
            if (listed is null)
            {
                components[purl] = Component(dependency.Id, dependency.Version, purl, spdxPackage: null);
                graph[purl] = new(StringComparer.Ordinal);
            }

            graph[rootRef].Add(listed ?? purl);
        }

        AddTransitiveEdges(components, graph);
        return Write(Document(spdx, root, rootRef, nuspec, packageSha256, components.Values, graph));
    }

    private static List<JsonElement> Array(JsonElement parent, string name)
    {
        return parent.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Array ? [.. value.EnumerateArray()] : [];
    }

    private static string Text(JsonElement parent, string name)
    {
        return parent.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : string.Empty;
    }

    private static string Purl(string name, string version)
    {
        return PurlPrefix + name + "@" + version.Replace("+", "%2B", StringComparison.Ordinal);
    }

    private static JsonArray Hashes(JsonElement element)
    {
        JsonArray hashes = [];
        foreach (JsonElement checksum in Array(element, "checksums").OrderBy(static c => Text(c, "algorithm"), StringComparer.Ordinal))
        {
            string algorithm = Text(checksum, "algorithm");
            if (algorithm is "SHA1" or "SHA256" or "SHA512")
            {
                hashes.Add((JsonNode)Hash("SHA-" + algorithm[3..], Text(checksum, "checksumValue")));
            }
        }

        return hashes;
    }

    private static JsonObject Hash(string algorithm, string content)
    {
        return new() { ["alg"] = algorithm, ["content"] = content };
    }

    private static JsonArray? Licenses(NuspecInfo? nuspec)
    {
        if (nuspec?.LicenseExpression is { } expression)
        {
            return [(JsonNode)new JsonObject { ["expression"] = expression }];
        }

        // A license file or a bare URL names no SPDX identifier.
        return nuspec?.LicenseUrl is { Length: > 0 } url
            ? [(JsonNode)new JsonObject { ["license"] = new JsonObject { ["name"] = "see the license URL", ["url"] = url } }]
            : null;
    }

    private JsonObject Component(string name, string version, string purl, JsonElement? spdxPackage)
    {
        JsonObject component = new()
        {
            ["type"] = "library",
            ["bom-ref"] = purl,
            ["name"] = name,
            ["version"] = version,
            ["purl"] = purl,
        };

        JsonArray hashes = spdxPackage is { } package ? Hashes(package) : [];
        string? folder = CacheFolder(name, version);
        if (folder is not null)
        {
            // The .sha512 file of the global packages folder holds the hash of the .nupkg in Base64.
            string hashFile = Path.Combine(folder, name.ToLowerInvariant() + "." + version.ToLowerInvariant() + ".nupkg.sha512");
            if (hashes.Count == 0 && File.Exists(hashFile))
            {
                string hex = System.Convert.ToHexStringLower(System.Convert.FromBase64String(File.ReadAllText(hashFile).Trim()));
                hashes.Add((JsonNode)Hash("SHA-512", hex));
            }
        }

        if (hashes.Count == 0 && _siblings.TryGetValue(purl, out (NuspecInfo Nuspec, string Sha256) sibling))
        {
            hashes.Add((JsonNode)Hash("SHA-256", sibling.Sha256));
        }

        if (hashes.Count != 0)
        {
            component["hashes"] = hashes;
        }

        if (Licenses(CachedNuspec(name, version)) is { } licenses)
        {
            component["licenses"] = licenses;
        }

        return component;
    }

    private string? CacheFolder(string name, string version)
    {
        if (_packageFolder is null)
        {
            return null;
        }

        string folder = Path.Combine(_packageFolder, name.ToLowerInvariant(), version.ToLowerInvariant());
        return Directory.Exists(folder) ? folder : null;
    }

    private NuspecInfo? CachedNuspec(string name, string version)
    {
        if (_siblings.TryGetValue(Purl(name, version), out (NuspecInfo Nuspec, string Sha256) sibling))
        {
            return sibling.Nuspec;
        }

        string? folder = CacheFolder(name, version);
        string? path = folder is null ? null : Path.Combine(folder, name.ToLowerInvariant() + ".nuspec");
        if (path is null || !File.Exists(path))
        {
            return null;
        }

        using FileStream stream = File.OpenRead(path);
        return NuspecInfo.Read(stream);
    }

    private void AddTransitiveEdges(SortedDictionary<string, JsonObject> components, SortedDictionary<string, SortedSet<string>> graph)
    {
        Dictionary<string, string> byName = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string reference, JsonObject component) in components)
        {
            byName.TryAdd((string)component["name"]!, reference);
        }

        foreach ((string reference, JsonObject component) in components)
        {
            foreach (PackageDependency dependency in CachedNuspec((string)component["name"]!, (string)component["version"]!)?.Dependencies ?? [])
            {
                if (byName.TryGetValue(dependency.Id, out string? target) && target != reference)
                {
                    graph[reference].Add(target);
                }
            }
        }
    }

    private static JsonObject Document(
        JsonElement spdx,
        JsonElement root,
        string rootRef,
        NuspecInfo? nuspec,
        string? packageSha256,
        IEnumerable<JsonObject> components,
        SortedDictionary<string, SortedSet<string>> graph)
    {
        JsonObject component = new()
        {
            ["type"] = nuspec is { IsTool: true } ? "application" : "library",
            ["bom-ref"] = rootRef,
            ["name"] = Text(root, "name"),
            ["version"] = Text(root, "versionInfo"),
            ["purl"] = rootRef,
        };
        const string Organization = "Organization: ";
        string supplier = Text(root, "supplier");
        if (supplier.StartsWith(Organization, StringComparison.Ordinal))
        {
            component["supplier"] = new JsonObject { ["name"] = supplier[Organization.Length..] };
        }

        if (packageSha256 is not null)
        {
            component["hashes"] = new JsonArray((JsonNode)Hash("SHA-256", packageSha256));
        }

        if (Licenses(nuspec) is { } licenses)
        {
            component["licenses"] = licenses;
        }

        JsonArray files = [];
        foreach (JsonElement file in Array(spdx, "files").OrderBy(static f => Text(f, "fileName"), StringComparer.Ordinal))
        {
            string name = Text(file, "fileName");
            name = name.StartsWith("./", StringComparison.Ordinal) ? name[2..] : name;
            files.Add((JsonNode)new JsonObject { ["type"] = "file", ["bom-ref"] = "file:" + name, ["name"] = name, ["hashes"] = Hashes(file) });
        }

        if (files.Count != 0)
        {
            component["components"] = files;
        }

        JsonObject metadata = new();
        if (spdx.TryGetProperty("creationInfo", out JsonElement creation))
        {
            metadata["timestamp"] = Text(creation, "created");
            JsonArray tools = [];
            foreach (string creator in Array(creation, "creators").Select(static c => c.GetString()!))
            {
                if (creator.StartsWith("Tool: ", StringComparison.Ordinal))
                {
                    tools.Add((JsonNode)new JsonObject { ["type"] = "application", ["name"] = creator["Tool: ".Length..] });
                }
            }

            tools.Add((JsonNode)new JsonObject { ["type"] = "application", ["name"] = "powersharp-eng sbom-convert" });
            metadata["tools"] = new JsonObject { ["components"] = tools };
        }

        metadata["component"] = component;

        JsonArray dependencies = [];
        foreach ((string reference, SortedSet<string> targets) in graph)
        {
            JsonArray dependsOn = [.. targets.Select(static t => (JsonNode)JsonValue.Create(t))];
            dependencies.Add((JsonNode)new JsonObject { ["ref"] = reference, ["dependsOn"] = dependsOn });
        }

        // A version 8 UUID (RFC 9562) of the SPDX namespace, so that the same manifest gives the same serial number.
        byte[] id = SHA256.HashData(Encoding.UTF8.GetBytes(Text(spdx, "documentNamespace") + "\n" + rootRef));
        id[6] = (byte)((id[6] & 0x0F) | 0x80);
        id[8] = (byte)((id[8] & 0x3F) | 0x80);

        return new JsonObject
        {
            ["bomFormat"] = "CycloneDX",
            ["specVersion"] = "1.6",
            ["serialNumber"] = "urn:uuid:" + new Guid(id.AsSpan(0, 16), bigEndian: true).ToString("D"),
            ["version"] = 1,
            ["metadata"] = metadata,
            ["components"] = new JsonArray([.. components.Select(static c => (JsonNode)c)]),
            ["dependencies"] = dependencies,
        };
    }

    private static byte[] Write(JsonObject document)
    {
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream, new JsonWriterOptions { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            document.WriteTo(writer);
        }

        return stream.ToArray();
    }
}
