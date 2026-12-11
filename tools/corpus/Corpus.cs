using System.Text.Json;
using System.Text.Json.Nodes;

namespace PowerSharp.CorpusTool;

/// <summary>
/// One manifest file <c>corpus/manifest/&lt;group&gt;.json</c> held as a JSON tree, so that the commands that edit it
/// keep every property they do not know about, in its order.
/// </summary>
internal sealed class ManifestDocument
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="path">The absolute path of the file.</param>
    /// <param name="group">The group of the manifest.</param>
    /// <param name="root">The parsed document.</param>
    /// <param name="original">The bytes on disk when the manifest was loaded, or <see langword="null"/> for a manifest that does not exist yet.</param>
    public ManifestDocument(string path, string group, JsonObject root, byte[]? original)
    {
        Path = path;
        Group = group;
        Root = root;
        Original = original;
    }

    /// <summary>Gets the absolute path of the file.</summary>
    public string Path { get; }

    /// <summary>Gets the source group.</summary>
    public string Group { get; }

    /// <summary>Gets the document.</summary>
    public JsonObject Root { get; }

    /// <summary>Gets the bytes the file had when it was loaded; <see langword="null"/> when the file does not exist. <see cref="CorpusModel.Save"/> leaves it alone, so a command can still take its change back when a later step fails.</summary>
    public byte[]? Original { get; }

    /// <summary>Gets the <c>entries</c> array.</summary>
    public JsonArray Entries => Root["entries"] as JsonArray ?? throw new InvalidOperationException("The manifest has no entries array.");

    /// <summary>Inserts an entry at the place that keeps the entries sorted by id in ordinal order (SR-TST-001).</summary>
    /// <param name="entry">The entry; it needs a string <c>id</c>.</param>
    public void InsertSorted(JsonObject entry)
    {
        string id = CorpusModel.IdOf(entry) ?? throw new ArgumentException("The entry has no id.", nameof(entry));
        JsonArray entries = Entries;
        int index = 0;
        while (index < entries.Count && string.CompareOrdinal(CorpusModel.IdOf(entries[index] as JsonObject) ?? string.Empty, id) < 0)
        {
            index++;
        }

        entries.Insert(index, entry);
    }
}

/// <summary>
/// The manifests of a repository for the commands that change them (<c>add</c>, <c>tag</c>, <c>retire</c>) or read them
/// as a whole (<c>report</c>). Every write is followed by the validation of all manifests; a write that makes them
/// invalid is taken back, so a command never leaves an invalid corpus behind (SR-TST-001, FR-TST-049).
/// </summary>
internal sealed class CorpusModel
{
    private static readonly JsonDocumentOptions s_strict = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        AllowDuplicateProperties = false,
    };

    private readonly List<ManifestDocument> _manifests;

    private CorpusModel(CorpusLayout layout, List<ManifestDocument> manifests)
    {
        Layout = layout;
        _manifests = manifests;
    }

    /// <summary>Gets the repository layout.</summary>
    public CorpusLayout Layout { get; }

    /// <summary>Gets the manifests in ordinal order of their file name.</summary>
    public IReadOnlyList<ManifestDocument> Manifests => _manifests;

    /// <summary>Gets the entries of all manifests: manifests in file order, entries in file order.</summary>
    public IEnumerable<(ManifestDocument Manifest, JsonObject Entry)> Entries
    {
        get
        {
            foreach (ManifestDocument manifest in _manifests)
            {
                foreach (JsonNode? node in manifest.Entries)
                {
                    if (node is JsonObject entry)
                    {
                        yield return (manifest, entry);
                    }
                }
            }
        }
    }

    /// <summary>Validates the manifests and loads them.</summary>
    /// <param name="layout">The repository layout.</param>
    /// <param name="findings">The findings of the validation when the manifests are not valid.</param>
    /// <returns>The model, or <see langword="null"/> when the manifests are not valid: a command only changes a valid corpus.</returns>
    public static CorpusModel? TryLoad(CorpusLayout layout, out IReadOnlyList<Finding> findings)
    {
        ManifestReport report = ManifestValidator.Validate(layout);
        findings = report.Findings;
        if (report.Findings.Count > 0)
        {
            return null;
        }

        List<ManifestDocument> manifests = [];
        if (Directory.Exists(layout.ManifestDirectory))
        {
            List<string> paths = [.. Directory.EnumerateFiles(layout.ManifestDirectory, "*.json", SearchOption.TopDirectoryOnly)];
            paths.Sort(StringComparer.Ordinal);
            foreach (string path in paths)
            {
                byte[] raw = File.ReadAllBytes(path);
                ReadOnlySpan<byte> bom = [0xEF, 0xBB, 0xBF];
                byte[] bytes = raw.AsSpan().StartsWith(bom) ? raw[bom.Length..] : raw;
                JsonObject root = JsonNode.Parse(bytes, null, s_strict) as JsonObject
                    ?? throw new InvalidDataException(path + " is not a JSON object.");
                string group = root["group"] is JsonValue value && value.GetValueKind() == JsonValueKind.String
                    ? value.GetValue<string>()
                    : Path.GetFileNameWithoutExtension(path);
                manifests.Add(new ManifestDocument(path, group, root, raw));
            }
        }

        return new CorpusModel(layout, manifests);
    }

    /// <summary>Gets the string property <c>id</c> of an entry.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The id, or <see langword="null"/>.</returns>
    public static string? IdOf(JsonObject? entry)
    {
        return StringOf(entry, "id");
    }

    /// <summary>Gets a string property of an entry.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="property">The property name.</param>
    /// <returns>The value, or <see langword="null"/> when it is missing or not a string.</returns>
    public static string? StringOf(JsonObject? entry, string property)
    {
        return entry is not null && entry[property] is JsonValue value && value.GetValueKind() == JsonValueKind.String
            ? value.GetValue<string>()
            : null;
    }

    /// <summary>Tells whether an entry is retired.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns><see langword="true"/> when its status is <c>retired</c>.</returns>
    public static bool IsRetired(JsonObject entry)
    {
        return string.Equals(StringOf(entry, "status"), "retired", StringComparison.Ordinal);
    }

    /// <summary>Gets the string items of an array property, for example <c>tags</c>.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="property">The property name.</param>
    /// <returns>The items in file order.</returns>
    public static IReadOnlyList<string> StringsOf(JsonObject entry, string property)
    {
        List<string> items = [];
        if (entry[property] is JsonArray array)
        {
            foreach (JsonNode? node in array)
            {
                if (node is JsonValue value && value.GetValueKind() == JsonValueKind.String)
                {
                    items.Add(value.GetValue<string>());
                }
            }
        }

        return items;
    }

    /// <summary>Finds an entry by id in any manifest, retired entries included.</summary>
    /// <param name="id">The id.</param>
    /// <returns>The manifest and the entry, or <see langword="null"/>.</returns>
    public (ManifestDocument Manifest, JsonObject Entry)? FindById(string id)
    {
        foreach ((ManifestDocument manifest, JsonObject entry) in Entries)
        {
            if (string.Equals(IdOf(entry), id, StringComparison.Ordinal))
            {
                return (manifest, entry);
            }
        }

        return null;
    }

    /// <summary>Finds an entry by content hash in any manifest, retired entries included.</summary>
    /// <param name="sha256">The hash.</param>
    /// <returns>The manifest and the entry, or <see langword="null"/>.</returns>
    public (ManifestDocument Manifest, JsonObject Entry)? FindBySha256(string sha256)
    {
        foreach ((ManifestDocument manifest, JsonObject entry) in Entries)
        {
            if (string.Equals(StringOf(entry, "sha256"), sha256, StringComparison.Ordinal))
            {
                return (manifest, entry);
            }
        }

        return null;
    }

    /// <summary>Returns the manifest of a group, adding an empty one (not yet on disk) when the group is new.</summary>
    /// <param name="group">The group.</param>
    /// <returns>The manifest.</returns>
    public ManifestDocument GetOrCreate(string group)
    {
        foreach (ManifestDocument manifest in _manifests)
        {
            if (string.Equals(manifest.Group, group, StringComparison.Ordinal))
            {
                return manifest;
            }
        }

        JsonObject root = new()
        {
            ["$schema"] = "../manifest.schema.json",
            ["group"] = group,
            ["entries"] = new JsonArray(),
        };
        ManifestDocument created = new(Path.Combine(Layout.ManifestDirectory, group + ".json"), group, root, null);
        _manifests.Add(created);
        _manifests.Sort(static (a, b) => string.CompareOrdinal(a.Path, b.Path));
        return created;
    }

    /// <summary>Writes a manifest and validates all manifests; invalid results are taken back.</summary>
    /// <param name="manifest">The manifest to write.</param>
    /// <returns>No findings when the manifests are valid after the write; otherwise the findings, and the file is as it was before.</returns>
    public IReadOnlyList<Finding> Save(ManifestDocument manifest)
    {
        byte[] bytes = ManifestWriter.Write(manifest.Root);
        Directory.CreateDirectory(Layout.ManifestDirectory);
        WriteAtomically(manifest.Path, bytes);
        ManifestReport report = ManifestValidator.Validate(Layout);
        if (report.Findings.Count > 0)
        {
            Restore(manifest);
            return report.Findings;
        }

        return [];
    }

    /// <summary>Puts a manifest file back to the bytes it had when it was loaded, or deletes it when it did not exist.</summary>
    /// <param name="manifest">The manifest.</param>
    public static void Restore(ManifestDocument manifest)
    {
        if (manifest.Original is null)
        {
            File.Delete(manifest.Path);
        }
        else
        {
            WriteAtomically(manifest.Path, manifest.Original);
        }
    }

    private static void WriteAtomically(string path, byte[] bytes)
    {
        string temporary = path + ".tmp";
        File.WriteAllBytes(temporary, bytes);
        File.Move(temporary, path, overwrite: true);
    }
}

/// <summary>The named subsets <c>corpus/subsets/&lt;name&gt;.txt</c> (FR-TST-048): one entry id per line; blank lines and lines starting with <c>#</c> are ignored.</summary>
internal static class CorpusSubsets
{
    /// <summary>The repository-relative directory of the subset lists.</summary>
    public const string RelativeDirectory = "corpus/subsets";

    /// <summary>Reads every subset.</summary>
    /// <param name="layout">The repository layout.</param>
    /// <returns>The subsets in ordinal order of their name, each with its ids in file order; none when the directory does not exist.</returns>
    public static IReadOnlyList<(string Name, string File, IReadOnlyList<string> Ids)> Read(CorpusLayout layout)
    {
        string directory = Path.Combine(layout.Root, "corpus", "subsets");
        List<(string Name, string File, IReadOnlyList<string> Ids)> subsets = [];
        if (!Directory.Exists(directory))
        {
            return subsets;
        }

        List<string> files = [.. Directory.EnumerateFiles(directory, "*.txt", SearchOption.TopDirectoryOnly)];
        files.Sort(StringComparer.Ordinal);
        foreach (string file in files)
        {
            List<string> ids = [];
            foreach (string raw in File.ReadAllLines(file))
            {
                // The format of corpus/subsets/README.md: '#' starts a comment that runs to the end of the line, also after an id.
                int hash = raw.IndexOf('#', StringComparison.Ordinal);
                string line = (hash >= 0 ? raw[..hash] : raw).Trim();
                if (line.Length > 0)
                {
                    ids.Add(line);
                }
            }

            subsets.Add((Path.GetFileNameWithoutExtension(file), layout.Relative(file), ids));
        }

        return subsets;
    }
}
