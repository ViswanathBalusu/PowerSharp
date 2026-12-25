// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;

namespace PowerSharp.Testing.Conformance;

/// <summary>
/// A RELAX NG schema in the XML syntax and a validator for it (T23.22.01, FR-ODP-431), because .NET has none. It works with derivatives of patterns, as the
/// method that James Clark published for RELAX NG does, and covers the constructs that the schemas of OpenDocument use; a schema with another construct is refused.
/// </summary>
/// <remarks>
/// <para>The datatypes are those of XML Schema Part 2 as .NET implements them, with their facets. A <c>QName</c> is checked by its form only. The types
/// <c>ID</c> and <c>IDREF</c> are names; that they are unique and resolve is not checked.</para>
/// <para>After an error the validator goes on: an element that is not allowed is passed over with its content, so that one report shows all errors of a document.</para>
/// <para>A schema keeps the derivatives that it computed. It is not thread-safe; use <see cref="Validate"/>, which takes a lock.</para>
/// </remarks>
public sealed class RelaxNgSchema
{
    private const string XsdLibrary = "http://www.w3.org/2001/XMLSchema-datatypes";
    private const int ShownNames = 12;

    private static readonly XNamespace s_rng = "http://relaxng.org/ns/structure/1.0";

    private readonly Lock _lock = new();
    private readonly RelaxNgPatterns _patterns = new();
    private readonly Dictionary<string, XElement> _defines = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RelaxNgPattern> _resolved = new(StringComparer.Ordinal);
    private readonly HashSet<string> _resolving = new(StringComparer.Ordinal);
    private readonly Dictionary<(int Pattern, XName Name), RelaxNgPattern> _openings = [];
    private readonly Dictionary<int, RelaxNgPattern> _closings = [];
    private readonly Dictionary<int, RelaxNgPattern> _texts = [];
    private readonly Dictionary<(int Pattern, string Text), bool> _data = [];
    private readonly NameTable _names = new();
    private readonly RelaxNgPattern _start;

    private RelaxNgSchema(XElement grammar)
    {
        if (grammar.Name != s_rng + "grammar")
        {
            throw new InvalidDataException("The root of a RELAX NG schema has to be 'grammar', not '" + grammar.Name.LocalName + "'.");
        }

        foreach (XElement define in grammar.Elements(s_rng + "define"))
        {
            if (define.Attribute("combine") is not null || !_defines.TryAdd((string)define.Attribute("name")!, define))
            {
                throw new NotSupportedException("The schema combines definitions of '" + (string?)define.Attribute("name") + "'.");
            }
        }

        _start = All(grammar.Elements(s_rng + "start").Single());
    }

    /// <summary>Reads a schema.</summary>
    /// <param name="document">The schema in the XML syntax.</param>
    /// <returns>The schema.</returns>
    /// <exception cref="InvalidDataException">The document is no RELAX NG grammar.</exception>
    /// <exception cref="NotSupportedException">The schema uses a construct that the validator does not have.</exception>
    public static RelaxNgSchema Load(byte[] document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(new MemoryStream(document, writable: false), settings);
        return new RelaxNgSchema(XElement.Load(reader));
    }

    /// <summary>Validates an element with its content.</summary>
    /// <param name="root">The root element. Comments and processing instructions in it are not looked at.</param>
    /// <returns>The errors in document order, each with the path of its element; none for a valid document.</returns>
    public IReadOnlyList<string> Validate(XElement root)
    {
        ArgumentNullException.ThrowIfNull(root);
        var errors = new List<string>();
        lock (_lock)
        {
            RelaxNgPattern rest = Child(_start, root, "/" + NameOf(root.Name), errors);
            if (errors.Count == 0 && !rest.IsNullable)
            {
                errors.Add("/: the document is not complete");
            }
        }

        return errors;
    }

    private static string NameOf(XName name)
    {
        string ns = name.NamespaceName;
        int end = ns.LastIndexOf(':');
        int start = end > 0 ? ns.LastIndexOf(':', end - 1) : -1;
        return start >= 0 ? string.Concat(ns.AsSpan(start + 1, end - start - 1), ":", name.LocalName) : name.LocalName;
    }

    private static string[] ShortNames(IEnumerable<XName> names)
    {
        string[] all = [.. names.Select(NameOf).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        return all.Length <= ShownNames ? all : [.. all.Take(ShownNames), "and " + (all.Length - ShownNames).ToString(CultureInfo.InvariantCulture) + " more"];
    }

    // --- The grammar -------------------------------------------------------------------------------------------------------------------------------------

    private RelaxNgPattern All(XElement parent, bool skipName = false)
    {
        RelaxNgPattern[] parts = [.. Patterns(parent, skipName).Select(Read)];
        return parts.Length == 0 ? _patterns.Empty : Fold(parts, _patterns.Group);
    }

    // Folding from the right gives chains to the right, the form in which derivatives of long lists stay short.
    private static RelaxNgPattern Fold(RelaxNgPattern[] parts, Func<RelaxNgPattern, RelaxNgPattern, RelaxNgPattern> join)
    {
        RelaxNgPattern result = parts[^1];
        for (int i = parts.Length - 2; i >= 0; i--)
        {
            result = join(parts[i], result);
        }

        return result;
    }

    private static IEnumerable<XElement> Patterns(XElement parent, bool skipName)
    {
        IEnumerable<XElement> children = parent.Elements().Where(static child => child.Name.Namespace == s_rng);
        return skipName ? children.Skip(1) : children;
    }

    private RelaxNgPattern Read(XElement element)
    {
        switch (element.Name.LocalName)
        {
            case "empty":
                return _patterns.Empty;
            case "notAllowed":
                return _patterns.NotAllowed;
            case "text":
                return _patterns.Text;
            case "ref":
                return Resolve((string)element.Attribute("name")!);
            case "group":
                return All(element);
            case "choice":
                return Fold([.. Patterns(element, skipName: false).Select(Read)], _patterns.Choice);
            case "interleave":
                return Fold([.. Patterns(element, skipName: false).Select(Read)], _patterns.Interleave);
            case "mixed":
                return _patterns.Interleave(_patterns.Text, All(element));
            case "optional":
                return _patterns.Optional(All(element));
            case "oneOrMore":
                return _patterns.OneOrMore(All(element));
            case "zeroOrMore":
                return _patterns.Optional(_patterns.OneOrMore(All(element)));
            case "list":
                return _patterns.List(All(element));
            case "element":
                {
                    (HashSet<XName>? names, bool inside) = Names(element, isAttribute: false);
                    return _patterns.Element(names, () => All(element, inside));
                }

            case "attribute":
                {
                    (HashSet<XName>? names, bool inside) = Names(element, isAttribute: true);
                    return _patterns.Attribute(names, Patterns(element, inside).Any() ? All(element, inside) : _patterns.Text);
                }

            case "value":
                return _patterns.Value(element.Value, (string?)element.Attribute("type") == "string");
            case "data":
                return _patterns.Data(Datatype(element));
            default:
                throw new NotSupportedException("The construct '" + element.Name.LocalName + "' of RELAX NG is not supported.");
        }
    }

    private RelaxNgPattern Resolve(string name)
    {
        if (_resolved.TryGetValue(name, out RelaxNgPattern? pattern))
        {
            return pattern;
        }

        if (!_defines.TryGetValue(name, out XElement? define) || !_resolving.Add(name))
        {
            throw new InvalidDataException("The definition '" + name + "' is missing or refers to itself outside an element.");
        }

        pattern = All(define);
        _ = _resolving.Remove(name);
        _resolved.Add(name, pattern);
        return pattern;
    }

    // The names of an element or attribute pattern, and whether its first child is the name class.
    private static (HashSet<XName>? Names, bool Inside) Names(XElement element, bool isAttribute)
    {
        if ((string?)element.Attribute("name") is { } name)
        {
            return ([Expand(name, element, isAttribute)], false);
        }

        XElement first = element.Elements().First(static child => child.Name.Namespace == s_rng);
        switch (first.Name.LocalName)
        {
            case "anyName" when !first.HasElements:
                return (null, true);
            case "name":
                return ([Expand(first.Value.Trim(), first, isAttribute: false)], true);
            case "choice" when first.Elements().All(static child => child.Name == s_rng + "name"):
                return ([.. first.Elements().Select(static child => Expand(child.Value.Trim(), child, isAttribute: false))], true);
            default:
                throw new NotSupportedException("The name class '" + first.Name.LocalName + "' is not supported.");
        }
    }

    private static XName Expand(string name, XElement scope, bool isAttribute)
    {
        int colon = name.IndexOf(':', StringComparison.Ordinal);
        if (colon >= 0)
        {
            return scope.GetNamespaceOfPrefix(name[..colon])! + name[(colon + 1)..];
        }

        string? ns = isAttribute ? null : scope.AncestorsAndSelf().Select(static element => (string?)element.Attribute("ns")).FirstOrDefault(static value => value is not null);
        return XNamespace.Get(ns ?? string.Empty) + name;
    }

    // The type "string" without a facet takes every text and has no datatype here.
    private static XmlSchemaDatatype? Datatype(XElement data)
    {
        string type = (string)data.Attribute("type")!;
        string? library = data.AncestorsAndSelf().Select(static element => (string?)element.Attribute("datatypeLibrary")).FirstOrDefault(static value => value is not null);
        XElement[] facets = [.. data.Elements(s_rng + "param")];
        if (facets.Length != data.Elements().Count())
        {
            throw new NotSupportedException("A 'data' with 'except' is not supported.");
        }

        if (facets.Length == 0 && type is "string" or "token")
        {
            return null;
        }

        if (library != XsdLibrary)
        {
            throw new NotSupportedException("The datatype library '" + library + "' is not supported.");
        }

        // The types whose values depend on other parts of the document are checked by their form.
        if (type is "ID" or "IDREF")
        {
            type = "NCName";
        }

        var restriction = new XmlSchemaSimpleTypeRestriction { BaseTypeName = new XmlQualifiedName(type is "QName" or "IDREFS" ? "string" : type, XmlSchema.Namespace) };
        if (type is "QName")
        {
            restriction.Facets.Add(new XmlSchemaPatternFacet { Value = @"\s*([\i-[:]][\c-[:]]*:)?[\i-[:]][\c-[:]]*\s*" });
        }
        else if (type is "IDREFS")
        {
            restriction.Facets.Add(new XmlSchemaPatternFacet { Value = @"\s*[\i-[:]][\c-[:]]*(\s+[\i-[:]][\c-[:]]*)*\s*" });
        }

        foreach (XElement facet in facets)
        {
            XmlSchemaFacet made = (string)facet.Attribute("name")! switch
            {
                "pattern" => new XmlSchemaPatternFacet(),
                "length" => new XmlSchemaLengthFacet(),
                "minLength" => new XmlSchemaMinLengthFacet(),
                "maxLength" => new XmlSchemaMaxLengthFacet(),
                "minInclusive" => new XmlSchemaMinInclusiveFacet(),
                "maxInclusive" => new XmlSchemaMaxInclusiveFacet(),
                "minExclusive" => new XmlSchemaMinExclusiveFacet(),
                "maxExclusive" => new XmlSchemaMaxExclusiveFacet(),
                string other => throw new NotSupportedException("The facet '" + other + "' is not supported."),
            };
            // In XML Schema a dollar sign is a plain character; the pattern facet of .NET takes it for the end of the text.
            made.Value = made is XmlSchemaPatternFacet ? facet.Value.Replace("$", @"\$", StringComparison.Ordinal) : facet.Value;
            restriction.Facets.Add(made);
        }

        var simple = new XmlSchemaSimpleType { Name = "t", Content = restriction };
        var schema = new XmlSchema();
        _ = schema.Items.Add(simple);
        var set = new XmlSchemaSet { XmlResolver = null };
        _ = set.Add(schema);
        set.Compile();
        return simple.Datatype;
    }

    // --- The document ------------------------------------------------------------------------------------------------------------------------------------

    private RelaxNgPattern Child(RelaxNgPattern pattern, XElement element, string path, List<string> errors)
    {
        RelaxNgPattern open = Open(pattern, element.Name);
        if (open == _patterns.NotAllowed)
        {
            var allowed = new List<XName>();
            CollectElements(pattern, allowed);
            errors.Add(path + ": the element is not allowed here" + (allowed.Count == 0 ? "; no element is" : "; allowed: " + string.Join(", ", ShortNames(allowed))));
            return pattern;
        }

        foreach (XAttribute attribute in element.Attributes())
        {
            if (attribute.IsNamespaceDeclaration)
            {
                continue;
            }

            RelaxNgPattern next = WithAttribute(open, attribute.Name, attribute.Value);
            if (next == _patterns.NotAllowed)
            {
                next = WithAttribute(open, attribute.Name, null);
                errors.Add(path + "/@" + NameOf(attribute.Name) + (next == _patterns.NotAllowed ? ": the attribute is not allowed here" : ": the value '" + attribute.Value + "' is not valid"));
            }

            open = next == _patterns.NotAllowed ? open : next;
        }

        RelaxNgPattern content = Close(open);
        if (content == _patterns.NotAllowed)
        {
            var missing = new List<XName>();
            CollectRequired(open, missing);
            errors.Add(path + ": an attribute is missing: " + string.Join(", ", ShortNames(missing)));
            content = WithoutAttributes(open);
        }

        content = Children(content, element, path, errors);
        RelaxNgPattern rest = End(content, recover: false);
        if (rest == _patterns.NotAllowed)
        {
            var expected = new List<XName>();
            CollectElements(content, expected);
            errors.Add(path + ": the content is not complete" + (expected.Count == 0 ? string.Empty : "; expected: " + string.Join(", ", ShortNames(expected))));
            rest = End(content, recover: true);
        }

        return rest;
    }

    private RelaxNgPattern Children(RelaxNgPattern pattern, XElement element, string path, List<string> errors)
    {
        if (!element.HasElements)
        {
            string text = element.Value;
            RelaxNgPattern matched = WithText(pattern, text);
            if (string.IsNullOrWhiteSpace(text))
            {
                return _patterns.Choice(pattern, matched);
            }

            if (matched != _patterns.NotAllowed)
            {
                return matched;
            }

            errors.Add(path + ": the text '" + Shorten(text) + "' is not allowed");
            return pattern;
        }

        var positions = new Dictionary<XName, int>();
        var run = new System.Text.StringBuilder();
        foreach (XNode node in element.Nodes())
        {
            switch (node)
            {
                case XText text:
                    _ = run.Append(text.Value);
                    break;
                case XElement child:
                    pattern = Run(pattern, run, path, errors);
                    positions[child.Name] = positions.GetValueOrDefault(child.Name) + 1;
                    pattern = Child(pattern, child, path + "/" + NameOf(child.Name) + "[" + positions[child.Name].ToString(CultureInfo.InvariantCulture) + "]", errors);
                    break;
                default:
                    break;
            }
        }

        return Run(pattern, run, path, errors);
    }

    private RelaxNgPattern Run(RelaxNgPattern pattern, System.Text.StringBuilder run, string path, List<string> errors)
    {
        string text = run.ToString();
        _ = run.Clear();
        if (string.IsNullOrWhiteSpace(text))
        {
            return pattern;
        }

        RelaxNgPattern matched = WithText(pattern, text);
        if (matched != _patterns.NotAllowed)
        {
            return matched;
        }

        errors.Add(path + ": the text '" + Shorten(text) + "' is not allowed");
        return pattern;
    }

    private static string Shorten(string text)
    {
        return text.Length <= 60 ? text : text[..60] + "...";
    }

    // --- The derivatives ---------------------------------------------------------------------------------------------------------------------------------

    private RelaxNgPattern Open(RelaxNgPattern pattern, XName name)
    {
        if (_openings.TryGetValue((pattern.Id, name), out RelaxNgPattern? known))
        {
            return known;
        }

        RelaxNgPattern result;
        switch (pattern.Kind)
        {
            case RelaxNgKind.Choice:
                result = _patterns.Choice(Open(pattern.First!, name), Open(pattern.Second!, name));
                break;
            case RelaxNgKind.Element:
                result = pattern.IsName(name) ? _patterns.After(pattern.Content, _patterns.Empty) : _patterns.NotAllowed;
                break;
            case RelaxNgKind.Interleave:
                result = _patterns.Choice(
                    Then(Open(pattern.First!, name), rest => _patterns.Interleave(rest, pattern.Second!)),
                    Then(Open(pattern.Second!, name), rest => _patterns.Interleave(pattern.First!, rest)));
                break;
            case RelaxNgKind.Group:
                result = Then(Open(pattern.First!, name), rest => _patterns.Group(rest, pattern.Second!));
                result = pattern.First!.IsNullable ? _patterns.Choice(result, Open(pattern.Second!, name)) : result;
                break;
            case RelaxNgKind.OneOrMore:
                result = Then(Open(pattern.First!, name), rest => _patterns.Group(rest, _patterns.Optional(pattern)));
                break;
            case RelaxNgKind.After:
                result = Then(Open(pattern.First!, name), rest => _patterns.After(rest, pattern.Second!));
                break;
            default:
                result = _patterns.NotAllowed;
                break;
        }

        _openings.Add((pattern.Id, name), result);
        return result;
    }

    private RelaxNgPattern Then(RelaxNgPattern pattern, Func<RelaxNgPattern, RelaxNgPattern> apply)
    {
        return pattern.Kind switch
        {
            RelaxNgKind.After => _patterns.After(pattern.First!, apply(pattern.Second!)),
            RelaxNgKind.Choice => _patterns.Choice(Then(pattern.First!, apply), Then(pattern.Second!, apply)),
            _ => _patterns.NotAllowed,
        };
    }

    // With the value null every value matches, which is how the validator goes on after a wrong one.
    private RelaxNgPattern WithAttribute(RelaxNgPattern pattern, XName name, string? value)
    {
        switch (pattern.Kind)
        {
            case RelaxNgKind.After:
                return _patterns.After(WithAttribute(pattern.First!, name, value), pattern.Second!);
            case RelaxNgKind.Choice:
                return _patterns.Choice(WithAttribute(pattern.First!, name, value), WithAttribute(pattern.Second!, name, value));
            case RelaxNgKind.Group:
                return _patterns.Choice(
                    _patterns.Group(WithAttribute(pattern.First!, name, value), pattern.Second!),
                    _patterns.Group(pattern.First!, WithAttribute(pattern.Second!, name, value)));
            case RelaxNgKind.Interleave:
                return _patterns.Choice(
                    _patterns.Interleave(WithAttribute(pattern.First!, name, value), pattern.Second!),
                    _patterns.Interleave(pattern.First!, WithAttribute(pattern.Second!, name, value)));
            case RelaxNgKind.OneOrMore:
                return _patterns.Group(WithAttribute(pattern.First!, name, value), _patterns.Optional(pattern));
            case RelaxNgKind.Attribute:
                return pattern.IsName(name) && (value is null || IsValue(pattern.First!, value)) ? _patterns.Empty : _patterns.NotAllowed;
            default:
                return _patterns.NotAllowed;
        }
    }

    private bool IsValue(RelaxNgPattern pattern, string value)
    {
        return (pattern.IsNullable && string.IsNullOrWhiteSpace(value)) || WithText(pattern, value).IsNullable;
    }

    private RelaxNgPattern Close(RelaxNgPattern pattern)
    {
        if (!_closings.TryGetValue(pattern.Id, out RelaxNgPattern? result))
        {
            result = MapAttributes(pattern, Close, _patterns.NotAllowed);
            _closings.Add(pattern.Id, result);
        }

        return result;
    }

    private RelaxNgPattern WithoutAttributes(RelaxNgPattern pattern)
    {
        return MapAttributes(pattern, WithoutAttributes, _patterns.Empty);
    }

    private RelaxNgPattern MapAttributes(RelaxNgPattern pattern, Func<RelaxNgPattern, RelaxNgPattern> map, RelaxNgPattern attribute)
    {
        return pattern.Kind switch
        {
            RelaxNgKind.After => _patterns.After(map(pattern.First!), pattern.Second!),
            RelaxNgKind.Choice => _patterns.Choice(map(pattern.First!), map(pattern.Second!)),
            RelaxNgKind.Group => _patterns.Group(map(pattern.First!), map(pattern.Second!)),
            RelaxNgKind.Interleave => _patterns.Interleave(map(pattern.First!), map(pattern.Second!)),
            RelaxNgKind.OneOrMore => _patterns.OneOrMore(map(pattern.First!)),
            RelaxNgKind.Attribute => attribute,
            _ => pattern,
        };
    }

    private RelaxNgPattern WithText(RelaxNgPattern pattern, string text)
    {
        if (!pattern.ReadsText && _texts.TryGetValue(pattern.Id, out RelaxNgPattern? known))
        {
            return known;
        }

        RelaxNgPattern result;
        switch (pattern.Kind)
        {
            case RelaxNgKind.Choice:
                result = _patterns.Choice(WithText(pattern.First!, text), WithText(pattern.Second!, text));
                break;
            case RelaxNgKind.Interleave:
                result = _patterns.Choice(
                    _patterns.Interleave(WithText(pattern.First!, text), pattern.Second!),
                    _patterns.Interleave(pattern.First!, WithText(pattern.Second!, text)));
                break;
            case RelaxNgKind.Group:
                result = _patterns.Group(WithText(pattern.First!, text), pattern.Second!);
                result = pattern.First!.IsNullable ? _patterns.Choice(result, WithText(pattern.Second!, text)) : result;
                break;
            case RelaxNgKind.After:
                result = _patterns.After(WithText(pattern.First!, text), pattern.Second!);
                break;
            case RelaxNgKind.OneOrMore:
                result = _patterns.Group(WithText(pattern.First!, text), _patterns.Optional(pattern));
                break;
            case RelaxNgKind.Text:
                result = pattern;
                break;
            case RelaxNgKind.Value:
                result = string.Equals(pattern.KeepsSpace ? text : RelaxNgPatterns.Collapse(text), pattern.Value, StringComparison.Ordinal) ? _patterns.Empty : _patterns.NotAllowed;
                break;
            case RelaxNgKind.Data:
                result = IsData(pattern, text) ? _patterns.Empty : _patterns.NotAllowed;
                break;
            case RelaxNgKind.List:
                result = RelaxNgPatterns.Words(text).Aggregate(pattern.First!, WithText).IsNullable ? _patterns.Empty : _patterns.NotAllowed;
                break;
            default:
                result = _patterns.NotAllowed;
                break;
        }

        if (!pattern.ReadsText)
        {
            _texts.Add(pattern.Id, result);
        }

        return result;
    }

    private bool IsData(RelaxNgPattern pattern, string text)
    {
        if (pattern.Datatype is not { } datatype)
        {
            return true;
        }

        if (!_data.TryGetValue((pattern.Id, text), out bool isValid))
        {
            try
            {
                _ = datatype.ParseValue(text, _names, null);
                isValid = true;
            }
            catch (Exception exception) when (exception is XmlSchemaException or FormatException or OverflowException)
            {
                isValid = false;
            }

            _data.Add((pattern.Id, text), isValid);
        }

        return isValid;
    }

    private RelaxNgPattern End(RelaxNgPattern pattern, bool recover)
    {
        return pattern.Kind switch
        {
            RelaxNgKind.Choice => _patterns.Choice(End(pattern.First!, recover), End(pattern.Second!, recover)),
            RelaxNgKind.After when recover || pattern.First!.IsNullable => pattern.Second!,
            _ => _patterns.NotAllowed,
        };
    }

    // --- Messages ----------------------------------------------------------------------------------------------------------------------------------------

    private static void CollectElements(RelaxNgPattern pattern, List<XName> names)
    {
        switch (pattern.Kind)
        {
            case RelaxNgKind.Element:
                names.AddRange(pattern.Names ?? []);
                break;
            case RelaxNgKind.Choice or RelaxNgKind.Interleave:
                CollectElements(pattern.First!, names);
                CollectElements(pattern.Second!, names);
                break;
            case RelaxNgKind.Group:
                CollectElements(pattern.First!, names);
                if (pattern.First!.IsNullable)
                {
                    CollectElements(pattern.Second!, names);
                }

                break;
            case RelaxNgKind.After or RelaxNgKind.OneOrMore:
                CollectElements(pattern.First!, names);
                break;
            default:
                break;
        }
    }

    private void CollectRequired(RelaxNgPattern pattern, List<XName> names)
    {
        if (Close(pattern) != _patterns.NotAllowed)
        {
            return;
        }

        switch (pattern.Kind)
        {
            case RelaxNgKind.Attribute:
                names.AddRange(pattern.Names ?? []);
                break;
            case RelaxNgKind.Choice or RelaxNgKind.Group or RelaxNgKind.Interleave:
                CollectRequired(pattern.First!, names);
                CollectRequired(pattern.Second!, names);
                break;
            case RelaxNgKind.After or RelaxNgKind.OneOrMore:
                CollectRequired(pattern.First!, names);
                break;
            default:
                break;
        }
    }
}
