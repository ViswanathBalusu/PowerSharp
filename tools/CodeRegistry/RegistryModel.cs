// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace PowerSharp.CodeRegistry;

/// <summary>The registry (or a command line) is malformed in a way that stops generation.</summary>
internal sealed class RegistryException : Exception
{
    public RegistryException(string message)
        : base(message)
    {
    }
}

/// <summary>One block of the registry's block table (FR-DIA-081): the two-digit key, the owning chapter and the assemblies that raise its codes.</summary>
internal sealed record RegistryBlock(string Key, int? Chapter, IReadOnlyList<string> Assemblies);

/// <summary>One entry of <c>eng/diagnostics/registry.json</c> (FR-DIA-080).</summary>
internal sealed record RegistryCode(
    string Code,
    string Name,
    string Kind,
    int Chapter,
    string? Severity,
    string? Category,
    string Message,
    string Remediation,
    string Status,
    string Since,
    string? RetiredIn,
    IReadOnlyList<string> Requirements)
{
    /// <summary>Gets the two-digit block of the code: the last four digits are <c>NNxx</c>.</summary>
    public string Block => Code.Substring(Code.Length - 4, 2);

    /// <summary>Gets a value indicating whether this is a <c>PS</c> diagnostic (the only kind with a severity and a category, and with a generated descriptor).</summary>
    public bool IsDiagnostic => string.Equals(Kind, RegistryFile.KindDiagnostic, StringComparison.Ordinal);

    /// <summary>Gets the anchor of the code's section in <c>docs/reference/codes.md</c> and the value of <c>DiagnosticDescriptor.HelpAnchor</c>.</summary>
    public string Anchor => Code.ToLowerInvariant();
}

/// <summary>The registry file: parsed strictly, and written back in canonical form (SR-DIA-002).</summary>
internal sealed class RegistryFile
{
    public const string KindDiagnostic = "diagnostic";
    public const string KindOperationError = "operationError";
    public const string KindLintRule = "lintRule";

    private static readonly string[] s_topLevelKeys = ["$schema", "schemaVersion", "blocks", "codes"];
    private static readonly string[] s_blockKeys = ["chapter", "assemblies"];
    private static readonly string[] s_entryKeys = ["code", "name", "kind", "chapter", "severity", "category", "message", "remediation", "status", "since", "retiredIn", "requirements"];

    private RegistryFile(string? schema, int schemaVersion, IReadOnlyList<RegistryBlock> blocks, IReadOnlyList<RegistryCode> codes)
    {
        Schema = schema;
        SchemaVersion = schemaVersion;
        Blocks = blocks;
        Codes = codes;
    }

    /// <summary>Gets the <c>$schema</c> reference, or <see langword="null"/> when the file has none.</summary>
    public string? Schema { get; }

    /// <summary>Gets the schema version.</summary>
    public int SchemaVersion { get; }

    /// <summary>Gets the blocks, sorted by key.</summary>
    public IReadOnlyList<RegistryBlock> Blocks { get; }

    /// <summary>Gets the codes, sorted by code in ordinal order.</summary>
    public IReadOnlyList<RegistryCode> Codes { get; }

    /// <summary>Parses the registry text. Only what generation depends on is checked; the full rules are those of the schema and of <c>CodeRegistry validate</c>.</summary>
    /// <param name="json">The text of <c>registry.json</c>.</param>
    /// <returns>The registry with blocks and codes in canonical order.</returns>
    /// <exception cref="RegistryException">The text is not valid JSON, has an unknown or missing member, or repeats a code or a name.</exception>
    public static RegistryFile Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Disallow });
            return ParseRoot(document.RootElement);
        }
        catch (JsonException ex)
        {
            throw new RegistryException("The registry is not valid JSON: " + ex.Message);
        }
    }

    /// <summary>Writes the registry in canonical form: two-space indentation, LF line ends, fixed key order, blocks and codes sorted, a final line feed.</summary>
    /// <returns>The canonical text.</returns>
    public string ToCanonicalJson()
    {
        var root = new OrderedObject();
        if (Schema is not null)
        {
            root.Add("$schema", Schema);
        }

        root.Add("schemaVersion", SchemaVersion);
        var blocks = new OrderedObject();
        foreach (RegistryBlock block in Blocks)
        {
            blocks.Add(block.Key, new OrderedObject().Add("chapter", block.Chapter).Add("assemblies", block.Assemblies));
        }

        root.Add("blocks", blocks);
        var codes = new List<object?>();
        foreach (RegistryCode code in Codes)
        {
            OrderedObject entry = new OrderedObject().Add("code", code.Code).Add("name", code.Name).Add("kind", code.Kind).Add("chapter", code.Chapter);
            if (code.Severity is not null)
            {
                entry.Add("severity", code.Severity);
            }

            if (code.Category is not null)
            {
                entry.Add("category", code.Category);
            }

            entry.Add("message", code.Message).Add("remediation", code.Remediation).Add("status", code.Status).Add("since", code.Since);
            if (code.RetiredIn is not null)
            {
                entry.Add("retiredIn", code.RetiredIn);
            }

            entry.Add("requirements", code.Requirements);
            codes.Add(entry);
        }

        root.Add("codes", codes);
        return JsonText.Write(root);
    }

    private static RegistryFile ParseRoot(JsonElement root)
    {
        RequireObject(root, "the registry");
        CheckKeys(root, s_topLevelKeys, "the registry");
        string? schema = root.TryGetProperty("$schema", out JsonElement schemaElement) ? ReadString(schemaElement, "$schema") : null;
        int schemaVersion = ReadInt(Require(root, "schemaVersion", "the registry"), "schemaVersion");
        JsonElement blocksElement = Require(root, "blocks", "the registry");
        RequireObject(blocksElement, "blocks");
        var blocks = new List<RegistryBlock>();
        foreach (JsonProperty property in blocksElement.EnumerateObject())
        {
            string where = "block " + property.Name;
            RequireObject(property.Value, where);
            CheckKeys(property.Value, s_blockKeys, where);
            JsonElement chapter = Require(property.Value, "chapter", where);
            int? chapterNumber = chapter.ValueKind == JsonValueKind.Null ? null : ReadInt(chapter, where + " chapter");
            JsonElement assemblies = Require(property.Value, "assemblies", where);
            blocks.Add(new RegistryBlock(property.Name, chapterNumber, ReadStringArray(assemblies, where + " assemblies")));
        }

        blocks.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
        for (int i = 1; i < blocks.Count; i++)
        {
            if (string.Equals(blocks[i].Key, blocks[i - 1].Key, StringComparison.Ordinal))
            {
                throw new RegistryException("Block " + blocks[i].Key + " appears twice.");
            }
        }

        JsonElement codesElement = Require(root, "codes", "the registry");
        if (codesElement.ValueKind != JsonValueKind.Array)
        {
            throw new RegistryException("codes must be an array.");
        }

        var codes = new List<RegistryCode>();
        foreach (JsonElement element in codesElement.EnumerateArray())
        {
            codes.Add(ParseCode(element));
        }

        codes.Sort((a, b) => string.CompareOrdinal(a.Code, b.Code));
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < codes.Count; i++)
        {
            if (i > 0 && string.Equals(codes[i].Code, codes[i - 1].Code, StringComparison.Ordinal))
            {
                throw new RegistryException("The code " + codes[i].Code + " appears twice.");
            }

            if (!names.Add(codes[i].Kind + "/" + codes[i].Name))
            {
                throw new RegistryException("The name " + codes[i].Name + " appears twice among the codes of kind " + codes[i].Kind + ".");
            }
        }

        return new RegistryFile(schema, schemaVersion, blocks, codes);
    }

    private static RegistryCode ParseCode(JsonElement element)
    {
        RequireObject(element, "a code entry");
        string code = element.TryGetProperty("code", out JsonElement codeElement) ? ReadString(codeElement, "code") : throw new RegistryException("A code entry has no code.");
        string where = "code " + code;
        CheckKeys(element, s_entryKeys, where);
        if (code.Length is not (6 or 7) || !code.StartsWith("PS", StringComparison.Ordinal) || !IsDigits(code.AsSpan(code.Length - 4)))
        {
            throw new RegistryException("The code " + code + " is malformed: PS, PSA or PSL followed by four digits.");
        }

        string kind = ReadString(Require(element, "kind", where), where + " kind");
        if (kind is not (KindDiagnostic or KindOperationError or KindLintRule))
        {
            throw new RegistryException(where + " has the unknown kind " + kind + ".");
        }

        string name = ReadString(Require(element, "name", where), where + " name");
        if (!IsPascalCaseIdentifier(name))
        {
            throw new RegistryException(where + " has the name " + name + ", which is not a PascalCase identifier.");
        }

        string message = ReadString(Require(element, "message", where), where + " message");
        if (!TemplateSyntax.TryGetPlaceholders(message, out _, out string? templateError))
        {
            throw new RegistryException(where + " has a malformed message template: " + templateError);
        }

        string status = ReadString(Require(element, "status", where), where + " status");
        if (status is not ("active" or "retired"))
        {
            throw new RegistryException(where + " has the unknown status " + status + ".");
        }

        return new RegistryCode(
            code,
            name,
            kind,
            ReadInt(Require(element, "chapter", where), where + " chapter"),
            element.TryGetProperty("severity", out JsonElement severity) ? ReadString(severity, where + " severity") : null,
            element.TryGetProperty("category", out JsonElement category) ? ReadString(category, where + " category") : null,
            message,
            ReadString(Require(element, "remediation", where), where + " remediation"),
            status,
            ReadString(Require(element, "since", where), where + " since"),
            element.TryGetProperty("retiredIn", out JsonElement retired) ? ReadString(retired, where + " retiredIn") : null,
            ReadStringArray(Require(element, "requirements", where), where + " requirements"));
    }

    private static bool IsDigits(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return !text.IsEmpty;
    }

    private static bool IsPascalCaseIdentifier(string name)
    {
        if (name.Length == 0 || !char.IsAsciiLetterUpper(name[0]))
        {
            return false;
        }

        foreach (char c in name)
        {
            if (!char.IsAsciiLetterOrDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    private static void RequireObject(JsonElement element, string where)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new RegistryException(where + " must be a JSON object.");
        }
    }

    private static void CheckKeys(JsonElement element, string[] allowed, string where)
    {
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (Array.IndexOf(allowed, property.Name) < 0)
            {
                throw new RegistryException(where + " has the unknown member " + property.Name + ".");
            }
        }
    }

    private static JsonElement Require(JsonElement element, string key, string where)
    {
        return element.TryGetProperty(key, out JsonElement value) ? value : throw new RegistryException(where + " has no member " + key + ".");
    }

    private static string ReadString(JsonElement element, string where)
    {
        return element.ValueKind == JsonValueKind.String ? element.GetString()! : throw new RegistryException(where + " must be a string.");
    }

    private static int ReadInt(JsonElement element, string where)
    {
        return element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out int value) ? value : throw new RegistryException(where + " must be an integer.");
    }

    private static IReadOnlyList<string> ReadStringArray(JsonElement element, string where)
    {
        if (element.ValueKind != JsonValueKind.Array)
        {
            throw new RegistryException(where + " must be an array of strings.");
        }

        var values = new List<string>();
        foreach (JsonElement item in element.EnumerateArray())
        {
            values.Add(ReadString(item, where));
        }

        return [.. values.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }
}

/// <summary>The message template rules of SR-DIA-003, as <c>CompositeFormatTemplate</c> in PowerSharp.Primitives parses them.</summary>
internal static class TemplateSyntax
{
    /// <summary>Checks a template and lists its distinct placeholder names in order of first use.</summary>
    /// <param name="template">The template text.</param>
    /// <param name="names">The placeholder names.</param>
    /// <param name="error">The reason when the template is malformed.</param>
    /// <returns><see langword="true"/> when the template is well formed.</returns>
    public static bool TryGetPlaceholders(string template, out IReadOnlyList<string> names, out string? error)
    {
        var found = new List<string>();
        names = found;
        int i = 0;
        while (i < template.Length)
        {
            char c = template[i];
            if (c == '{')
            {
                if (i + 1 < template.Length && template[i + 1] == '{')
                {
                    i += 2;
                    continue;
                }

                int close = template.IndexOf('}', i + 1);
                if (close < 0 || !IsPlaceholderName(template.AsSpan(i + 1, close - i - 1)))
                {
                    error = string.Create(CultureInfo.InvariantCulture, $"malformed placeholder at index {i}");
                    return false;
                }

                string name = template.Substring(i + 1, close - i - 1);
                if (!found.Contains(name))
                {
                    found.Add(name);
                }

                i = close + 1;
                continue;
            }

            if (c == '}')
            {
                if (i + 1 < template.Length && template[i + 1] == '}')
                {
                    i += 2;
                    continue;
                }

                error = string.Create(CultureInfo.InvariantCulture, $"unmatched closing brace at index {i}");
                return false;
            }

            i++;
        }

        error = null;
        return true;
    }

    private static bool IsPlaceholderName(ReadOnlySpan<char> name)
    {
        if (name.IsEmpty || !char.IsAsciiLetterLower(name[0]))
        {
            return false;
        }

        foreach (char c in name)
        {
            if (!char.IsAsciiLetterOrDigit(c))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>A JSON object that keeps the order in which members were added.</summary>
internal sealed class OrderedObject
{
    private readonly List<KeyValuePair<string, object?>> _members = [];

    public IReadOnlyList<KeyValuePair<string, object?>> Members => _members;

    public OrderedObject Add(string key, object? value)
    {
        _members.Add(new KeyValuePair<string, object?>(key, value));
        return this;
    }
}

/// <summary>Writes JSON the way the registry file is kept: two-space indentation, LF line ends, empty arrays as <c>[]</c>, non-ASCII text unescaped.</summary>
internal static class JsonText
{
    /// <summary>Writes a value with a final line feed.</summary>
    /// <param name="value">An <see cref="OrderedObject"/>, a sequence, a string, a number, a Boolean or <see langword="null"/>.</param>
    /// <returns>The text.</returns>
    public static string Write(object? value)
    {
        var builder = new StringBuilder();
        WriteValue(builder, value, 0);
        builder.Append('\n');
        return builder.ToString();
    }

    private static void WriteValue(StringBuilder builder, object? value, int depth)
    {
        switch (value)
        {
            case null:
                builder.Append("null");
                break;
            case string text:
                WriteString(builder, text);
                break;
            case bool flag:
                builder.Append(flag ? "true" : "false");
                break;
            case int number:
                builder.Append(number.ToString(CultureInfo.InvariantCulture));
                break;
            case OrderedObject obj:
                WriteObject(builder, obj, depth);
                break;
            case System.Collections.IEnumerable sequence:
                WriteArray(builder, sequence, depth);
                break;
            default:
                throw new InvalidOperationException("Unsupported JSON value of type " + value.GetType().Name + ".");
        }
    }

    private static void WriteObject(StringBuilder builder, OrderedObject obj, int depth)
    {
        if (obj.Members.Count == 0)
        {
            builder.Append("{}");
            return;
        }

        builder.Append('{');
        bool first = true;
        foreach (KeyValuePair<string, object?> member in obj.Members)
        {
            builder.Append(first ? "\n" : ",\n");
            first = false;
            builder.Append(' ', (depth + 1) * 2);
            WriteString(builder, member.Key);
            builder.Append(": ");
            WriteValue(builder, member.Value, depth + 1);
        }

        builder.Append('\n').Append(' ', depth * 2).Append('}');
    }

    private static void WriteArray(StringBuilder builder, System.Collections.IEnumerable sequence, int depth)
    {
        bool first = true;
        foreach (object? item in sequence)
        {
            builder.Append(first ? "[\n" : ",\n");
            first = false;
            builder.Append(' ', (depth + 1) * 2);
            WriteValue(builder, item, depth + 1);
        }

        if (first)
        {
            builder.Append("[]");
            return;
        }

        builder.Append('\n').Append(' ', depth * 2).Append(']');
    }

    private static void WriteString(StringBuilder builder, string text)
    {
        builder.Append('"');
        foreach (char c in text)
        {
            switch (c)
            {
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                case '\b':
                    builder.Append("\\b");
                    break;
                case '\f':
                    builder.Append("\\f");
                    break;
                default:
                    if (c < ' ')
                    {
                        builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        builder.Append(c);
                    }

                    break;
            }
        }

        builder.Append('"');
    }
}
