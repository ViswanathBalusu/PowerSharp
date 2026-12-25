// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using PowerSharp.CodeRegistry;

namespace PowerSharp.DocChecks;

/// <summary>
/// One documentation page per diagnostic, operation error and lint code, generated from the code registry (T35.16.05,
/// NFR-NFR-264, FR-AIX-091). The pages are output of the documentation build and are not committed.
/// </summary>
internal static class CodeCatalogPages
{
    /// <summary>The code registry, relative to the repository root.</summary>
    public const string RegistryPath = "eng/diagnostics/registry.json";

    /// <summary>The code catalog that ships in the library, relative to the repository root.</summary>
    public const string AgentCatalogPath = "src/PowerSharp/Agent/Catalog/codes.json";

    /// <summary>What a page says for a code whose remediation text is not written yet.</summary>
    public const string NoRemediation = "No advice is written for this code yet.";

    /// <summary>The name of the page of a code.</summary>
    public static string FileName(string code)
    {
        return code + ".md";
    }

    /// <summary>The pages by file name: one per code and the index <c>README.md</c>.</summary>
    public static IReadOnlyDictionary<string, string> Render(RegistryFile registry)
    {
        SortedDictionary<string, string> pages = new(StringComparer.Ordinal);
        var index = new StringBuilder("# Diagnostic, operation error and lint codes\n\n| Code | Name |\n|---|---|\n");
        foreach (RegistryCode code in registry.Codes)
        {
            pages.Add(FileName(code.Code), Page(code));
            index.Append(CultureInfo.InvariantCulture, $"| [{code.Code}]({FileName(code.Code)}) | {code.Name} |\n");
        }

        pages.Add("README.md", index.ToString());
        return pages;
    }

    /// <summary>
    /// What is incomplete: a code of the registry or of the shipped catalog without a page, or a code without a meaning.
    /// Remediation texts are checked by <c>CodeRegistry validate</c> (FR-DIA-088), which holds the list of those still owed.
    /// </summary>
    public static IReadOnlyList<string> Check(RegistryFile registry, IReadOnlyDictionary<string, string> pages, IEnumerable<string> shippedCodes)
    {
        List<string> findings = [];
        foreach (RegistryCode code in registry.Codes)
        {
            if (!pages.ContainsKey(FileName(code.Code)))
            {
                findings.Add(code.Code + ": no page");
            }

            if (string.IsNullOrWhiteSpace(code.Message))
            {
                findings.Add(code.Code + ": no meaning (message) in the registry");
            }
        }

        foreach (string code in shippedCodes)
        {
            if (!pages.ContainsKey(FileName(code)))
            {
                findings.Add(code + ": in " + AgentCatalogPath + " but has no page");
            }
        }

        return findings;
    }

    /// <summary>The codes of the shipped catalog.</summary>
    public static IReadOnlyList<string> ShippedCodes(string json)
    {
        using var document = JsonDocument.Parse(json);
        return [.. document.RootElement.GetProperty("codes").EnumerateArray().Select(static code => code.GetProperty("code").GetString()!)];
    }

    private static string Page(RegistryCode code)
    {
        string kind = code.Kind switch
        {
            RegistryFile.KindDiagnostic => "Diagnostic",
            RegistryFile.KindOperationError => "Operation error",
            _ => "Lint rule",
        };
        var page = new StringBuilder();
        page.Append(CultureInfo.InvariantCulture, $"# {code.Code} {code.Name}\n\n{kind}");
        if (code.Severity is not null)
        {
            page.Append(", severity ").Append(code.Severity);
        }

        if (code.Category is not null)
        {
            page.Append(", category ").Append(code.Category);
        }

        page.Append(", since ").Append(code.Since);
        if (code.Status != "active")
        {
            page.Append(", ").Append(code.Status);
            if (code.RetiredIn is not null)
            {
                page.Append(" in ").Append(code.RetiredIn);
            }
        }

        page.Append("\n\n## Meaning\n\n`").Append(code.Message).Append("`\n");
        if (code.Message.Contains('{', StringComparison.Ordinal))
        {
            page.Append("\nA name in braces stands for a value of the message.\n");
        }

        string remediation = code.Remediation.Trim();
        page.Append("\n## What to do\n\n").Append(remediation.Length == 0 ? NoRemediation : remediation.Replace("<", "&lt;", StringComparison.Ordinal)).Append('\n');
        if (code.Requirements.Count > 0)
        {
            page.Append("\n## Requirements\n\n").AppendJoin(", ", code.Requirements).Append('\n');
        }

        return page.ToString();
    }
}
