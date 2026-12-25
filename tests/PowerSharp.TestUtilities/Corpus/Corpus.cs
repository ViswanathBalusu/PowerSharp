// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;

namespace PowerSharp.Testing.Corpus;

/// <summary>
/// Access to the test corpus (spec 36 section 3.3, FR-TST-043, FR-TST-048). Harnesses select files only through a tag
/// query or a named subset:
/// </summary>
/// <example>
/// <code>
/// foreach (CorpusFile file in Corpus.Query("format:pptx and feature:table and not malformed"))
/// {
///     using Stream stream = file.OpenRead();
///     // ...
/// }
///
/// IReadOnlyList&lt;CorpusFile&gt; files = Corpus.Subset("m1-roundtrip");
/// </code>
/// </example>
/// <remarks>
/// <para>
/// The corpus of the repository is found from the test assembly by walking up to the directory that holds
/// <c>PowerSharp.slnx</c>. Its manifests are <c>corpus/manifest/*.json</c>, its subsets <c>corpus/subsets/*.txt</c> and its
/// cache <c>corpus/.cache/</c> (filled by <c>powersharp-corpus fetch</c>). <see cref="Open"/> reads another tree, which
/// is how the tests of this class work on a fixture.
/// </para>
/// <para>
/// Both methods list the active (not retired) files in ordinal order of the id; they select, they do not read content.
/// A file that is not in the cache fails only when a test reads it (<see cref="CorpusFile.OpenRead"/>), where it marks the
/// test inconclusive with the fetch command.
/// </para>
/// </remarks>
[SuppressMessage(
    "Naming",
    "CA1724:Type names should not match namespaces",
    Justification = "The name Corpus.Query and Corpus.Subset is the API the backlog item T36.02.04 names; the namespace follows the folder.")]
public static class Corpus
{
    /// <summary>The command that fills the cache, as shown in messages (run from the repository root).</summary>
    public const string FetchCommand = "dotnet run --project tools/corpus -c Release -- fetch";

    /// <summary>The environment variable that tells <c>fetch</c> where the store is.</summary>
    public const string StoreVariable = "POWERSHARP_CORPUS_STORE";

    private static readonly Lazy<CorpusCatalog> s_default = new(
        () => CorpusCatalog.Open(CorpusCatalog.FindRepositoryRoot(AppContext.BaseDirectory)),
        LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Gets the catalog of the repository the tests run in.</summary>
    /// <exception cref="CorpusException">The repository root cannot be found or a manifest cannot be read.</exception>
    public static CorpusCatalog Default => s_default.Value;

    /// <summary>Opens the corpus of another repository tree.</summary>
    /// <param name="repositoryRoot">The directory that holds <c>corpus/</c>.</param>
    /// <returns>The catalog.</returns>
    /// <exception cref="CorpusException">A manifest cannot be read.</exception>
    public static CorpusCatalog Open(string repositoryRoot)
    {
        return CorpusCatalog.Open(repositoryRoot);
    }

    /// <summary>Selects the files whose tags satisfy a tag query.</summary>
    /// <param name="query">The query, for example <c>format:pptx and feature:table and not malformed</c> (see <see cref="TagQuery"/>).</param>
    /// <returns>The active files that match, in ordinal order of the id; empty when none does.</returns>
    /// <exception cref="TagQueryException">The query is not valid or uses an unknown tag prefix.</exception>
    /// <exception cref="CorpusException">The repository root cannot be found or a manifest cannot be read.</exception>
    public static IReadOnlyList<CorpusFile> Query(string query)
    {
        return Default.Query(query);
    }

    /// <summary>Gets the files of a named subset (<c>corpus/subsets/&lt;name&gt;.txt</c>).</summary>
    /// <param name="name">The subset name, for example <c>m1-roundtrip</c>.</param>
    /// <returns>The files, in ordinal order of the id.</returns>
    /// <exception cref="CorpusException">The subset does not exist or lists an id that cannot be used.</exception>
    public static IReadOnlyList<CorpusFile> Subset(string name)
    {
        return Default.Subset(name);
    }
}

/// <summary>The corpus data of one repository tree: its manifests, subsets and cache. <see cref="Corpus"/> holds the one of the repository the tests run in.</summary>
public sealed class CorpusCatalog
{
    private const string RepositoryMarker = "PowerSharp.slnx";
    private const string ValidateCommand = "dotnet run --project tools/corpus -c Release -- validate";

    private static readonly JsonDocumentOptions s_strictJson = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        AllowDuplicateProperties = false,
    };

    private readonly CorpusFile[] _files;
    private readonly Dictionary<string, CorpusFile> _byId;
    private readonly HashSet<string> _retired;

    private CorpusCatalog(string root, CorpusFile[] files, HashSet<string> retired)
    {
        RepositoryRoot = root;
        _files = files;
        _retired = retired;
        _byId = new Dictionary<string, CorpusFile>(files.Length, StringComparer.Ordinal);
        HashSet<string> prefixes = new(TagQuery.DefaultPrefixes, StringComparer.Ordinal);
        foreach (CorpusFile file in files)
        {
            _byId[file.Id] = file;
            foreach (string tag in file.Tags)
            {
                int colon = tag.IndexOf(':', StringComparison.Ordinal);
                if (colon > 0)
                {
                    prefixes.Add(tag[..colon]);
                }
            }
        }

        TagPrefixes = prefixes.ToFrozenSet(StringComparer.Ordinal);
    }

    /// <summary>Gets the repository root, the directory that holds <c>corpus/</c>.</summary>
    public string RepositoryRoot { get; }

    /// <summary>Gets the directory of the manifests, <c>corpus/manifest</c>.</summary>
    public string ManifestDirectory => Path.Combine(RepositoryRoot, "corpus", "manifest");

    /// <summary>Gets the directory of the subset lists, <c>corpus/subsets</c>.</summary>
    public string SubsetDirectory => Path.Combine(RepositoryRoot, "corpus", "subsets");

    /// <summary>Gets the cache directory, <c>corpus/.cache</c>.</summary>
    public string CacheDirectory => Path.Combine(RepositoryRoot, "corpus", ".cache");

    /// <summary>Gets every active file in ordinal order of the id.</summary>
    public IReadOnlyList<CorpusFile> Files => _files;

    /// <summary>Gets the tag prefixes a query may use: the defaults of <see cref="TagQuery.DefaultPrefixes"/> and every prefix that occurs in the loaded manifests.</summary>
    public IReadOnlySet<string> TagPrefixes { get; }

    /// <summary>Reads the manifests of a repository tree. A tree without <c>corpus/manifest</c> has no files.</summary>
    /// <param name="repositoryRoot">The directory that holds <c>corpus/</c>.</param>
    /// <returns>The catalog.</returns>
    /// <exception cref="CorpusException">A manifest cannot be read or is not usable.</exception>
    public static CorpusCatalog Open(string repositoryRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
        string root = Path.GetFullPath(repositoryRoot);
        string manifests = Path.Combine(root, "corpus", "manifest");
        string cache = Path.Combine(root, "corpus", ".cache");
        List<CorpusFile> files = [];
        HashSet<string> retired = new(StringComparer.Ordinal);
        if (Directory.Exists(manifests))
        {
            List<string> paths = [.. Directory.EnumerateFiles(manifests, "*.json", SearchOption.TopDirectoryOnly)];
            paths.Sort(StringComparer.Ordinal);
            foreach (string path in paths)
            {
                ReadManifest(root, path, cache, files, retired);
            }
        }

        files.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        for (int i = 1; i < files.Count; i++)
        {
            if (string.Equals(files[i - 1].Id, files[i].Id, StringComparison.Ordinal))
            {
                throw new CorpusException(string.Create(CultureInfo.InvariantCulture, $"The corpus id '{files[i].Id}' is defined twice; an id is never reused (FR-TST-050). Run '{ValidateCommand}'."));
            }
        }

        return new CorpusCatalog(root, [.. files], retired);
    }

    /// <summary>Selects the files whose tags satisfy a tag query.</summary>
    /// <param name="query">The query (see <see cref="TagQuery"/>); the prefixes of <see cref="TagPrefixes"/> are accepted.</param>
    /// <returns>The active files that match, in ordinal order of the id.</returns>
    /// <exception cref="TagQueryException">The query is not valid or uses an unknown tag prefix.</exception>
    public IReadOnlyList<CorpusFile> Query(string query)
    {
        return Query(TagQuery.Parse(query, TagPrefixes));
    }

    /// <summary>Selects the files whose tags satisfy a parsed tag query.</summary>
    /// <param name="query">The query.</param>
    /// <returns>The active files that match, in ordinal order of the id.</returns>
    public IReadOnlyList<CorpusFile> Query(TagQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return [.. _files.Where(file => query.Matches(file.Tags))];
    }

    /// <summary>Gets one active file by its id.</summary>
    /// <param name="id">The id, <c>&lt;source-group&gt;/&lt;name&gt;</c>.</param>
    /// <returns>The file.</returns>
    /// <exception cref="CorpusException">There is no active file with the id.</exception>
    public CorpusFile Get(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return _byId.TryGetValue(id, out CorpusFile? file)
            ? file
            : throw new CorpusException(UnusableId(id, "the corpus manifests"));
    }

    /// <summary>Lists the names of the subsets in <c>corpus/subsets</c>.</summary>
    /// <returns>The names in ordinal order.</returns>
    public IReadOnlyList<string> SubsetNames()
    {
        if (!Directory.Exists(SubsetDirectory))
        {
            return [];
        }

        List<string> names = [.. Directory.EnumerateFiles(SubsetDirectory, "*.txt", SearchOption.TopDirectoryOnly).Select(static p => Path.GetFileNameWithoutExtension(p.AsSpan()).ToString())];
        names.Sort(StringComparer.Ordinal);
        return names;
    }

    /// <summary>
    /// Gets the files of a named subset: the ids listed in <c>corpus/subsets/&lt;name&gt;.txt</c> (one per line; <c>#</c> starts
    /// a comment; blank lines are ignored).
    /// </summary>
    /// <param name="name">The subset name: lower-case letters and digits separated by single hyphens.</param>
    /// <returns>The files in ordinal order of the id, whatever the order in the list.</returns>
    /// <exception cref="CorpusException">
    /// The name is not valid, the subset does not exist, or it lists an id that is unknown, retired, repeated or whose
    /// privacy review is still pending (such a file stays out of every subset).
    /// </exception>
    public IReadOnlyList<CorpusFile> Subset(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!IsSubsetName(name))
        {
            throw new CorpusException(string.Create(CultureInfo.InvariantCulture, $"'{name}' is not a subset name: use lower-case letters and digits separated by single hyphens, for example m1-roundtrip."));
        }

        string path = Path.Combine(SubsetDirectory, name + ".txt");
        string relative = "corpus/subsets/" + name + ".txt";
        if (!File.Exists(path))
        {
            IReadOnlyList<string> names = SubsetNames();
            string available = names.Count == 0 ? "there are no subsets" : "the subsets are: " + string.Join(", ", names);
            throw new CorpusException(string.Create(CultureInfo.InvariantCulture, $"There is no subset '{name}' ({relative} does not exist); {available}."));
        }

        List<CorpusFile> members = [];
        Dictionary<string, int> seen = new(StringComparer.Ordinal);
        string[] lines = File.ReadAllLines(path);
        for (int i = 0; i < lines.Length; i++)
        {
            int number = i + 1;
            string line = lines[i];
            int hash = line.IndexOf('#', StringComparison.Ordinal);
            string id = (hash >= 0 ? line[..hash] : line).Trim();
            if (id.Length == 0)
            {
                continue;
            }

            if (seen.TryGetValue(id, out int first))
            {
                throw new CorpusException(string.Create(CultureInfo.InvariantCulture, $"{relative}({number}): '{id}' is listed twice (first on line {first})."));
            }

            seen.Add(id, number);
            if (!_byId.TryGetValue(id, out CorpusFile? file))
            {
                throw new CorpusException(string.Create(CultureInfo.InvariantCulture, $"{relative}({number}): {UnusableId(id, "the active entries of the corpus manifests")}"));
            }

            if (file.PrivacyReviewPending)
            {
                throw new CorpusException(string.Create(CultureInfo.InvariantCulture, $"{relative}({number}): '{id}' has no privacy review yet; a file stays out of every subset until a maintainer records the review (SR-TST-002)."));
            }

            members.Add(file);
        }

        members.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        return members;
    }

    /// <summary>Finds the repository root: the nearest directory, starting at <paramref name="startDirectory"/> and going up, that holds <c>PowerSharp.slnx</c>.</summary>
    /// <param name="startDirectory">Where to start, usually the directory of the test assembly.</param>
    /// <returns>The root.</returns>
    /// <exception cref="CorpusException">No ancestor holds the solution file.</exception>
    internal static string FindRepositoryRoot(string startDirectory)
    {
        for (DirectoryInfo? directory = new(Path.GetFullPath(startDirectory)); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, RepositoryMarker)))
            {
                return directory.FullName;
            }
        }

        throw new CorpusException(string.Create(CultureInfo.InvariantCulture, $"The corpus is found through the repository root, but no directory above '{startDirectory}' holds {RepositoryMarker}. Run the tests from a checkout of the repository, or use Corpus.Open with the root."));
    }

    private static bool IsSubsetName(string name)
    {
        if (name.Length == 0 || name[0] == '-' || name[^1] == '-' || name.Contains("--", StringComparison.Ordinal))
        {
            return false;
        }

        foreach (char c in name)
        {
            if (c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '-'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsSha256(string? value)
    {
        if (value is null || value.Length != 64)
        {
            return false;
        }

        foreach (char c in value)
        {
            if (c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f')))
            {
                return false;
            }
        }

        return true;
    }

    private static void ReadManifest(string root, string path, string cache, List<CorpusFile> files, HashSet<string> retired)
    {
        string relative = Path.GetRelativePath(root, path).Replace('\\', '/');
        JsonDocument document;
        try
        {
            byte[] raw = File.ReadAllBytes(path);
            ReadOnlySpan<byte> bom = [0xEF, 0xBB, 0xBF];
            document = JsonDocument.Parse(raw.AsMemory(raw.AsSpan().StartsWith(bom) ? bom.Length : 0), s_strictJson);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            throw new CorpusException(string.Create(CultureInfo.InvariantCulture, $"The manifest {relative} cannot be read: {ex.Message} Run '{ValidateCommand}'."), ex);
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("entries", out JsonElement entries)
                || entries.ValueKind != JsonValueKind.Array)
            {
                throw new CorpusException(string.Create(CultureInfo.InvariantCulture, $"The manifest {relative} has no 'entries' array. Run '{ValidateCommand}'."));
            }

            int index = 0;
            foreach (JsonElement entry in entries.EnumerateArray())
            {
                ReadEntry(relative, index++, entry, cache, files, retired);
            }
        }
    }

    private static void ReadEntry(string manifest, int index, JsonElement entry, string cache, List<CorpusFile> files, HashSet<string> retired)
    {
        string where = string.Create(CultureInfo.InvariantCulture, $"{manifest}: entries[{index}]");
        if (entry.ValueKind != JsonValueKind.Object)
        {
            throw Unusable(where, "is not an object");
        }

        string id = RequiredString(entry, "id", where);
        where = string.Create(CultureInfo.InvariantCulture, $"{manifest}: entry '{id}'");
        if (string.Equals(OptionalString(entry, "status"), "retired", StringComparison.Ordinal))
        {
            retired.Add(id);
            return;
        }

        string sha256 = RequiredString(entry, "sha256", where);
        if (!IsSha256(sha256))
        {
            throw Unusable(where, "has a sha256 that is not 64 lower-case hexadecimal digits");
        }

        if (!entry.TryGetProperty("size", out JsonElement sizeElement) || sizeElement.ValueKind != JsonValueKind.Number || !sizeElement.TryGetInt64(out long size) || size < 0)
        {
            throw Unusable(where, "has no valid 'size'");
        }

        string format = RequiredString(entry, "format", where);
        List<string> tags = StringArray(entry, "tags", where);
        List<string> manualTags = StringArray(entry, "manualTags", where);
        bool pending = entry.TryGetProperty("privacyReview", out JsonElement review)
            && review.ValueKind == JsonValueKind.Object
            && (!review.TryGetProperty("reviewer", out JsonElement reviewer) || reviewer.ValueKind == JsonValueKind.Null);
        bool ExpectsNot(string property)
        {
            return entry.TryGetProperty("expectations", out JsonElement expectations)
                && expectations.ValueKind == JsonValueKind.Object
                && expectations.TryGetProperty(property, out JsonElement value)
                && value.ValueKind == JsonValueKind.False;
        }

        files.Add(new CorpusFile(id, sha256, size, format, tags, manualTags, pending, cache)
        {
            SchemaValid = !ExpectsNot("schemaValid"),
            OpensWithoutRepair = !ExpectsNot("opensWithoutRepair"),
        });
    }

    private static CorpusException Unusable(string where, string problem)
    {
        return new CorpusException(string.Create(CultureInfo.InvariantCulture, $"{where} {problem}. Run '{ValidateCommand}'."));
    }

    private static string? OptionalString(JsonElement element, string property)
    {
        return element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static string RequiredString(JsonElement element, string property, string where)
    {
        string? value = OptionalString(element, property);
        return string.IsNullOrEmpty(value)
            ? throw Unusable(where, string.Create(CultureInfo.InvariantCulture, $"has no '{property}'"))
            : value;
    }

    private static List<string> StringArray(JsonElement element, string property, string where)
    {
        List<string> values = [];
        if (!element.TryGetProperty(property, out JsonElement array))
        {
            return values;
        }

        if (array.ValueKind != JsonValueKind.Array)
        {
            throw Unusable(where, string.Create(CultureInfo.InvariantCulture, $"has a '{property}' that is not an array"));
        }

        foreach (JsonElement item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(item.GetString()))
            {
                throw Unusable(where, string.Create(CultureInfo.InvariantCulture, $"has a '{property}' item that is not a non-empty string"));
            }

            values.Add(item.GetString()!);
        }

        return values;
    }

    private string UnusableId(string id, string source)
    {
        return _retired.Contains(id)
            ? string.Create(CultureInfo.InvariantCulture, $"'{id}' is retired; its content is no longer needed (FR-TST-050) and it cannot be used.")
            : string.Create(CultureInfo.InvariantCulture, $"'{id}' is not an id in {source}.");
    }
}

/// <summary>The corpus cannot be used: a manifest or subset list is unreadable or wrong, or the repository root is not found. This is an error of the repository data, not a failed assertion about the code under test.</summary>
public sealed class CorpusException : Exception
{
    /// <summary>Initializes a new instance.</summary>
    public CorpusException()
        : base("The corpus cannot be used.")
    {
    }

    /// <summary>Initializes a new instance.</summary>
    /// <param name="message">The message.</param>
    public CorpusException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public CorpusException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}
