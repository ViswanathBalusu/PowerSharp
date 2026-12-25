// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.DocChecks;

/// <summary>One feature area of <c>eng/feature-areas.json</c>: the library projects and namespaces it covers and its guides.</summary>
internal sealed record FeatureArea(string Name, IReadOnlyList<string> Projects, IReadOnlyList<string> Namespaces, IReadOnlyList<string> Guides);

/// <summary>The findings of one run and the report written for it.</summary>
internal sealed record XmlDocResult(IReadOnlyList<string> Findings, string Report);

/// <summary>
/// The XML documentation coverage report (T35.16.01, NFR-NFR-260). The coverage itself is enforced by the compiler: a public
/// member of a library without XML documentation is CS1591, which src/.editorconfig makes a warning and warnings are errors.
/// This check keeps that gate closed (no library may switch it off) and lists the guides of every feature area.
/// </summary>
internal static partial class XmlDocCoverage
{
    /// <summary>The file of the feature areas, relative to the repository root.</summary>
    public const string AreasPath = "eng/feature-areas.json";

    private const string GuidesFolder = "docs/guides";

    // The Roslyn components of ADR-0005 have no public API of their own to document.
    private static readonly string[] s_analyzerProjects = ["PowerSharp.Generators", "PowerSharp.Migration.Analyzers"];

    [GeneratedRegex(@"^\s*#pragma\s+warning\s+disable\b(?<codes>[^\r\n]*)", RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex PragmaPattern();

    [GeneratedRegex(@"dotnet_diagnostic\.CS1591\.severity\s*=\s*(?<severity>\w+)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex SeverityPattern();

    [GeneratedRegex(@"<(NoWarn|GenerateDocumentationFile|WarningsNotAsErrors)\b[^>]*>(?<value>[^<]*)<", RegexOptions.CultureInvariant)]
    private static partial Regex PropertyPattern();

    /// <summary>Reads the feature areas.</summary>
    public static IReadOnlyList<FeatureArea> ParseAreas(string json)
    {
        using var document = JsonDocument.Parse(json);
        List<FeatureArea> areas = [];
        foreach (JsonElement area in document.RootElement.GetProperty("areas").EnumerateArray())
        {
            areas.Add(new FeatureArea(
                area.GetProperty("name").GetString()!,
                Strings(area, "projects"),
                Strings(area, "namespaces"),
                Strings(area, "guides")));
        }

        return areas;
    }

    /// <summary>Checks the libraries of a repository and builds the report.</summary>
    public static XmlDocResult Check(string root)
    {
        IReadOnlyList<FeatureArea> areas = ParseAreas(File.ReadAllText(Path.Combine(root, AreasPath)));
        List<string> findings = [];
        string source = Path.Combine(root, "src");
        string[] libraries =
        [
            .. Directory.GetDirectories(source)
                .Select(static folder => Path.GetFileName(folder))
                .Where(name => File.Exists(Path.Combine(source, name, name + ".csproj")) && !s_analyzerProjects.Contains(name, StringComparer.Ordinal))
                .Order(StringComparer.Ordinal),
        ];

        CheckGate(root, findings);
        CheckAreas(root, areas, libraries, findings);

        int[] members = new int[areas.Count];
        foreach (string library in libraries)
        {
            foreach (string file in (string[])["PublicAPI.Shipped.txt", "PublicAPI.Unshipped.txt"])
            {
                string path = Path.Combine(source, library, file);
                if (!File.Exists(path))
                {
                    continue;
                }

                foreach (string line in File.ReadLines(path))
                {
                    if (line.Length == 0 || line[0] == '#' || line.StartsWith("*REMOVED*", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    int area = AreaOf(areas, library, MemberName(line));
                    if (area >= 0)
                    {
                        members[area]++;
                    }
                }
            }
        }

        return new XmlDocResult(findings, Report(areas, members));
    }

    /// <summary>The qualified name of a line of a public API file, without its modifiers, parameters and type.</summary>
    internal static string MemberName(string line)
    {
        ReadOnlySpan<char> text = line;
        int end = text.IndexOf(" -> ", StringComparison.Ordinal);
        if (end >= 0)
        {
            text = text[..end];
        }

        end = text.IndexOfAny('(', '<', '=');
        if (end >= 0)
        {
            text = text[..end];
        }

        text = text.TrimEnd();
        return text[(text.LastIndexOf(' ') + 1)..].TrimStart('~').ToString();
    }

    // The area with the longest namespace that holds the member; otherwise the first area that names the project.
    private static int AreaOf(IReadOnlyList<FeatureArea> areas, string project, string member)
    {
        int best = -1;
        int length = 0;
        for (int i = 0; i < areas.Count; i++)
        {
            foreach (string space in areas[i].Namespaces)
            {
                if (space.Length > length && member.StartsWith(space + ".", StringComparison.Ordinal))
                {
                    best = i;
                    length = space.Length;
                }
            }
        }

        for (int i = 0; best < 0 && i < areas.Count; i++)
        {
            if (areas[i].Projects.Contains(project, StringComparer.Ordinal))
            {
                best = i;
            }
        }

        return best;
    }

    private static void CheckGate(string root, List<string> findings)
    {
        string source = Path.Combine(root, "src");
        string editorConfig = Path.Combine(source, ".editorconfig");
        if (!File.Exists(editorConfig)
            || SeverityPattern().Match(File.ReadAllText(editorConfig)) is not { Success: true } gate
            || gate.Groups["severity"].Value is not ("warning" or "error"))
        {
            findings.Add("src/.editorconfig: CS1591 has to be a warning or an error");
        }

        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            string[] segments = relative.Split('/');
            if (segments.Any(static segment => segment is "bin" or "obj"))
            {
                continue;
            }

            string name = segments[^1];
            if (name.EndsWith(".cs", StringComparison.Ordinal))
            {
                foreach (Match pragma in PragmaPattern().Matches(File.ReadAllText(file)))
                {
                    string codes = pragma.Groups["codes"].Value.Split("//")[0].Trim();
                    if (codes.Length == 0 || codes.Contains("1591", StringComparison.Ordinal))
                    {
                        findings.Add(relative + ": a pragma switches the documentation warning CS1591 off");
                    }
                }
            }
            else if (name.EndsWith(".csproj", StringComparison.Ordinal) || name.EndsWith(".props", StringComparison.Ordinal) || name.EndsWith(".targets", StringComparison.Ordinal))
            {
                if (s_analyzerProjects.Contains(Path.GetFileNameWithoutExtension(name), StringComparer.Ordinal))
                {
                    continue;
                }

                foreach (Match property in PropertyPattern().Matches(File.ReadAllText(file)))
                {
                    string value = property.Groups["value"].Value.Trim();
                    bool off = property.Groups[1].Value == "GenerateDocumentationFile"
                        ? !value.Equals("true", StringComparison.OrdinalIgnoreCase)
                        : value.Contains("1591", StringComparison.Ordinal);
                    if (off)
                    {
                        findings.Add(relative + ": " + property.Groups[1].Value + " switches the documentation gate off");
                    }
                }
            }
            else if (name is ".editorconfig" || name.EndsWith(".globalconfig", StringComparison.Ordinal))
            {
                foreach (Match severity in SeverityPattern().Matches(File.ReadAllText(file)))
                {
                    if (severity.Groups["severity"].Value is not ("warning" or "error"))
                    {
                        findings.Add(relative + ": CS1591 is lowered to " + severity.Groups["severity"].Value);
                    }
                }
            }
        }
    }

    private static void CheckAreas(string root, IReadOnlyList<FeatureArea> areas, IReadOnlyList<string> libraries, List<string> findings)
    {
        foreach (string library in libraries)
        {
            if (!areas.Any(area => area.Projects.Contains(library, StringComparer.Ordinal)))
            {
                findings.Add(AreasPath + ": no feature area names the library " + library);
            }
        }

        HashSet<string> listed = new(StringComparer.Ordinal);
        foreach (FeatureArea area in areas)
        {
            foreach (string guide in area.Guides)
            {
                listed.Add(guide);
                string path = Path.Combine(root, GuidesFolder, guide);
                if (!File.Exists(path))
                {
                    findings.Add(AreasPath + ": the guide " + guide + " of the area '" + area.Name + "' does not exist");
                }
                else if (!File.ReadAllText(path).Contains("```", StringComparison.Ordinal))
                {
                    findings.Add(GuidesFolder + "/" + guide + ": the guide has no snippet");
                }
            }
        }

        foreach (string guide in Directory.EnumerateFiles(Path.Combine(root, GuidesFolder), "*.md", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string relative = Path.GetRelativePath(Path.Combine(root, GuidesFolder), guide).Replace('\\', '/');
            if (!listed.Contains(relative))
            {
                findings.Add(AreasPath + ": no feature area lists the guide " + relative);
            }
        }
    }

    private static string Report(IReadOnlyList<FeatureArea> areas, int[] members)
    {
        var report = new StringBuilder();
        report.Append("# XML documentation coverage and guides\n\n");
        report.Append("Every public member of a library has XML documentation, or the library does not build (CS1591 is an error). ");
        report.Append("The table lists the public API of each feature area and its guides under `docs/guides`.\n\n");
        report.Append("| Feature area | Public API entries | Guides |\n|---|---|---|\n");
        for (int i = 0; i < areas.Count; i++)
        {
            string guides = areas[i].Guides.Count == 0 ? "none yet" : string.Join(", ", areas[i].Guides);
            report.Append(CultureInfo.InvariantCulture, $"| {areas[i].Name} | {members[i]} | {guides} |\n");
        }

        int missing = areas.Count(static area => area.Guides.Count == 0);
        report.Append(CultureInfo.InvariantCulture, $"\n{areas.Count} feature areas, {missing} without a guide.\n");
        return report.ToString();
    }

    private static IReadOnlyList<string> Strings(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out JsonElement array) ? [.. array.EnumerateArray().Select(static item => item.GetString()!)] : [];
    }
}
