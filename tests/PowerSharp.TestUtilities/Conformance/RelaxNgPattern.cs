// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using System.Xml.Schema;

namespace PowerSharp.Testing.Conformance;

internal enum RelaxNgKind
{
    Empty,
    NotAllowed,
    Text,
    Choice,
    Interleave,
    Group,
    OneOrMore,
    List,
    Data,
    Value,
    Attribute,
    Element,
    After,
}

/// <summary>
/// A pattern of RELAX NG in the simplified form. Patterns are made by <see cref="RelaxNgPatterns"/> only, which gives equal patterns the same instance, so that
/// a derivative is computed once.
/// </summary>
internal sealed class RelaxNgPattern
{
    private RelaxNgPattern? _content;

    public RelaxNgPattern(int id, RelaxNgKind kind, RelaxNgPattern? first, RelaxNgPattern? second, bool isNullable, bool readsText)
    {
        Id = id;
        Kind = kind;
        First = first;
        Second = second;
        IsNullable = isNullable;
        ReadsText = readsText;
    }

    public int Id { get; }

    public RelaxNgKind Kind { get; }

    public RelaxNgPattern? First { get; }

    public RelaxNgPattern? Second { get; }

    /// <summary>Gets a value indicating whether the pattern matches nothing at all.</summary>
    public bool IsNullable { get; }

    /// <summary>Gets a value indicating whether the text itself decides if it matches (data, values and lists), so that it is no key of a memo.</summary>
    public bool ReadsText { get; }

    /// <summary>Gets the names of an element or attribute; <see langword="null"/> for any name.</summary>
    public HashSet<XName>? Names { get; init; }

    /// <summary>Gets the content of an element, which is read from the grammar at its first use because elements refer to each other.</summary>
    public Func<RelaxNgPattern>? ContentFactory { get; init; }

    public RelaxNgPattern Content => _content ??= ContentFactory!();

    public string? Value { get; init; }

    /// <summary>Gets a value indicating whether white space counts when a value is compared (the type <c>string</c>).</summary>
    public bool KeepsSpace { get; init; }

    public XmlSchemaDatatype? Datatype { get; init; }

    public bool IsName(XName name)
    {
        return Names is null || Names.Contains(name);
    }
}

/// <summary>Makes the patterns of one schema and applies the rules that keep them small.</summary>
internal sealed class RelaxNgPatterns
{
    private readonly Dictionary<(RelaxNgKind Kind, int First, int Second), RelaxNgPattern> _pairs = [];
    private int _count;

    public RelaxNgPatterns()
    {
        Empty = Create(RelaxNgKind.Empty, null, null, isNullable: true, readsText: false);
        NotAllowed = Create(RelaxNgKind.NotAllowed, null, null, isNullable: false, readsText: false);
        Text = Create(RelaxNgKind.Text, null, null, isNullable: true, readsText: false);
    }

    public RelaxNgPattern Empty { get; }

    public RelaxNgPattern NotAllowed { get; }

    public RelaxNgPattern Text { get; }

    public RelaxNgPattern Choice(RelaxNgPattern first, RelaxNgPattern second)
    {
        if (first == NotAllowed || first == second)
        {
            return second;
        }

        if (second == NotAllowed)
        {
            return first;
        }

        // A choice is a chain to the right without a repeated member.
        if (first.Kind == RelaxNgKind.Choice)
        {
            return Choice(first.First!, Choice(first.Second!, second));
        }

        for (RelaxNgPattern rest = second; ; rest = rest.Second!)
        {
            if (rest == first || (rest.Kind == RelaxNgKind.Choice && rest.First == first))
            {
                return second;
            }

            if (rest.Kind != RelaxNgKind.Choice)
            {
                break;
            }
        }

        return Pair(RelaxNgKind.Choice, first, second, first.IsNullable || second.IsNullable);
    }

    public RelaxNgPattern Group(RelaxNgPattern first, RelaxNgPattern second)
    {
        return Join(RelaxNgKind.Group, first, second);
    }

    public RelaxNgPattern Interleave(RelaxNgPattern first, RelaxNgPattern second)
    {
        return Join(RelaxNgKind.Interleave, first, second);
    }

    public RelaxNgPattern After(RelaxNgPattern first, RelaxNgPattern second)
    {
        return first == NotAllowed || second == NotAllowed ? NotAllowed : Pair(RelaxNgKind.After, first, second, isNullable: false);
    }

    public RelaxNgPattern OneOrMore(RelaxNgPattern pattern)
    {
        return pattern == NotAllowed || pattern == Empty || pattern.Kind == RelaxNgKind.OneOrMore
            ? pattern
            : Pair(RelaxNgKind.OneOrMore, pattern, null, pattern.IsNullable);
    }

    public RelaxNgPattern Optional(RelaxNgPattern pattern)
    {
        return Choice(pattern, Empty);
    }

    public RelaxNgPattern List(RelaxNgPattern pattern)
    {
        return Create(RelaxNgKind.List, pattern, null, isNullable: false, readsText: true);
    }

    public RelaxNgPattern Element(HashSet<XName>? names, Func<RelaxNgPattern> content)
    {
        return new RelaxNgPattern(_count++, RelaxNgKind.Element, null, null, isNullable: false, readsText: false) { Names = names, ContentFactory = content };
    }

    public RelaxNgPattern Attribute(HashSet<XName>? names, RelaxNgPattern value)
    {
        return new RelaxNgPattern(_count++, RelaxNgKind.Attribute, value, null, isNullable: false, readsText: false) { Names = names };
    }

    public RelaxNgPattern Value(string value, bool keepsSpace)
    {
        return new RelaxNgPattern(_count++, RelaxNgKind.Value, null, null, isNullable: false, readsText: true) { Value = keepsSpace ? value : Collapse(value), KeepsSpace = keepsSpace };
    }

    public RelaxNgPattern Data(XmlSchemaDatatype? datatype)
    {
        return new RelaxNgPattern(_count++, RelaxNgKind.Data, null, null, isNullable: false, readsText: true) { Datatype = datatype };
    }

    public static string Collapse(string text)
    {
        return string.Join(' ', Words(text));
    }

    public static string[] Words(string text)
    {
        return text.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
    }

    private RelaxNgPattern Join(RelaxNgKind kind, RelaxNgPattern first, RelaxNgPattern second)
    {
        if (first == NotAllowed || second == NotAllowed)
        {
            return NotAllowed;
        }

        if (first == Empty)
        {
            return second;
        }

        return second == Empty ? first : Pair(kind, first, second, first.IsNullable && second.IsNullable);
    }

    private RelaxNgPattern Pair(RelaxNgKind kind, RelaxNgPattern first, RelaxNgPattern? second, bool isNullable)
    {
        (RelaxNgKind Kind, int First, int Second) key = (kind, first.Id, second?.Id ?? -1);
        if (!_pairs.TryGetValue(key, out RelaxNgPattern? pattern))
        {
            // What follows an element does not read the text inside it.
            bool readsText = first.ReadsText || (kind != RelaxNgKind.After && second is { ReadsText: true });
            pattern = Create(kind, first, second, isNullable, readsText);
            _pairs.Add(key, pattern);
        }

        return pattern;
    }

    private RelaxNgPattern Create(RelaxNgKind kind, RelaxNgPattern? first, RelaxNgPattern? second, bool isNullable, bool readsText)
    {
        return new RelaxNgPattern(_count++, kind, first, second, isNullable, readsText);
    }
}
