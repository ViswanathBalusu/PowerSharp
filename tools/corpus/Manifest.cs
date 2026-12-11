using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;

namespace PowerSharp.CorpusTool;

/// <summary>The outcome of validating the manifests of a repository.</summary>
/// <param name="ManifestCount">The number of manifest files read.</param>
/// <param name="EntryCount">The number of entries in them.</param>
/// <param name="Findings">The findings in deterministic order.</param>
internal sealed record ManifestReport(int ManifestCount, int EntryCount, IReadOnlyList<Finding> Findings);

/// <summary>
/// Validates the corpus manifests <c>corpus/manifest/&lt;group&gt;.json</c> (SR-TST-001, SR-TST-002, FR-TST-042,
/// FR-TST-049, FR-TST-050): each against <c>corpus/manifest.schema.json</c>, then the rules a schema cannot express.
/// </summary>
/// <remarks>
/// Finding codes: MAN001 unreadable or malformed JSON; MAN002 schema violation; MAN003 the group is not the file
/// name; MAN004 an entry id does not start with its group; MAN005 entries not sorted by id; MAN006 duplicate id;
/// MAN007 duplicate sha256; MAN008 tags or manualTags not in ordinal order; MAN009 the schema is missing, malformed
/// or uses a keyword the validator does not implement.
/// </remarks>
internal static class ManifestValidator
{
    private static readonly JsonDocumentOptions s_strict = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        AllowDuplicateProperties = false,
    };

    private static readonly string[] s_tagArrays = ["tags", "manualTags"];

    /// <summary>Validates every manifest of a repository.</summary>
    /// <param name="layout">The repository layout.</param>
    /// <returns>The report; a repository without a manifest directory has no manifests and no findings.</returns>
    public static ManifestReport Validate(CorpusLayout layout)
    {
        FindingBag findings = new();
        string schemaFile = CorpusLayout.SchemaRelativePath;
        if (!TryReadJson(layout.SchemaPath, out _, out JsonDocument? schemaDocument, out string? problem, out int problemLine))
        {
            findings.Add("MAN009", schemaFile, problemLine, "the manifest schema cannot be used: " + problem);
            return new ManifestReport(0, 0, findings.Sorted());
        }

        using (schemaDocument)
        {
            List<string> files = Directory.Exists(layout.ManifestDirectory)
                ? [.. Directory.EnumerateFiles(layout.ManifestDirectory, "*.json", SearchOption.TopDirectoryOnly)]
                : [];
            files.Sort(StringComparer.Ordinal);

            Registry registry = new();
            int entryCount = 0;
            foreach (string file in files)
            {
                try
                {
                    entryCount += ValidateFile(layout, schemaDocument.RootElement, file, registry, findings);
                }
                catch (NotSupportedException ex)
                {
                    findings.Add("MAN009", schemaFile, 0, "the manifest schema cannot be used: " + ex.Message);
                    return new ManifestReport(files.Count, entryCount, findings.Sorted());
                }
            }

            return new ManifestReport(files.Count, entryCount, findings.Sorted());
        }
    }

    private static int ValidateFile(CorpusLayout layout, JsonElement schema, string path, Registry registry, FindingBag findings)
    {
        string relative = layout.Relative(path);
        if (!TryReadJson(path, out byte[]? bytes, out JsonDocument? document, out string? problem, out int problemLine))
        {
            findings.Add("MAN001", relative, problemLine, problem ?? "the file cannot be read");
            return 0;
        }

        using (document)
        {
            var lines = JsonLineIndex.Build(bytes);
            foreach (SchemaViolation violation in SchemaValidator.Validate(schema, document.RootElement))
            {
                string where = violation.Pointer.Length == 0 ? "/" : violation.Pointer;
                findings.Add("MAN002", relative, lines.LineOf(violation.Pointer), where + ": " + violation.Message);
            }

            return CheckRules(Path.GetFileNameWithoutExtension(path), relative, document.RootElement, lines, registry, findings);
        }
    }

    private static int CheckRules(string fileGroup, string relative, JsonElement root, JsonLineIndex lines, Registry registry, FindingBag findings)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return 0;
        }

        string? group = StringOf(root, "group");
        if (group is not null && !string.Equals(group, fileGroup, StringComparison.Ordinal))
        {
            findings.Add("MAN003", relative, lines.LineOf("/group"), FormattableString.Invariant($"the group '{group}' must equal the file name '{fileGroup}' (SR-TST-001)"));
        }

        if (!root.TryGetProperty("entries", out JsonElement entries) || entries.ValueKind != JsonValueKind.Array)
        {
            return 0;
        }

        string expectedGroup = group ?? fileGroup;
        string? previousId = null;
        int index = 0;
        foreach (JsonElement entry in entries.EnumerateArray())
        {
            string pointer = "/entries/" + index.ToString(CultureInfo.InvariantCulture);
            index++;
            if (entry.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            string? id = StringOf(entry, "id");
            if (id is not null)
            {
                CheckId(relative, pointer, id, previousId, expectedGroup, lines, registry, findings);
                previousId = id;
            }

            string? sha256 = StringOf(entry, "sha256");
            if (sha256 is not null)
            {
                CheckHash(relative, pointer, id, sha256, lines, registry, findings);
            }

            foreach (string name in s_tagArrays)
            {
                CheckTagOrder(relative, pointer + "/" + name, name, entry, lines, findings);
            }
        }

        return index;
    }

    private static void CheckId(string relative, string pointer, string id, string? previousId, string group, JsonLineIndex lines, Registry registry, FindingBag findings)
    {
        int line = lines.LineOf(pointer + "/id");
        if (!id.StartsWith(group + "/", StringComparison.Ordinal))
        {
            findings.Add("MAN004", relative, line, FormattableString.Invariant($"the id '{id}' must start with the group '{group}/' (SR-TST-002)"));
        }

        if (registry.Ids.TryGetValue(id, out string? first))
        {
            findings.Add("MAN006", relative, line, FormattableString.Invariant($"duplicate id '{id}' (first defined at {first}); an id is never reused (FR-TST-050)"));
        }
        else
        {
            registry.Ids[id] = FormattableString.Invariant($"{relative}({line})");
        }

        if (previousId is not null && string.CompareOrdinal(previousId, id) > 0)
        {
            findings.Add("MAN005", relative, line, FormattableString.Invariant($"the entry '{id}' must come before '{previousId}': entries are sorted by id in ordinal order (SR-TST-001)"));
        }
    }

    private static void CheckHash(string relative, string pointer, string? id, string sha256, JsonLineIndex lines, Registry registry, FindingBag findings)
    {
        int line = lines.LineOf(pointer + "/sha256");
        string name = id ?? "(no id)";
        if (registry.Hashes.TryGetValue(sha256, out HashOwner? owner))
        {
            findings.Add("MAN007", relative, line, FormattableString.Invariant($"the sha256 of '{name}' is the same as the one of '{owner.Id}' ({owner.Location}); the same content cannot be in the corpus twice (FR-TST-049)"));
        }
        else
        {
            registry.Hashes[sha256] = new HashOwner(name, FormattableString.Invariant($"{relative}({line})"));
        }
    }

    private static void CheckTagOrder(string relative, string pointer, string name, JsonElement entry, JsonLineIndex lines, FindingBag findings)
    {
        if (!entry.TryGetProperty(name, out JsonElement array) || array.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        string? previous = null;
        int index = 0;
        foreach (JsonElement item in array.EnumerateArray())
        {
            string current = item.ValueKind == JsonValueKind.String ? item.GetString() ?? string.Empty : string.Empty;
            if (item.ValueKind == JsonValueKind.String)
            {
                if (previous is not null && string.CompareOrdinal(previous, current) > 0)
                {
                    int line = lines.LineOf(pointer + "/" + index.ToString(CultureInfo.InvariantCulture));
                    findings.Add("MAN008", relative, line, FormattableString.Invariant($"{name}: '{current}' must come before '{previous}': tags are in ordinal order"));
                }

                previous = current;
            }

            index++;
        }
    }

    private static string? StringOf(JsonElement element, string property)
    {
        return element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static bool TryReadJson(string path, [NotNullWhen(true)] out byte[]? bytes, [NotNullWhen(true)] out JsonDocument? document, [NotNullWhen(false)] out string? problem, out int line)
    {
        bytes = null;
        document = null;
        problem = null;
        line = 0;
        try
        {
            byte[] raw = File.ReadAllBytes(path);
            ReadOnlySpan<byte> bom = [0xEF, 0xBB, 0xBF];
            bytes = raw.AsSpan().StartsWith(bom) ? raw[bom.Length..] : raw;
            document = JsonDocument.Parse(bytes, s_strict);
            return true;
        }
        catch (JsonException ex)
        {
            line = (int)((ex.LineNumber ?? -1) + 1);
            int position = ex.Message.IndexOf(" LineNumber:", StringComparison.Ordinal);
            problem = "the JSON is not valid: " + (position < 0 ? ex.Message : ex.Message[..position]);
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            problem = ex.Message;
            return false;
        }
    }

    private sealed record HashOwner(string Id, string Location);

    private sealed class Registry
    {
        public Dictionary<string, string> Ids { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, HashOwner> Hashes { get; } = new(StringComparer.Ordinal);
    }
}
