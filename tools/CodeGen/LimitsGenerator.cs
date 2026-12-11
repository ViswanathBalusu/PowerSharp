// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
// The generator of tools/CodeGen/Limits.cs (T05.02.01): the catalog model and its validation, and the C# emitters. This file is
// compiled into the file-based app with #:include and into tests/PowerSharp.Tools.Tests, which run it in process.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.CodeGen;

/// <summary>The type of a limit property: <c>int</c>, <c>long</c>, <c>double</c> (a ratio) or <c>TimeSpan?</c> (a duration).</summary>
internal enum LimitType
{
    Int,
    Long,
    Double,
    Duration,
}

/// <summary>A preset value: the text of the catalog (for the documentation) and the number in base units (milliseconds for a duration).</summary>
internal sealed record LimitValue(string Text, double Number);

/// <summary>One limit of the catalog.</summary>
internal sealed record LimitDefinition(
    string Name,
    LimitType Type,
    string Unit,
    string Description,
    LimitValue? Untrusted,
    LimitValue? Server,
    LimitValue? TrustedDesktop,
    string? DerivedFrom,
    IReadOnlyList<string> Actions,
    string DefaultAction,
    int Owner,
    IReadOnlyList<int> EnforcedIn)
{
    /// <summary>Gets the name of the private field behind a derived limit.</summary>
    public string FieldName => "_" + char.ToLowerInvariant(Name[0]) + Name[1..];

    /// <summary>Gets the C# type of the property.</summary>
    public string CSharpType => Type switch
    {
        LimitType.Int => "int",
        LimitType.Long => "long",
        LimitType.Double => "double",
        _ => "TimeSpan?",
    };
}

/// <summary>The validated limit catalog.</summary>
internal sealed partial class LimitCatalog
{
    private static readonly HashSet<string> s_catalogKeys = ["version", "comment", "limits"];

    private static readonly HashSet<string> s_limitKeys =
    [
        "name", "type", "unit", "description", "untrusted", "server", "trustedDesktop", "derivedFrom", "actions", "defaultAction", "owner", "enforcedIn",
    ];

    private static readonly string[] s_allActions = ["Fail", "Clamp"];

    // FR-DIA-133: a limit that must not exceed another limit, in every preset.
    private static readonly (string Smaller, string Larger)[] s_orderedPairs =
    [
        ("MaxEntryUncompressedBytes", "MaxTotalUncompressedBytes"),
        ("MaxXmlPartBytes", "MaxEntryUncompressedBytes"),
    ];

    private LimitCatalog(IReadOnlyList<LimitDefinition> limits)
    {
        Limits = limits;
    }

    /// <summary>Gets the limits in catalog order.</summary>
    public IReadOnlyList<LimitDefinition> Limits { get; }

    /// <summary>Parses and validates the catalog.</summary>
    /// <exception cref="InvalidDataException">The text is not valid JSON or breaks a rule of the catalog.</exception>
    public static LimitCatalog Parse(string json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The catalog is not valid JSON: " + exception.Message, exception);
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            RequireObject(root, "the catalog");
            RequireKeys(root, s_catalogKeys, "the catalog");
            if (!root.TryGetProperty("version", out JsonElement version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int versionNumber) || versionNumber != 1)
            {
                throw new InvalidDataException("The catalog needs \"version\": 1.");
            }

            if (!root.TryGetProperty("limits", out JsonElement array) || array.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException("The catalog needs a \"limits\" array.");
            }

            List<LimitDefinition> limits = [];
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonElement element in array.EnumerateArray())
            {
                LimitDefinition limit = ParseLimit(element, limits.Count);
                if (!names.Add(limit.Name))
                {
                    throw new InvalidDataException($"The limit {limit.Name} is listed twice.");
                }

                limits.Add(limit);
            }

            if (limits.Count == 0)
            {
                throw new InvalidDataException("The catalog lists no limit.");
            }

            ValidateRelations(limits);
            return new LimitCatalog(limits);
        }
    }

    private static LimitDefinition ParseLimit(JsonElement element, int index)
    {
        string context = $"limits[{index}]";
        RequireObject(element, context);
        RequireKeys(element, s_limitKeys, context);
        string name = RequireString(element, "name", context);
        context = name;
        if (!NamePattern().IsMatch(name))
        {
            throw new InvalidDataException($"limits[{index}]: '{name}' is not a limit name (an identifier that starts with an upper-case letter).");
        }

        LimitType type = RequireString(element, "type", context) switch
        {
            "int" => LimitType.Int,
            "long" => LimitType.Long,
            "double" => LimitType.Double,
            "duration" => LimitType.Duration,
            string other => throw new InvalidDataException($"{context}: the type '{other}' must be int, long, double or duration."),
        };

        string unit = RequireText(element, "unit", context);
        string description = RequireText(element, "description", context);
        if (!description.EndsWith('.'))
        {
            throw new InvalidDataException($"{context}: the description must be a sentence that ends with a period.");
        }

        string? derivedFrom = null;
        if (element.TryGetProperty("derivedFrom", out JsonElement derived))
        {
            derivedFrom = derived.ValueKind == JsonValueKind.String ? derived.GetString() : null;
            if (string.IsNullOrEmpty(derivedFrom) || !NamePattern().IsMatch(derivedFrom))
            {
                throw new InvalidDataException($"{context}: derivedFrom must be the name of another limit.");
            }
        }

        LimitValue? untrusted = null;
        LimitValue? server = null;
        LimitValue? trustedDesktop = null;
        if (derivedFrom is null)
        {
            untrusted = ParsePreset(element, "untrusted", type, context);
            server = ParsePreset(element, "server", type, context);
            trustedDesktop = ParsePreset(element, "trustedDesktop", type, context);
            RequireOrdered(untrusted, server, "untrusted", "server", context);
            RequireOrdered(server, trustedDesktop, "server", "trustedDesktop", context);
        }
        else if (element.TryGetProperty("untrusted", out _) || element.TryGetProperty("server", out _) || element.TryGetProperty("trustedDesktop", out _))
        {
            throw new InvalidDataException($"{context}: a limit with derivedFrom has no preset values.");
        }

        List<string> actions = [];
        if (!element.TryGetProperty("actions", out JsonElement actionArray) || actionArray.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException($"{context}: actions must be an array.");
        }

        foreach (JsonElement action in actionArray.EnumerateArray())
        {
            string? text = action.ValueKind == JsonValueKind.String ? action.GetString() : null;
            if (text is null || Array.IndexOf(s_allActions, text) < 0 || actions.Contains(text))
            {
                throw new InvalidDataException($"{context}: actions must list each of Fail and Clamp at most once.");
            }

            actions.Add(text);
        }

        if (actions.Count == 0)
        {
            throw new InvalidDataException($"{context}: actions must list at least one action.");
        }

        string defaultAction = RequireString(element, "defaultAction", context);
        if (!actions.Contains(defaultAction))
        {
            throw new InvalidDataException($"{context}: the default action '{defaultAction}' is not one of the allowed actions.");
        }

        if (!element.TryGetProperty("owner", out JsonElement ownerElement) || !ownerElement.TryGetInt32(out int owner) || !IsChapter(owner))
        {
            throw new InvalidDataException($"{context}: owner must be a chapter number from 0 to 41.");
        }

        List<int> enforcedIn = [];
        if (!element.TryGetProperty("enforcedIn", out JsonElement enforcedArray) || enforcedArray.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException($"{context}: enforcedIn must be an array of chapter numbers.");
        }

        foreach (JsonElement chapter in enforcedArray.EnumerateArray())
        {
            if (!chapter.TryGetInt32(out int number) || !IsChapter(number) || enforcedIn.Contains(number))
            {
                throw new InvalidDataException($"{context}: enforcedIn must list distinct chapter numbers from 0 to 41.");
            }

            enforcedIn.Add(number);
        }

        if (enforcedIn.Count == 0)
        {
            throw new InvalidDataException($"{context}: a limit needs an enforcing chapter.");
        }

        return new LimitDefinition(name, type, unit, description, untrusted, server, trustedDesktop, derivedFrom, actions, defaultAction, owner, enforcedIn);
    }

    private static bool IsChapter(int number)
    {
        return number is >= 0 and <= 41;
    }

    private static void ValidateRelations(List<LimitDefinition> limits)
    {
        var byName = limits.ToDictionary(l => l.Name, StringComparer.Ordinal);
        foreach (LimitDefinition limit in limits)
        {
            if (limit.DerivedFrom is not { } source)
            {
                continue;
            }

            if (!byName.TryGetValue(source, out LimitDefinition? target) || target.DerivedFrom is not null || target.Type != limit.Type || source == limit.Name)
            {
                throw new InvalidDataException($"{limit.Name}: derivedFrom '{source}' must name another limit of the same type that has preset values.");
            }
        }

        foreach ((string smaller, string larger) in s_orderedPairs)
        {
            if (!byName.TryGetValue(smaller, out LimitDefinition? a) || !byName.TryGetValue(larger, out LimitDefinition? b))
            {
                throw new InvalidDataException($"The catalog must list {smaller} and {larger} (FR-DIA-133).");
            }

            foreach (string preset in new[] { "untrusted", "server", "trustedDesktop" })
            {
                if (Compare(Preset(a, preset), Preset(b, preset)) > 0)
                {
                    throw new InvalidDataException($"The {preset} value of {smaller} must not exceed the {preset} value of {larger} (FR-DIA-133).");
                }
            }
        }

        if (byName.TryGetValue("MaxCompressionRatio", out LimitDefinition? ratio))
        {
            foreach (string preset in new[] { "untrusted", "server", "trustedDesktop" })
            {
                if (Preset(ratio, preset) is not { } value || value.Number < 1)
                {
                    throw new InvalidDataException($"The {preset} value of MaxCompressionRatio must be at least 1 (FR-DIA-133).");
                }
            }
        }
    }

    private static LimitValue? Preset(LimitDefinition limit, string preset)
    {
        return preset switch
        {
            "untrusted" => limit.Untrusted,
            "server" => limit.Server,
            _ => limit.TrustedDesktop,
        };
    }

    // null is "no limit", which is above every number.
    private static int Compare(LimitValue? a, LimitValue? b)
    {
        double x = a?.Number ?? double.PositiveInfinity;
        double y = b?.Number ?? double.PositiveInfinity;
        return x.CompareTo(y);
    }

    private static void RequireOrdered(LimitValue? lower, LimitValue? upper, string lowerName, string upperName, string context)
    {
        if (Compare(lower, upper) > 0)
        {
            throw new InvalidDataException($"{context}: the {lowerName} value must not exceed the {upperName} value.");
        }
    }

    private static LimitValue? ParsePreset(JsonElement element, string key, LimitType type, string context)
    {
        if (!element.TryGetProperty(key, out JsonElement value))
        {
            throw new InvalidDataException($"{context}: the preset value '{key}' is missing (use null for no limit of a duration).");
        }

        string where = $"{context}.{key}";
        double number;
        string text;
        switch (value.ValueKind)
        {
            case JsonValueKind.Null when type == LimitType.Duration:
                return null;
            case JsonValueKind.Null:
                throw new InvalidDataException($"{where}: only a duration can have no limit.");
            case JsonValueKind.Number:
                number = value.GetDouble();
                text = type == LimitType.Duration
                    ? number.ToString("N0", CultureInfo.InvariantCulture) + " ms"
                    : number.ToString(type == LimitType.Double && number != Math.Floor(number) ? "R" : "N0", CultureInfo.InvariantCulture);
                break;
            case JsonValueKind.String:
                text = value.GetString()!;
                Match match = QuantityPattern().Match(text);
                if (!match.Success)
                {
                    throw new InvalidDataException($"{where}: '{text}' is not an integer with an optional unit (Ki, Mi, Gi, KiB, MiB, GiB, M or s).");
                }

                string suffix = match.Groups["unit"].Value;
                if ((suffix == "s") != (type == LimitType.Duration))
                {
                    throw new InvalidDataException($"{where}: the unit 's' belongs to durations, and a duration is given in seconds ('s') or as a plain number of milliseconds.");
                }

                number = double.Parse(match.Groups["number"].Value, NumberStyles.None, CultureInfo.InvariantCulture) * suffix switch
                {
                    "Ki" or "KiB" => 1024d,
                    "Mi" or "MiB" => 1024d * 1024,
                    "Gi" or "GiB" => 1024d * 1024 * 1024,
                    "M" => 1_000_000d,
                    "s" => 1000d,
                    _ => 1d,
                };
                break;
            default:
                throw new InvalidDataException($"{where}: the value must be a number, a string or null.");
        }

        if (!(number > 0) || double.IsInfinity(number) || number > 9_007_199_254_740_992d)
        {
            throw new InvalidDataException($"{where}: the value must be positive and at most 2^53.");
        }

        if (type != LimitType.Double && number != Math.Floor(number))
        {
            throw new InvalidDataException($"{where}: the value must be an integer.");
        }

        if (type == LimitType.Int && number > int.MaxValue)
        {
            throw new InvalidDataException($"{where}: the value does not fit an int.");
        }

        if (type == LimitType.Duration && number > TimeSpan.MaxValue.TotalMilliseconds)
        {
            throw new InvalidDataException($"{where}: the duration is too long.");
        }

        return new LimitValue(text, number);
    }

    private static void RequireObject(JsonElement element, string context)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException($"{context} must be a JSON object.");
        }
    }

    private static void RequireKeys(JsonElement element, HashSet<string> allowed, string context)
    {
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (!allowed.Contains(property.Name))
            {
                throw new InvalidDataException($"{context}: unknown key '{property.Name}'.");
            }
        }
    }

    private static string RequireString(JsonElement element, string key, string context)
    {
        if (!element.TryGetProperty(key, out JsonElement value) || value.ValueKind != JsonValueKind.String)
        {
            throw new InvalidDataException($"{context}: '{key}' must be a string.");
        }

        return value.GetString()!;
    }

    private static string RequireText(JsonElement element, string key, string context)
    {
        string text = RequireString(element, key, context);
        if (text.Length == 0 || text.Trim() != text || text.Any(char.IsControl))
        {
            throw new InvalidDataException($"{context}: '{key}' must be text without control characters, leading or trailing white space.");
        }

        return text;
    }

    [GeneratedRegex("^[A-Z][A-Za-z0-9]*$")]
    private static partial Regex NamePattern();

    [GeneratedRegex(@"^(?<number>[0-9]+)(?: (?<unit>KiB|MiB|GiB|Ki|Mi|Gi|M|s))?$")]
    private static partial Regex QuantityPattern();
}

/// <summary>Reads the catalog and writes the C# sources.</summary>
internal static class LimitsGenerator
{
    private const string DefaultInput = "eng/limits/limits.json";
    private const string LimitsPath = "src/PowerSharp.Primitives/Limits/ResourceLimits.g.cs";
    private const string IdsPath = "src/PowerSharp.Primitives/Limits/LimitIds.g.cs";
    private const string PresetsPath = "src/PowerSharp.Primitives/Limits/ResourceLimits.Presets.g.cs";
    private const string ReferencePath = "docs/reference/limits.md";

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        bool check = false;
        string? input = null;
        string? root = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--check":
                    check = true;
                    break;
                case "--input" when i + 1 < args.Length:
                    input = args[++i];
                    break;
                case "--root" when i + 1 < args.Length:
                    root = args[++i];
                    break;
                default:
                    error.WriteLine($"Unknown or incomplete argument: {args[i]}");
                    return 2;
            }
        }

        root ??= FindRoot(Directory.GetCurrentDirectory());
        if (root is null)
        {
            error.WriteLine("Cannot find the repository root (a directory that holds PowerSharp.slnx); pass --root.");
            return 2;
        }

        input ??= Path.Combine(root, DefaultInput);
        if (!File.Exists(input))
        {
            error.WriteLine($"The catalog {input} does not exist.");
            return 2;
        }

        LimitCatalog catalog;
        try
        {
            catalog = LimitCatalog.Parse(File.ReadAllText(input, Encoding.UTF8));
        }
        catch (InvalidDataException exception)
        {
            error.WriteLine($"{input}: {exception.Message}");
            return 2;
        }

        (string Path, string Source)[] files =
        [
            (LimitsPath, EmitResourceLimits(catalog)),
            (IdsPath, EmitLimitIds(catalog)),
            (PresetsPath, EmitPresets(catalog)),
            (ReferencePath, EmitReference(catalog, SpecFiles(root))),
        ];
        if (check)
        {
            bool stale = false;
            foreach ((string path, string source) in files)
            {
                string target = Path.Combine(root, path);
                string current = File.Exists(target) ? File.ReadAllText(target, Encoding.UTF8) : string.Empty;
                if (!string.Equals(current.ReplaceLineEndings("\n"), source, StringComparison.Ordinal))
                {
                    error.WriteLine($"{path} differs from a regeneration; run `dotnet run tools/CodeGen/Limits.cs` without --check.");
                    stale = true;
                }
            }

            if (stale)
            {
                return 1;
            }

            output.WriteLine($"{LimitsPath}, {IdsPath}, {PresetsPath} and {ReferencePath} are up to date ({catalog.Limits.Count} limits).");
            return LimitSpecScan.Run(root, catalog, output, error) == 0 ? 0 : 1;
        }

        UTF8Encoding utf8 = new(encoderShouldEmitUTF8Identifier: false);
        foreach ((string path, string source) in files)
        {
            string target = Path.Combine(root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, source, utf8);
        }

        output.WriteLine($"Wrote {LimitsPath}, {IdsPath}, {PresetsPath} and {ReferencePath}: {catalog.Limits.Count} limits.");
        return LimitSpecScan.Run(root, catalog, output, error) == 0 ? 0 : 1;
    }

    /// <summary>Gets the spec chapter files of <c>docs/spec</c> (<c>NN-*.md</c>), by chapter number; empty when the folder does not exist.</summary>
    private static Dictionary<int, string> SpecFiles(string root)
    {
        Dictionary<int, string> files = [];
        string folder = Path.Combine(root, "docs", "spec");
        if (Directory.Exists(folder))
        {
            foreach (string file in Directory.GetFiles(folder, "*.md", SearchOption.TopDirectoryOnly).Order(StringComparer.Ordinal))
            {
                string name = Path.GetFileName(file);
                if (name.Length > 3 && name[2] == '-' && int.TryParse(name.AsSpan(0, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int number))
                {
                    files[number] = name;
                }
            }
        }

        return files;
    }

    /// <summary>
    /// Writes the limits reference page (<c>docs/reference/limits.md</c>, FR-DIA-137): per limit the unit, the description, the three
    /// preset values, the actions, the owning chapter and the enforcing chapters; line endings are LF. A chapter that has a file in
    /// <paramref name="specFiles"/> is linked, any other is named.
    /// </summary>
    public static string EmitReference(LimitCatalog catalog, IReadOnlyDictionary<int, string> specFiles)
    {
        StringBuilder s = new();
        s.Append("<!-- Generated by tools/CodeGen/Limits.cs from eng/limits/limits.json (FR-DIA-137, SR-DIA-007). Do not edit: run `dotnet run tools/CodeGen/Limits.cs`. -->\n\n");
        s.Append("# Resource limits reference\n\n");
        s.Append("Every limit of `ResourceLimits`, from the limit catalog `eng/limits/limits.json`, the one source of the properties, the presets and this page. ");
        s.Append("Each options record carries them in its `Limits` property; customize a preset with a `with` expression, for example `ResourceLimits.Untrusted with { MaxSlides = 500 }`.\n\n");
        s.Append("- **Presets:** `Untrusted` is for documents from unknown sources, `Server` is the default of every options record, and `TrustedDesktop` is for documents the user owns. A value of `none` means no limit.\n");
        s.Append("- **Actions:** `Fail` throws a `ResourceLimitExceededException` that names the limit. `Clamp` reduces the work to the limit and reports a diagnostic. Where a limit allows both, the action marked `(default)` applies unless `ActionOverrides` switches it.\n");
        s.Append("- **Chapters:** the owning chapter defines the limit and its default; the enforcing chapters check it and test that exceeding it fails.\n\n");
        s.Append(CultureInfo.InvariantCulture, $"{catalog.Limits.Count} limits.\n\n");

        s.Append("## Summary\n\n");
        s.Append("| Limit | Unit | Untrusted | Server (default) | TrustedDesktop | Actions | Enforced in |\n");
        s.Append("|---|---|---|---|---|---|---|\n");
        foreach (LimitDefinition limit in catalog.Limits)
        {
            string presets = limit.DerivedFrom is { } source
                ? $"equals [{source}](#{Anchor(source)}) | equals [{source}](#{Anchor(source)}) | equals [{source}](#{Anchor(source)})"
                : $"{PageValue(limit.Untrusted)} | {PageValue(limit.Server)} | {PageValue(limit.TrustedDesktop)}";
            s.Append(CultureInfo.InvariantCulture, $"| [{limit.Name}](#{Anchor(limit.Name)}) | {Cell(limit.Unit)} | {presets} | {ActionList(limit, "/")} | {ChapterList(limit.EnforcedIn, specFiles)} |\n");
        }

        s.Append("\n## Limits\n");
        foreach (LimitDefinition limit in catalog.Limits)
        {
            s.Append(CultureInfo.InvariantCulture, $"\n<a id=\"{Anchor(limit.Name)}\"></a>\n\n### {limit.Name}\n\n{Cell(limit.Description)}\n\n");
            s.Append(CultureInfo.InvariantCulture, $"- Unit: {Cell(limit.Unit)}\n");
            if (limit.DerivedFrom is { } source)
            {
                s.Append(CultureInfo.InvariantCulture, $"- Preset values: every preset equals [{source}](#{Anchor(source)}) unless the caller sets it\n");
            }
            else
            {
                s.Append(CultureInfo.InvariantCulture, $"- Preset values: Untrusted {PageValue(limit.Untrusted)}, Server (default) {PageValue(limit.Server)}, TrustedDesktop {PageValue(limit.TrustedDesktop)}\n");
            }

            s.Append(CultureInfo.InvariantCulture, $"- Actions: {ActionList(limit, ", ")}\n");
            s.Append(CultureInfo.InvariantCulture, $"- Defined by: {ChapterList([limit.Owner], specFiles)}\n");
            s.Append(CultureInfo.InvariantCulture, $"- Enforced in: {ChapterList(limit.EnforcedIn, specFiles)}\n");
        }

        return s.ToString();
    }

    private static string Anchor(string name)
    {
        return name.ToLowerInvariant();
    }

    private static string PageValue(LimitValue? value)
    {
        return value is null ? "none" : Cell(value.Text);
    }

    private static string Cell(string text)
    {
        return text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal).Replace("|", "\\|", StringComparison.Ordinal);
    }

    private static string ActionList(LimitDefinition limit, string separator)
    {
        return string.Join(separator, limit.Actions.Select(a => a == limit.DefaultAction && limit.Actions.Count > 1 ? a + " (default)" : a));
    }

    private static string ChapterList(IEnumerable<int> chapters, IReadOnlyDictionary<int, string> specFiles)
    {
        return string.Join(", ", chapters.Select(number =>
        {
            string name = number.ToString("00", CultureInfo.InvariantCulture);
            return specFiles.TryGetValue(number, out string? file) ? $"[{name}](../spec/{file})" : name;
        }));
    }

    /// <summary>Writes the C# source of the <c>ResourceLimits</c> members that the catalog defines; line endings are LF.</summary>
    public static string EmitResourceLimits(LimitCatalog catalog)
    {
        StringBuilder s = new();
        AppendHeader(s, "ResourceLimits", "Do not edit: run `dotnet run tools/CodeGen/Limits.cs` (T05.02.01, FR-DIA-130, FR-DIA-136).");
        s.Append("""
            using System;
            using System.Globalization;

            namespace PowerSharp.Primitives.Limits;

            public sealed partial record ResourceLimits
            {

            """);
        foreach (LimitDefinition limit in catalog.Limits)
        {
            if (limit.DerivedFrom is { } source)
            {
                s.Append(CultureInfo.InvariantCulture, $"    private long? {limit.FieldName};\n\n");
                AppendPropertyDocumentation(s, limit);
                s.Append(CultureInfo.InvariantCulture, $"    public {limit.CSharpType} {limit.Name}\n    {{\n        get => {limit.FieldName} ?? {source};\n        init => {limit.FieldName} = value;\n    }}\n\n");
            }
            else
            {
                AppendPropertyDocumentation(s, limit);
                string initializer = limit.Server is null ? string.Empty : " = " + Literal(limit.Type, limit.Server) + ";";
                s.Append(CultureInfo.InvariantCulture, $"    public {limit.CSharpType} {limit.Name} {{ get; init; }}{initializer}\n\n");
            }
        }

        s.Append("""
                /// <summary>
                /// Gets the value of one limit by its identifier, in the unit of the limit (uniform access for tooling, diagnostics and
                /// budgets). A ratio is rounded down, a duration is given in milliseconds, rounded up, and a duration
                /// that is not set is <see cref="long.MaxValue"/>.
                /// </summary>
                /// <param name="id">The identifier of the limit, one of the members of <see cref="LimitIds"/>.</param>
                /// <returns>The configured value.</returns>
                /// <exception cref="ArgumentException"><paramref name="id"/> is not the identifier of a limit.</exception>
                public long Get(LimitId id) => id.Name switch
                {

            """);
        foreach (LimitDefinition limit in catalog.Limits)
        {
            string read = limit.Type switch
            {
                LimitType.Double => $"ToLong({limit.Name})",
                LimitType.Duration => $"ToMilliseconds({limit.Name})",
                _ => limit.Name,
            };
            s.Append(CultureInfo.InvariantCulture, $"        \"{limit.Name}\" => {read},\n");
        }

        s.Append("""
                    _ => throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"'{id.Name}' is not the name of a limit."), nameof(id)),
                };

                private void ValidateEachLimit()
                {

            """);
        foreach (LimitDefinition limit in catalog.Limits)
        {
            s.Append(CultureInfo.InvariantCulture, $"        RequirePositive({limit.Name}, nameof({limit.Name}));\n");
        }

        s.Append("    }\n}\n");
        return s.ToString();
    }

    /// <summary>Writes the C# source of <c>LimitIds</c>; line endings are LF.</summary>
    public static string EmitLimitIds(LimitCatalog catalog)
    {
        StringBuilder s = new();
        AppendHeader(s, "LimitIds", "Do not edit: run `dotnet run tools/CodeGen/Limits.cs` (T05.02.01, FR-DIA-136).");
        s.Append("""
            using System;
            using System.Collections.Generic;

            namespace PowerSharp.Primitives.Limits;

            /// <summary>
            /// The identifiers of the limits of <see cref="ResourceLimits"/>, one per limit of the catalog of spec 05 section 8.1
            /// (FR-DIA-136). The names are stable: they appear in exceptions, diagnostics, telemetry and documentation.
            /// </summary>
            public static class LimitIds
            {

            """);
        foreach (LimitDefinition limit in catalog.Limits)
        {
            s.Append(CultureInfo.InvariantCulture, $"    /// <summary>Gets the identifier of <see cref=\"ResourceLimits.{limit.Name}\"/>.</summary>\n");
            s.Append(CultureInfo.InvariantCulture, $"    public static readonly LimitId {limit.Name} = new(\"{limit.Name}\");\n\n");
        }

        s.Append("""
                /// <summary>Gets the identifiers of all limits, in the order of the catalog.</summary>
                public static IReadOnlyList<LimitId> All { get; } = Array.AsReadOnly<LimitId>(
                [

            """);
        foreach (LimitDefinition limit in catalog.Limits)
        {
            s.Append(CultureInfo.InvariantCulture, $"        {limit.Name},\n");
        }

        s.Append("    ]);\n}\n");
        return s.ToString();
    }

    /// <summary>
    /// Writes the C# source of the presets and of the action rules of <c>ResourceLimits</c> (T05.02.02, FR-DIA-131, FR-DIA-135);
    /// line endings are LF.
    /// </summary>
    public static string EmitPresets(LimitCatalog catalog)
    {
        StringBuilder s = new();
        AppendHeader(s, "ResourceLimits", "Do not edit: run `dotnet run tools/CodeGen/Limits.cs` (T05.02.02, FR-DIA-131, FR-DIA-135).");
        s.Append("""
            using System;
            using System.Globalization;

            namespace PowerSharp.Primitives.Limits;

            public sealed partial record ResourceLimits
            {
                /// <summary>
                /// Gets the preset for documents from unknown parties, such as uploads, agents and MCP clients: the lowest values of the
                /// catalog and a time limit of 60 seconds per operation (spec 05 section 8.1, FR-DIA-131). Each value is at most the
                /// value of <see cref="Server"/>.
                /// </summary>
                public static ResourceLimits Untrusted { get; } = new()
                {

            """);
        AppendPresetValues(s, catalog, limit => limit.Untrusted);
        s.Append("""
                };

                /// <summary>
                /// Gets the preset for the batch conversion of business documents, the default of every options record (spec 05
                /// section 8.1, FR-DIA-131). It has the values that a new <see cref="ResourceLimits"/> carries, so that
                /// <c>new ResourceLimits()</c> is equal to this instance.
                /// </summary>
                public static ResourceLimits Server { get; } = new();

                /// <summary>
                /// Gets the preset for the local files of the user: the highest values of the catalog and no time limit (spec 05
                /// section 8.1, FR-DIA-131). Each value is at least the value of <see cref="Server"/>.
                /// </summary>
                public static ResourceLimits TrustedDesktop { get; } = new()
                {

            """);
        AppendPresetValues(s, catalog, limit => limit.TrustedDesktop);
        s.Append("""
                };

                /// <summary>The bit of an action rule that is set when the action <see cref="LimitAction.Fail"/> is allowed.</summary>
                internal const int AllowsFail = 1;

                /// <summary>The bit of an action rule that is set when the action <see cref="LimitAction.Clamp"/> is allowed.</summary>
                internal const int AllowsClamp = 2;

                private const int DefaultsToClamp = 4;

                /// <summary>
                /// Gets the action that a limit takes when no override is set (spec 05 section 8.1).
                /// </summary>
                /// <param name="id">The identifier of the limit, one of the members of <see cref="LimitIds"/>.</param>
                /// <returns>The default action of the limit.</returns>
                /// <exception cref="ArgumentException"><paramref name="id"/> is not the identifier of a limit.</exception>
                public static LimitAction GetDefaultAction(LimitId id)
                {
                    return (RequireActionRule(id) & DefaultsToClamp) != 0 ? LimitAction.Clamp : LimitAction.Fail;
                }

                /// <summary>
                /// Tells whether the catalog allows an action for a limit: a limit that lists both actions can be switched between
                /// <see cref="LimitAction.Fail"/> and <see cref="LimitAction.Clamp"/>, and every other limit allows only its own action
                /// (spec 05 section 8.1, FR-DIA-135).
                /// </summary>
                /// <param name="id">The identifier of the limit, one of the members of <see cref="LimitIds"/>.</param>
                /// <param name="action">The action.</param>
                /// <returns><see langword="true"/> when <paramref name="action"/> is one of the allowed actions of the limit.</returns>
                /// <exception cref="ArgumentException"><paramref name="id"/> is not the identifier of a limit.</exception>
                public static bool IsActionAllowed(LimitId id, LimitAction action)
                {
                    int rule = RequireActionRule(id);
                    return action switch
                    {
                        LimitAction.Fail => (rule & AllowsFail) != 0,
                        LimitAction.Clamp => (rule & AllowsClamp) != 0,
                        _ => false,
                    };
                }

                /// <summary>
                /// Gets the action that applies to a limit of this instance: the entry of <see cref="ActionOverrides"/> if there is one,
                /// otherwise the default action of the limit.
                /// </summary>
                /// <param name="id">The identifier of the limit, one of the members of <see cref="LimitIds"/>.</param>
                /// <returns>The action that is taken when the limit is exceeded.</returns>
                /// <exception cref="ArgumentException"><paramref name="id"/> is not the identifier of a limit.</exception>
                public LimitAction GetAction(LimitId id)
                {
                    LimitAction defaultAction = GetDefaultAction(id);
                    return ActionOverrides.TryGetValue(id, out LimitAction action) ? action : defaultAction;
                }

                /// <summary>Gets the action rule of a limit: the bits <see cref="AllowsFail"/>, <see cref="AllowsClamp"/> and the default; -1 for an unknown name.</summary>
                internal static int ActionRule(string? name) => name switch
                {

            """);
        List<(int Rule, List<string> Names)> groups = [];
        foreach (LimitDefinition limit in catalog.Limits)
        {
            int rule = (limit.Actions.Contains("Fail") ? 1 : 0) | (limit.Actions.Contains("Clamp") ? 2 : 0) | (limit.DefaultAction == "Clamp" ? 4 : 0);
            int index = groups.FindIndex(g => g.Rule == rule);
            if (index < 0)
            {
                groups.Add((rule, [limit.Name]));
            }
            else
            {
                groups[index].Names.Add(limit.Name);
            }
        }

        foreach ((int rule, List<string> names) in groups)
        {
            string expression = string.Join(" | ", new[] { (rule & 1) != 0 ? "AllowsFail" : null, (rule & 2) != 0 ? "AllowsClamp" : null, (rule & 4) != 0 ? "DefaultsToClamp" : null }.Where(n => n is not null));
            s.Append("        ");
            for (int i = 0; i < names.Count; i++)
            {
                if (i > 0)
                {
                    s.Append(i % 3 == 0 ? " or\n        " : " or ");
                }

                s.Append(CultureInfo.InvariantCulture, $"\"{names[i]}\"");
            }

            s.Append(CultureInfo.InvariantCulture, $" =>\n            {expression},\n");
        }

        s.Append("""
                    _ => -1,
                };

                private static int RequireActionRule(LimitId id)
                {
                    int rule = ActionRule(id.Name);
                    if (rule < 0)
                    {
                        throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"'{id.Name}' is not the name of a limit."), nameof(id));
                    }

                    return rule;
                }
            }

            """);
        return s.ToString();
    }

    private static void AppendPresetValues(StringBuilder s, LimitCatalog catalog, Func<LimitDefinition, LimitValue?> preset)
    {
        foreach (LimitDefinition limit in catalog.Limits)
        {
            if (limit.DerivedFrom is not null)
            {
                continue;
            }

            LimitValue? value = preset(limit);
            string literal = value is null ? "null" : Literal(limit.Type, value);
            s.Append(CultureInfo.InvariantCulture, $"        {limit.Name} = {literal},\n");
        }
    }

    private static void AppendHeader(StringBuilder s, string type, string instruction)
    {
        s.Append(CultureInfo.InvariantCulture, $"// <auto-generated/>\n// Copyright (c) PowerSharp contributors. Licensed under the MIT license.\n// Generated by tools/CodeGen/Limits.cs from eng/limits/limits.json (spec 05 section 8.1) for {type}.\n// {instruction}\n#nullable enable\n\n");
    }

    private static void AppendPropertyDocumentation(StringBuilder s, LimitDefinition limit)
    {
        string presets = limit.DerivedFrom is { } source
            ? $"every preset equals <see cref=\"{source}\"/> unless set"
            : $"Untrusted {PresetText(limit.Untrusted)}, Server (default) {PresetText(limit.Server)}, TrustedDesktop {PresetText(limit.TrustedDesktop)}";
        string actions = string.Join(", ", limit.Actions.Select(a => a == limit.DefaultAction && limit.Actions.Count > 1 ? a + " (default)" : a));
        string enforced = limit.EnforcedIn.Count == 1 ? "chapter " : "chapters ";
        s.Append(CultureInfo.InvariantCulture, $"    /// <summary>Gets {XmlEscape(LowerFirst(limit.Description))}</summary>\n");
        s.Append("    /// <remarks>\n");
        s.Append(CultureInfo.InvariantCulture, $"    /// Unit: {XmlEscape(limit.Unit)}. Preset values: {presets}. Actions: {actions}.\n");
        s.Append(CultureInfo.InvariantCulture, $"    /// Defined by chapter {limit.Owner}; enforced in {enforced}{string.Join(", ", limit.EnforcedIn)}.\n");
        s.Append("    /// </remarks>\n");
    }

    private static string PresetText(LimitValue? value)
    {
        return value is null ? "none" : XmlEscape(value.Text);
    }

    private static string LowerFirst(string text)
    {
        return char.ToLowerInvariant(text[0]) + text[1..];
    }

    private static string XmlEscape(string text)
    {
        return text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);
    }

    private static string Literal(LimitType type, LimitValue value)
    {
        long whole = (long)value.Number;
        return type switch
        {
            LimitType.Int => Grouped(whole),
            LimitType.Long => Grouped(whole) + "L",
            LimitType.Double => (value.Number == Math.Floor(value.Number) ? Grouped(whole) + ".0" : value.Number.ToString("R", CultureInfo.InvariantCulture)) + "D",
            _ => $"TimeSpan.FromMilliseconds({Grouped(whole)})",
        };
    }

    private static string Grouped(long value)
    {
        return value.ToString("N0", CultureInfo.InvariantCulture).Replace(',', '_');
    }

    private static string? FindRoot(string start)
    {
        string? directory = start;
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory, "PowerSharp.slnx")))
            {
                return directory;
            }

            directory = Path.GetDirectoryName(directory);
        }

        return null;
    }
}
