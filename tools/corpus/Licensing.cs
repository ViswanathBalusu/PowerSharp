using System.Globalization;
using System.Text.Json;

namespace PowerSharp.CorpusTool;

/// <summary>The policy class of a license in the pinned list (<c>eng/spdx-licenses.json</c>).</summary>
internal enum LicenseCategory
{
    /// <summary>Redistribution with a notice; may be embedded in packages and samples.</summary>
    Permissive,

    /// <summary>Dedication or license without conditions; may be embedded; needs no attribution.</summary>
    PublicDomain,

    /// <summary>File-level or share-alike copyleft (MPL, LGPL, EPL, CC-BY-SA): testing only, never embedded (FR-TST-072).</summary>
    WeakCopyleft,

    /// <summary>Strong copyleft (GPL family): testing only, never embedded (FR-TST-072).</summary>
    StrongCopyleft,

    /// <summary>Network copyleft (AGPL): testing only, never embedded (FR-TST-072).</summary>
    NetworkCopyleft,

    /// <summary>Non-commercial, no-derivatives or source-available terms: the file is not redistributable (FR-TST-071) and never embedded.</summary>
    Restricted,
}

/// <summary>One license of the pinned list.</summary>
/// <param name="Id">The SPDX license identifier.</param>
/// <param name="Category">The policy class.</param>
/// <param name="AttributionRequired">Whether redistribution needs a notice (false for CC0-1.0, Unlicense and similar).</param>
/// <param name="Deprecated">Whether SPDX deprecated the identifier.</param>
/// <param name="ReplacedBy">The identifier that replaces a deprecated one.</param>
internal sealed record SpdxLicense(string Id, LicenseCategory Category, bool AttributionRequired, bool Deprecated, string? ReplacedBy);

/// <summary>
/// The pinned subset of the SPDX License List the corpus tool validates license expressions against
/// (<c>eng/spdx-licenses.json</c>, embedded in the tool; FR-TST-070). The file records the version of the SPDX list it
/// mirrors and how to update it; the tool never downloads anything.
/// </summary>
internal sealed class SpdxLicenseList
{
    private const string ResourceName = "PowerSharp.CorpusTool.spdx-licenses.json";

    private static readonly Lazy<SpdxLicenseList> s_default = new(LoadEmbedded);

    private static readonly JsonDocumentOptions s_strict = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        AllowDuplicateProperties = false,
    };

    private readonly Dictionary<string, SpdxLicense> _licenses;
    private readonly HashSet<string> _exceptions;
    private readonly Dictionary<string, string> _canonicalIds;

    private SpdxLicenseList(string version, Dictionary<string, SpdxLicense> licenses, HashSet<string> exceptions)
    {
        Version = version;
        _licenses = licenses;
        _exceptions = exceptions;
        _canonicalIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string id in licenses.Keys.Concat(exceptions))
        {
            _canonicalIds.TryAdd(id, id);
        }
    }

    /// <summary>Gets the list embedded in the tool.</summary>
    public static SpdxLicenseList Default => s_default.Value;

    /// <summary>Gets the version of the SPDX License List the file mirrors.</summary>
    public string Version { get; }

    /// <summary>Gets the licenses by identifier.</summary>
    public IReadOnlyDictionary<string, SpdxLicense> Licenses => _licenses;

    /// <summary>Gets the license exception identifiers.</summary>
    public IReadOnlySet<string> Exceptions => _exceptions;

    /// <summary>Reads a list.</summary>
    /// <param name="utf8">The JSON document.</param>
    /// <returns>The list.</returns>
    /// <exception cref="InvalidDataException">The document is not a valid list.</exception>
    public static SpdxLicenseList Parse(ReadOnlyMemory<byte> utf8)
    {
        try
        {
            using var document = JsonDocument.Parse(utf8, s_strict);
            JsonElement root = document.RootElement;
            string version = RequireString(root, "spdxLicenseListVersion");
            Dictionary<string, SpdxLicense> licenses = new(StringComparer.Ordinal);
            foreach (JsonElement item in RequireArray(root, "licenses").EnumerateArray())
            {
                string id = RequireString(item, "id");
                LicenseCategory category = ParseCategory(RequireString(item, "category"), id);
                bool attribution = RequireBool(item, "attribution", id);
                bool deprecated = item.TryGetProperty("deprecated", out JsonElement flag) && flag.ValueKind == JsonValueKind.True;
                string? replacedBy = item.TryGetProperty("replacedBy", out JsonElement replacement) && replacement.ValueKind == JsonValueKind.String ? replacement.GetString() : null;
                if (!licenses.TryAdd(id, new SpdxLicense(id, category, attribution, deprecated, replacedBy)))
                {
                    throw new InvalidDataException("duplicate license id '" + id + "'");
                }
            }

            HashSet<string> exceptions = new(StringComparer.Ordinal);
            foreach (JsonElement item in RequireArray(root, "exceptions").EnumerateArray())
            {
                string id = item.ValueKind == JsonValueKind.String ? item.GetString() ?? string.Empty : string.Empty;
                if (id.Length == 0 || !exceptions.Add(id))
                {
                    throw new InvalidDataException("exception ids must be unique non-empty strings");
                }
            }

            foreach (SpdxLicense license in licenses.Values)
            {
                if (license.ReplacedBy is not null && !licenses.ContainsKey(license.ReplacedBy))
                {
                    throw new InvalidDataException("'" + license.Id + "' is replaced by the unknown id '" + license.ReplacedBy + "'");
                }
            }

            return new SpdxLicenseList(version, licenses, exceptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("the SPDX license list is not valid JSON: " + ex.Message, ex);
        }
    }

    /// <summary>Finds the identifier that differs from <paramref name="id"/> only in case.</summary>
    /// <param name="id">A license or exception id as written.</param>
    /// <returns>The identifier as the list spells it, or <see langword="null"/>.</returns>
    public string? FindIgnoringCase(string id)
    {
        return _canonicalIds.GetValueOrDefault(id);
    }

    private static SpdxLicenseList LoadEmbedded()
    {
        using Stream stream = typeof(SpdxLicenseList).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("The pinned SPDX license list is not embedded in the tool.");
        using MemoryStream copy = new();
        stream.CopyTo(copy);
        return Parse(copy.GetBuffer().AsMemory(0, (int)copy.Length));
    }

    private static string RequireString(JsonElement element, string property)
    {
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text
            ? text
            : throw new InvalidDataException("'" + property + "' must be a non-empty string");
    }

    private static JsonElement RequireArray(JsonElement element, string property)
    {
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.Array
            ? value
            : throw new InvalidDataException("'" + property + "' must be an array");
    }

    private static bool RequireBool(JsonElement element, string property, string id)
    {
        return element.TryGetProperty(property, out JsonElement value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.ValueKind == JsonValueKind.True
            : throw new InvalidDataException("'" + id + "': '" + property + "' must be true or false");
    }

    private static LicenseCategory ParseCategory(string text, string id)
    {
        return text switch
        {
            "permissive" => LicenseCategory.Permissive,
            "public-domain" => LicenseCategory.PublicDomain,
            "weak-copyleft" => LicenseCategory.WeakCopyleft,
            "strong-copyleft" => LicenseCategory.StrongCopyleft,
            "network-copyleft" => LicenseCategory.NetworkCopyleft,
            "restricted" => LicenseCategory.Restricted,
            _ => throw new InvalidDataException("'" + id + "' has the unknown category '" + text + "'"),
        };
    }
}

/// <summary>A node of a parsed SPDX license expression.</summary>
internal abstract record SpdxNode;

/// <summary>A license identifier, with the <c>+</c> (or later) suffix when <paramref name="OrLater"/> is set.</summary>
/// <param name="Id">The identifier as written.</param>
/// <param name="OrLater">Whether the identifier is followed by <c>+</c>.</param>
internal sealed record SpdxLicenseId(string Id, bool OrLater) : SpdxNode;

/// <summary>A <c>LicenseRef-</c> or <c>DocumentRef-</c> reference as written.</summary>
/// <param name="Id">The reference.</param>
internal sealed record SpdxLicenseRef(string Id) : SpdxNode;

/// <summary>A license with an exception (<c>WITH</c>).</summary>
/// <param name="License">The license.</param>
/// <param name="Exception">The exception identifier.</param>
internal sealed record SpdxWith(SpdxLicenseId License, string Exception) : SpdxNode;

/// <summary>Both operands apply (<c>AND</c>).</summary>
/// <param name="Left">The left operand.</param>
/// <param name="Right">The right operand.</param>
internal sealed record SpdxAnd(SpdxNode Left, SpdxNode Right) : SpdxNode;

/// <summary>One of the operands applies, at the choice of the recipient (<c>OR</c>).</summary>
/// <param name="Left">The left operand.</param>
/// <param name="Right">The right operand.</param>
internal sealed record SpdxOr(SpdxNode Left, SpdxNode Right) : SpdxNode;

/// <summary>
/// A parser of SPDX license expressions: <c>simple-expression</c> (license id, optionally followed by <c>+</c>, or a
/// license reference), <c>WITH</c> an exception id, <c>AND</c>, <c>OR</c> and parentheses, with the SPDX precedence
/// (<c>WITH</c> binds tighter than <c>AND</c>, which binds tighter than <c>OR</c>). The operators are upper case.
/// It checks the syntax only; <see cref="LicenseChecker"/> checks the identifiers against the list.
/// </summary>
internal sealed class SpdxExpressionParser
{
    /// <summary>The longest expression that is parsed (the manifest schema allows 200).</summary>
    public const int MaxLength = 200;

    private readonly string _text;
    private readonly List<Token> _tokens = [];
    private int _index;

    private SpdxExpressionParser(string text)
    {
        _text = text;
    }

    private enum TokenKind
    {
        Word,
        Open,
        Close,
        Plus,
        Eof,
    }

    /// <summary>Parses an expression.</summary>
    /// <param name="text">The expression.</param>
    /// <param name="node">The parsed expression.</param>
    /// <param name="error">What is wrong, with the 1-based position, when the parse fails.</param>
    /// <returns><see langword="true"/> when the text is a well-formed expression.</returns>
    public static bool TryParse(string text, out SpdxNode? node, out string? error)
    {
        node = null;
        error = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "the license expression is empty";
            return false;
        }

        if (text.Length > MaxLength)
        {
            error = FormattableString.Invariant($"the license expression is longer than {MaxLength} characters");
            return false;
        }

        SpdxExpressionParser parser = new(text);
        error = parser.Tokenize();
        if (error is not null)
        {
            return false;
        }

        try
        {
            SpdxNode result = parser.ParseOr();
            if (parser._index < parser._tokens.Count)
            {
                throw new FormatException(Unexpected(parser._tokens[parser._index]));
            }

            node = result;
            return true;
        }
        catch (FormatException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>Enumerates the license identifiers of an expression (with their exceptions), in order of appearance.</summary>
    /// <param name="node">The expression.</param>
    /// <returns>The license identifiers and the references.</returns>
    public static IEnumerable<SpdxNode> Leaves(SpdxNode node)
    {
        switch (node)
        {
            case SpdxAnd and:
                foreach (SpdxNode leaf in Leaves(and.Left).Concat(Leaves(and.Right)))
                {
                    yield return leaf;
                }

                break;
            case SpdxOr or:
                foreach (SpdxNode leaf in Leaves(or.Left).Concat(Leaves(or.Right)))
                {
                    yield return leaf;
                }

                break;
            default:
                yield return node;
                break;
        }
    }

    private static bool IsWordChar(char c)
    {
        return c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '.' or ':';
    }

    private string? Tokenize()
    {
        int i = 0;
        while (i < _text.Length)
        {
            char c = _text[i];
            if (c == ' ')
            {
                i++;
            }
            else if (c == '(')
            {
                _tokens.Add(new Token(TokenKind.Open, "(", i));
                i++;
            }
            else if (c == ')')
            {
                _tokens.Add(new Token(TokenKind.Close, ")", i));
                i++;
            }
            else if (c == '+')
            {
                if (i == 0 || _tokens.Count == 0 || _tokens[^1].Kind != TokenKind.Word || _tokens[^1].End != i)
                {
                    return FormattableString.Invariant($"'+' must directly follow a license id (position {i + 1})");
                }

                _tokens.Add(new Token(TokenKind.Plus, "+", i));
                i++;
            }
            else if (IsWordChar(c))
            {
                int start = i;
                while (i < _text.Length && IsWordChar(_text[i]))
                {
                    i++;
                }

                _tokens.Add(new Token(TokenKind.Word, _text[start..i], start));
            }
            else
            {
                return FormattableString.Invariant($"unexpected character '{(char.IsControl(c) ? '?' : c)}' (position {i + 1}); an expression has license ids, AND, OR, WITH, '+' and parentheses separated by single spaces");
            }
        }

        return null;
    }

    private SpdxNode ParseOr()
    {
        SpdxNode left = ParseAnd();
        while (PeekIsWord("OR"))
        {
            _index++;
            left = new SpdxOr(left, ParseAnd());
        }

        return left;
    }

    private SpdxNode ParseAnd()
    {
        SpdxNode left = ParseWith();
        while (PeekIsWord("AND"))
        {
            _index++;
            left = new SpdxAnd(left, ParseWith());
        }

        return left;
    }

    private SpdxNode ParseWith()
    {
        Token start = Peek();
        SpdxNode primary = ParsePrimary();
        if (!PeekIsWord("WITH"))
        {
            return primary;
        }

        if (start.Kind == TokenKind.Open || primary is not SpdxLicenseId license)
        {
            throw new FormatException(FormattableString.Invariant($"WITH needs a license id on its left (position {start.Position + 1})"));
        }

        _index++;
        Token exception = Peek();
        if (exception.Kind != TokenKind.Word || IsOperator(exception.Text))
        {
            throw new FormatException(FormattableString.Invariant($"WITH needs an exception id (position {exception.Position + 1})"));
        }

        _index++;
        return new SpdxWith(license, exception.Text);
    }

    private SpdxNode ParsePrimary()
    {
        Token token = Peek();
        if (token.Kind == TokenKind.Open)
        {
            _index++;
            SpdxNode inner = ParseOr();
            if (Peek().Kind != TokenKind.Close)
            {
                throw new FormatException(FormattableString.Invariant($"missing ')' (position {Peek().Position + 1})"));
            }

            _index++;
            return inner;
        }

        if (token.Kind != TokenKind.Word)
        {
            throw new FormatException(token.Kind == TokenKind.Eof ? "the expression ends where a license id is expected" : Unexpected(token));
        }

        if (IsOperator(token.Text))
        {
            throw new FormatException(FormattableString.Invariant($"a license id is expected, found the operator {token.Text} (position {token.Position + 1})"));
        }

        if (token.Text.ToUpperInvariant() is "AND" or "OR" or "WITH")
        {
            throw new FormatException(FormattableString.Invariant($"the operators AND, OR and WITH are upper case (position {token.Position + 1})"));
        }

        _index++;
        if (token.Text.StartsWith("LicenseRef-", StringComparison.Ordinal) || token.Text.StartsWith("DocumentRef-", StringComparison.Ordinal))
        {
            return new SpdxLicenseRef(token.Text);
        }

        if (token.Text.Contains(':', StringComparison.Ordinal))
        {
            throw new FormatException(FormattableString.Invariant($"':' is only valid in a DocumentRef reference (position {token.Position + 1})"));
        }

        bool orLater = Peek().Kind == TokenKind.Plus;
        if (orLater)
        {
            _index++;
        }

        return new SpdxLicenseId(token.Text, orLater);
    }

    private bool PeekIsWord(string word)
    {
        Token token = Peek();
        return token.Kind == TokenKind.Word && string.Equals(token.Text, word, StringComparison.Ordinal);
    }

    private Token Peek()
    {
        return _index < _tokens.Count ? _tokens[_index] : new Token(TokenKind.Eof, string.Empty, _text.Length);
    }

    private static string Unexpected(Token token)
    {
        string hint = token.Kind == TokenKind.Word && !IsOperator(token.Text) && (token.Text.Equals("and", StringComparison.OrdinalIgnoreCase) || token.Text.Equals("or", StringComparison.OrdinalIgnoreCase) || token.Text.Equals("with", StringComparison.OrdinalIgnoreCase))
            ? "; the operators AND, OR and WITH are written in upper case"
            : string.Empty;
        return FormattableString.Invariant($"unexpected '{token.Text}' (position {token.Position + 1}){hint}");
    }

    private static bool IsOperator(string text)
    {
        return text is "AND" or "OR" or "WITH";
    }

    private readonly record struct Token(TokenKind Kind, string Text, int Position)
    {
        public int End => Position + Text.Length;
    }
}

/// <summary>One written permission of <c>corpus/permissions.json</c> (FR-TST-070).</summary>
/// <param name="Id">The reference, <c>LicenseRef-permission-&lt;n&gt;</c>.</param>
/// <param name="Grantor">Who gave the permission.</param>
/// <param name="Date">The date it was given, yyyy-MM-dd.</param>
/// <param name="Scope">What the permission covers.</param>
/// <param name="Redistributable">Whether the permission allows redistributing the files (FR-TST-071).</param>
internal sealed record PermissionRecord(string Id, string Grantor, string Date, string Scope, bool Redistributable);

/// <summary>
/// The written permissions that corpus files may cite as <c>LicenseRef-permission-&lt;n&gt;</c> (FR-TST-070), recorded in
/// <c>corpus/permissions.json</c>: <c>{ "permissions": [ { "id", "grantor", "date", "scope", "redistributable" } ] }</c>.
/// The file holds the facts of each permission (never the permission text itself, which lives with the maintainers);
/// <c>add</c> rejects a reference that no record backs.
/// </summary>
internal sealed class PermissionRegistry
{
    /// <summary>The repository-relative path of the permissions file.</summary>
    public const string RelativePath = "corpus/permissions.json";

    private static readonly JsonDocumentOptions s_strict = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        AllowDuplicateProperties = false,
    };

    private readonly Dictionary<string, PermissionRecord> _records;

    private PermissionRegistry(Dictionary<string, PermissionRecord> records)
    {
        _records = records;
    }

    /// <summary>Gets a registry without any permission.</summary>
    public static PermissionRegistry Empty { get; } = new([]);

    /// <summary>Gets the recorded permissions in ordinal order of their id.</summary>
    public IEnumerable<PermissionRecord> Records => _records.Values.OrderBy(static r => r.Id, StringComparer.Ordinal);

    /// <summary>Tells whether a reference is of the form <c>LicenseRef-permission-&lt;n&gt;</c>.</summary>
    /// <param name="id">The reference.</param>
    /// <returns><see langword="true"/> for a permission reference.</returns>
    public static bool IsPermissionReference(string id)
    {
        const string Prefix = "LicenseRef-permission-";
        if (!id.StartsWith(Prefix, StringComparison.Ordinal) || id.Length == Prefix.Length)
        {
            return false;
        }

        for (int i = Prefix.Length; i < id.Length; i++)
        {
            if (id[i] is < '0' or > '9')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads the permissions of a repository.</summary>
    /// <param name="layout">The repository layout.</param>
    /// <param name="problems">The problems of the file (LIC050); empty when the file is absent or valid.</param>
    /// <returns>The registry; a missing file is a registry without permissions, an invalid file one with the valid records only.</returns>
    public static PermissionRegistry Load(CorpusLayout layout, out IReadOnlyList<Finding> problems)
    {
        List<Finding> found = [];
        problems = found;
        string path = Path.Combine(layout.Root, "corpus", "permissions.json");
        if (!File.Exists(path))
        {
            return Empty;
        }

        Dictionary<string, PermissionRecord> records = new(StringComparer.Ordinal);
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(path), s_strict);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("permissions", out JsonElement list)
                || list.ValueKind != JsonValueKind.Array)
            {
                found.Add(new Finding("LIC050", RelativePath, 0, "the file must be an object with a 'permissions' array"));
                return new PermissionRegistry(records);
            }

            int index = 0;
            foreach (JsonElement item in list.EnumerateArray())
            {
                string where = FormattableString.Invariant($"permissions[{index++}]");
                string? problem = ReadRecord(item, out PermissionRecord? record);
                if (problem is not null || record is null)
                {
                    found.Add(new Finding("LIC050", RelativePath, 0, where + ": " + problem));
                }
                else if (!records.TryAdd(record.Id, record))
                {
                    found.Add(new Finding("LIC050", RelativePath, 0, where + ": duplicate id '" + record.Id + "'"));
                }
            }
        }
        catch (JsonException ex)
        {
            found.Add(new Finding("LIC050", RelativePath, 0, "the JSON is not valid: " + ex.Message));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            found.Add(new Finding("LIC050", RelativePath, 0, "the file cannot be read: " + ex.Message));
        }

        return new PermissionRegistry(records);
    }

    /// <summary>Finds a permission.</summary>
    /// <param name="id">The reference.</param>
    /// <returns>The record, or <see langword="null"/> when none is recorded.</returns>
    public PermissionRecord? Find(string id)
    {
        return _records.GetValueOrDefault(id);
    }

    private static string? ReadRecord(JsonElement item, out PermissionRecord? record)
    {
        record = null;
        if (item.ValueKind != JsonValueKind.Object)
        {
            return "a permission must be an object";
        }

        string id = TextOf(item, "id");
        string grantor = TextOf(item, "grantor");
        string date = TextOf(item, "date");
        string scope = TextOf(item, "scope");
        if (!IsPermissionReference(id))
        {
            return "'id' must be LicenseRef-permission-<n>";
        }

        if (grantor.Length == 0 || scope.Length == 0)
        {
            return "'grantor' and 'scope' must be non-empty";
        }

        if (date.Length != 10 || !DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            return "'date' must be a date, yyyy-MM-dd";
        }

        if (!item.TryGetProperty("redistributable", out JsonElement flag) || flag.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return "'redistributable' must be true or false";
        }

        record = new PermissionRecord(id, grantor, date, scope, flag.ValueKind == JsonValueKind.True);
        return null;
    }

    private static string TextOf(JsonElement item, string property)
    {
        return item.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String ? (value.GetString() ?? string.Empty).Trim() : string.Empty;
    }
}

/// <summary>A finding of the license rules; errors reject, warnings only inform.</summary>
/// <param name="Code">The rule code, <c>LICnnn</c>.</param>
/// <param name="IsError">Whether the finding rejects the entry.</param>
/// <param name="Message">What is wrong.</param>
internal sealed record LicenseFinding(string Code, bool IsError, string Message)
{
    /// <summary>Formats the finding as <c>file(line): error|warning CODE: message</c>.</summary>
    /// <param name="file">The file the finding is reported against.</param>
    /// <param name="line">The 1-based line, or 0.</param>
    /// <returns>The formatted finding.</returns>
    public string Format(string file, int line = 0)
    {
        string location = line > 0 ? FormattableString.Invariant($"{file}({line})") : file;
        return FormattableString.Invariant($"{location}: {(IsError ? "error" : "warning")} {Code}: {Message}");
    }
}

/// <summary>What the license rules need to know about one corpus file.</summary>
/// <param name="License">The license expression.</param>
/// <param name="Source">The source: <c>team</c> or a URL.</param>
/// <param name="Redistributable">Whether the entry is marked redistributable.</param>
/// <param name="ProducerApplication">The producing application.</param>
/// <param name="ProducerVersion">The version of the producing application.</param>
/// <param name="Attribution">The attribution text.</param>
/// <param name="Notes">The notes (the purpose of a team-authored file).</param>
internal sealed record LicenseSubject(string License, string Source, bool Redistributable, string ProducerApplication, string ProducerVersion, string Attribution, string? Notes);

/// <summary>The outcome of the license rules for one corpus file.</summary>
/// <param name="Findings">The findings in deterministic order.</param>
/// <param name="Embeddable">Whether the file may be embedded in packages or samples; false for copyleft, restricted and permission-based licenses (FR-TST-072) and for invalid expressions.</param>
/// <param name="Redistributable">Whether the license allows redistributing the file (FR-TST-071).</param>
/// <param name="AttributionRequired">Whether redistribution needs a notice (FR-TST-076).</param>
internal sealed record LicenseVerdict(IReadOnlyList<LicenseFinding> Findings, bool Embeddable, bool Redistributable, bool AttributionRequired)
{
    /// <summary>Gets a value that tells whether any finding is an error.</summary>
    public bool HasErrors => Findings.Any(static f => f.IsError);
}

/// <summary>
/// The license rules of the corpus (spec 36 section 4.4, T36.02.06):
/// <list type="bullet">
/// <item>LIC001 the expression is empty or not valid SPDX syntax; LIC002 a license id is not in the pinned list; LIC007 an exception id is not in it (FR-TST-070).</item>
/// <item>LIC003 a <c>LicenseRef</c> that is not <c>LicenseRef-permission-&lt;n&gt;</c>; LIC004 a permission that <c>corpus/permissions.json</c> does not record (FR-TST-070).</item>
/// <item>LIC005 a team-authored file that is not licensed MIT or CC0-1.0 only (FR-TST-075).</item>
/// <item>LIC006 the entry is marked redistributable but its license (or permission) does not allow it (FR-TST-071).</item>
/// <item>LIC010 a team file made with PowerPoint or LibreOffice without the tool version or the purpose (FR-TST-075); warning LIC011 without the author.</item>
/// <item>warning LIC008 a deprecated license id; warning LIC020 a redistributable file whose license needs attribution but whose attribution is 'none' (FR-TST-076).</item>
/// <item>LIC030 (check-licenses) a non-embeddable file without the manual tag <see cref="NonEmbeddableTag"/> (FR-TST-072).</item>
/// <item>LIC050 <c>corpus/permissions.json</c> is not valid.</item>
/// </list>
/// A copyleft file may be used for testing and may be redistributed inside the corpus store, but it is flagged with the
/// tag <see cref="NonEmbeddableTag"/>: it never goes into a package or a sample. For <c>OR</c> the recipient chooses, so
/// the file is embeddable when one alternative is; for <c>AND</c> every part must be.
/// </summary>
internal static class LicenseChecker
{
    /// <summary>The manual tag that flags a file as not embeddable in packages and samples (FR-TST-072).</summary>
    public const string NonEmbeddableTag = "license:non-embeddable";

    private static readonly string[] s_teamLicenses = ["MIT", "CC0-1.0"];

    /// <summary>Applies the license rules to a file.</summary>
    /// <param name="subject">The facts about the file.</param>
    /// <param name="list">The pinned SPDX list.</param>
    /// <param name="permissions">The recorded permissions.</param>
    /// <returns>The verdict.</returns>
    public static LicenseVerdict Evaluate(LicenseSubject subject, SpdxLicenseList list, PermissionRegistry permissions)
    {
        List<LicenseFinding> findings = [];
        if (!SpdxExpressionParser.TryParse(subject.License, out SpdxNode? node, out string? error) || node is null)
        {
            findings.Add(new LicenseFinding("LIC001", true, FormattableString.Invariant($"'{Clip(subject.License)}' is not a valid SPDX license expression: {error}")));
            return new LicenseVerdict(findings, false, false, false);
        }

        Flags flags = Walk(node, list, permissions, findings);
        if (flags.Valid)
        {
            CheckTeamLicense(subject, node, findings);
            CheckRedistribution(subject, flags, findings);
            CheckAttribution(subject, flags, findings);
        }

        CheckTeamRecords(subject, findings);
        List<LicenseFinding> distinct = [.. findings.DistinctBy(static f => (f.Code, f.Message))
            .OrderBy(static f => f.Code, StringComparer.Ordinal)
            .ThenBy(static f => f.Message, StringComparer.Ordinal)];
        return new LicenseVerdict(distinct, flags.Valid && flags.Embeddable, flags.Valid && flags.Redistributable, flags.Valid && flags.Attribution);
    }

    /// <summary>Tells whether a producer string names PowerPoint or LibreOffice (FR-TST-075).</summary>
    /// <param name="application">The producing application.</param>
    /// <returns><see langword="true"/> for PowerPoint and LibreOffice.</returns>
    public static bool IsTeamTool(string application)
    {
        return application.Contains("PowerPoint", StringComparison.OrdinalIgnoreCase) || application.Contains("LibreOffice", StringComparison.OrdinalIgnoreCase);
    }

    private static Flags Walk(SpdxNode node, SpdxLicenseList list, PermissionRegistry permissions, List<LicenseFinding> findings)
    {
        switch (node)
        {
            case SpdxAnd and:
                Flags left = Walk(and.Left, list, permissions, findings);
                Flags right = Walk(and.Right, list, permissions, findings);
                return new Flags(left.Valid && right.Valid, left.Embeddable && right.Embeddable, left.Redistributable && right.Redistributable, left.Attribution || right.Attribution);
            case SpdxOr or:
                Flags first = Walk(or.Left, list, permissions, findings);
                Flags second = Walk(or.Right, list, permissions, findings);
                bool valid = first.Valid && second.Valid;
                return new Flags(valid, first.Embeddable || second.Embeddable, first.Redistributable || second.Redistributable, first.Attribution && second.Attribution);
            case SpdxWith with:
                Flags license = Walk(with.License, list, permissions, findings);
                if (!list.Exceptions.Contains(with.Exception))
                {
                    findings.Add(new LicenseFinding("LIC007", true, UnknownMessage("exception id", with.Exception, list)));
                    return license with { Valid = false };
                }

                return license;
            case SpdxLicenseId id:
                return WalkLicense(id, list, findings);
            case SpdxLicenseRef reference:
                return WalkReference(reference, permissions, findings);
            default:
                throw new InvalidOperationException("Unsupported SPDX node.");
        }
    }

    private static Flags WalkLicense(SpdxLicenseId id, SpdxLicenseList list, List<LicenseFinding> findings)
    {
        if (!list.Licenses.TryGetValue(id.Id, out SpdxLicense? license))
        {
            findings.Add(new LicenseFinding("LIC002", true, UnknownMessage("license id", id.Id, list)));
            return new Flags(false, false, false, false);
        }

        if (license.Deprecated)
        {
            string hint = license.ReplacedBy is null ? string.Empty : "; use '" + license.ReplacedBy + "'";
            findings.Add(new LicenseFinding("LIC008", false, FormattableString.Invariant($"the license id '{license.Id}' is deprecated by SPDX{hint}")));
        }

        bool embeddable = license.Category is LicenseCategory.Permissive or LicenseCategory.PublicDomain;
        bool redistributable = license.Category != LicenseCategory.Restricted;
        return new Flags(true, embeddable, redistributable, license.AttributionRequired);
    }

    private static Flags WalkReference(SpdxLicenseRef reference, PermissionRegistry permissions, List<LicenseFinding> findings)
    {
        if (!PermissionRegistry.IsPermissionReference(reference.Id))
        {
            findings.Add(new LicenseFinding("LIC003", true, FormattableString.Invariant($"'{Clip(reference.Id)}' is not a valid reference: the only reference a corpus file may use is LicenseRef-permission-<n>, a recorded written permission")));
            return new Flags(false, false, false, false);
        }

        PermissionRecord? record = permissions.Find(reference.Id);
        if (record is null)
        {
            findings.Add(new LicenseFinding("LIC004", true, FormattableString.Invariant($"the permission '{reference.Id}' is not recorded in {PermissionRegistry.RelativePath}; record who gave it, when, for what and whether the files may be redistributed")));
            return new Flags(false, false, false, false);
        }

        return new Flags(true, false, record.Redistributable, true);
    }

    private static void CheckTeamLicense(LicenseSubject subject, SpdxNode node, List<LicenseFinding> findings)
    {
        if (!string.Equals(subject.Source, "team", StringComparison.Ordinal))
        {
            return;
        }

        bool onlyAllowed = SpdxExpressionParser.Leaves(node).All(static leaf => leaf is SpdxLicenseId { OrLater: false } id && Array.Exists(s_teamLicenses, allowed => string.Equals(allowed, id.Id, StringComparison.Ordinal)));
        if (!onlyAllowed)
        {
            findings.Add(new LicenseFinding("LIC005", true, FormattableString.Invariant($"a file the PowerSharp team authored must be licensed MIT or CC0-1.0 (FR-TST-075), not '{Clip(subject.License)}'")));
        }
    }

    private static void CheckRedistribution(LicenseSubject subject, Flags flags, List<LicenseFinding> findings)
    {
        if (subject.Redistributable && !flags.Redistributable)
        {
            findings.Add(new LicenseFinding("LIC006", true, FormattableString.Invariant($"the file is marked redistributable but '{Clip(subject.License)}' does not allow redistribution (FR-TST-071); leave --redistributable out")));
        }
    }

    private static void CheckAttribution(LicenseSubject subject, Flags flags, List<LicenseFinding> findings)
    {
        if (subject.Redistributable && flags.Attribution && string.Equals(subject.Attribution.Trim(), "none", StringComparison.OrdinalIgnoreCase))
        {
            findings.Add(new LicenseFinding("LIC020", false, FormattableString.Invariant($"'{Clip(subject.License)}' requires attribution for a redistributed file, but the attribution is 'none' (FR-TST-076); give --attribution")));
        }
    }

    private static void CheckTeamRecords(LicenseSubject subject, List<LicenseFinding> findings)
    {
        if (!string.Equals(subject.Source, "team", StringComparison.Ordinal) || !IsTeamTool(subject.ProducerApplication))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(subject.ProducerVersion) || string.Equals(subject.ProducerVersion, "unknown", StringComparison.OrdinalIgnoreCase))
        {
            findings.Add(new LicenseFinding("LIC010", true, "a file the team created with PowerPoint or LibreOffice records the tool version (--producer-version) (FR-TST-075)"));
        }

        if (string.IsNullOrWhiteSpace(subject.Notes))
        {
            findings.Add(new LicenseFinding("LIC010", true, "a file the team created with PowerPoint or LibreOffice records its purpose (--notes) (FR-TST-075)"));
        }

        if (string.Equals(subject.Attribution.Trim(), "none", StringComparison.OrdinalIgnoreCase))
        {
            findings.Add(new LicenseFinding("LIC011", false, "record the author of a team file in --attribution (FR-TST-075)"));
        }
    }

    private static string UnknownMessage(string kind, string id, SpdxLicenseList list)
    {
        string? canonical = list.FindIgnoringCase(id);
        string hint = canonical is not null && !string.Equals(canonical, id, StringComparison.Ordinal)
            ? "; SPDX spells it '" + canonical + "'"
            : "; add it to eng/spdx-licenses.json after a policy decision if it is a real SPDX id";
        return FormattableString.Invariant($"the {kind} '{Clip(id)}' is not in the pinned SPDX list (version {list.Version}){hint}");
    }

    private static string Clip(string text)
    {
        return text.Length <= 80 ? text : text[..80] + "...";
    }

    private readonly record struct Flags(bool Valid, bool Embeddable, bool Redistributable, bool Attribution);
}
