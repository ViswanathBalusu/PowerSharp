using System.Text.Json;

namespace PowerSharp.MigrationMap;

/// <summary>Reads the research catalog <c>api-surface.json</c> (T37.05.01, FR-CMP-020).</summary>
internal static class CatalogReader
{
    private const string RootNamespace = "Aspose.Slides";

    /// <summary>Strips the <c>Aspose.Slides.</c> prefix and surrounding backticks from a type name.</summary>
    /// <param name="name">Raw name from the catalog or from a coverage cell.</param>
    /// <returns>The name relative to the <c>Aspose.Slides</c> namespace.</returns>
    public static string NormalizeTypeName(string name)
    {
        string trimmed = name.Trim();
        if (trimmed.Length >= 2 && trimmed[0] == '`' && trimmed[^1] == '`')
        {
            trimmed = trimmed[1..^1].Trim();
        }

        const string Prefix = RootNamespace + ".";
        return trimmed.StartsWith(Prefix, StringComparison.Ordinal) ? trimmed[Prefix.Length..] : trimmed;
    }

    /// <summary>Reads the public types of the catalog (<c>types[]</c> with <c>name</c>, <c>namespace</c> and <c>kind</c>).</summary>
    /// <param name="path">Absolute path of <c>api-surface.json</c>.</param>
    /// <param name="relativePath">Repository-relative path used in findings.</param>
    /// <param name="findings">Receives the findings for unreadable or malformed input.</param>
    /// <returns>The types sorted by namespace and name (ordinal); empty when the file cannot be read.</returns>
    public static IReadOnlyList<CatalogType> Read(string path, string relativePath, FindingBag findings)
    {
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (IOException exception)
        {
            findings.Add("MM001", relativePath, 0, "the catalog cannot be read: " + exception.Message);
            return [];
        }
        catch (UnauthorizedAccessException exception)
        {
            findings.Add("MM001", relativePath, 0, "the catalog cannot be read: " + exception.Message);
            return [];
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(bytes);
        }
        catch (JsonException exception)
        {
            findings.Add("MM001", relativePath, 0, "the catalog is not valid JSON: " + exception.Message);
            return [];
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("types", out JsonElement types)
                || types.ValueKind != JsonValueKind.Array)
            {
                findings.Add("MM001", relativePath, 0, "the catalog has no 'types' array");
                return [];
            }

            Dictionary<string, CatalogType> byName = new(StringComparer.Ordinal);
            int index = 0;
            foreach (JsonElement type in types.EnumerateArray())
            {
                index++;
                if (type.ValueKind != JsonValueKind.Object
                    || !TryGetString(type, "name", out string? name)
                    || !TryGetString(type, "namespace", out string? ns))
                {
                    findings.Add("MM001", relativePath, 0, FormattableString.Invariant($"catalog type #{index} has no string 'name' and 'namespace'"));
                    continue;
                }

                string kind = TryGetString(type, "kind", out string? k) ? k : "type";
                string relative = NormalizeTypeName(name);
                if (byName.ContainsKey(relative))
                {
                    findings.Add("MM002", relativePath, 0, FormattableString.Invariant($"catalog type '{relative}' is listed twice"));
                    continue;
                }

                byName.Add(relative, new CatalogType(relative, ns, kind));
            }

            return [.. byName.Values
                .OrderBy(t => t.Namespace, StringComparer.Ordinal)
                .ThenBy(t => t.Name, StringComparer.Ordinal)];
        }
    }

    private static bool TryGetString(JsonElement element, string property, out string value)
    {
        if (element.TryGetProperty(property, out JsonElement found) && found.ValueKind == JsonValueKind.String)
        {
            string? text = found.GetString();
            if (!string.IsNullOrEmpty(text))
            {
                value = text;
                return true;
            }
        }

        value = string.Empty;
        return false;
    }
}
