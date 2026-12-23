// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;

namespace PowerSharp.Eng.Sbom;

/// <summary>A dependency named by a nuspec: the package and the lowest version of its range.</summary>
internal sealed record PackageDependency(string Id, string Version);

/// <summary>What a nuspec says about the license and the dependencies of a package.</summary>
internal sealed record NuspecInfo(string? LicenseExpression, string? LicenseUrl, bool IsTool, IReadOnlyList<PackageDependency> Dependencies)
{
    public static NuspecInfo Read(Stream nuspec)
    {
        XElement metadata = XDocument.Load(nuspec).Root?.Elements().FirstOrDefault(static e => e.Name.LocalName == "metadata")
            ?? throw new InvalidDataException("the nuspec has no metadata element");
        XElement? license = metadata.Elements().FirstOrDefault(static e => e.Name.LocalName == "license");
        string? expression = license is not null && (string?)license.Attribute("type") == "expression" ? license.Value.Trim() : null;
        string? url = metadata.Elements().FirstOrDefault(static e => e.Name.LocalName == "licenseUrl")?.Value.Trim();
        bool tool = metadata.Descendants().Any(static e => e.Name.LocalName == "packageType" && (string?)e.Attribute("name") == "DotnetTool");

        SortedDictionary<string, PackageDependency> dependencies = new(StringComparer.OrdinalIgnoreCase);
        foreach (XElement dependency in metadata.Descendants().Where(static e => e.Name.LocalName == "dependency"))
        {
            string id = (string?)dependency.Attribute("id") ?? string.Empty;
            string range = (string?)dependency.Attribute("version") ?? string.Empty;
            string version = range.TrimStart('[', '(').Split(',')[0].TrimEnd(']', ')').Trim();
            if (id.Length != 0 && version.Length != 0)
            {
                dependencies.TryAdd(id, new PackageDependency(id, version));
            }
        }

        return new NuspecInfo(expression, url, tool, [.. dependencies.Values]);
    }
}
