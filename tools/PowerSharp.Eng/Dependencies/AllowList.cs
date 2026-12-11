// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.Eng.Dependencies;

/// <summary>Whether an allow-list entry is shipped to consumers or only used to build and test.</summary>
internal enum AllowListScope
{
    /// <summary>Part of the runtime closure of library packages (spec 02 section 2.1).</summary>
    Runtime,

    /// <summary>Build-time or test-time only; never in a runtime closure (spec 02 section 2.2, FR-PLT-007).</summary>
    Build,
}

/// <summary>What an allow-list entry names.</summary>
internal enum AllowListKind
{
    /// <summary>A NuGet package.</summary>
    Package,

    /// <summary>A shared framework such as <c>Microsoft.AspNetCore.App</c> (FR-PLT-006).</summary>
    Framework,
}

/// <summary>A reviewed exception for a package that declares no SPDX license expression (FR-PLT-008).</summary>
internal sealed record LicenseException(string Reviewer, string Date, string? Reason);

/// <summary>Thrown when the allow-list file is missing, unreadable or violates its schema.</summary>
internal sealed class AllowListException : Exception
{
    public AllowListException(IReadOnlyList<string> errors)
        : base(string.Join("\n", errors))
    {
        Errors = errors;
    }

    /// <summary>One message per violation, each starting with the file name.</summary>
    public IReadOnlyList<string> Errors { get; }
}

/// <summary>One package or framework of <c>eng/dependency-allowlist.json</c> (FR-PLT-004).</summary>
internal sealed class AllowListEntry
{
    public AllowListEntry(
        string id,
        AllowListKind kind,
        AllowListScope scope,
        IReadOnlyList<string> allowedIn,
        string license,
        string approval,
        string? decision,
        LicenseException? licenseException,
        string? notes)
    {
        Id = id;
        Kind = kind;
        Scope = scope;
        AllowedIn = allowedIn;
        License = license;
        Approval = approval;
        Decision = decision;
        LicenseException = licenseException;
        Notes = notes;
    }

    /// <summary>The package ID or the shared-framework name.</summary>
    public string Id { get; }

    public AllowListKind Kind { get; }

    public AllowListScope Scope { get; }

    /// <summary>Project or package names that may use the entry; <c>*</c> inside a name matches any characters, the single entry <c>*</c> matches every library.</summary>
    public IReadOnlyList<string> AllowedIn { get; }

    /// <summary>The SPDX license expression the package is expected to declare.</summary>
    public string License { get; }

    /// <summary>The ADR or chapter section that approves the entry, relative to <c>docs/spec</c> (for example <c>02-platform-build-packaging.md#21-runtime-shipped-dependencies</c>).</summary>
    public string Approval { get; }

    /// <summary>The owner decision (<c>D-NNN</c>) the entry waits for, or null.</summary>
    public string? Decision { get; }

    public LicenseException? LicenseException { get; }

    public string? Notes { get; }

    /// <summary>True when every library may use the entry.</summary>
    public bool IsAllowedEverywhere => AllowedIn.Count == 1 && AllowedIn[0] == "*";

    /// <summary>True when <paramref name="name"/> (a project or package name) matches one of <see cref="AllowedIn"/>.</summary>
    public bool IsAllowedIn(string name)
    {
        foreach (string pattern in AllowedIn)
        {
            if (Matches(pattern, name))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The allowed names as written, for messages.</summary>
    public string DescribeAllowedIn()
    {
        return string.Join(", ", AllowedIn);
    }

    private static bool Matches(string pattern, string name)
    {
        if (pattern == "*")
        {
            return true;
        }

        if (!pattern.Contains('*', StringComparison.Ordinal))
        {
            return string.Equals(pattern, name, StringComparison.OrdinalIgnoreCase);
        }

        string expression = "^" + Regex.Escape(pattern).Replace("\\*", ".*", StringComparison.Ordinal) + "$";
        return Regex.IsMatch(name, expression, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}

/// <summary>
/// The reviewed allow-list of packages and shared frameworks (spec 02 section 2, FR-PLT-004), read from
/// <c>eng/dependency-allowlist.json</c> and validated against <c>eng/schemas/dependency-allowlist.schema.json</c>.
/// The loader enforces the same rules in code: unknown properties, duplicate IDs and entries without
/// <c>approval</c> are errors; an entry that waits for a pending owner decision produces a warning.
/// </summary>
internal sealed partial class AllowList
{
    /// <summary>The path of the allow-list relative to the repository root.</summary>
    public const string DefaultRelativePath = "eng/dependency-allowlist.json";

    private static readonly string[] s_topLevelProperties = ["$schema", "version", "description", "entries"];

    private static readonly string[] s_entryProperties = ["id", "kind", "scope", "allowedIn", "license", "approval", "decision", "licenseException", "notes"];

    private readonly Dictionary<string, AllowListEntry> _byKey;

    private AllowList(List<AllowListEntry> entries, List<string> warnings)
    {
        Entries = entries;
        Warnings = warnings;
        _byKey = new Dictionary<string, AllowListEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (AllowListEntry entry in entries)
        {
            _byKey[Key(entry.Kind, entry.Id)] = entry;
        }
    }

    public IReadOnlyList<AllowListEntry> Entries { get; }

    /// <summary>One line per entry that waits for a pending owner decision.</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>Finds the entry of a package or framework (IDs are case-insensitive), or null.</summary>
    public AllowListEntry? Find(AllowListKind kind, string id)
    {
        return _byKey.TryGetValue(Key(kind, id), out AllowListEntry? entry) ? entry : null;
    }

    /// <summary>Searches upwards from <paramref name="startDirectory"/> for <c>eng/dependency-allowlist.json</c>.</summary>
    public static string? FindFile(string startDirectory)
    {
        DirectoryInfo? directory = new(Path.GetFullPath(startDirectory));
        while (directory is not null)
        {
            string candidate = Path.Combine(directory.FullName, "eng", "dependency-allowlist.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        return null;
    }

    /// <summary>Reads and validates the allow-list file. <paramref name="decisions"/> may be null to skip the decision checks.</summary>
    public static AllowList Load(string file, DecisionRegistry? decisions = null)
    {
        string fullPath = Path.GetFullPath(file);
        if (!File.Exists(fullPath))
        {
            throw new AllowListException([$"{file}: allow-list file not found"]);
        }

        return Parse(File.ReadAllText(fullPath), file, decisions);
    }

    /// <summary>Validates allow-list JSON. <paramref name="source"/> names the file in messages.</summary>
    public static AllowList Parse(string json, string source, DecisionRegistry? decisions = null)
    {
        List<string> errors = [];
        List<AllowListEntry> entries = [];
        List<string> warnings = [];

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, AllowDuplicateProperties = false });
        }
        catch (JsonException exception)
        {
            throw new AllowListException([$"{source}: not valid JSON: {exception.Message}"]);
        }

        using (document)
        {
            JsonElement top = document.RootElement;
            if (top.ValueKind != JsonValueKind.Object)
            {
                throw new AllowListException([$"{source}: the top-level value must be an object"]);
            }

            ReportUnknownProperties(top, s_topLevelProperties, source, errors);

            if (!top.TryGetProperty("version", out JsonElement version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int versionNumber) || versionNumber != 1)
            {
                errors.Add($"{source}: \"version\" must be the number 1");
            }

            if (top.TryGetProperty("description", out JsonElement description) && description.ValueKind != JsonValueKind.String)
            {
                errors.Add($"{source}: \"description\" must be a string");
            }

            if (!top.TryGetProperty("entries", out JsonElement list) || list.ValueKind != JsonValueKind.Array)
            {
                errors.Add($"{source}: \"entries\" must be an array");
            }
            else
            {
                int index = 0;
                HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
                foreach (JsonElement element in list.EnumerateArray())
                {
                    AllowListEntry? entry = ParseEntry(element, index, source, decisions, errors, warnings);
                    index++;
                    if (entry is null)
                    {
                        continue;
                    }

                    if (!seen.Add(Key(entry.Kind, entry.Id)))
                    {
                        errors.Add($"{source}: entries[{index - 1}] ({entry.Id}): duplicate entry for {DescribeKind(entry.Kind)} '{entry.Id}'");
                        continue;
                    }

                    entries.Add(entry);
                }
            }
        }

        if (errors.Count > 0)
        {
            throw new AllowListException(errors);
        }

        return new AllowList(entries, warnings);
    }

    private static AllowListEntry? ParseEntry(JsonElement element, int index, string source, DecisionRegistry? decisions, List<string> errors, List<string> warnings)
    {
        string where = $"{source}: entries[{index.ToString(CultureInfo.InvariantCulture)}]";
        if (element.ValueKind != JsonValueKind.Object)
        {
            errors.Add($"{where}: every entry must be an object");
            return null;
        }

        int errorsBefore = errors.Count;

        string? id = ReadString(element, "id", where, errors, required: true);
        if (id is not null)
        {
            where += $" ({id})";
            if (!IdPattern().IsMatch(id))
            {
                errors.Add($"{where}: \"id\" '{id}' is not a valid package ID");
            }
        }

        ReportUnknownProperties(element, s_entryProperties, where, errors);

        AllowListKind kind = AllowListKind.Package;
        string? kindText = ReadString(element, "kind", where, errors, required: true);
        if (kindText is not null)
        {
            switch (kindText)
            {
                case "package":
                    kind = AllowListKind.Package;
                    break;
                case "framework":
                    kind = AllowListKind.Framework;
                    break;
                default:
                    errors.Add($"{where}: \"kind\" must be \"package\" or \"framework\", not \"{kindText}\"");
                    break;
            }
        }

        AllowListScope scope = AllowListScope.Runtime;
        string? scopeText = ReadString(element, "scope", where, errors, required: true);
        if (scopeText is not null)
        {
            switch (scopeText)
            {
                case "runtime":
                    scope = AllowListScope.Runtime;
                    break;
                case "build":
                    scope = AllowListScope.Build;
                    break;
                default:
                    errors.Add($"{where}: \"scope\" must be \"runtime\" or \"build\", not \"{scopeText}\"");
                    break;
            }
        }

        if (kind == AllowListKind.Framework && scope == AllowListScope.Build)
        {
            errors.Add($"{where}: a shared framework cannot have scope \"build\"");
        }

        List<string> allowedIn = ReadAllowedIn(element, where, errors);

        string? license = ReadString(element, "license", where, errors, required: true);
        if (license is not null && !SpdxExpression.TryParse(license, out _, out string? licenseError))
        {
            errors.Add($"{where}: \"license\" '{license}' is not an SPDX license expression ({licenseError})");
        }

        string? approval = ReadString(element, "approval", where, errors, required: true);
        if (approval is not null && !ApprovalPattern().IsMatch(approval))
        {
            errors.Add($"{where}: \"approval\" '{approval}' must name an ADR (adr/NNNN-name.md) or a chapter section (NN-name.md#anchor) relative to docs/spec");
        }

        string? decision = ReadString(element, "decision", where, errors, required: false);
        if (decision is not null)
        {
            if (!DecisionPattern().IsMatch(decision))
            {
                errors.Add($"{where}: \"decision\" '{decision}' must look like D-012");
            }
            else if (decisions is not null)
            {
                if (!decisions.Contains(decision))
                {
                    errors.Add($"{where}: \"decision\" {decision} is not a decision of docs/decisions.md");
                }
                else if (decisions.IsPending(decision))
                {
                    warnings.Add($"warning: allow-list entry '{id}' depends on decision {decision}, which is still pending in docs/decisions.md; the entry stays allowed until the owner decides");
                }
            }
        }

        LicenseException? licenseException = ReadLicenseException(element, where, errors);
        string? notes = ReadString(element, "notes", where, errors, required: false);

        if (errors.Count > errorsBefore || id is null || license is null || approval is null)
        {
            return null;
        }

        return new AllowListEntry(id, kind, scope, allowedIn, license, approval, decision, licenseException, notes);
    }

    private static List<string> ReadAllowedIn(JsonElement element, string where, List<string> errors)
    {
        List<string> allowedIn = [];
        if (!element.TryGetProperty("allowedIn", out JsonElement list) || list.ValueKind != JsonValueKind.Array)
        {
            errors.Add($"{where}: \"allowedIn\" must be an array of project or package names (\"*\" for every library)");
            return allowedIn;
        }

        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement item in list.EnumerateArray())
        {
            string? name = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
            if (name is null || !AllowedInPattern().IsMatch(name))
            {
                errors.Add($"{where}: \"allowedIn\" items must be project or package names, optionally with '*'");
            }
            else if (!seen.Add(name))
            {
                errors.Add($"{where}: \"allowedIn\" lists '{name}' twice");
            }
            else
            {
                allowedIn.Add(name);
            }
        }

        if (list.GetArrayLength() == 0)
        {
            errors.Add($"{where}: \"allowedIn\" must not be empty");
        }

        if (allowedIn.Contains("*") && allowedIn.Count > 1)
        {
            errors.Add($"{where}: \"allowedIn\" must be [\"*\"] alone when it contains \"*\"");
        }

        return allowedIn;
    }

    private static LicenseException? ReadLicenseException(JsonElement element, string where, List<string> errors)
    {
        if (!element.TryGetProperty("licenseException", out JsonElement exception))
        {
            return null;
        }

        if (exception.ValueKind != JsonValueKind.Object)
        {
            errors.Add($"{where}: \"licenseException\" must be an object with \"reviewer\" and \"date\"");
            return null;
        }

        string path = where + " licenseException";
        ReportUnknownProperties(exception, ["reviewer", "date", "reason"], path, errors);
        string? reviewer = ReadString(exception, "reviewer", path, errors, required: true);
        string? date = ReadString(exception, "date", path, errors, required: true);
        string? reason = ReadString(exception, "reason", path, errors, required: false);
        if (date is not null && !DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            errors.Add($"{path}: \"date\" '{date}' must be a date as yyyy-MM-dd");
        }

        return reviewer is null || date is null ? null : new LicenseException(reviewer, date, reason);
    }

    private static string? ReadString(JsonElement element, string name, string where, List<string> errors, bool required)
    {
        if (!element.TryGetProperty(name, out JsonElement value))
        {
            if (required)
            {
                errors.Add($"{where}: missing \"{name}\"" + (name == "approval" ? " (every entry must cite the ADR or chapter section that approves it, FR-PLT-009)" : string.Empty));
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
                errors.Add($"{where}: unknown property \"{property.Name}\"");
            }
        }
    }

    private static string Key(AllowListKind kind, string id)
    {
        return (kind == AllowListKind.Package ? "package:" : "framework:") + id;
    }

    private static string DescribeKind(AllowListKind kind)
    {
        return kind == AllowListKind.Package ? "package" : "framework";
    }

    [GeneratedRegex(@"^[A-Za-z0-9_][A-Za-z0-9_.\-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"^(adr/[0-9]{4}-[a-z0-9\-]+\.md|[0-9]{2}-[a-z0-9\-]+\.md#[a-z0-9\-]+)$", RegexOptions.CultureInvariant)]
    private static partial Regex ApprovalPattern();

    [GeneratedRegex(@"^D-[0-9]{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex DecisionPattern();

    [GeneratedRegex(@"^(\*|[A-Za-z0-9_*][A-Za-z0-9_.*\-]*)$", RegexOptions.CultureInvariant)]
    private static partial Regex AllowedInPattern();
}
