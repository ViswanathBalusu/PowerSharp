// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Eng.Samples;

namespace PowerSharp.Eng.Commands;

/// <summary>
/// <c>powersharp-eng audit-vulnerabilities &lt;report.json&gt; [--allowlist &lt;file&gt;] [--today &lt;yyyy-MM-dd&gt;]</c>: reads the report of
/// <c>dotnet list package --vulnerable --include-transitive --format json</c> and fails on a known high or critical vulnerability
/// that <c>eng/vulnerability-allowlist.json</c> does not accept (NFR-NFR-182, T35.11.06). It fails too when the report is
/// incomplete or an accepted entry has expired. The command starts no process and opens no connection.
/// </summary>
internal sealed class AuditVulnerabilitiesCommand : Command
{
    /// <summary>The allow-list, relative to the repository root.</summary>
    public const string AllowListPath = "eng/vulnerability-allowlist.json";

    public override string Name => "audit-vulnerabilities";

    public override string Summary => "fail on a known high or critical vulnerability in the NuGet closure";

    public override int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        string? report = null;
        string? allowListFile = null;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        for (int i = 0; i < args.Count; i++)
        {
            if (args[i] == "--allowlist" && i + 1 < args.Count)
            {
                allowListFile = args[++i];
            }
            else if (args[i] == "--today" && i + 1 < args.Count && DateOnly.TryParseExact(args[i + 1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly given))
            {
                today = given;
                i++;
            }
            else if (report is null && !args[i].StartsWith("--", StringComparison.Ordinal))
            {
                report = args[i];
            }
            else
            {
                error.WriteLine("usage: powersharp-eng audit-vulnerabilities <report.json> [--allowlist <file>] [--today <yyyy-MM-dd>]");
                return ExitUsage;
            }
        }

        if (report is null)
        {
            error.WriteLine("powersharp-eng audit-vulnerabilities: the report of dotnet list package is missing");
            return ExitUsage;
        }

        if (allowListFile is null)
        {
            string? root = SampleDiscovery.FindRepositoryRoot(Directory.GetCurrentDirectory());
            if (root is null)
            {
                error.WriteLine("powersharp-eng audit-vulnerabilities: PowerSharp.slnx was not found above the current directory; pass --allowlist");
                return ExitUsage;
            }

            allowListFile = Path.Combine(root, AllowListPath);
        }

        try
        {
            IReadOnlyList<Exemption> exemptions = ParseAllowList(File.ReadAllText(allowListFile));
            using var document = JsonDocument.Parse(File.ReadAllText(report));
            return Check(document.RootElement, exemptions, today, output, error);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            error.WriteLine("powersharp-eng audit-vulnerabilities: " + exception.Message);
            return ExitUsage;
        }
    }

    /// <summary>Reads the entries of the allow-list; each needs a package, an advisory, a reason and a date on which it ends.</summary>
    internal static IReadOnlyList<Exemption> ParseAllowList(string json)
    {
        using var document = JsonDocument.Parse(json);
        List<Exemption> exemptions = [];
        foreach (JsonElement entry in document.RootElement.GetProperty("entries").EnumerateArray())
        {
            Exemption exemption = new(
                Required(entry, "package"),
                Required(entry, "advisory"),
                Required(entry, "reason"),
                DateOnly.ParseExact(Required(entry, "expires"), "yyyy-MM-dd", CultureInfo.InvariantCulture));
            exemptions.Add(exemption);
        }

        return exemptions;
    }

    private static string Required(JsonElement entry, string name)
    {
        string? value = entry.GetProperty(name).GetString();
        return string.IsNullOrWhiteSpace(value) ? throw new FormatException("an allow-list entry has an empty '" + name + "'") : value;
    }

    private static int Check(JsonElement report, IReadOnlyList<Exemption> exemptions, DateOnly today, TextWriter output, TextWriter error)
    {
        List<string> findings = [];
        SortedSet<string> notes = new(StringComparer.Ordinal);
        HashSet<Exemption> used = [];

        if (report.TryGetProperty("problems", out JsonElement problems))
        {
            foreach (JsonElement problem in problems.EnumerateArray())
            {
                string level = problem.TryGetProperty("level", out JsonElement value) ? value.GetString() ?? "error" : "error";
                if (!level.Equals("warning", StringComparison.OrdinalIgnoreCase))
                {
                    findings.Add("the report is incomplete: " + problem.GetProperty("text").GetString());
                }
            }
        }

        JsonElement projects = report.GetProperty("projects");
        if (projects.GetArrayLength() == 0)
        {
            findings.Add("the report names no project");
        }

        SortedSet<string> severe = new(StringComparer.Ordinal);
        foreach (JsonElement project in projects.EnumerateArray())
        {
            if (!project.TryGetProperty("frameworks", out JsonElement frameworks))
            {
                continue;
            }

            foreach (JsonElement framework in frameworks.EnumerateArray())
            {
                foreach (string kind in (string[])["topLevelPackages", "transitivePackages"])
                {
                    if (!framework.TryGetProperty(kind, out JsonElement packages))
                    {
                        continue;
                    }

                    foreach (JsonElement package in packages.EnumerateArray())
                    {
                        if (!package.TryGetProperty("vulnerabilities", out JsonElement vulnerabilities))
                        {
                            continue;
                        }

                        string id = package.GetProperty("id").GetString()!;
                        string version = package.GetProperty("resolvedVersion").GetString()!;
                        foreach (JsonElement vulnerability in vulnerabilities.EnumerateArray())
                        {
                            string severity = vulnerability.GetProperty("severity").GetString()!;
                            string advisory = vulnerability.GetProperty("advisoryurl").GetString()!;
                            string line = $"{id} {version}: {severity} {advisory}";

                            // Anything that is not known to be harmless counts as severe.
                            if (severity.Equals("Low", StringComparison.OrdinalIgnoreCase) || severity.Equals("Moderate", StringComparison.OrdinalIgnoreCase))
                            {
                                notes.Add(line);
                                continue;
                            }

                            Exemption? exemption = exemptions.FirstOrDefault(entry =>
                                entry.Package.Equals(id, StringComparison.OrdinalIgnoreCase) && entry.Advisory.Equals(advisory, StringComparison.OrdinalIgnoreCase));
                            if (exemption is null)
                            {
                                severe.Add(line);
                                continue;
                            }

                            used.Add(exemption);
                        }
                    }
                }
            }
        }

        findings.AddRange(severe);
        foreach (Exemption exemption in exemptions)
        {
            if (exemption.Expires < today)
            {
                findings.Add(string.Create(CultureInfo.InvariantCulture, $"{exemption.Package}: the allow-list entry for {exemption.Advisory} expired on {exemption.Expires:yyyy-MM-dd}; review it"));
            }
            else if (!used.Contains(exemption))
            {
                notes.Add($"{exemption.Package}: the allow-list entry for {exemption.Advisory} matches nothing and can be removed");
            }
        }

        foreach (string note in notes)
        {
            output.WriteLine("note: " + note);
        }

        foreach (string finding in findings)
        {
            error.WriteLine(finding);
        }

        output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"audit-vulnerabilities: {projects.GetArrayLength()} projects, {used.Count} accepted, {findings.Count} findings"));
        return findings.Count == 0 ? ExitOk : ExitFindings;
    }

    /// <summary>A reviewed exception: this advisory of this package is a false positive until the date.</summary>
    internal sealed record Exemption(string Package, string Advisory, string Reason, DateOnly Expires);
}
