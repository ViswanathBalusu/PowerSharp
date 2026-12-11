// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
// The generator of tools/CodeGen/UnderstoodNamespaces.cs (T06.03.06): the table model and its validation, and the C# emitter. This file is
// compiled into the file-based app with #:include and into tests/PowerSharp.Tools.Tests, which run it in process.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.CodeGen;

/// <summary>One namespace of the understood-namespace table (spec 06 section 6.8): its names, its owning chapters and the milestone from which it is understood.</summary>
internal sealed record UnderstoodNamespaceRow(string Prefix, string Uri, string? StrictUri, IReadOnlyList<int> Owners, int Milestone)
{
    /// <summary>Gets the milestone as written in the table (<c>M1</c>).</summary>
    public string MilestoneName => "M" + Milestone.ToString(CultureInfo.InvariantCulture);
}

/// <summary>The validated understood-namespace table.</summary>
internal sealed partial class UnderstoodNamespaceTable
{
    private static readonly HashSet<string> s_tableKeys = ["version", "comment", "defaultMilestone", "namespaces"];

    private static readonly HashSet<string> s_rowKeys = ["prefix", "uri", "strictUri", "owners", "milestone"];

    // The prefixes that a table row cannot claim: XML and XML namespaces reserve the first two, and the MCE namespace is always understood.
    private static readonly string[] s_reservedPrefixes = ["xml", "xmlns", "mc"];

    private UnderstoodNamespaceTable(int defaultMilestone, IReadOnlyList<UnderstoodNamespaceRow> rows)
    {
        DefaultMilestone = defaultMilestone;
        Rows = rows;
    }

    /// <summary>Gets the milestone whose understood set the generator emits unless <c>--milestone</c> says another.</summary>
    public int DefaultMilestone { get; }

    /// <summary>Gets the rows in table order.</summary>
    public IReadOnlyList<UnderstoodNamespaceRow> Rows { get; }

    /// <summary>Parses a milestone name (<c>M0</c> to <c>M7</c>, spec 00).</summary>
    /// <param name="text">The text.</param>
    /// <param name="milestone">The milestone number.</param>
    /// <returns><see langword="true"/> when the text names a milestone.</returns>
    public static bool TryParseMilestone(string? text, out int milestone)
    {
        if (text is { Length: 2 } && text[0] == 'M' && text[1] is >= '0' and <= '7')
        {
            milestone = text[1] - '0';
            return true;
        }

        milestone = 0;
        return false;
    }

    /// <summary>Parses and validates the table.</summary>
    /// <param name="json">The JSON text of eng/data/understood-namespaces.json.</param>
    /// <returns>The table.</returns>
    /// <exception cref="InvalidDataException">The text is not valid JSON or breaks a rule of the table.</exception>
    public static UnderstoodNamespaceTable Parse(string json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The table is not valid JSON: " + exception.Message, exception);
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            RequireObject(root, "the table");
            RequireKeys(root, s_tableKeys, "the table");
            if (!root.TryGetProperty("version", out JsonElement version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int versionNumber) || versionNumber != 1)
            {
                throw new InvalidDataException("The table needs \"version\": 1.");
            }

            if (!TryParseMilestone(RequireString(root, "defaultMilestone", "the table"), out int defaultMilestone) || defaultMilestone < 1)
            {
                throw new InvalidDataException("The table needs \"defaultMilestone\" between M1 and M7.");
            }

            if (!root.TryGetProperty("namespaces", out JsonElement array) || array.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException("The table needs a \"namespaces\" array.");
            }

            List<UnderstoodNamespaceRow> rows = [];
            HashSet<string> prefixes = new(StringComparer.Ordinal);
            HashSet<string> uris = new(StringComparer.Ordinal);
            foreach (JsonElement element in array.EnumerateArray())
            {
                UnderstoodNamespaceRow row = ParseRow(element, rows.Count);
                if (!prefixes.Add(row.Prefix))
                {
                    throw new InvalidDataException($"The prefix {row.Prefix} is listed twice.");
                }

                if (!uris.Add(row.Uri) || (row.StrictUri is not null && !uris.Add(row.StrictUri)))
                {
                    throw new InvalidDataException($"{row.Prefix}: a namespace name is listed twice.");
                }

                rows.Add(row);
            }

            if (rows.Count == 0)
            {
                throw new InvalidDataException("The table lists no namespace.");
            }

            return new UnderstoodNamespaceTable(defaultMilestone, rows);
        }
    }

    private static UnderstoodNamespaceRow ParseRow(JsonElement element, int index)
    {
        string context = $"namespaces[{index}]";
        RequireObject(element, context);
        RequireKeys(element, s_rowKeys, context);
        string prefix = RequireString(element, "prefix", context);
        if (!PrefixPattern().IsMatch(prefix) || Array.IndexOf(s_reservedPrefixes, prefix) >= 0)
        {
            throw new InvalidDataException($"{context}: '{prefix}' is not a usable prefix (an XML name without a colon; xml, xmlns and mc are reserved).");
        }

        context = prefix;
        string uri = RequireString(element, "uri", context);
        RequireNamespaceName(uri, "uri", context);
        string? strictUri = null;
        if (element.TryGetProperty("strictUri", out _))
        {
            strictUri = RequireString(element, "strictUri", context);
            RequireNamespaceName(strictUri, "strictUri", context);
            if (string.Equals(strictUri, uri, StringComparison.Ordinal))
            {
                throw new InvalidDataException($"{context}: strictUri equals uri; leave strictUri out when both conformance classes use one name.");
            }
        }

        if (!element.TryGetProperty("owners", out JsonElement ownerArray) || ownerArray.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException($"{context}: owners must be an array of chapter numbers.");
        }

        List<int> owners = [];
        foreach (JsonElement owner in ownerArray.EnumerateArray())
        {
            if (owner.ValueKind != JsonValueKind.Number || !owner.TryGetInt32(out int chapter) || chapter is < 0 or > 99 || (owners.Count > 0 && chapter <= owners[^1]))
            {
                throw new InvalidDataException($"{context}: owners must be chapter numbers from 0 to 99 in ascending order, each once.");
            }

            owners.Add(chapter);
        }

        if (owners.Count == 0)
        {
            throw new InvalidDataException($"{context}: a namespace needs at least one owning chapter (FR-PKG-263).");
        }

        if (!TryParseMilestone(RequireString(element, "milestone", context), out int milestone) || milestone < 1)
        {
            throw new InvalidDataException($"{context}: milestone must be between M1 and M7.");
        }

        return new UnderstoodNamespaceRow(prefix, uri, strictUri, owners, milestone);
    }

    private static void RequireNamespaceName(string value, string key, string context)
    {
        // A namespace name is kept exactly as written, so the table accepts only a name without white space, quotes, backslashes and
        // control characters: those cannot be a typing slip that the generated source would hide.
        if (value.Length == 0 || value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '"' or '\\' or '<' or '>' or '&'))
        {
            throw new InvalidDataException($"{context}: {key} must be a namespace name without white space, quotes, backslashes, angle brackets, ampersands and control characters.");
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out _))
        {
            throw new InvalidDataException($"{context}: {key} '{value}' is not an absolute URI.");
        }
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
                throw new InvalidDataException($"{context}: unknown key \"{property.Name}\".");
            }
        }
    }

    private static string RequireString(JsonElement element, string key, string context)
    {
        if (!element.TryGetProperty(key, out JsonElement value) || value.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(value.GetString()))
        {
            throw new InvalidDataException($"{context}: \"{key}\" must be a non-empty string.");
        }

        return value.GetString()!;
    }

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_.-]*$")]
    private static partial Regex PrefixPattern();
}

/// <summary>Reads the table and writes the C# source of the default understood set.</summary>
internal static class UnderstoodNamespacesGenerator
{
    private const string DefaultInput = "eng/data/understood-namespaces.json";
    private const string OutputPath = "src/PowerSharp.Packaging/Mce/UnderstoodNamespaces.g.cs";

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        bool check = false;
        string? input = null;
        string? root = null;
        int? milestone = null;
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
                case "--milestone" when i + 1 < args.Length:
                    if (!UnderstoodNamespaceTable.TryParseMilestone(args[++i], out int parsed) || parsed < 1)
                    {
                        error.WriteLine($"--milestone takes M1 to M7, not '{args[i]}'.");
                        return 2;
                    }

                    milestone = parsed;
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
            error.WriteLine($"The table {input} does not exist.");
            return 2;
        }

        UnderstoodNamespaceTable table;
        try
        {
            table = UnderstoodNamespaceTable.Parse(File.ReadAllText(input, Encoding.UTF8));
        }
        catch (InvalidDataException exception)
        {
            error.WriteLine($"{input}: {exception.Message}");
            return 2;
        }

        int target = milestone ?? table.DefaultMilestone;
        string source = Emit(table, target);
        string path = Path.Combine(root, OutputPath);
        if (check)
        {
            string current = File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : string.Empty;
            if (!string.Equals(current.ReplaceLineEndings("\n"), source, StringComparison.Ordinal))
            {
                error.WriteLine($"{OutputPath} differs from a regeneration; run `dotnet run tools/CodeGen/UnderstoodNamespaces.cs` without --check.");
                return 1;
            }

            output.WriteLine($"{OutputPath} is up to date ({table.Rows.Count} table rows, understood up to M{target}).");
            return 0;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, source, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        int understood = table.Rows.Where(r => r.Milestone <= target).Sum(r => r.StrictUri is null ? 1 : 2);
        int names = table.Rows.Sum(r => r.StrictUri is null ? 1 : 2);
        output.WriteLine($"Wrote {OutputPath}: {understood} of {names} namespace names are understood up to M{target} (Strict names included).");
        return 0;
    }

    /// <summary>Writes the C# source: the entries of the default set for a milestone and the entries that a later milestone adds; line endings are LF.</summary>
    /// <param name="table">The table.</param>
    /// <param name="milestone">The milestone whose understood set becomes the default.</param>
    /// <returns>The source text.</returns>
    public static string Emit(UnderstoodNamespaceTable table, int milestone)
    {
        StringBuilder s = new();
        s.Append("// <auto-generated/>\n");
        s.Append("// Copyright (c) PowerSharp contributors. Licensed under the MIT license.\n");
        s.Append(CultureInfo.InvariantCulture, $"// Generated by tools/CodeGen/UnderstoodNamespaces.cs from eng/data/understood-namespaces.json for milestone M{milestone} (spec 06 section 6.8).\n");
        s.Append("// Do not edit: run `dotnet run tools/CodeGen/UnderstoodNamespaces.cs` (T06.03.06, FR-PKG-260, FR-PKG-263).\n");
        s.Append("#nullable enable\n\n");
        s.Append("namespace PowerSharp.Packaging.Mce;\n\n");
        s.Append("public sealed partial class UnderstoodNamespaces\n{\n");
        s.Append("    /// <summary>The milestone whose understood set <see cref=\"Default\"/> holds (FR-PKG-261).</summary>\n");
        s.Append(CultureInfo.InvariantCulture, $"    internal const string DefaultMilestone = \"M{milestone}\";\n\n");
        s.Append("    /// <summary>Creates the entries of <see cref=\"Default\"/>: each namespace the owning chapters implement up to <see cref=\"DefaultMilestone\"/>, Transitional name first and Strict name second (FR-PKG-260, FR-PKG-263).</summary>\n");
        s.Append("    /// <returns>A new array in table order.</returns>\n");
        EmitMethod(s, "CreateDefaultEntries", table.Rows.Where(r => r.Milestone <= milestone));
        s.Append('\n');
        s.Append("    /// <summary>Creates the entries of namespaces that a later milestone adds; they are not understood yet, and their content is preserved (FR-PKG-261).</summary>\n");
        s.Append("    /// <returns>A new array in table order.</returns>\n");
        EmitMethod(s, "CreatePendingEntries", table.Rows.Where(r => r.Milestone > milestone));
        s.Append("}\n");
        return s.ToString();
    }

    private static void EmitMethod(StringBuilder s, string name, IEnumerable<UnderstoodNamespaceRow> rows)
    {
        s.Append(CultureInfo.InvariantCulture, $"    internal static Entry[] {name}()\n    {{\n");
        List<string> lines = [];
        foreach (UnderstoodNamespaceRow row in rows)
        {
            string owners = string.Join(", ", row.Owners.Select(o => o.ToString(CultureInfo.InvariantCulture)));
            lines.Add($"new(\"{row.Prefix}\", \"{row.Uri}\", false, [{owners}], \"{row.MilestoneName}\"),");
            if (row.StrictUri is not null)
            {
                lines.Add($"new(\"{row.Prefix}\", \"{row.StrictUri}\", true, [{owners}], \"{row.MilestoneName}\"),");
            }
        }

        if (lines.Count == 0)
        {
            s.Append("        return [];\n    }\n");
            return;
        }

        s.Append("        return\n        [\n");
        foreach (string line in lines)
        {
            s.Append("            ").Append(line).Append('\n');
        }

        s.Append("        ];\n    }\n");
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
