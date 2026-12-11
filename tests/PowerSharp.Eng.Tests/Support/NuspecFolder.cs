// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Eng.Tests.Support;

/// <summary>
/// A fixture NuGet global packages folder: <c>&lt;id&gt;/&lt;version&gt;/&lt;id&gt;.nuspec</c> in lower case, as restore lays it out.
/// </summary>
internal sealed class NuspecFolder : IDisposable
{
    private readonly TempFolder _folder = new();

    public string Path => _folder.Path;

    /// <summary>A package that declares <c>&lt;license type="expression"&gt;</c>.</summary>
    public void AddExpression(string id, string version, string expression)
    {
        Write(id, version, $"<license type=\"expression\">{expression}</license><licenseUrl>https://licenses.nuget.org/{expression}</licenseUrl>");
    }

    /// <summary>A package that declares only the deprecated <c>&lt;licenseUrl&gt;</c>.</summary>
    public void AddUrlOnly(string id, string version, string url)
    {
        Write(id, version, $"<licenseUrl>{url}</licenseUrl>");
    }

    /// <summary>A package that declares <c>&lt;license type="file"&gt;</c>.</summary>
    public void AddFile(string id, string version, string file)
    {
        Write(id, version, $"<license type=\"file\">{file}</license><licenseUrl>https://aka.ms/deprecateLicenseUrl</licenseUrl>");
    }

    /// <summary>A package without any license element.</summary>
    public void AddNoLicense(string id, string version)
    {
        Write(id, version, string.Empty);
    }

    public void Dispose()
    {
        _folder.Dispose();
    }

    private void Write(string id, string version, string licenseElements)
    {
        string lowerId = id.ToLowerInvariant();
        string nuspec = $"""
            <?xml version="1.0" encoding="utf-8"?>
            <package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
              <metadata>
                <id>{id}</id>
                <version>{version}</version>
                <authors>fixture</authors>
                {licenseElements}
                <description>fixture</description>
              </metadata>
            </package>
            """;
        _folder.Write($"{lowerId}/{version.ToLowerInvariant()}/{lowerId}.nuspec", nuspec);
    }
}
