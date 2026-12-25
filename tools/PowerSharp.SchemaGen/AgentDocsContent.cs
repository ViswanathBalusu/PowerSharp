using System.Text;
using System.Text.Json;

namespace PowerSharp.SchemaGen;

/// <summary>One schema document as the agent documents list it.</summary>
/// <param name="Path">The path below the schema directory, with <c>/</c> separators, for example <c>deck-view.schema.json</c>.</param>
/// <param name="Name">The document name, for example <c>deck-view</c> or <c>operations/setText</c>.</param>
/// <param name="Id">The versioned <c>$id</c>, which is also the address that the docs site publishes the document at.</param>
/// <param name="Version">The schema version.</param>
/// <param name="Title">The <c>title</c>.</param>
/// <param name="Description">The <c>description</c>.</param>
/// <param name="Text">The text of the document.</param>
/// <param name="HandWritten">Whether a person maintains the document (<see cref="SchemaInput.HandWritten"/>).</param>
internal sealed record SchemaEntry(string Path, string Name, string Id, SchemaVersion Version, string Title, string Description, string Text, bool HandWritten)
{
    private const string FileSuffix = ".schema.json";

    /// <summary>Reads the entry of a document from its text.</summary>
    /// <param name="path">The path below the schema directory.</param>
    /// <param name="text">The text of the document.</param>
    /// <param name="handWritten">Whether a person maintains the document.</param>
    /// <returns>The entry.</returns>
    /// <exception cref="SchemaGenException">The text is not a schema document with a versioned <c>$id</c>.</exception>
    public static SchemaEntry FromText(string path, string text, bool handWritten)
    {
        JsonElement root;
        try
        {
            root = JsonElement.Parse(text);
        }
        catch (JsonException exception)
        {
            throw new SchemaGenException(path + " is not JSON: " + exception.Message);
        }

        string id = ReadString(root, "$id");
        if (!SchemaIds.TryParse(id, out _, out SchemaVersion version))
        {
            throw new SchemaGenException(path + ": the $id '" + id + "' carries no version.");
        }

        string name = path.EndsWith(FileSuffix, StringComparison.Ordinal) ? path[..^FileSuffix.Length] : path;
        return new SchemaEntry(path, name, id, version, ReadString(root, "title"), ReadString(root, "description"), text, handWritten);
    }

    private static string ReadString(JsonElement root, string name)
    {
        return root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : string.Empty;
    }
}

/// <summary>A type of the public API and its members.</summary>
/// <param name="Name">The name relative to the namespace, for example <c>ElementRef</c>.</param>
/// <param name="Members">The members, one line each, in ordinal order.</param>
internal sealed record ApiType(string Name, IReadOnlyList<string> Members);

/// <summary>A namespace of the public API.</summary>
/// <param name="Name">The namespace, for example <c>PowerSharp.AgentInterface</c>.</param>
/// <param name="Types">The types in ordinal order.</param>
internal sealed record ApiNamespace(string Name, IReadOnlyList<ApiType> Types);

/// <summary>One entry of the code catalog.</summary>
/// <param name="Code">The code, for example <c>PSA3801</c>.</param>
/// <param name="Name">The PascalCase name.</param>
/// <param name="IsLintRule">Whether the code is a lint rule (<c>PSL</c>) and not an operation error (<c>PSA</c>).</param>
/// <param name="Severity">The default severity of a lint rule; <see langword="null"/> for an operation error.</param>
/// <param name="Message">The message template.</param>
/// <param name="Remediation">The remediation text on one line; empty while none has been written.</param>
/// <param name="IsRetired">Whether the code is retired.</param>
internal sealed record CatalogCode(string Code, string Name, bool IsLintRule, string? Severity, string Message, string Remediation, bool IsRetired);

/// <summary>Everything that <c>llms.txt</c>, <c>llms-full.txt</c> and the published-schemas page list.</summary>
/// <param name="Schemas">Every schema document, generated and hand-written, in ordinal order of the paths.</param>
/// <param name="Api">The public API of the agent interface, in ordinal order of the namespaces.</param>
/// <param name="Codes">The operation errors and lint rules of the code catalog, in ordinal order of the codes.</param>
internal sealed record AgentDocsContent(IReadOnlyList<SchemaEntry> Schemas, IReadOnlyList<ApiNamespace> Api, IReadOnlyList<CatalogCode> Codes)
{
    /// <summary>Gets the schemas of the command line, which people write, in ordinal order of the paths.</summary>
    public IReadOnlyList<SchemaEntry> CliSchemas { get; init; } = [];
}

/// <summary>Reads the sources of the agent documents from a repository tree.</summary>
internal static class AgentDocsLoader
{
    /// <summary>The path of the agent code catalog below the repository root.</summary>
    public const string CodeCatalogPath = "src/PowerSharp/Agent/Catalog/codes.json";

    /// <summary>
    /// The namespaces whose public API the agent documents list, with their sub-namespaces (spec 38 section 3; <c>docs/api/namespaces.md</c>
    /// C12). A namespace that has no public type yet adds nothing.
    /// </summary>
    public static readonly IReadOnlyList<string> ApiNamespaces =
    [
        "PowerSharp.AgentInterface",
        "PowerSharp.Rendering.Lint",
        "PowerSharp.Rendering.Reflow",
        "PowerSharp.Rendering.Vision",
    ];

    /// <summary>The directory of the schemas of the command line below the repository root (spec 34 section 4.8).</summary>
    public const string CliSchemasPath = "schemas/cli";

    private const string RemovedMarker = "*REMOVED*";

    private static readonly string[] s_apiFiles = ["PublicAPI.Shipped.txt", "PublicAPI.Unshipped.txt"];

    /// <summary>Reads the sources.</summary>
    /// <param name="root">The repository root (the folder that holds <c>PowerSharp.slnx</c>).</param>
    /// <param name="documents">The generated schema documents.</param>
    /// <param name="handWritten">The paths of the hand-written schema files.</param>
    /// <param name="schemaDirectory">The directory that holds the schema files; hand-written ones are read from it when they exist.</param>
    /// <returns>The content.</returns>
    /// <exception cref="SchemaGenException">A source is missing or damaged.</exception>
    public static AgentDocsContent Load(string root, IReadOnlyList<SchemaDocument> documents, IReadOnlyList<string> handWritten, string schemaDirectory)
    {
        var schemas = new SortedDictionary<string, SchemaEntry>(StringComparer.Ordinal);
        foreach (SchemaDocument document in documents)
        {
            schemas[document.Path] = SchemaEntry.FromText(document.Path, document.Text, handWritten: false);
        }

        foreach (string path in handWritten)
        {
            string file = Path.Combine(schemaDirectory, path.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(file))
            {
                schemas[path] = SchemaEntry.FromText(path, File.ReadAllText(file, Encoding.UTF8), handWritten: true);
            }
        }

        return new AgentDocsContent([.. schemas.Values], ReadPublicApi(root, ApiNamespaces), ReadCodeCatalog(Path.Combine(root, CodeCatalogPath.Replace('/', Path.DirectorySeparatorChar))))
        {
            CliSchemas = ReadCliSchemas(Path.Combine(root, CliSchemasPath.Replace('/', Path.DirectorySeparatorChar))),
        };
    }

    /// <summary>Reads the schemas of the command line.</summary>
    /// <param name="directory">The directory. One that does not exist has none.</param>
    /// <returns>The entries in ordinal order of the names.</returns>
    /// <exception cref="SchemaGenException">A file is not a schema document with a versioned <c>$id</c>.</exception>
    public static IReadOnlyList<SchemaEntry> ReadCliSchemas(string directory)
    {
        return !Directory.Exists(directory)
            ? []
            :
            [
                .. Directory.GetFiles(directory, "*.schema.json")
                    .Select(static file => SchemaEntry.FromText(Path.GetFileName(file), File.ReadAllText(file, Encoding.UTF8), handWritten: true))
                    .OrderBy(static schema => schema.Name, StringComparer.Ordinal),
            ];
    }

    /// <summary>Reads the operation errors and lint rules of the agent code catalog.</summary>
    /// <param name="file">The path of <c>codes.json</c>.</param>
    /// <returns>The codes in ordinal order.</returns>
    /// <exception cref="SchemaGenException">The file is missing or damaged.</exception>
    public static IReadOnlyList<CatalogCode> ReadCodeCatalog(string file)
    {
        if (!File.Exists(file))
        {
            throw new SchemaGenException("The code catalog " + file + " does not exist.");
        }

        var codes = new List<CatalogCode>();
        try
        {
            using var catalog = JsonDocument.Parse(File.ReadAllText(file, Encoding.UTF8));
            foreach (JsonElement entry in catalog.RootElement.GetProperty("codes").EnumerateArray())
            {
                string kind = entry.GetProperty("kind").GetString()!;
                if (kind is not ("operationError" or "lintRule"))
                {
                    continue;
                }

                JsonElement severity = entry.GetProperty("severity");
                codes.Add(
                    new CatalogCode(
                        entry.GetProperty("code").GetString()!,
                        entry.GetProperty("name").GetString()!,
                        kind == "lintRule",
                        severity.ValueKind == JsonValueKind.String ? severity.GetString() : null,
                        OneLine(entry.GetProperty("message").GetString()!),
                        OneLine(entry.GetProperty("remediation").GetString()!),
                        entry.GetProperty("status").GetString() == "retired"));
            }
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new SchemaGenException("The code catalog " + file + " cannot be read: " + exception.Message);
        }

        codes.Sort(static (a, b) => string.CompareOrdinal(a.Code, b.Code));
        return codes;
    }

    /// <summary>
    /// Reads the public API of the given namespaces from the <c>PublicAPI.Shipped.txt</c> and <c>PublicAPI.Unshipped.txt</c> files of
    /// every project below <c>src</c>: the types of each namespace and their members. Members that every record has (<c>Equals</c>,
    /// <c>GetHashCode</c>, <c>Deconstruct</c>, the clone method and the equality operators) are left out, and the accessors of a
    /// property are joined into one line.
    /// </summary>
    /// <param name="root">The repository root.</param>
    /// <param name="namespaces">The namespaces; their sub-namespaces are included.</param>
    /// <returns>The namespaces that have a public type, in ordinal order.</returns>
    public static IReadOnlyList<ApiNamespace> ReadPublicApi(string root, IReadOnlyList<string> namespaces)
    {
        var lines = new HashSet<string>(StringComparer.Ordinal);
        var removed = new HashSet<string>(StringComparer.Ordinal);
        string source = Path.Combine(root, "src");
        if (Directory.Exists(source))
        {
            foreach (string project in Directory.EnumerateDirectories(source))
            {
                foreach (string name in s_apiFiles)
                {
                    string file = Path.Combine(project, name);
                    if (!File.Exists(file))
                    {
                        continue;
                    }

                    foreach (string raw in File.ReadAllLines(file, Encoding.UTF8))
                    {
                        string line = raw.Trim();
                        if (line.Length == 0 || line.StartsWith('#'))
                        {
                            continue;
                        }

                        if (line.StartsWith(RemovedMarker, StringComparison.Ordinal))
                        {
                            _ = removed.Add(line[RemovedMarker.Length..]);
                        }
                        else
                        {
                            _ = lines.Add(line);
                        }
                    }
                }
            }
        }

        lines.ExceptWith(removed);
        var declarations = new List<ApiLine>();
        foreach (string line in lines)
        {
            var parsed = ApiLine.Parse(line);
            if (parsed is not null && namespaces.Any(prefix => parsed.Symbol.StartsWith(prefix + ".", StringComparison.Ordinal)))
            {
                declarations.Add(parsed);
            }
        }

        var typeNames = new HashSet<string>(declarations.Where(static line => line.IsType).Select(static line => line.Symbol), StringComparer.Ordinal);
        var membersByType = new Dictionary<string, SortedDictionary<string, AccessorSet>>(StringComparer.Ordinal);
        var plainMembers = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        foreach (ApiLine line in declarations.Where(static line => !line.IsType && !line.IsRecordMember))
        {
            string? owner = OwnerOf(line.Symbol, typeNames);
            if (owner is null)
            {
                continue;
            }

            if (!plainMembers.TryGetValue(owner, out SortedSet<string>? set))
            {
                plainMembers[owner] = set = new SortedSet<string>(StringComparer.Ordinal);
            }

            if (line.Accessor is { } accessor)
            {
                if (!membersByType.TryGetValue(owner, out SortedDictionary<string, AccessorSet>? accessors))
                {
                    membersByType[owner] = accessors = new SortedDictionary<string, AccessorSet>(StringComparer.Ordinal);
                }

                string key = line.Modifiers + line.Symbol[..^(accessor.Length + 1)];
                if (!accessors.TryGetValue(key, out AccessorSet? found))
                {
                    accessors[key] = found = new AccessorSet();
                }

                found.Add(accessor, line.ReturnType);
            }
            else
            {
                _ = set.Add(line.Display);
            }
        }

        var grouped = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (string type in typeNames)
        {
            string parent = type;
            do
            {
                parent = parent[..parent.LastIndexOf('.')];
            }
            while (typeNames.Contains(parent));

            if (!grouped.TryGetValue(parent, out List<string>? list))
            {
                grouped[parent] = list = [];
            }

            list.Add(type);
        }

        var result = new List<ApiNamespace>();
        foreach ((string ns, List<string> types) in grouped)
        {
            string prefix = ns + ".";
            var apiTypes = new List<ApiType>();
            foreach (string type in types.Order(StringComparer.Ordinal))
            {
                var members = new SortedSet<string>(StringComparer.Ordinal);
                if (plainMembers.TryGetValue(type, out SortedSet<string>? plain))
                {
                    members.UnionWith(plain);
                }

                if (membersByType.TryGetValue(type, out SortedDictionary<string, AccessorSet>? accessors))
                {
                    foreach ((string key, AccessorSet set) in accessors)
                    {
                        _ = members.Add(set.Format(key));
                    }
                }

                string relative = type[prefix.Length..];
                apiTypes.Add(new ApiType(relative, [.. members.Select(member => Shorten(member, prefix, relative + "."))]));
            }

            result.Add(new ApiNamespace(ns, apiTypes));
        }

        return result;
    }

    // Members are listed under their type and namespace, so the namespace prefix and the leading type name of the member are left out.
    private static string Shorten(string member, string namespacePrefix, string typePrefix)
    {
        string text = member.Replace(namespacePrefix, string.Empty, StringComparison.Ordinal);
        int at = text.IndexOf(typePrefix, StringComparison.Ordinal);
        return at >= 0 ? text.Remove(at, typePrefix.Length) : text;
    }

    private static string? OwnerOf(string symbol, HashSet<string> types)
    {
        string candidate = symbol;
        while (true)
        {
            int dot = candidate.LastIndexOf('.');
            if (dot < 0)
            {
                return null;
            }

            candidate = candidate[..dot];
            if (types.Contains(candidate))
            {
                return candidate;
            }
        }
    }

    private static string OneLine(string text)
    {
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private sealed class AccessorSet
    {
        private static readonly string[] s_accessorOrder = ["get", "set", "init"];

        private readonly SortedSet<string> _accessors = new(StringComparer.Ordinal);

        private string? _type;

        public void Add(string accessor, string? type)
        {
            _ = _accessors.Add(accessor);
            if (accessor == "get")
            {
                _type = type;
            }
        }

        public string Format(string key)
        {
            // get before set before init, as C# writes them.
            string list = string.Join(' ', s_accessorOrder.Where(_accessors.Contains).Select(static name => name + ";"));
            return key + " { " + list + " }" + (_type is null ? string.Empty : " -> " + _type);
        }
    }

    /// <summary>One line of a <c>PublicAPI.*.txt</c> file.</summary>
    private sealed class ApiLine
    {
        private static readonly string[] s_modifiers = ["static ", "override ", "virtual ", "abstract ", "sealed ", "const ", "readonly ", "new ", "extern ", "unsafe "];

        private static readonly string[] s_recordNoise = [".Equals(", ".GetHashCode()", ".Deconstruct(", ".PrintMembers(", ".EqualityContract.", ".<Clone>$()", ".operator ==(", ".operator !=("];

        private static readonly string[] s_markers = ["(", " -> ", " = "];

        private static readonly string[] s_accessorNames = ["get", "set", "init"];

        private ApiLine(string symbol, string modifiers, string display, bool isType, string? accessor, string? returnType)
        {
            Symbol = symbol;
            Modifiers = modifiers;
            Display = display;
            IsType = isType;
            Accessor = accessor;
            ReturnType = returnType;
        }

        public string Symbol { get; }

        public string Modifiers { get; }

        public string Display { get; }

        public bool IsType { get; }

        public string? Accessor { get; }

        public string? ReturnType { get; }

        public bool IsRecordMember => s_recordNoise.Any(marker => Display.Contains(marker, StringComparison.Ordinal));

        public static ApiLine? Parse(string raw)
        {
            // The "!" after a type is the non-null marker of the PublicAPI files; the operator != keeps its own.
            string line = raw.Replace("operator !=", "operator \u0001=", StringComparison.Ordinal)
                .Replace("!", string.Empty, StringComparison.Ordinal)
                .Replace('\u0001', '!')
                .TrimStart('~');
            string rest = line;
            var modifiers = new StringBuilder();
            bool found;
            do
            {
                found = false;
                foreach (string modifier in s_modifiers)
                {
                    if (rest.StartsWith(modifier, StringComparison.Ordinal))
                    {
                        _ = modifiers.Append(modifier);
                        rest = rest[modifier.Length..];
                        found = true;
                    }
                }
            }
            while (found);

            int cut = rest.Length;
            foreach (string marker in s_markers)
            {
                int at = rest.IndexOf(marker, StringComparison.Ordinal);
                if (at >= 0 && at < cut)
                {
                    cut = at;
                }
            }

            string symbol = rest[..cut];
            if (symbol.Length == 0 || !symbol.Contains('.', StringComparison.Ordinal))
            {
                return null;
            }

            bool isType = cut == rest.Length;
            string? accessor = null;
            string? returnType = null;
            if (!isType && rest.AsSpan(cut).StartsWith(" -> ", StringComparison.Ordinal))
            {
                foreach (string name in s_accessorNames)
                {
                    if (symbol.EndsWith("." + name, StringComparison.Ordinal))
                    {
                        accessor = name;
                        returnType = rest[(cut + 4)..];
                    }
                }
            }

            return new ApiLine(symbol, modifiers.ToString(), line, isType, accessor, returnType);
        }
    }
}
