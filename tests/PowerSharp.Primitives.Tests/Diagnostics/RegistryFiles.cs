// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;

namespace PowerSharp.Primitives.Tests.Diagnostics;

/// <summary>Locates and reads the registry and the spec chapters in the repository for the registry tests.</summary>
internal static class RegistryFiles
{
    private static readonly Lazy<string> s_root = new(FindRoot);
    private static readonly Lazy<RegistryData> s_registry = new(() => RegistryData.Parse(ReadText("eng/diagnostics/registry.json")));

    public static string Root => s_root.Value;

    public static RegistryData Registry => s_registry.Value;

    public static string Path(string relative)
    {
        return System.IO.Path.Combine(Root, relative.Replace('/', System.IO.Path.DirectorySeparatorChar));
    }

    public static string ReadText(string relative)
    {
        return File.ReadAllText(Path(relative));
    }

    public static IEnumerable<string> SpecChapterFiles()
    {
        string[] files = [.. Directory.GetFiles(Path("docs/spec"), "*.md").Where(f => char.IsAsciiDigit(System.IO.Path.GetFileName(f)[0]) && char.IsAsciiDigit(System.IO.Path.GetFileName(f)[1]) && System.IO.Path.GetFileName(f)[2] == '-').Order(StringComparer.Ordinal)];
        return files.Length == 42 ? files : throw new InvalidOperationException("Expected 42 spec chapters but found " + files.Length);
    }

    private static string FindRoot()
    {
        foreach (string start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory(), Environment.GetEnvironmentVariable("POWERSHARP_REPO_ROOT") ?? string.Empty })
        {
            string? directory = start.Length == 0 ? null : start;
            while (directory is not null)
            {
                if (File.Exists(System.IO.Path.Combine(directory, "PowerSharp.slnx")))
                {
                    return directory;
                }

                directory = System.IO.Path.GetDirectoryName(directory);
            }
        }

        throw new InvalidOperationException("PowerSharp.slnx was not found above " + AppContext.BaseDirectory + " or the current directory.");
    }
}

/// <summary>One entry of <c>eng/diagnostics/registry.json</c>.</summary>
internal sealed record RegistryEntry(
    string Code,
    string Name,
    string Kind,
    int Chapter,
    string? Severity,
    string? Category,
    string Message,
    string Remediation,
    string Status,
    string Since,
    string? RetiredIn,
    IReadOnlyList<string> Requirements);

/// <summary>One block of the registry's block table.</summary>
internal sealed record RegistryBlock(int Number, int? Chapter, IReadOnlyList<string> Assemblies);

/// <summary>The registry file, parsed.</summary>
internal sealed class RegistryData
{
    private RegistryData(int schemaVersion, IReadOnlyList<RegistryBlock> blocks, IReadOnlyList<RegistryEntry> codes)
    {
        SchemaVersion = schemaVersion;
        Blocks = blocks;
        Codes = codes;
    }

    public int SchemaVersion { get; }

    public IReadOnlyList<RegistryBlock> Blocks { get; }

    public IReadOnlyList<RegistryEntry> Codes { get; }

    public static RegistryData Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        var blocks = new List<RegistryBlock>();
        foreach (JsonProperty property in root.GetProperty("blocks").EnumerateObject())
        {
            JsonElement chapter = property.Value.GetProperty("chapter");
            blocks.Add(new RegistryBlock(
                int.Parse(property.Name, System.Globalization.CultureInfo.InvariantCulture),
                chapter.ValueKind == JsonValueKind.Null ? null : chapter.GetInt32(),
                [.. property.Value.GetProperty("assemblies").EnumerateArray().Select(a => a.GetString()!)]));
        }

        var codes = new List<RegistryEntry>();
        foreach (JsonElement entry in root.GetProperty("codes").EnumerateArray())
        {
            codes.Add(new RegistryEntry(
                entry.GetProperty("code").GetString()!,
                entry.GetProperty("name").GetString()!,
                entry.GetProperty("kind").GetString()!,
                entry.GetProperty("chapter").GetInt32(),
                entry.TryGetProperty("severity", out JsonElement severity) ? severity.GetString() : null,
                entry.TryGetProperty("category", out JsonElement category) ? category.GetString() : null,
                entry.GetProperty("message").GetString()!,
                entry.GetProperty("remediation").GetString()!,
                entry.GetProperty("status").GetString()!,
                entry.GetProperty("since").GetString()!,
                entry.TryGetProperty("retiredIn", out JsonElement retired) ? retired.GetString() : null,
                [.. entry.GetProperty("requirements").EnumerateArray().Select(r => r.GetString()!)]));
        }

        return new RegistryData(root.GetProperty("schemaVersion").GetInt32(), blocks, codes);
    }
}
