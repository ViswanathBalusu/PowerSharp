// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Frozen;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PowerSharp.Testing.Harness;

/// <summary>What a normalization rule accepts. The code of the harness implements each kind; the rules of the JSON files switch a kind on for a scope and give the reason.</summary>
public enum NormalizationKind
{
    /// <summary>Other prefixes for the same namespaces, and other places of the declarations (NR-36-01).</summary>
    NamespacePrefixes,

    /// <summary>Another order of the attributes of an element (NR-36-02).</summary>
    AttributeOrder,

    /// <summary>An attribute that is equal to its listed schema default on one side and absent on the other (NR-36-03).</summary>
    SchemaDefaults,

    /// <summary>Another lexical form of the same value of a listed type (NR-36-04).</summary>
    TypedValues,

    /// <summary>Another relationship ID for the same source, type and target (NR-36-05).</summary>
    RelationshipIds,

    /// <summary>Another order of the children of a listed element (NR-36-06).</summary>
    UnorderedChildren,

    /// <summary>A prefix list that names the same namespaces (NR-36-07).</summary>
    NamespaceSets,

    /// <summary>Whitespace between the children of a listed element with element-only content (NR-36-08).</summary>
    InsignificantWhitespace,

    /// <summary>The XML declaration, comments and processing instructions (NR-36-09).</summary>
    PrologAndComments,

    /// <summary>Entry order, compression and timestamps of the ZIP container (NR-36-10).</summary>
    ZipContainer,

    /// <summary>Other <c>Default</c> and <c>Override</c> entries that give every part the same content type (NR-36-11).</summary>
    ContentTypeForm,

    /// <summary>Another order of the relationships of a source (NR-36-12).</summary>
    RelationshipOrder,

    /// <summary>A value rounded to the precision the model stores (NR-36-13).</summary>
    ModelPrecision,

    /// <summary>A numeric difference within the tolerance of the rule, for the attributes the rule names (FR-TST-118).</summary>
    Tolerance,

    /// <summary>An element without attributes and content that only the actual side has, where the scope names its parent in <c>elements</c> and itself in <c>children</c>.</summary>
    AddedEmptyElement,

    /// <summary>A part, with its relationship, that only the actual side has, of a content type that the scope lists.</summary>
    AddedPart,
}

/// <summary>
/// A documented normalization (SR-TST-010, spec 36 section 6.2): the one thing that lets the diff accept a difference, and the reason it may.
/// </summary>
/// <param name="Id">The rule ID, <c>NR-&lt;chapter&gt;-&lt;nn&gt;</c>.</param>
/// <param name="Chapter">The owning chapter.</param>
/// <param name="Normalization">What the rule accepts.</param>
/// <param name="Scope">Where it applies.</param>
/// <param name="Description">The accepted difference.</param>
/// <param name="Justification">Why the difference has no meaning, and what stays reported.</param>
/// <param name="Tolerance">The largest accepted numeric difference, for <see cref="NormalizationKind.Tolerance"/> only.</param>
public sealed record NormalizationRule(
    string Id,
    int Chapter,
    NormalizationKind Normalization,
    NormalizationScope Scope,
    string Description,
    string Justification,
    decimal? Tolerance);

/// <summary>Where a normalization rule applies: content types, elements and attributes. A part that is not stated does not restrict the rule.</summary>
public sealed class NormalizationScope
{
    private readonly FrozenSet<string>? _contentTypes;
    private readonly NamePattern? _elements;
    private readonly NamePattern? _exceptElements;
    private readonly NamePattern? _attributes;

    internal NormalizationScope(FrozenSet<string>? contentTypes, NamePattern? elements, NamePattern? exceptElements, NamePattern? attributes)
    {
        _contentTypes = contentTypes;
        _elements = elements;
        _exceptElements = exceptElements;
        _attributes = attributes;
    }

    internal bool Names(NormalizationKind kind)
    {
        // A rule that gives up order, or allows a number to change, must say where: it never applies to everything.
        return kind switch
        {
            NormalizationKind.UnorderedChildren or NormalizationKind.InsignificantWhitespace => _elements is { MatchesAll: false },
            NormalizationKind.Tolerance or NormalizationKind.AddedEmptyElement => _elements is { MatchesAll: false } && _attributes is { MatchesAll: false },
            NormalizationKind.AddedPart => _contentTypes is not null,
            _ => true,
        };
    }

    internal bool Matches(string? contentType, XName? element, XName? attribute)
    {
        return (_contentTypes is null || (contentType is not null && _contentTypes.Contains(contentType)))
            && (_elements is null || _elements.Matches(element))
            && (_exceptElements is null || !_exceptElements.Matches(element))
            && (_attributes is null || _attributes.Matches(attribute));
    }
}

/// <summary>A list of names of the tables: <c>a:off</c>, every name of a namespace (<c>a:*</c>) or every name (<c>*</c>).</summary>
internal sealed class NamePattern
{
    private readonly HashSet<XName> _names = [];
    private readonly HashSet<XNamespace> _namespaces = [];

    public bool MatchesAll { get; private set; }

    public bool Matches(XName? name)
    {
        return MatchesAll || (name is not null && (_names.Contains(name) || _namespaces.Contains(name.Namespace)));
    }

    public void Add(string text, IReadOnlyDictionary<string, string[]> namespaces, Func<string, NormalizationProfileException> fail)
    {
        if (string.Equals(text, "*", StringComparison.Ordinal))
        {
            MatchesAll = true;
            return;
        }

        foreach (XName name in Expand(text, namespaces, fail))
        {
            if (string.Equals(name.LocalName, NormalizationProfile.AnyLocalName, StringComparison.Ordinal))
            {
                _namespaces.Add(name.Namespace);
            }
            else
            {
                _names.Add(name);
            }
        }
    }

    // One name for each namespace of the prefix, so that a table line serves the Transitional and the Strict vocabulary.
    public static IEnumerable<XName> Expand(string text, IReadOnlyDictionary<string, string[]> namespaces, Func<string, NormalizationProfileException> fail)
    {
        int colon = text.IndexOf(':', StringComparison.Ordinal);
        string local = text[(colon + 1)..];
        if (string.Equals(local, "*", StringComparison.Ordinal) && colon > 0)
        {
            local = NormalizationProfile.AnyLocalName;
        }

        if (local.Length == 0 || local.Contains(':', StringComparison.Ordinal) || local.Contains('*', StringComparison.Ordinal))
        {
            throw fail("'" + text + "' is not a name of the form prefix:name, prefix:* or name");
        }

        if (colon < 0)
        {
            return [XName.Get(local)];
        }

        return namespaces.TryGetValue(text[..colon], out string[]? uris)
            ? [.. uris.Select(uri => XNamespace.Get(uri).GetName(local))]
            : throw fail("'" + text + "' uses a prefix that no 'namespaces' section defines");
    }
}

/// <summary>A normalization file is wrong. This is an error of the repository data, not a failed assertion about the code under test.</summary>
public sealed class NormalizationProfileException : Exception
{
    /// <summary>Initializes a new instance.</summary>
    public NormalizationProfileException()
        : base("A normalization file is wrong.")
    {
    }

    /// <summary>Initializes a new instance.</summary>
    /// <param name="message">The message.</param>
    public NormalizationProfileException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public NormalizationProfileException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// The normalization rules and the tables of attribute types and schema defaults that the semantic diff works with (T36.03.02, T36.03.03, SR-TST-010). They are the JSON files of
/// <c>tests/PowerSharp.Conformance/Normalizations</c>, which are compiled into this assembly; a chapter adds its own file there, and no code changes.
/// </summary>
/// <remarks>
/// <para>
/// A file is an object with any of these sections: <c>namespaces</c> (prefix to its Transitional and Strict URI), <c>rules</c>, <c>types</c>, <c>defaults</c> and
/// <c>notDefaults</c>. All files are read together, so one can use the prefixes of another. A line that contradicts or repeats another, an unknown property, an unknown prefix, a
/// rule without a justification, and a default that <c>notDefaults</c> refuses are errors: a table that is read wrongly could hide a difference.
/// </para>
/// </remarks>
public sealed partial class NormalizationProfile
{
    internal const string AnyLocalName = "_any_";

    private const string ResourcePrefix = "Normalizations/";

    private static readonly Lazy<NormalizationProfile> s_default = new(static () => new NormalizationProfile(ReadResources(), []));

    private readonly IReadOnlyList<KeyValuePair<string, string>> _sources;
    private readonly FrozenSet<string> _excluded;
    private readonly NormalizationRule[][] _rulesByKind;
    private readonly Dictionary<string, string[]> _namespaces = new(StringComparer.Ordinal);
    private readonly Dictionary<XNamespace, string> _prefixes = [];
    private readonly Dictionary<XName, Dictionary<XName, XmlValueKind>> _types = [];
    private readonly Dictionary<XName, XmlValueKind> _typesOnAnyElement = [];
    private readonly Dictionary<XName, XmlValueKind> _textTypes = [];
    private readonly Dictionary<XName, Dictionary<XName, string>> _defaults = [];
    private readonly Dictionary<(XName Element, XName Attribute), string> _notDefaults = [];

    private NormalizationProfile(IReadOnlyList<KeyValuePair<string, string>> sources, IEnumerable<string> excluded)
    {
        _sources = sources;
        _excluded = excluded.ToFrozenSet(StringComparer.Ordinal);
        List<NormalizationRule> rules = [];
        List<JsonDocument> documents = [];
        try
        {
            foreach ((string name, string json) in sources)
            {
                documents.Add(Parse(name, json));
            }

            ForEach(documents, "namespaces", ReadNamespaces);
            ForEach(documents, "rules", (section, file) => ReadRules(section, file, rules));
            ForEach(documents, "types", ReadTypes);
            ForEach(documents, "notDefaults", ReadNotDefaults);
            ForEach(documents, "defaults", ReadDefaults);
        }
        finally
        {
            documents.ForEach(static d => d.Dispose());
        }

        rules.Sort(static (a, b) => string.CompareOrdinal(a.Id, b.Id));
        Rules = [.. rules.Where(r => !_excluded.Contains(r.Id))];
        _rulesByKind = [.. Enum.GetValues<NormalizationKind>().Select(kind => Rules.Where(r => r.Normalization == kind).ToArray())];
    }

    /// <summary>Gets the profile of the repository: every file of <c>tests/PowerSharp.Conformance/Normalizations</c>.</summary>
    /// <exception cref="NormalizationProfileException">A file is wrong.</exception>
    public static NormalizationProfile Default => s_default.Value;

    /// <summary>Gets the rules in the order of their IDs.</summary>
    public IReadOnlyList<NormalizationRule> Rules { get; }

    /// <summary>Reads a profile from JSON text.</summary>
    /// <param name="files">The files: a name for messages and the text of each.</param>
    /// <returns>The profile, with nothing but the content of these files.</returns>
    /// <exception cref="NormalizationProfileException">A file is wrong.</exception>
    public static NormalizationProfile Parse(params IEnumerable<KeyValuePair<string, string>> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        return new NormalizationProfile([.. files], []);
    }

    /// <summary>Adds a file, for a harness with rules of its own (the cross-format round trips of FR-TST-096, for example).</summary>
    /// <param name="name">The name of the file, for messages.</param>
    /// <param name="json">The text of the file.</param>
    /// <returns>A profile with the rules and tables of this one and of the file.</returns>
    /// <exception cref="NormalizationProfileException">The file is wrong or contradicts the profile.</exception>
    public NormalizationProfile With(string name, string json)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(json);
        return new NormalizationProfile([.. _sources, new(name, json)], _excluded);
    }

    /// <summary>Removes a rule, so that the differences it accepts are failures.</summary>
    /// <param name="ruleId">The rule ID.</param>
    /// <returns>A profile without the rule.</returns>
    /// <exception cref="ArgumentException">The profile has no such rule.</exception>
    public NormalizationProfile Without(string ruleId)
    {
        ArgumentNullException.ThrowIfNull(ruleId);
        return Rules.Any(r => string.Equals(r.Id, ruleId, StringComparison.Ordinal))
            ? new NormalizationProfile(_sources, [.. _excluded, ruleId])
            : throw new ArgumentException("The profile has no rule '" + ruleId + "'.", nameof(ruleId));
    }

    /// <summary>Finds the rule that accepts a kind of difference at a place.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="contentType">The content type of the part, or <see langword="null"/> when it is not known.</param>
    /// <param name="element">The element, if the difference is at one.</param>
    /// <param name="attribute">The attribute, if the difference is at one.</param>
    /// <returns>The first rule in the order of the IDs whose scope matches, or <see langword="null"/>: then the difference is a failure.</returns>
    public NormalizationRule? FindRule(NormalizationKind kind, string? contentType = null, XName? element = null, XName? attribute = null)
    {
        foreach (NormalizationRule rule in _rulesByKind[(int)kind])
        {
            if (rule.Scope.Matches(contentType, element, attribute))
            {
                return rule;
            }
        }

        return null;
    }

    /// <summary>Gets the type of an attribute value.</summary>
    /// <param name="element">The element.</param>
    /// <param name="attribute">The attribute.</param>
    /// <returns>The type, <see cref="XmlValueKind.Text"/> when no table lists the attribute.</returns>
    public XmlValueKind GetAttributeKind(XName element, XName attribute)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(attribute);
        if (_types.TryGetValue(element, out Dictionary<XName, XmlValueKind>? attributes) && attributes.TryGetValue(attribute, out XmlValueKind kind))
        {
            return kind;
        }

        // An attribute without a namespace belongs to its element, so only a qualified one can be listed for every element.
        return attribute.Namespace != XNamespace.None
            && (_typesOnAnyElement.TryGetValue(attribute, out kind) || _typesOnAnyElement.TryGetValue(attribute.Namespace.GetName(AnyLocalName), out kind))
                ? kind
                : XmlValueKind.Text;
    }

    /// <summary>Gets the type of the text of an element.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The type, <see cref="XmlValueKind.Text"/> when no table lists the element.</returns>
    public XmlValueKind GetTextKind(XName element)
    {
        return _textTypes.GetValueOrDefault(element, XmlValueKind.Text);
    }

    /// <summary>Gets the schema default of an attribute that counts as an absent attribute (FR-TST-111).</summary>
    /// <param name="element">The element.</param>
    /// <param name="attribute">The attribute.</param>
    /// <returns>The canonical default, or <see langword="null"/> when no table lists one.</returns>
    public string? GetDefault(XName element, XName attribute)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(attribute);
        return _defaults.TryGetValue(element, out Dictionary<XName, string>? attributes) ? attributes.GetValueOrDefault(attribute) : null;
    }

    /// <summary>Gives a name as a path step writes it: with the prefix of the tables, or as <c>Q{uri}name</c> for a namespace they do not list.</summary>
    /// <param name="name">The expanded name.</param>
    /// <returns>The text.</returns>
    public string Display(XName name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.Namespace == XNamespace.None
            ? name.LocalName
            : _prefixes.TryGetValue(name.Namespace, out string? prefix) ? prefix + ":" + name.LocalName : "Q{" + name.NamespaceName + "}" + name.LocalName;
    }

    [GeneratedRegex("^NR-([0-9]{2})-[0-9]{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex RuleIdPattern();

    private static List<KeyValuePair<string, string>> ReadResources()
    {
        Assembly assembly = typeof(NormalizationProfile).Assembly;
        List<KeyValuePair<string, string>> files = [];
        foreach (string name in assembly.GetManifestResourceNames().Where(static n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
            files.Add(new(name, reader.ReadToEnd()));
        }

        return files;
    }

    private static JsonDocument Parse(string name, string json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });
        }
        catch (JsonException ex)
        {
            throw new NormalizationProfileException(name + ": " + ex.Message, ex);
        }

        CheckProperties(document.RootElement, name, ["schemaVersion", "description", "namespaces", "rules", "types", "defaults", "notDefaults"]);
        return document;
    }

    private void ForEach(List<JsonDocument> documents, string section, Action<JsonElement, string> read)
    {
        for (int i = 0; i < documents.Count; i++)
        {
            if (documents[i].RootElement.TryGetProperty(section, out JsonElement element))
            {
                read(element, _sources[i].Key + ": " + section);
            }
        }
    }

    private static void CheckProperties(JsonElement element, string where, string[] known)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw Error(where, "expected an object");
        }

        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (Array.IndexOf(known, property.Name) < 0)
            {
                throw Error(where, "unknown property '" + property.Name + "'");
            }
        }
    }

    private static NormalizationProfileException Error(string where, string problem)
    {
        return new NormalizationProfileException(where + ": " + problem + ".");
    }

    private static string RequiredText(JsonElement element, string property, string where)
    {
        return element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!
            : throw Error(where, "'" + property + "' must be a text that is not empty");
    }

    private static int RequiredChapter(JsonElement element, string where)
    {
        return element.TryGetProperty("chapter", out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int chapter) && chapter is >= 0 and <= 99
            ? chapter
            : throw Error(where, "'chapter' must be the number of the owning chapter");
    }

    private static string[] RequiredTexts(JsonElement element, string property, string where)
    {
        string[] texts = element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.Array
            ? [.. value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? item.GetString()! : string.Empty)]
            : [];
        return texts.Length > 0 && !texts.Contains(string.Empty, StringComparer.Ordinal) ? texts : throw Error(where, "'" + property + "' must be a list of texts with at least one item");
    }

    private static T ParseEnum<T>(string text, string where)
        where T : struct, Enum
    {
        // Names only, in camel case: Enum.TryParse alone would also take numbers and any case.
        return text.Length > 0 && char.IsAsciiLetterLower(text[0]) && Enum.TryParse(char.ToUpperInvariant(text[0]) + text[1..], ignoreCase: false, out T value) && Enum.IsDefined(value)
            ? value
            : throw Error(where, "'" + text + "' is not a " + typeof(T).Name);
    }

    private void ReadNamespaces(JsonElement section, string where)
    {
        foreach (JsonProperty property in section.EnumerateObject())
        {
            string[] uris = property.Value.ValueKind == JsonValueKind.Array ? [.. property.Value.EnumerateArray().Select(static u => u.GetString() ?? string.Empty)] : [];
            if (uris.Length == 0 || uris.Contains(string.Empty, StringComparer.Ordinal))
            {
                throw Error(where, "the prefix '" + property.Name + "' needs a list of URIs");
            }

            if (!_namespaces.TryAdd(property.Name, uris))
            {
                throw Error(where, "the prefix '" + property.Name + "' is already defined");
            }

            foreach (string uri in uris)
            {
                if (!_prefixes.TryAdd(uri, property.Name))
                {
                    throw Error(where, "the namespace '" + uri + "' already has a prefix");
                }
            }
        }
    }

    private void ReadRules(JsonElement section, string where, List<NormalizationRule> rules)
    {
        foreach (JsonElement entry in section.EnumerateArray())
        {
            CheckProperties(entry, where, ["id", "chapter", "normalization", "scope", "description", "justification", "tolerance"]);
            string id = RequiredText(entry, "id", where);
            string at = where + ": " + id;
            int chapter = RequiredChapter(entry, at);
            if (RuleIdPattern().Match(id) is not { Success: true } match || int.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture) != chapter)
            {
                throw Error(at, "the ID must be NR-<chapter>-<nn> with the number of the owning chapter");
            }

            if (rules.Exists(r => string.Equals(r.Id, id, StringComparison.Ordinal)))
            {
                throw Error(at, "the rule is defined twice");
            }

            NormalizationKind kind = ParseEnum<NormalizationKind>(RequiredText(entry, "normalization", at), at);
            if (!entry.TryGetProperty("scope", out JsonElement scopeElement))
            {
                throw Error(at, "the rule has no scope");
            }

            NormalizationScope scope = ReadScope(scopeElement, at);
            if (!scope.Names(kind))
            {
                throw Error(at, "a rule of this kind must name its elements (and its attributes when it has a tolerance)");
            }

            decimal? tolerance = entry.TryGetProperty("tolerance", out JsonElement t) && t.ValueKind == JsonValueKind.Number ? t.GetDecimal() : null;
            if (tolerance is null == (kind == NormalizationKind.Tolerance) || tolerance < 0)
            {
                throw Error(at, "'tolerance' is a number that is not negative, for the kind 'tolerance' only");
            }

            rules.Add(new NormalizationRule(id, chapter, kind, scope, RequiredText(entry, "description", at), RequiredText(entry, "justification", at), tolerance));
        }
    }

    private NormalizationScope ReadScope(JsonElement element, string where)
    {
        CheckProperties(element, where, ["contentTypes", "elements", "exceptElements", "attributes", "children"]);
        if (!element.EnumerateObject().Any())
        {
            throw Error(where, "the scope is empty; write \"contentTypes\": [\"*\"] for a rule that applies everywhere");
        }

        FrozenSet<string>? contentTypes = null;
        if (element.TryGetProperty("contentTypes", out _))
        {
            string[] listed = RequiredTexts(element, "contentTypes", where);
            contentTypes = listed is ["*"] ? null : listed.ToFrozenSet(StringComparer.Ordinal);
        }

        return new NormalizationScope(contentTypes, Pattern("elements"), Pattern("exceptElements"), Pattern("attributes") ?? Pattern("children"));

        NamePattern? Pattern(string property)
        {
            if (!element.TryGetProperty(property, out _))
            {
                return null;
            }

            NamePattern pattern = new();
            foreach (string name in RequiredTexts(element, property, where))
            {
                pattern.Add(name, _namespaces, problem => Error(where, problem));
            }

            return pattern;
        }
    }

    private void ReadTypes(JsonElement section, string where)
    {
        foreach (JsonElement entry in section.EnumerateArray())
        {
            CheckProperties(entry, where, ["source", "elements", "attributes", "text"]);
            string at = where + ": " + RequiredText(entry, "source", where);
            foreach (string text in RequiredTexts(entry, "elements", at))
            {
                bool any = string.Equals(text, "*", StringComparison.Ordinal);
                foreach (XName element in any ? [XName.Get(AnyLocalName)] : NamePattern.Expand(text, _namespaces, p => Error(at, p)))
                {
                    if (entry.TryGetProperty("text", out JsonElement textKind))
                    {
                        if (any || !_textTypes.TryAdd(element, ParseEnum<XmlValueKind>(textKind.GetString() ?? string.Empty, at)))
                        {
                            throw Error(at, "the text of '" + text + "' has a type already, or the line names no element");
                        }
                    }

                    if (entry.TryGetProperty("attributes", out JsonElement attributes))
                    {
                        AddTypes(any ? _typesOnAnyElement : GetOrAdd(_types, element), attributes, any, text, at);
                    }
                }
            }
        }
    }

    private void AddTypes(Dictionary<XName, XmlValueKind> table, JsonElement attributes, bool anyElement, string element, string where)
    {
        foreach (JsonProperty property in attributes.EnumerateObject())
        {
            foreach (XName attribute in NamePattern.Expand(property.Name, _namespaces, p => Error(where, p)))
            {
                if (anyElement && attribute.Namespace == XNamespace.None)
                {
                    throw Error(where, "the attribute '" + property.Name + "' has no namespace, so its type depends on the element");
                }

                if (!table.TryAdd(attribute, ParseEnum<XmlValueKind>(property.Value.GetString() ?? string.Empty, where)))
                {
                    throw Error(where, element + "@" + property.Name + " has a type already");
                }
            }
        }
    }

    private void ReadNotDefaults(JsonElement section, string where)
    {
        foreach (JsonElement entry in section.EnumerateArray())
        {
            CheckProperties(entry, where, ["elements", "attributes", "reason"]);
            string reason = RequiredText(entry, "reason", where);
            foreach (XName element in RequiredTexts(entry, "elements", where).SelectMany(e => NamePattern.Expand(e, _namespaces, p => Error(where, p))))
            {
                foreach (XName attribute in RequiredTexts(entry, "attributes", where).SelectMany(a => NamePattern.Expand(a, _namespaces, p => Error(where, p))))
                {
                    _notDefaults[(element, attribute)] = reason;
                }
            }
        }
    }

    private void ReadDefaults(JsonElement section, string where)
    {
        foreach (JsonElement entry in section.EnumerateArray())
        {
            CheckProperties(entry, where, ["source", "chapter", "elements", "attributes"]);
            string at = where + ": " + RequiredText(entry, "source", where);
            _ = RequiredChapter(entry, at);
            if (!entry.TryGetProperty("attributes", out JsonElement attributes))
            {
                throw Error(at, "the line has no attributes");
            }

            foreach (string text in RequiredTexts(entry, "elements", at))
            {
                foreach (XName element in NamePattern.Expand(text, _namespaces, p => Error(at, p)))
                {
                    foreach (JsonProperty property in attributes.EnumerateObject())
                    {
                        foreach (XName attribute in NamePattern.Expand(property.Name, _namespaces, p => Error(at, p)))
                        {
                            AddDefault(element, attribute, property.Value.GetString() ?? throw Error(at, "a default must be a text"), text + "@" + property.Name, at);
                        }
                    }
                }
            }
        }
    }

    private void AddDefault(XName element, XName attribute, string value, string name, string where)
    {
        if (_notDefaults.TryGetValue((element, attribute), out string? reason))
        {
            throw Error(where, name + " must not be listed as a default: " + reason);
        }

        XmlValueKind kind = GetAttributeKind(element, attribute);
        if (kind is XmlValueKind.RelationshipId or XmlValueKind.NamespacePrefixes or XmlValueKind.QualifiedName or XmlValueKind.QualifiedNames)
        {
            throw Error(where, name + " depends on its context and cannot have a default");
        }

        if (!GetOrAdd(_defaults, element).TryAdd(attribute, ValueNormalizers.Normalize(kind, value)))
        {
            throw Error(where, name + " has a default already");
        }
    }

    private static Dictionary<XName, TValue> GetOrAdd<TValue>(Dictionary<XName, Dictionary<XName, TValue>> table, XName key)
    {
        if (!table.TryGetValue(key, out Dictionary<XName, TValue>? value))
        {
            table.Add(key, value = []);
        }

        return value;
    }
}
