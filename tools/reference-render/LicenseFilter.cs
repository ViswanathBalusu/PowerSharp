// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.CorpusTool;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.ReferenceRenderTool;

/// <summary>
/// Which corpus files may be rendered (FR-TST-174, T36.15.04). A picture of a slide is a derived work that the store keeps and gives to others, so the license must allow
/// both: the rule is that of <c>powersharp-corpus</c> for files that may be redistributed, which leaves out non-commercial, no-derivatives and source-available terms, unknown
/// licenses and permissions that nobody recorded.
/// </summary>
internal sealed class LicenseFilter
{
    private readonly Dictionary<string, string> _refusals = new(StringComparer.Ordinal);

    private LicenseFilter()
    {
    }

    /// <summary>Reads the licenses of the corpus.</summary>
    /// <param name="catalog">The corpus.</param>
    /// <returns>The filter.</returns>
    /// <exception cref="InvalidDataException">The recorded permissions cannot be read.</exception>
    public static LicenseFilter Open(CorpusCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var permissions = PermissionRegistry.Load(new CorpusLayout(catalog.RepositoryRoot), out IReadOnlyList<Finding> problems);
        if (problems.Count > 0)
        {
            throw new InvalidDataException(PermissionRegistry.RelativePath + " is not valid; run powersharp-corpus validate.");
        }

        LicenseFilter filter = new();
        foreach (string path in Directory.EnumerateFiles(catalog.ManifestDirectory, "*.json").Order(StringComparer.Ordinal))
        {
            using var manifest = JsonDocument.Parse(File.ReadAllBytes(path));
            foreach (JsonElement entry in manifest.RootElement.GetProperty("entries").EnumerateArray())
            {
                if (Judge(entry, permissions) is { } refusal)
                {
                    filter._refusals[entry.GetProperty("id").GetString()!] = refusal;
                }
            }
        }

        return filter;
    }

    /// <summary>Tells why a file may not be rendered.</summary>
    /// <param name="corpus">The ID of an entry of the manifests.</param>
    /// <returns>The reason, or <see langword="null"/> when it may.</returns>
    public string? Refusal(string corpus)
    {
        return _refusals.GetValueOrDefault(corpus);
    }

    private static string? Judge(JsonElement entry, PermissionRegistry permissions)
    {
        string license = Text(entry, "license");
        if (license.Length == 0)
        {
            return "the manifest names no license (FR-TST-174)";
        }

        // The expression decides, not the flag of the entry: that one says whether the file itself is offered, and is false for many files of the team.
        LicenseSubject subject = new(license, Text(entry, "source"), Redistributable: false, string.Empty, string.Empty, Text(entry, "attribution"), null);
        LicenseVerdict verdict = LicenseChecker.Evaluate(subject, SpdxLicenseList.Default, permissions);
        return verdict.Findings.FirstOrDefault(static finding => finding.IsError) is { } error ? $"{error.Code}: {error.Message}"
            : verdict.Redistributable ? null
            : $"the license {license} does not allow to share pictures of the file (FR-TST-174)";
    }

    private static string Text(JsonElement entry, string property)
    {
        return entry.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : string.Empty;
    }
}
