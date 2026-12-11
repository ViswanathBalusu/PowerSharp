// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml;
using System.Xml.Linq;

namespace PowerSharp.Eng.Dependencies;

/// <summary>How a package declares its license in its <c>.nuspec</c>.</summary>
internal enum PackageLicenseKind
{
    /// <summary><c>&lt;license type="expression"&gt;</c>.</summary>
    Expression,

    /// <summary><c>&lt;license type="file"&gt;</c>: a license file instead of an SPDX expression.</summary>
    File,

    /// <summary>Only the deprecated <c>&lt;licenseUrl&gt;</c>.</summary>
    UrlOnly,

    /// <summary>No license information at all.</summary>
    None,

    /// <summary>The <c>.nuspec</c> was not found in any NuGet package folder.</summary>
    NotFound,
}

/// <summary>The license a package declares: the SPDX expression for <see cref="PackageLicenseKind.Expression"/>, otherwise the file name or URL.</summary>
internal sealed record PackageLicense(PackageLicenseKind Kind, string? Text)
{
    /// <summary>Short text for reports.</summary>
    public string Describe()
    {
        return Kind switch
        {
            PackageLicenseKind.Expression => Text ?? string.Empty,
            PackageLicenseKind.File => "license file " + Text,
            PackageLicenseKind.UrlOnly => "URL only: " + Text,
            PackageLicenseKind.None => "none declared",
            _ => "nuspec not found",
        };
    }
}

/// <summary>
/// Checks the license of every package of a runtime closure against ADR-0009 and FR-PLT-008 (T02.02.05): the
/// <c>.nuspec</c> from the NuGet package folders must declare an SPDX expression that can be satisfied with MIT,
/// Apache-2.0, BSD-2-Clause or BSD-3-Clause only (one <c>OR</c> branch may do), must equal the license recorded
/// in the allow-list entry (a changed license on an update fails), and a package that declares only a license URL
/// or a license file needs a <c>licenseException</c> with reviewer and date in its entry.
/// </summary>
internal sealed class LicenseCheck
{
    private static readonly string[] s_acceptedLicenses = ["MIT", "Apache-2.0", "BSD-2-Clause", "BSD-3-Clause"];

    private readonly AllowList _allowList;
    private readonly IReadOnlyList<string>? _packageFolders;

    /// <param name="allowList">The allow-list that holds the expected licenses and exceptions.</param>
    /// <param name="packageFolders">The NuGet package folders to read nuspecs from; null uses the folders recorded in each assets file, then NuGet's default locations.</param>
    public LicenseCheck(AllowList allowList, IReadOnlyList<string>? packageFolders = null)
    {
        _allowList = allowList;
        _packageFolders = packageFolders;
    }

    /// <summary>The licenses ADR-0009 accepts for dependencies.</summary>
    public static IReadOnlyList<string> AcceptedLicenses => s_acceptedLicenses;

    /// <summary>Returns at most one finding per package of the closure.</summary>
    public IReadOnlyList<AuditFinding> Check(RuntimeClosure closure)
    {
        List<AuditFinding> findings = [];
        foreach (ClosureItem package in closure.Packages)
        {
            string? problem = CheckPackage(closure, package);
            if (problem is not null)
            {
                findings.Add(new AuditFinding(closure.ProjectName, $"{package.Display} {problem}; chain: {package.ChainText}"));
            }
        }

        return findings;
    }

    /// <summary>Reads the license a package declares in its nuspec.</summary>
    public PackageLicense ReadLicense(RuntimeClosure closure, ClosureItem package)
    {
        return ReadNuspec(ResolveFolders(closure), package.Name, package.Version);
    }

    private string? CheckPackage(RuntimeClosure closure, ClosureItem package)
    {
        AllowListEntry? entry = _allowList.Find(AllowListKind.Package, package.Name);
        PackageLicense license = ReadLicense(closure, package);
        switch (license.Kind)
        {
            case PackageLicenseKind.NotFound:
                return "license cannot be checked (nuspec not found in the NuGet package folders; restore the project)";
            case PackageLicenseKind.Expression:
                return CheckExpression(license.Text!, entry);
            default:
                if (entry?.LicenseException is not null)
                {
                    return null;
                }

                string declared = license.Kind switch
                {
                    PackageLicenseKind.UrlOnly => "only a license URL",
                    PackageLicenseKind.File => "only a license file",
                    _ => "no license",
                };
                return $"declares {declared}, not an SPDX expression; accept it only with a reviewed licenseException (reviewer and date) in its allow-list entry";
        }
    }

    private static string? CheckExpression(string text, AllowListEntry? entry)
    {
        if (!SpdxExpression.TryParse(text, out SpdxExpression? expression, out string? error))
        {
            return $"license expression '{text}' is not valid SPDX ({error})";
        }

        bool differs = entry is not null
            && SpdxExpression.TryParse(entry.License, out SpdxExpression? expected, out _)
            && !string.Equals(expected.ToString(), expression.ToString(), StringComparison.OrdinalIgnoreCase);

        if (!expression.IsSatisfiedBy(static id => s_acceptedLicenses.Contains(id, StringComparer.OrdinalIgnoreCase)))
        {
            return $"license '{expression}' is not MIT-compatible (accepted: {string.Join(", ", s_acceptedLicenses)})" + (differs ? $"; the allow-list entry expects '{entry!.License}'" : string.Empty);
        }

        return differs
            ? $"license changed: the package declares '{expression}' but the allow-list entry expects '{entry!.License}'; review the new license and update the entry"
            : null;
    }

    private IReadOnlyList<string> ResolveFolders(RuntimeClosure closure)
    {
        if (_packageFolders is not null)
        {
            return _packageFolders;
        }

        List<string> folders = [.. closure.PackageFolders];
        folders.AddRange(NuGetPackageFolders.DefaultFolders());
        return folders;
    }

    private static PackageLicense ReadNuspec(IReadOnlyList<string> folders, string id, string version)
    {
        string lowerId = id.ToLowerInvariant();
        string lowerVersion = version.ToLowerInvariant();
        foreach (string folder in folders)
        {
            string nuspec = Path.Combine(folder, lowerId, lowerVersion, lowerId + ".nuspec");
            if (File.Exists(nuspec))
            {
                return ParseNuspec(nuspec);
            }
        }

        return new PackageLicense(PackageLicenseKind.NotFound, null);
    }

    private static PackageLicense ParseNuspec(string nuspecFile)
    {
        XmlReaderSettings settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(nuspecFile, settings);
        var document = XDocument.Load(reader);

        XElement? metadata = document.Root?.Elements().FirstOrDefault(static element => element.Name.LocalName == "metadata");
        XElement? license = metadata?.Elements().FirstOrDefault(static element => element.Name.LocalName == "license");
        if (license is not null)
        {
            string type = (string?)license.Attribute("type") ?? "expression";
            string text = license.Value.Trim();
            return type.Equals("file", StringComparison.OrdinalIgnoreCase)
                ? new PackageLicense(PackageLicenseKind.File, text)
                : new PackageLicense(PackageLicenseKind.Expression, text);
        }

        XElement? url = metadata?.Elements().FirstOrDefault(static element => element.Name.LocalName == "licenseUrl");
        return url is not null && url.Value.Trim().Length > 0
            ? new PackageLicense(PackageLicenseKind.UrlOnly, url.Value.Trim())
            : new PackageLicense(PackageLicenseKind.None, null);
    }
}

/// <summary>Finds the global packages folder the way NuGet does.</summary>
internal static class NuGetPackageFolders
{
    /// <summary>The folder named by <c>NUGET_PACKAGES</c>, otherwise <c>~/.nuget/packages</c> (<c>NUGET_PACKAGES</c> wins over <c>globalPackagesFolder</c> of a config file, which restore records in the assets file).</summary>
    public static IEnumerable<string> DefaultFolders()
    {
        string? fromEnvironment = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
        {
            yield return fromEnvironment;
        }

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(home))
        {
            yield return Path.Combine(home, ".nuget", "packages");
        }
    }
}
