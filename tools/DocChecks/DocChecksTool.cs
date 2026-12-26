// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.CodeRegistry;

namespace PowerSharp.DocChecks;

/// <summary>
/// <c>powersharp-doc-checks xml-docs|code-pages|snippets|threat-model [--root &lt;dir&gt;] [--out &lt;dir&gt;]</c>. Exit codes: 0 success, 1 findings, 2 usage error
/// or unreadable input.
/// </summary>
internal static class DocChecksTool
{
    private const string Usage = "usage: powersharp-doc-checks xml-docs|code-pages|snippets|threat-model [--root <dir>] [--out <dir>]";

    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        string? command = null;
        string root = Directory.GetCurrentDirectory();
        string? outputFolder = null;
        for (int i = 0; i < args.Count; i++)
        {
            if (args[i] == "--root" && i + 1 < args.Count)
            {
                root = args[++i];
            }
            else if (args[i] == "--out" && i + 1 < args.Count)
            {
                outputFolder = args[++i];
            }
            else if (command is null && args[i] is "xml-docs" or "code-pages" or "snippets" or "threat-model")
            {
                command = args[i];
            }
            else
            {
                error.WriteLine(Usage);
                return 2;
            }
        }

        if (command is null)
        {
            error.WriteLine(Usage);
            return 2;
        }

        try
        {
            return command switch
            {
                "xml-docs" => XmlDocs(root, outputFolder, output, error),
                "snippets" => Snippets(root, outputFolder, output, error),
                "threat-model" => ThreatModel(root, output, error),
                _ => CodePages(root, outputFolder, output, error),
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or RegistryException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException)
        {
            error.WriteLine("powersharp-doc-checks " + command + ": " + exception.Message);
            return 2;
        }
    }

    private static int XmlDocs(string root, string? outputFolder, TextWriter output, TextWriter error)
    {
        XmlDocResult result = XmlDocCoverage.Check(root);
        string folder = outputFolder ?? Path.Combine(root, "artifacts", "docs");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "xml-doc-coverage.md"), result.Report, new UTF8Encoding(false));
        output.Write(result.Report);
        return Report("xml-docs", result.Findings, output, error);
    }

    private static int Snippets(string root, string? outputFolder, TextWriter output, TextWriter error)
    {
        string full = Path.GetFullPath(root);
        string folder = Path.GetFullPath(outputFolder ?? Path.Combine(full, "artifacts", "docs", "snippets"));
        (int guides, int blocks, int fragments, IReadOnlyList<string> findings) = SnippetExtractor.Write(full, folder);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"snippets: {blocks} blocks of {guides} guides and package readmes to compile, {fragments} fragments left out"));
        return Report("snippets", findings, output, error);
    }

    private static int ThreatModel(string root, TextWriter output, TextWriter error)
    {
        (int mitigations, int planned, IReadOnlyList<string> findings) = ThreatModelLinks.Check(root);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"threat-model: {mitigations} mitigations; {planned} tests belong to tasks that are open"));
        return Report("threat-model", findings, output, error);
    }

    private static int CodePages(string root, string? outputFolder, TextWriter output, TextWriter error)
    {
        var registry = RegistryFile.Parse(File.ReadAllText(Path.Combine(root, CodeCatalogPages.RegistryPath)));
        IReadOnlyDictionary<string, string> pages = CodeCatalogPages.Render(registry);
        string folder = outputFolder ?? Path.Combine(root, "artifacts", "docs", "codes");
        Directory.CreateDirectory(folder);
        foreach (KeyValuePair<string, string> page in pages)
        {
            File.WriteAllText(Path.Combine(folder, page.Key), page.Value, new UTF8Encoding(false));
        }

        int owed = registry.Codes.Count(static code => string.IsNullOrWhiteSpace(code.Remediation));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"code-pages: {pages.Count - 1} code pages and the index; {owed} codes have no remediation text yet"));
        IReadOnlyList<string> shipped = CodeCatalogPages.ShippedCodes(File.ReadAllText(Path.Combine(root, CodeCatalogPages.AgentCatalogPath)));
        return Report("code-pages", CodeCatalogPages.Check(registry, pages, shipped), output, error);
    }

    private static int Report(string command, IReadOnlyList<string> findings, TextWriter output, TextWriter error)
    {
        foreach (string finding in findings)
        {
            error.WriteLine(finding);
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{command}: {findings.Count} findings"));
        return findings.Count == 0 ? 0 : 1;
    }
}
