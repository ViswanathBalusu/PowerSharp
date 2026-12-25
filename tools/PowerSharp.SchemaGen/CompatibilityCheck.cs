using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PowerSharp.SchemaGen;

/// <summary>Whether a change to a schema document can break a client that was written for the previous release.</summary>
internal enum SchemaChangeKind
{
    /// <summary>The change only adds: an optional member, an allowed value, a definition, a loosened limit, or text for people.</summary>
    Compatible,

    /// <summary>The change removes or tightens: a member, an allowed value or a definition goes, a limit or a requirement is added, or a type changes.</summary>
    Breaking,
}

/// <summary>The kind of version increase that a set of changes needs, and that a document carries (FR-AIX-202).</summary>
internal enum VersionBump
{
    /// <summary>The version stays.</summary>
    None = 0,

    /// <summary>The minor version rises: the document only grew.</summary>
    Minor = 1,

    /// <summary>The major version rises: something was removed, tightened or retyped.</summary>
    Major = 2,
}

/// <summary>One difference between a document of the baseline and the current document.</summary>
/// <param name="Pointer">The JSON Pointer of the place in the current document (the baseline one where the place was removed); empty for the root.</param>
/// <param name="Kind">Whether the change is compatible or breaking.</param>
/// <param name="Description">What changed, in one line.</param>
internal sealed record SchemaChange(string Pointer, SchemaChangeKind Kind, string Description);

/// <summary>The result of comparing one schema document with its baseline.</summary>
/// <param name="Path">The path below the schema directory, with <c>/</c> separators.</param>
/// <param name="Baseline">The version in the baseline; <see langword="null"/> for a document that the baseline does not have.</param>
/// <param name="Current">The version of the current document; <see langword="null"/> for a document that was removed.</param>
/// <param name="Required">The version increase that the changes need.</param>
/// <param name="Changes">Every difference, in the order of the documents.</param>
/// <param name="Problem">What breaks the policy; <see langword="null"/> when the document follows it.</param>
internal sealed record DocumentCompatibility(
    string Path,
    SchemaVersion? Baseline,
    SchemaVersion? Current,
    VersionBump Required,
    IReadOnlyList<SchemaChange> Changes,
    string? Problem);

/// <summary>The result of comparing a schema directory with the baseline directory.</summary>
/// <param name="BaselineFound">Whether the baseline directory exists; without one there is no previous release to compare with.</param>
/// <param name="Documents">One entry per document of the baseline or of the current directory, in ordinal order of the paths.</param>
internal sealed record CompatibilityReport(bool BaselineFound, IReadOnlyList<DocumentCompatibility> Documents)
{
    /// <summary>Gets a value indicating whether every document follows the policy.</summary>
    public bool IsCompatible => Documents.All(static document => document.Problem is null);
}

/// <summary>
/// The schema compatibility policy (FR-AIX-202) applied to the schemas of the current tree and the schemas of the previous release,
/// which the checked-in baseline directory holds: a document that only grows needs a higher minor version, and a document from which
/// something is removed or whose type changes needs a higher major version.
/// </summary>
/// <remarks>
/// The comparison reads the documents and not the generator, so that it also covers the hand-written schemas. The rules are in
/// <c>docs/agents/schema-versioning.md</c>; <see cref="SchemaDiff"/> classifies each change.
/// </remarks>
internal static class CompatibilityCheck
{
    private const string FileSuffix = ".schema.json";

    /// <summary>Compares two directories of schema documents.</summary>
    /// <param name="baselineDirectory">The schemas of the previous release; it need not exist.</param>
    /// <param name="currentDirectory">The schemas of the current tree.</param>
    /// <returns>The report.</returns>
    public static CompatibilityReport Check(string baselineDirectory, string currentDirectory)
    {
        if (!Directory.Exists(baselineDirectory))
        {
            return new CompatibilityReport(BaselineFound: false, []);
        }

        SortedDictionary<string, string> baseline = Read(baselineDirectory);
        SortedDictionary<string, string> current = Read(currentDirectory);
        var results = new List<DocumentCompatibility>();
        foreach (string path in baseline.Keys.Union(current.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            bool inBaseline = baseline.TryGetValue(path, out string? before);
            bool inCurrent = current.TryGetValue(path, out string? after);
            results.Add(Compare(path, inBaseline ? before : null, inCurrent ? after : null));
        }

        return new CompatibilityReport(BaselineFound: true, results);
    }

    /// <summary>Compares the text of one document of the baseline with the text of the current document.</summary>
    /// <param name="path">The path of the document, for messages.</param>
    /// <param name="baselineText">The baseline text; <see langword="null"/> when the baseline has no such document.</param>
    /// <param name="currentText">The current text; <see langword="null"/> when the document was removed.</param>
    /// <returns>The result.</returns>
    public static DocumentCompatibility Compare(string path, string? baselineText, string? currentText)
    {
        JsonElement baselineDocument = default;
        JsonElement currentDocument = default;
        SchemaVersion? baselineVersion = null;
        SchemaVersion? currentVersion = null;
        if (baselineText is not null)
        {
            if (!TryParse(baselineText, out baselineDocument, out baselineVersion, out string? problem))
            {
                return Failed(path, null, null, "the baseline document is not usable: " + problem + ".");
            }
        }

        if (currentText is not null)
        {
            if (!TryParse(currentText, out currentDocument, out currentVersion, out string? problem))
            {
                return Failed(path, baselineVersion, null, "the document is not usable: " + problem + ".");
            }
        }

        if (baselineText is null)
        {
            return new DocumentCompatibility(path, null, currentVersion, VersionBump.None, [new SchemaChange(string.Empty, SchemaChangeKind.Compatible, "new document")], null);
        }

        if (currentText is null)
        {
            return new DocumentCompatibility(
                path,
                baselineVersion,
                null,
                VersionBump.Major,
                [new SchemaChange(string.Empty, SchemaChangeKind.Breaking, "document removed")],
                "the document of the previous release (" + baselineVersion + ") is gone, and a removal is a breaking change; the versioned address of the previous release stays published, "
                + "but a client of this document has nothing to read. Keep the document, or replace the baseline in a major release (docs/agents/schema-versioning.md).");
        }

        IReadOnlyList<SchemaChange> changes = SchemaDiff.Compare(baselineDocument, currentDocument);
        VersionBump required = changes.Any(static change => change.Kind == SchemaChangeKind.Breaking)
            ? VersionBump.Major
            : changes.Count > 0 ? VersionBump.Minor : VersionBump.None;
        SchemaVersion from = baselineVersion!.Value;
        SchemaVersion to = currentVersion!.Value;
        string? violation = null;
        if (to.Major < from.Major || (to.Major == from.Major && to.Minor < from.Minor))
        {
            violation = "the version went back from " + from + " to " + to + "; a version never decreases.";
        }
        else
        {
            VersionBump actual = to.Major > from.Major ? VersionBump.Major : to.Minor > from.Minor ? VersionBump.Minor : VersionBump.None;
            if (actual < required)
            {
                SchemaVersion expected = required == VersionBump.Major ? new SchemaVersion(from.Major + 1, 0) : new SchemaVersion(from.Major, from.Minor + 1);
                int breaking = changes.Count(static change => change.Kind == SchemaChangeKind.Breaking);
                violation = required == VersionBump.Major
                    ? breaking.ToString(CultureInfo.InvariantCulture) + " breaking change(s) since " + from + " need a major version; the document is at " + to + ", it must be at least " + expected + "."
                    : "additions since " + from + " need a minor version; the document is at " + to + ", it must be at least " + expected + ".";
            }
        }

        return new DocumentCompatibility(path, from, to, required, changes, violation);
    }

    private static DocumentCompatibility Failed(string path, SchemaVersion? baseline, SchemaVersion? current, string problem)
    {
        return new DocumentCompatibility(path, baseline, current, VersionBump.None, [], problem);
    }

    private static bool TryParse(string text, out JsonElement document, out SchemaVersion? version, out string? problem)
    {
        document = default;
        version = null;
        try
        {
            document = JsonElement.Parse(text);
        }
        catch (JsonException exception)
        {
            problem = "it is not JSON (" + exception.Message + ")";
            return false;
        }

        if (document.ValueKind != JsonValueKind.Object
            || !document.TryGetProperty("$id", out JsonElement id)
            || id.ValueKind != JsonValueKind.String
            || !SchemaIds.TryParse(id.GetString()!, out _, out SchemaVersion parsed))
        {
            problem = "its $id is missing or carries no version (" + SchemaGenerator.IdBase + "{name}/{major}.{minor}/{file}.schema.json)";
            return false;
        }

        version = parsed;
        problem = null;
        return true;
    }

    private static SortedDictionary<string, string> Read(string directory)
    {
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (!Directory.Exists(directory))
        {
            return files;
        }

        foreach (string file in Directory.EnumerateFiles(directory, "*" + FileSuffix, SearchOption.AllDirectories))
        {
            string relative = System.IO.Path.GetRelativePath(directory, file).Replace(System.IO.Path.DirectorySeparatorChar, '/');
            files[relative] = File.ReadAllText(file, Encoding.UTF8);
        }

        return files;
    }
}

/// <summary>The versioned <c>$id</c> of a schema document.</summary>
internal static class SchemaIds
{
    private const string FileSuffix = ".schema.json";

    // The schemas of the command line, which people write.
    private const string CliIdBase = "https://schemas.powersharp.dev/cli/";

    /// <summary>Reads <c>https://schemas.powersharp.dev/agent/{name}/{major}.{minor}/{last segment}.schema.json</c>, or the same below <c>cli</c>.</summary>
    /// <param name="id">The <c>$id</c>.</param>
    /// <param name="name">The document name.</param>
    /// <param name="version">The version.</param>
    /// <returns><see langword="true"/> when the id has the form.</returns>
    public static bool TryParse(string id, out string name, out SchemaVersion version)
    {
        name = string.Empty;
        version = default;
        string idBase = id.StartsWith(CliIdBase, StringComparison.Ordinal) ? CliIdBase : SchemaGenerator.IdBase;
        if (!id.StartsWith(idBase, StringComparison.Ordinal) || !id.EndsWith(FileSuffix, StringComparison.Ordinal))
        {
            return false;
        }

        string[] parts = id[idBase.Length..].Split('/');
        if (parts.Length < 3)
        {
            return false;
        }

        string[] numbers = parts[^2].Split('.');
        if (numbers.Length != 2
            || !int.TryParse(numbers[0], NumberStyles.None, CultureInfo.InvariantCulture, out int major)
            || !int.TryParse(numbers[1], NumberStyles.None, CultureInfo.InvariantCulture, out int minor))
        {
            return false;
        }

        name = string.Join('/', parts[..^2]);
        version = new SchemaVersion(major, minor);
        return name.Length > 0;
    }
}

/// <summary>
/// Classifies the differences between two JSON Schema 2020-12 documents (FR-AIX-202). A change is <see cref="SchemaChangeKind.Breaking"/>
/// when it can make a value that the previous document accepted invalid, or removes a member, an allowed value or a definition, or
/// changes a type. It is <see cref="SchemaChangeKind.Compatible"/> when it only adds an optional member, an allowed value or a
/// definition, or loosens a limit. Text for people (<c>title</c>, <c>description</c>, <c>examples</c>, <c>default</c>) is not a change.
/// </summary>
/// <remarks>
/// A keyword that the rules do not know counts as breaking, so that a schema never changes silently. The walk is deterministic:
/// keywords and members are visited in ordinal order.
/// </remarks>
internal sealed class SchemaDiff
{
    private static readonly JsonElement s_emptySchema = JsonElement.Parse("{}");

    private static readonly JsonSerializerOptions s_compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly List<SchemaChange> _changes = [];

    private SchemaDiff()
    {
    }

    /// <summary>Compares two documents.</summary>
    /// <param name="baseline">The document of the previous release.</param>
    /// <param name="current">The current document.</param>
    /// <returns>Every difference, in document order.</returns>
    public static IReadOnlyList<SchemaChange> Compare(JsonElement baseline, JsonElement current)
    {
        var diff = new SchemaDiff();
        diff.CompareSchemas(baseline, current, string.Empty);
        return diff._changes;
    }

    private static string Child(string pointer, string token)
    {
        return pointer + "/" + token.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
    }

    private static string Show(JsonElement value)
    {
        string text = JsonNode.Parse(value.GetRawText())!.ToJsonString(s_compact);
        return text.Length <= 80 ? text : text[..77] + "...";
    }

    private static bool? AllowsAll(JsonElement schema)
    {
        return schema.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null,
        };
    }

    private void Add(string pointer, SchemaChangeKind kind, string description)
    {
        _changes.Add(new SchemaChange(pointer, kind, description));
    }

    private void CompareSchemas(JsonElement before, JsonElement after, string pointer)
    {
        if (JsonElement.DeepEquals(before, after))
        {
            return;
        }

        bool beforeObject = before.ValueKind == JsonValueKind.Object;
        bool afterObject = after.ValueKind == JsonValueKind.Object;
        if (beforeObject && afterObject)
        {
            CompareKeywords(before, after, pointer);
            return;
        }

        bool beforeBoolean = before.ValueKind is JsonValueKind.True or JsonValueKind.False;
        bool afterBoolean = after.ValueKind is JsonValueKind.True or JsonValueKind.False;
        if (!(beforeObject || beforeBoolean) || !(afterObject || afterBoolean))
        {
            Add(pointer, SchemaChangeKind.Breaking, "a schema became something that is neither an object nor a boolean");
        }
        else if (AllowsAll(after) == false)
        {
            Add(pointer, SchemaChangeKind.Breaking, "the schema now accepts no value");
        }
        else if (AllowsAll(before) == false)
        {
            Add(pointer, SchemaChangeKind.Compatible, "the schema accepted no value and now accepts some");
        }
        else if (AllowsAll(before) == true)
        {
            CompareKeywords(s_emptySchema, after, pointer);
        }
        else
        {
            CompareKeywords(before, s_emptySchema, pointer);
        }
    }

    private void CompareKeywords(JsonElement before, JsonElement after, string pointer)
    {
        foreach (string keyword in Names(before).Union(Names(after), StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            bool hasBefore = TryGet(before, keyword, out JsonElement oldValue);
            bool hasAfter = TryGet(after, keyword, out JsonElement newValue);
            if (hasBefore && hasAfter && JsonElement.DeepEquals(oldValue, newValue))
            {
                continue;
            }

            string at = Child(pointer, keyword);
            switch (keyword)
            {
                case "$id" when pointer.Length == 0:
                case "title":
                case "description":
                case "$comment":
                case "examples":
                case "default":
                case "deprecated":
                case "readOnly":
                case "writeOnly":
                    break;
                case "type":
                    Add(at, SchemaChangeKind.Breaking, "type changed from " + (hasBefore ? Show(oldValue) : "(none)") + " to " + (hasAfter ? Show(newValue) : "(none)"));
                    break;
                case "minimum":
                case "exclusiveMinimum":
                case "minLength":
                case "minItems":
                case "minProperties":
                case "minContains":
                    CompareBound(keyword, at, hasBefore, oldValue, hasAfter, newValue, raisingTightens: true);
                    break;
                case "maximum":
                case "exclusiveMaximum":
                case "maxLength":
                case "maxItems":
                case "maxProperties":
                case "maxContains":
                    CompareBound(keyword, at, hasBefore, oldValue, hasAfter, newValue, raisingTightens: false);
                    break;
                case "pattern":
                case "format":
                case "multipleOf":
                case "const":
                case "$ref":
                case "contentEncoding":
                case "contentMediaType":
                    CompareRestriction(keyword, at, hasBefore, oldValue, hasAfter, newValue);
                    break;
                case "uniqueItems":
                    CompareUniqueItems(at, hasAfter && newValue.ValueKind == JsonValueKind.True);
                    break;
                case "enum":
                    CompareEnum(at, hasBefore, oldValue, hasAfter, newValue);
                    break;
                case "required":
                    CompareRequired(at, hasBefore, oldValue, hasAfter, newValue);
                    break;
                case "properties":
                    CompareMap(at, "property", hasBefore, oldValue, hasAfter, newValue);
                    break;
                case "patternProperties":
                    CompareMap(at, "pattern property", hasBefore, oldValue, hasAfter, newValue);
                    break;
                case "$defs":
                case "definitions":
                    CompareMap(at, "definition", hasBefore, oldValue, hasAfter, newValue);
                    break;
                case "additionalProperties":
                case "unevaluatedProperties":
                case "unevaluatedItems":
                case "items":
                case "contains":
                case "propertyNames":
                case "contentSchema":
                    CompareSchemas(hasBefore ? oldValue : s_emptySchema, hasAfter ? newValue : s_emptySchema, at);
                    break;
                case "anyOf":
                case "oneOf":
                    CompareChoices(keyword, at, intersection: false, hasBefore, oldValue, hasAfter, newValue);
                    break;
                case "allOf":
                    CompareChoices(keyword, at, intersection: true, hasBefore, oldValue, hasAfter, newValue);
                    break;
                case "prefixItems":
                    CompareTuple(at, hasBefore, oldValue, hasAfter, newValue);
                    break;
                default:
                    Add(at, SchemaChangeKind.Breaking, "keyword '" + keyword + "' changed, and the policy does not know it, so the change counts as breaking");
                    break;
            }
        }
    }

    private static JsonElement[] Items(JsonElement value)
    {
        return value.ValueKind == JsonValueKind.Array ? [.. value.EnumerateArray()] : [];
    }

    private static string Text(JsonElement value)
    {
        return value.ValueKind == JsonValueKind.String ? value.GetString()! : Show(value);
    }

    private static bool TryGet(JsonElement value, string name, out JsonElement member)
    {
        member = default;
        return value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out member);
    }

    private static IEnumerable<string> Names(JsonElement value)
    {
        return value.ValueKind == JsonValueKind.Object ? value.EnumerateObject().Select(static property => property.Name) : [];
    }

    private void CompareBound(string keyword, string at, bool hasBefore, JsonElement before, bool hasAfter, JsonElement after, bool raisingTightens)
    {
        if (!hasBefore)
        {
            Add(at, SchemaChangeKind.Breaking, "'" + keyword + "' added: " + Show(after));
        }
        else if (!hasAfter)
        {
            Add(at, SchemaChangeKind.Compatible, "'" + keyword + "' removed (was " + Show(before) + ")");
        }
        else if (before.ValueKind == JsonValueKind.Number && after.ValueKind == JsonValueKind.Number && before.TryGetDouble(out double oldNumber) && after.TryGetDouble(out double newNumber))
        {
            bool tighter = raisingTightens ? newNumber > oldNumber : newNumber < oldNumber;
            Add(
                at,
                tighter ? SchemaChangeKind.Breaking : SchemaChangeKind.Compatible,
                "'" + keyword + "' " + (newNumber > oldNumber ? "raised" : "lowered") + " from " + Show(before) + " to " + Show(after));
        }
        else
        {
            Add(at, SchemaChangeKind.Breaking, "'" + keyword + "' changed from " + Show(before) + " to " + Show(after));
        }
    }

    private void CompareRestriction(string keyword, string at, bool hasBefore, JsonElement before, bool hasAfter, JsonElement after)
    {
        if (!hasBefore)
        {
            Add(at, SchemaChangeKind.Breaking, "'" + keyword + "' added: " + Show(after));
        }
        else if (!hasAfter)
        {
            Add(at, SchemaChangeKind.Compatible, "'" + keyword + "' removed (was " + Show(before) + ")");
        }
        else
        {
            Add(at, SchemaChangeKind.Breaking, "'" + keyword + "' changed from " + Show(before) + " to " + Show(after));
        }
    }

    private void CompareUniqueItems(string at, bool unique)
    {
        Add(at, unique ? SchemaChangeKind.Breaking : SchemaChangeKind.Compatible, unique ? "'uniqueItems' is now required" : "'uniqueItems' is no longer required");
    }

    private void CompareEnum(string at, bool hasBefore, JsonElement before, bool hasAfter, JsonElement after)
    {
        if (!hasBefore)
        {
            Add(at, SchemaChangeKind.Breaking, "values restricted by a new 'enum'");
            return;
        }

        if (!hasAfter)
        {
            Add(at, SchemaChangeKind.Compatible, "the 'enum' restriction was removed");
            return;
        }

        string[] oldValues = [.. Items(before).Select(Show)];
        string[] newValues = [.. Items(after).Select(Show)];
        foreach (string value in oldValues.Except(newValues, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            Add(at, SchemaChangeKind.Breaking, "enum value " + value + " removed");
        }

        foreach (string value in newValues.Except(oldValues, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            Add(at, SchemaChangeKind.Compatible, "enum value " + value + " added");
        }
    }

    private void CompareRequired(string at, bool hasBefore, JsonElement before, bool hasAfter, JsonElement after)
    {
        string[] oldNames = hasBefore ? [.. Items(before).Select(Text)] : [];
        string[] newNames = hasAfter ? [.. Items(after).Select(Text)] : [];
        foreach (string name in newNames.Except(oldNames, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            Add(at, SchemaChangeKind.Breaking, "member '" + name + "' is now required");
        }

        foreach (string name in oldNames.Except(newNames, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            Add(at, SchemaChangeKind.Compatible, "member '" + name + "' is no longer required");
        }
    }

    private void CompareMap(string at, string noun, bool hasBefore, JsonElement before, bool hasAfter, JsonElement after)
    {
        foreach (string name in Names(before).Union(Names(after), StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            JsonElement oldSchema = default;
            JsonElement newSchema = default;
            bool inBefore = hasBefore && TryGet(before, name, out oldSchema);
            bool inAfter = hasAfter && TryGet(after, name, out newSchema);
            string place = Child(at, name);
            if (inBefore && inAfter)
            {
                CompareSchemas(oldSchema, newSchema, place);
            }
            else if (inBefore)
            {
                Add(place, SchemaChangeKind.Breaking, noun + " '" + name + "' removed");
            }
            else
            {
                Add(place, SchemaChangeKind.Compatible, noun + " '" + name + "' added");
            }
        }
    }

    // anyOf and oneOf accept a value that one alternative accepts, so fewer alternatives are breaking; allOf requires every schema, so more are.
    // Alternatives that appear unchanged on both sides are matched first, and what is left is paired in order and compared.
    private void CompareChoices(string keyword, string at, bool intersection, bool hasBefore, JsonElement before, bool hasAfter, JsonElement after)
    {
        if (!hasBefore || !hasAfter)
        {
            Add(
                at,
                hasBefore ? SchemaChangeKind.Compatible : SchemaChangeKind.Breaking,
                hasAfter ? "'" + keyword + "' added" : "'" + keyword + "' removed");
            return;
        }

        List<(int Index, JsonElement Value)> removed = [.. Items(before).Select(static (value, index) => (index, value))];
        List<(int Index, JsonElement Value)> added = [];
        int position = 0;
        foreach (JsonElement value in Items(after))
        {
            int match = removed.FindIndex(candidate => JsonElement.DeepEquals(candidate.Value, value));
            if (match >= 0)
            {
                removed.RemoveAt(match);
            }
            else
            {
                added.Add((position, value));
            }

            position++;
        }

        int paired = Math.Min(removed.Count, added.Count);
        for (int i = 0; i < paired; i++)
        {
            CompareSchemas(removed[i].Value, added[i].Value, Child(at, added[i].Index.ToString(CultureInfo.InvariantCulture)));
        }

        for (int i = paired; i < removed.Count; i++)
        {
            Add(
                Child(at, removed[i].Index.ToString(CultureInfo.InvariantCulture)),
                intersection ? SchemaChangeKind.Compatible : SchemaChangeKind.Breaking,
                (intersection ? "schema removed from '" : "alternative removed from '") + keyword + "': " + Show(removed[i].Value));
        }

        for (int i = paired; i < added.Count; i++)
        {
            Add(
                Child(at, added[i].Index.ToString(CultureInfo.InvariantCulture)),
                intersection ? SchemaChangeKind.Breaking : SchemaChangeKind.Compatible,
                (intersection ? "schema added to '" : "alternative added to '") + keyword + "': " + Show(added[i].Value));
        }
    }

    private void CompareTuple(string at, bool hasBefore, JsonElement before, bool hasAfter, JsonElement after)
    {
        if (!hasBefore || !hasAfter)
        {
            Add(at, hasBefore ? SchemaChangeKind.Compatible : SchemaChangeKind.Breaking, hasAfter ? "'prefixItems' added" : "'prefixItems' removed");
            return;
        }

        JsonElement[] oldItems = [.. Items(before)];
        JsonElement[] newItems = [.. Items(after)];
        for (int i = 0; i < Math.Min(oldItems.Length, newItems.Length); i++)
        {
            CompareSchemas(oldItems[i], newItems[i], Child(at, i.ToString(CultureInfo.InvariantCulture)));
        }

        for (int i = newItems.Length; i < oldItems.Length; i++)
        {
            Add(Child(at, i.ToString(CultureInfo.InvariantCulture)), SchemaChangeKind.Compatible, "positional schema " + i.ToString(CultureInfo.InvariantCulture) + " removed");
        }

        for (int i = oldItems.Length; i < newItems.Length; i++)
        {
            Add(Child(at, i.ToString(CultureInfo.InvariantCulture)), SchemaChangeKind.Breaking, "positional schema " + i.ToString(CultureInfo.InvariantCulture) + " added");
        }
    }
}
