// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.Eng.Packaging;

/// <summary>Whether a package kind needs a symbol package (<c>.snupkg</c>).</summary>
internal enum SymbolRequirement
{
    /// <summary>The package must have a matching symbol package (libraries, FR-PLT-043).</summary>
    Required,

    /// <summary>A symbol package may exist.</summary>
    Optional,

    /// <summary>A symbol package must not exist (analyzers embed their debug information; meta-packages have no assemblies).</summary>
    None,
}

/// <summary>Thrown when <c>eng/package-layouts.json</c> is missing, unreadable or violates its rules.</summary>
internal sealed class PackageLayoutException : Exception
{
    public PackageLayoutException(IReadOnlyList<string> errors)
        : base(string.Join("\n", errors))
    {
        Errors = errors;
    }

    /// <summary>One message per violation, each starting with the file name.</summary>
    public IReadOnlyList<string> Errors { get; }
}

/// <summary>The expected content of the packages of one kind (library, analyzer, tool, native, meta).</summary>
internal sealed class PackageKindLayout
{
    public PackageKindLayout(
        string name,
        string summary,
        SymbolRequirement symbols,
        IReadOnlyList<string> symbolFiles,
        IReadOnlyList<string> required,
        IReadOnlyList<string> allowed,
        IReadOnlyDictionary<string, IReadOnlyList<string>> requiredWith,
        bool developmentDependency,
        string? packageType)
    {
        Name = name;
        Summary = summary;
        Symbols = symbols;
        SymbolFiles = symbolFiles;
        Required = required;
        Allowed = allowed;
        RequiredWith = requiredWith;
        DevelopmentDependency = developmentDependency;
        PackageType = packageType;
    }

    /// <summary>The kind name used in <c>packages</c>, for example <c>analyzer</c>.</summary>
    public string Name { get; }

    public string Summary { get; }

    public SymbolRequirement Symbols { get; }

    /// <summary>Patterns of the files the symbol package must contain.</summary>
    public IReadOnlyList<string> SymbolFiles { get; }

    /// <summary>Patterns (without wildcards) of the files the package must contain, besides the common ones.</summary>
    public IReadOnlyList<string> Required { get; }

    /// <summary>Patterns of further files the package may contain, besides the required and the common ones.</summary>
    public IReadOnlyList<string> Allowed { get; }

    /// <summary>The files that the package must contain when it has one that matches the pattern of the key.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> RequiredWith { get; }

    /// <summary>True when the nuspec must declare <c>developmentDependency</c> (analyzers, FR-PLT-046).</summary>
    public bool DevelopmentDependency { get; }

    /// <summary>The NuGet package type the nuspec must declare (<c>DotnetTool</c>), or null for the default type.</summary>
    public string? PackageType { get; }
}

/// <summary>The kind of one package ID and, for a tool, the command it installs.</summary>
internal sealed class PackageLayoutEntry
{
    public PackageLayoutEntry(string id, PackageKindLayout kind, string? command)
    {
        Id = id;
        Kind = kind;
        Command = command;
    }

    public string Id { get; }

    public PackageKindLayout Kind { get; }

    /// <summary>The tool command name (<c>powersharp</c>), or null for packages that are not tools.</summary>
    public string? Command { get; }
}

/// <summary>
/// The package layouts of <c>eng/package-layouts.json</c> (spec 02 section 7, FR-PLT-048, T02.06.06): which files each
/// package kind contains, which kind every package ID has, and the license expression every package declares. Validation
/// is in code like the one of <see cref="Dependencies.AllowList"/>: unknown properties, unknown kinds, duplicate IDs and
/// malformed patterns are errors.
/// </summary>
internal sealed partial class PackageLayouts
{
    /// <summary>The path of the layouts file relative to the repository root.</summary>
    public const string DefaultRelativePath = "eng/package-layouts.json";

    private static readonly string[] s_topLevelProperties = ["version", "description", "license", "common", "kinds", "packages", "unpublished"];
    private static readonly string[] s_commonProperties = ["required", "allowed"];
    private static readonly string[] s_kindProperties = ["summary", "symbols", "symbolFiles", "required", "allowed", "requiredWith", "developmentDependency", "packageType"];
    private static readonly string[] s_packageProperties = ["kind", "command"];

    private readonly Dictionary<string, PackageLayoutEntry> _packages;
    private readonly HashSet<string> _unpublished;

    private PackageLayouts(
        string license,
        IReadOnlyList<string> commonRequired,
        IReadOnlyList<string> commonAllowed,
        Dictionary<string, PackageKindLayout> kinds,
        Dictionary<string, PackageLayoutEntry> packages,
        HashSet<string> unpublished)
    {
        License = license;
        CommonRequired = commonRequired;
        CommonAllowed = commonAllowed;
        Kinds = kinds;
        _packages = packages;
        _unpublished = unpublished;
    }

    /// <summary>The license expression every package declares (<c>MIT</c>, ADR-0009).</summary>
    public string License { get; }

    /// <summary>The files every package contains (README, icon, LICENSE and notices).</summary>
    public IReadOnlyList<string> CommonRequired { get; }

    /// <summary>The package-format files every package may contain (nuspec, relationships, content types, core properties, signature).</summary>
    public IReadOnlyList<string> CommonAllowed { get; }

    public IReadOnlyDictionary<string, PackageKindLayout> Kinds { get; }

    /// <summary>The IDs of every published package, in ID order.</summary>
    public IEnumerable<string> PackageIds => _packages.Values.Select(static entry => entry.Id).Order(StringComparer.OrdinalIgnoreCase);

    /// <summary>The IDs of the packages that are never published and so are not verified.</summary>
    public IEnumerable<string> UnpublishedIds => _unpublished.Order(StringComparer.OrdinalIgnoreCase);

    /// <summary>Finds the entry of a package ID (case-insensitive), or null.</summary>
    public PackageLayoutEntry? Find(string id)
    {
        return _packages.TryGetValue(id, out PackageLayoutEntry? entry) ? entry : null;
    }

    /// <summary>True for a package that only exists in the repository (such as <c>PowerSharp.SpecTool</c>) and is never published.</summary>
    public bool IsUnpublished(string id)
    {
        return _unpublished.Contains(id);
    }

    /// <summary>Searches upwards from <paramref name="startDirectory"/> for <c>eng/package-layouts.json</c>.</summary>
    public static string? FindFile(string startDirectory)
    {
        DirectoryInfo? directory = new(Path.GetFullPath(startDirectory));
        while (directory is not null)
        {
            string candidate = Path.Combine(directory.FullName, "eng", "package-layouts.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        return null;
    }

    /// <summary>Reads and validates the layouts file.</summary>
    public static PackageLayouts Load(string file)
    {
        string fullPath = Path.GetFullPath(file);
        if (!File.Exists(fullPath))
        {
            throw new PackageLayoutException([$"{file}: package layouts file not found"]);
        }

        return Parse(File.ReadAllText(fullPath), file);
    }

    /// <summary>Validates layouts JSON. <paramref name="source"/> names the file in messages.</summary>
    public static PackageLayouts Parse(string json, string source)
    {
        List<string> errors = [];
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, AllowDuplicateProperties = false });
        }
        catch (JsonException exception)
        {
            throw new PackageLayoutException([$"{source}: not valid JSON: {exception.Message}"]);
        }

        using (document)
        {
            JsonElement top = document.RootElement;
            if (top.ValueKind != JsonValueKind.Object)
            {
                throw new PackageLayoutException([$"{source}: the top-level value must be an object"]);
            }

            ReportUnknownProperties(top, s_topLevelProperties, source, errors);

            if (!top.TryGetProperty("version", out JsonElement version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int versionNumber) || versionNumber != 1)
            {
                errors.Add($"{source}: \"version\" must be the number 1");
            }

            string license = ReadString(top, "license", source, errors) ?? "MIT";

            List<string> commonRequired = [];
            List<string> commonAllowed = [];
            if (!top.TryGetProperty("common", out JsonElement common) || common.ValueKind != JsonValueKind.Object)
            {
                errors.Add($"{source}: \"common\" must be an object with \"required\" and \"allowed\"");
            }
            else
            {
                ReportUnknownProperties(common, s_commonProperties, source + " common", errors);
                commonRequired = ReadPatterns(common, "required", source + " common", errors, allowWildcards: false);
                commonAllowed = ReadPatterns(common, "allowed", source + " common", errors, allowWildcards: true);
            }

            Dictionary<string, PackageKindLayout> kinds = new(StringComparer.Ordinal);
            if (!top.TryGetProperty("kinds", out JsonElement kindList) || kindList.ValueKind != JsonValueKind.Object)
            {
                errors.Add($"{source}: \"kinds\" must be an object");
            }
            else
            {
                foreach (JsonProperty kind in kindList.EnumerateObject())
                {
                    PackageKindLayout? layout = ParseKind(kind.Name, kind.Value, source, errors);
                    if (layout is not null)
                    {
                        kinds.Add(kind.Name, layout);
                    }
                }
            }

            Dictionary<string, PackageLayoutEntry> packages = new(StringComparer.OrdinalIgnoreCase);
            if (!top.TryGetProperty("packages", out JsonElement packageList) || packageList.ValueKind != JsonValueKind.Object)
            {
                errors.Add($"{source}: \"packages\" must be an object of package IDs");
            }
            else
            {
                foreach (JsonProperty package in packageList.EnumerateObject())
                {
                    PackageLayoutEntry? entry = ParsePackage(package.Name, package.Value, kinds, source, errors);
                    if (entry is null)
                    {
                        continue;
                    }

                    if (!packages.TryAdd(entry.Id, entry))
                    {
                        errors.Add($"{source}: packages: duplicate package ID '{entry.Id}' (IDs are case-insensitive)");
                    }
                }
            }

            HashSet<string> unpublished = new(StringComparer.OrdinalIgnoreCase);
            if (top.TryGetProperty("unpublished", out JsonElement unpublishedList))
            {
                if (unpublishedList.ValueKind != JsonValueKind.Array)
                {
                    errors.Add($"{source}: \"unpublished\" must be an array of package IDs");
                }
                else
                {
                    foreach (JsonElement item in unpublishedList.EnumerateArray())
                    {
                        string? id = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
                        if (id is null || !IdPattern().IsMatch(id))
                        {
                            errors.Add($"{source}: \"unpublished\" items must be package IDs");
                        }
                        else if (packages.ContainsKey(id))
                        {
                            errors.Add($"{source}: unpublished: '{id}' is also listed in \"packages\"");
                        }
                        else if (!unpublished.Add(id))
                        {
                            errors.Add($"{source}: unpublished: '{id}' is listed twice");
                        }
                    }
                }
            }

            if (errors.Count > 0)
            {
                throw new PackageLayoutException(errors);
            }

            return new PackageLayouts(license, commonRequired, commonAllowed, kinds, packages, unpublished);
        }
    }

    /// <summary>
    /// Compiles a layout pattern for the package <paramref name="id"/>: <c>{id}</c> is replaced by the ID, <c>**</c> matches any
    /// characters, <c>*</c> any characters except <c>/</c>, everything else matches itself. Entry names are compared as they are
    /// (case-sensitive), like the paths of the folders NuGet reads (<c>lib/net10.0/</c>, <c>README.md</c>).
    /// </summary>
    public static Regex CompilePattern(string pattern, string id)
    {
        StringBuilder expression = new("^");
        string text = pattern.Replace("{id}", id, StringComparison.Ordinal);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '*' && i + 1 < text.Length && text[i + 1] == '*')
            {
                expression.Append(".*");
                i++;
            }
            else if (c == '*')
            {
                expression.Append("[^/]*");
            }
            else
            {
                expression.Append(Regex.Escape(c.ToString()));
            }
        }

        expression.Append('$');
        return new Regex(expression.ToString(), RegexOptions.CultureInvariant);
    }

    private static PackageKindLayout? ParseKind(string name, JsonElement element, string source, List<string> errors)
    {
        string where = $"{source}: kinds.{name}";
        if (element.ValueKind != JsonValueKind.Object)
        {
            errors.Add($"{where}: must be an object");
            return null;
        }

        int errorsBefore = errors.Count;
        ReportUnknownProperties(element, s_kindProperties, where, errors);
        string summary = ReadString(element, "summary", where, errors) ?? string.Empty;

        SymbolRequirement symbols = SymbolRequirement.None;
        string? symbolsText = ReadString(element, "symbols", where, errors);
        if (symbolsText is not null)
        {
            switch (symbolsText)
            {
                case "required":
                    symbols = SymbolRequirement.Required;
                    break;
                case "optional":
                    symbols = SymbolRequirement.Optional;
                    break;
                case "none":
                    symbols = SymbolRequirement.None;
                    break;
                default:
                    errors.Add($"{where}: \"symbols\" must be \"required\", \"optional\" or \"none\", not \"{symbolsText}\"");
                    break;
            }
        }

        List<string> symbolFiles = ReadPatterns(element, "symbolFiles", where, errors, allowWildcards: false, optional: true);
        if (symbols == SymbolRequirement.Required && symbolFiles.Count == 0)
        {
            errors.Add($"{where}: \"symbolFiles\" must list the files of the symbol package when \"symbols\" is \"required\"");
        }

        List<string> required = ReadPatterns(element, "required", where, errors, allowWildcards: false);
        List<string> allowed = ReadPatterns(element, "allowed", where, errors, allowWildcards: true);

        Dictionary<string, IReadOnlyList<string>> requiredWith = new(StringComparer.Ordinal);
        if (element.TryGetProperty("requiredWith", out JsonElement conditions))
        {
            if (conditions.ValueKind != JsonValueKind.Object)
            {
                errors.Add($"{where}: \"requiredWith\" must be an object of patterns");
            }
            else
            {
                foreach (JsonProperty condition in conditions.EnumerateObject())
                {
                    requiredWith.Add(condition.Name, ReadPatterns(conditions, condition.Name, where + " requiredWith", errors, allowWildcards: false));
                }
            }
        }

        bool developmentDependency = false;
        if (element.TryGetProperty("developmentDependency", out JsonElement dev))
        {
            if (dev.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                developmentDependency = dev.GetBoolean();
            }
            else
            {
                errors.Add($"{where}: \"developmentDependency\" must be true or false");
            }
        }

        string? packageType = element.TryGetProperty("packageType", out _) ? ReadString(element, "packageType", where, errors) : null;

        return errors.Count > errorsBefore ? null : new PackageKindLayout(name, summary, symbols, symbolFiles, required, allowed, requiredWith, developmentDependency, packageType);
    }

    private static PackageLayoutEntry? ParsePackage(string id, JsonElement element, Dictionary<string, PackageKindLayout> kinds, string source, List<string> errors)
    {
        string where = $"{source}: packages.{id}";
        if (!IdPattern().IsMatch(id))
        {
            errors.Add($"{where}: '{id}' is not a valid package ID");
            return null;
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            errors.Add($"{where}: must be an object with \"kind\"");
            return null;
        }

        int errorsBefore = errors.Count;
        ReportUnknownProperties(element, s_packageProperties, where, errors);
        string? kindName = ReadString(element, "kind", where, errors);
        PackageKindLayout? kind = null;
        if (kindName is not null && !kinds.TryGetValue(kindName, out kind))
        {
            errors.Add($"{where}: kind '{kindName}' is not one of the kinds ({string.Join(", ", kinds.Keys)})");
        }

        string? command = element.TryGetProperty("command", out _) ? ReadString(element, "command", where, errors) : null;
        if (kind is not null)
        {
            if (kind.PackageType == "DotnetTool" && command is null)
            {
                errors.Add($"{where}: a tool package needs \"command\" (the name of the installed command)");
            }
            else if (kind.PackageType != "DotnetTool" && command is not null)
            {
                errors.Add($"{where}: \"command\" is only for tool packages");
            }
        }

        return errors.Count > errorsBefore || kind is null ? null : new PackageLayoutEntry(id, kind, command);
    }

    private static List<string> ReadPatterns(JsonElement element, string name, string where, List<string> errors, bool allowWildcards, bool optional = false)
    {
        List<string> patterns = [];
        if (!element.TryGetProperty(name, out JsonElement list))
        {
            if (!optional)
            {
                errors.Add($"{where}: missing \"{name}\" (an array of file patterns)");
            }

            return patterns;
        }

        if (list.ValueKind != JsonValueKind.Array)
        {
            errors.Add($"{where}: \"{name}\" must be an array of file patterns");
            return patterns;
        }

        foreach (JsonElement item in list.EnumerateArray())
        {
            string? pattern = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
            if (string.IsNullOrWhiteSpace(pattern) || pattern.StartsWith('/') || pattern.Contains('\\', StringComparison.Ordinal))
            {
                errors.Add($"{where}: \"{name}\" items must be non-empty entry paths with '/' separators and no leading '/'");
            }
            else if (!allowWildcards && pattern.Contains('*', StringComparison.Ordinal))
            {
                errors.Add($"{where}: \"{name}\" item '{pattern}' must name one file, without wildcards");
            }
            else if (patterns.Contains(pattern))
            {
                errors.Add($"{where}: \"{name}\" lists '{pattern}' twice");
            }
            else
            {
                patterns.Add(pattern);
            }
        }

        return patterns;
    }

    private static string? ReadString(JsonElement element, string name, string where, List<string> errors)
    {
        if (!element.TryGetProperty(name, out JsonElement value))
        {
            if (name is "license" or "summary" or "symbols" or "kind")
            {
                errors.Add($"{where}: missing \"{name}\"");
            }

            return null;
        }

        if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
        {
            errors.Add($"{where}: \"{name}\" must be a non-empty string");
            return null;
        }

        return value.GetString();
    }

    private static void ReportUnknownProperties(JsonElement element, string[] known, string where, List<string> errors)
    {
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (Array.IndexOf(known, property.Name) < 0)
            {
                errors.Add(string.Create(CultureInfo.InvariantCulture, $"{where}: unknown property \"{property.Name}\""));
            }
        }
    }

    [GeneratedRegex(@"^[A-Za-z0-9_][A-Za-z0-9_.\-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();
}
