// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Document;

/// <summary>What a structure element is for the import (ISO 32000-2 section 14.8.4).</summary>
internal enum StructureKind
{
    /// <summary>It groups others, or its type is not known.</summary>
    Container,

    /// <summary>A part of a paragraph, such as <c>Span</c> and <c>Link</c>.</summary>
    Inline,

    /// <summary><c>Title</c>.</summary>
    Title,

    /// <summary><c>H</c> and <c>H1</c>, <c>H2</c>, ...</summary>
    Heading,

    /// <summary><c>P</c> and other types whose text is one paragraph.</summary>
    Paragraph,

    /// <summary><c>L</c>.</summary>
    List,

    /// <summary><c>LI</c>.</summary>
    ListItem,

    /// <summary><c>Lbl</c>.</summary>
    Label,

    /// <summary><c>LBody</c>.</summary>
    ListBody,

    /// <summary><c>Table</c>.</summary>
    Table,

    /// <summary><c>TR</c>.</summary>
    TableRow,

    /// <summary><c>TH</c>.</summary>
    TableHeader,

    /// <summary><c>TD</c>.</summary>
    TableData,

    /// <summary><c>Figure</c>.</summary>
    Figure,

    /// <summary><c>Artifact</c>.</summary>
    Artifact,
}

/// <summary>An element of the logical structure (ISO 32000-2 section 14.7.2).</summary>
internal sealed class StructureElement
{
    private readonly PdfObjectStore _store;
    private Dictionary<PdfReference, int>? _places;

    /// <summary>Initializes an element.</summary>
    /// <param name="store">The store of the document.</param>
    /// <param name="reference">Its reference.</param>
    /// <param name="dictionary">Its dictionary.</param>
    /// <param name="parent">The element around it, or <see langword="null"/>.</param>
    /// <param name="type">Its standard type, or <see langword="null"/> when it has none.</param>
    public StructureElement(PdfObjectStore store, PdfReference reference, PdfDictionary dictionary, StructureElement? parent, string? type)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(dictionary);
        _store = store;
        Reference = reference;
        Dictionary = dictionary;
        Parent = parent;
        Type = type;
        (Kind, Level) = Classify(type);
        Depth = parent is null ? 1 : parent.Depth + 1;
        Language = LanguageTag.Check(Text("Lang"u8)) ?? parent?.Language;
    }

    /// <summary>Gets the reference.</summary>
    public PdfReference Reference { get; }

    /// <summary>Gets the dictionary.</summary>
    public PdfDictionary Dictionary { get; }

    /// <summary>Gets the element around it, or <see langword="null"/> for one at the top.</summary>
    public StructureElement? Parent { get; }

    /// <summary>Gets the standard type after the role maps, or <see langword="null"/>.</summary>
    public string? Type { get; }

    /// <summary>Gets what it is.</summary>
    public StructureKind Kind { get; }

    /// <summary>Gets the level of a heading from 1, or 0.</summary>
    public int Level { get; }

    /// <summary>Gets the number of elements from the top to this one.</summary>
    public int Depth { get; }

    /// <summary>Gets the language that it or the nearest element around it states; <see cref="LanguageTag.Unknown"/> or <see langword="null"/> without one.</summary>
    public string? Language { get; }

    /// <summary>Gets the alternate description, <c>/Alt</c>, else the replacement text, <c>/ActualText</c>.</summary>
    public string? Alternate => Text("Alt"u8) is { Length: > 0 } text ? text : Text("ActualText"u8);

    /// <summary>Gets the index of each element that <c>/K</c> lists.</summary>
    public IReadOnlyDictionary<PdfReference, int> Children => _places ??= ReadPlaces(_store, Dictionary.Get("K"u8));

    /// <summary>Finds the nearest element of a kind, this one included.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The element, or <see langword="null"/>.</returns>
    public StructureElement? Find(StructureKind kind)
    {
        StructureElement? element = this;
        while (element is not null && element.Kind != kind)
        {
            element = element.Parent;
        }

        return element;
    }

    /// <summary>Gets the place of a child among the children.</summary>
    /// <param name="child">The reference to the child.</param>
    /// <returns>Its index, or <see cref="int.MaxValue"/> when the element does not list it.</returns>
    public int GetPlace(PdfReference child)
    {
        return Children.GetValueOrDefault(child, int.MaxValue);
    }

    /// <summary>Reads an integer attribute (section 14.7.6): one of the element comes before those of its classes, and later ones before earlier ones.</summary>
    /// <param name="owner">The owner of the attribute, such as <c>Table</c>.</param>
    /// <param name="name">The name.</param>
    /// <param name="classes">The class map, or <see langword="null"/>.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    public long? GetAttribute(ReadOnlySpan<byte> owner, ReadOnlySpan<byte> name, PdfDictionary? classes)
    {
        long? value = Find(Dictionary.Get("A"u8), owner, name);
        if (value is not null || classes is null)
        {
            return value;
        }

        PdfObject named = _store.Resolve(Dictionary.Get("C"u8));
        for (int i = 0; i < (named is PdfArray list ? list.Count : 1); i++)
        {
            _store.Guard.Tick();
            if ((named is PdfArray names ? _store.Resolve(names[i]) : named) is PdfName key)
            {
                value = Find(classes.Get(key), owner, name) ?? value;
            }
        }

        return value;

        // Revision numbers can stand between the dictionaries.
        long? Find(PdfObject? attributes, ReadOnlySpan<byte> owner, ReadOnlySpan<byte> name)
        {
            PdfObject resolved = _store.Resolve(attributes);
            long? found = null;
            for (int i = 0; i < (resolved is PdfArray list ? list.Count : 1); i++)
            {
                _store.Guard.Tick();
                if ((resolved is PdfArray items ? _store.Resolve(items[i]) : resolved).AsDictionary() is { } item && _store.Resolve(item.Get("O"u8)).AsName()?.Equals(owner) == true)
                {
                    found = _store.Resolve(item.Get(name)).AsInteger() ?? found;
                }
            }

            return found;
        }
    }

    /// <summary>Reads the places of the elements that a value of <c>/K</c> lists.</summary>
    /// <param name="store">The store of the document.</param>
    /// <param name="kids">The value.</param>
    /// <returns>The index of each element.</returns>
    public static Dictionary<PdfReference, int> ReadPlaces(PdfObjectStore store, PdfObject? kids)
    {
        ArgumentNullException.ThrowIfNull(store);
        Dictionary<PdfReference, int> places = [];
        if (kids is PdfReference single)
        {
            _ = places.TryAdd(single, 0);
        }

        if (store.Resolve(kids) is PdfArray list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                store.Guard.Tick();
                if (list[i] is PdfReference child)
                {
                    _ = places.TryAdd(child, i);
                }
            }
        }

        return places;
    }

    private static (StructureKind Kind, int Level) Classify(string? type)
    {
        return type switch
        {
            "Title" => (StructureKind.Title, 0),
            "H" => (StructureKind.Heading, 1),
            "P" or "Note" or "FENote" or "Caption" or "TOCI" or "Code" or "BibEntry" => (StructureKind.Paragraph, 0),
            "L" => (StructureKind.List, 0),
            "LI" => (StructureKind.ListItem, 0),
            "Lbl" => (StructureKind.Label, 0),
            "LBody" => (StructureKind.ListBody, 0),
            "Table" => (StructureKind.Table, 0),
            "TR" => (StructureKind.TableRow, 0),
            "TH" => (StructureKind.TableHeader, 0),
            "TD" => (StructureKind.TableData, 0),
            "Figure" => (StructureKind.Figure, 0),
            "Artifact" => (StructureKind.Artifact, 0),
            "Span" or "Quote" or "Reference" or "Link" or "Annot" or "Em" or "Strong" or "Sub" or "Ruby" or "RB" or "RT" or "RP" or "Warichu" or "WT" or "WP" => (StructureKind.Inline, 0),
            _ when StructureTree.ReadHeading(type) is { } level => (StructureKind.Heading, level),
            _ => (StructureKind.Container, 0),
        };
    }

    private string? Text(ReadOnlySpan<byte> key)
    {
        return _store.Resolve(Dictionary.Get(key)).AsString() is { } text ? PdfTextString.Decode(text, _store.Guard.Aggregator).Text : null;
    }
}

/// <summary>
/// The logical structure of a tagged document (ISO 32000-2 section 14.7, spec 31 FR-IMP-109). Elements are read when content leads to them, from the element up to the
/// root, so that one page of a long document costs little. A chain of parents ends at an element that it has already (PS3104) and after <see cref="MaxDepth"/>.
/// </summary>
internal sealed class StructureTree
{
    /// <summary>The most elements inside of each other. The outermost of deeper ones count as the top.</summary>
    public const int MaxDepth = 256;

    /// <summary>The most steps from a type to a standard type (section 6.7).</summary>
    public const int MaxRoleSteps = 8;

    private static readonly HashSet<string> s_standard = new(StringComparer.Ordinal)
    {
        // Tables 364 to 374 of ISO 32000-2 and those of ISO 32000-1 that it does not have any more.
        "Document", "DocumentFragment", "Part", "Art", "Sect", "Div", "BlockQuote", "Aside", "TOC", "TOCI", "Index", "NonStruct", "Private", "Title", "FENote", "Sub", "P", "H", "L", "LI", "Lbl",
        "LBody", "Table", "TR", "TH", "TD", "THead", "TBody", "TFoot", "Caption", "Figure", "Formula", "Form", "Artifact", "Span", "Quote", "Note", "Reference", "BibEntry", "Code", "Link",
        "Annot", "Em", "Strong", "Ruby", "RB", "RT", "RP", "Warichu", "WT", "WP",
    };

    private readonly PdfObjectStore _store;
    private readonly PdfDictionary _root;
    private readonly ParentTree _parents;
    private readonly PdfDictionary? _roles;
    private readonly Dictionary<PdfReference, StructureElement?> _elements = [];
    private readonly Dictionary<(PdfName Type, PdfReference? Space), string?> _types = [];
    private Dictionary<PdfReference, int>? _places;

    private StructureTree(PdfObjectStore store, PdfDictionary root)
    {
        _store = store;
        _root = root;
        _parents = ParentTree.Read(store, root.Get("ParentTree"u8));
        _roles = store.Resolve(root.Get("RoleMap"u8)).AsDictionary();
        Classes = store.Resolve(root.Get("ClassMap"u8)).AsDictionary();
    }

    /// <summary>Gets the class map, or <see langword="null"/>.</summary>
    public PdfDictionary? Classes { get; }

    /// <summary>Reads the structure of a document.</summary>
    /// <param name="store">The store of the document.</param>
    /// <param name="catalog">The catalog.</param>
    /// <returns>The structure, or <see langword="null"/> when the document has none.</returns>
    public static StructureTree? Read(PdfObjectStore store, PdfDictionary catalog)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(catalog);
        return store.Resolve(catalog.Get("StructTreeRoot"u8)).AsDictionary() is { } root ? new StructureTree(store, root) : null;
    }

    /// <summary>Reads the level of a type such as <c>H2</c>.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The level from 1, or <see langword="null"/>.</returns>
    public static int? ReadHeading(string? type)
    {
        return type is { Length: >= 2 and <= 4 } && type[0] == 'H' && type[1] != '0' && int.TryParse(type.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int level) ? level : null;
    }

    /// <summary>Finds the element that content belongs to.</summary>
    /// <param name="scope">The marked-content sequence of the content, or <see langword="null"/>.</param>
    /// <returns>The element; <see langword="null"/> for artifacts and content that the structure does not have.</returns>
    public StructureElement? Find(MarkedContentScope? scope)
    {
        return scope is { IsArtifact: false, Structure: { } key } && _parents.Find(key) is { } reference ? Get(reference) : null;
    }

    /// <summary>Lists the elements in an element.</summary>
    /// <param name="element">The element.</param>
    /// <returns>Its children in order. An element that names another parent is left out, so nothing is in itself.</returns>
    public IReadOnlyList<StructureElement> GetChildren(StructureElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return [.. element.Children.OrderBy(static child => child.Value).Select(child => Get(child.Key)).OfType<StructureElement>().Where(child => ReferenceEquals(child.Parent, element))];
    }

    /// <summary>Numbers elements in the order of the document: elements before what is in them.</summary>
    /// <param name="elements">The elements.</param>
    /// <returns>The number of each element and of all elements around them.</returns>
    public IReadOnlyDictionary<StructureElement, int> Order(IEnumerable<StructureElement> elements)
    {
        ArgumentNullException.ThrowIfNull(elements);
        List<StructureElement> top = [];
        Dictionary<StructureElement, List<StructureElement>> children = [];
        foreach (StructureElement element in elements)
        {
            if (!children.TryAdd(element, []))
            {
                continue;
            }

            StructureElement child = element;
            while (child.Parent is { } parent)
            {
                _store.Guard.Tick();
                if (children.TryGetValue(parent, out List<StructureElement>? siblings))
                {
                    siblings.Add(child);
                    break;
                }

                children.Add(parent, [child]);
                child = parent;
            }

            if (child.Parent is null)
            {
                top.Add(child);
            }
        }

        Dictionary<StructureElement, int> numbers = [];
        var open = new Stack<StructureElement>();
        Push(top, element => (_places ??= StructureElement.ReadPlaces(_store, _root.Get("K"u8))).GetValueOrDefault(element.Reference, int.MaxValue));
        while (open.TryPop(out StructureElement? element))
        {
            numbers.Add(element, numbers.Count);
            Push(children[element], child => element.GetPlace(child.Reference));
        }

        return numbers;

        void Push(List<StructureElement> list, Func<StructureElement, int> getPlace)
        {
            (int Place, int Index, StructureElement Element)[] sorted = new (int, int, StructureElement)[list.Count];
            for (int i = 0; i < sorted.Length; i++)
            {
                sorted[i] = (getPlace(list[i]), i, list[i]);
            }

            Array.Sort(sorted, static (a, b) => a.Place != b.Place ? a.Place.CompareTo(b.Place) : a.Index.CompareTo(b.Index));
            for (int i = sorted.Length - 1; i >= 0; i--)
            {
                open.Push(sorted[i].Element);
            }
        }
    }

    /// <summary>Finds the standard type of an element (section 14.7.3, and 14.7.4 for namespaces).</summary>
    /// <param name="element">The dictionary of the element.</param>
    /// <returns>The type, or <see langword="null"/> when neither the type nor what it is mapped to is a standard one.</returns>
    public string? GetStandardType(PdfDictionary element)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (_store.Resolve(element.Get("S"u8)) is not PdfName type)
        {
            return null;
        }

        PdfObject? space = element.Get("NS"u8);
        (PdfName, PdfReference?) key = (type, space as PdfReference);
        if (space is PdfReference or null && _types.TryGetValue(key, out string? known))
        {
            return known;
        }

        string? result = FollowRoles(type, space);
        if (space is PdfReference or null)
        {
            _types.Add(key, result);
        }

        return result;
    }

    // A type can be mapped even when it has the name of a standard one, and then it is not that one. A type that is mapped to itself is what its name says.
    private string? FollowRoles(PdfName type, PdfObject? space)
    {
        HashSet<(PdfName, PdfObject?)> visited = [(type, space)];
        for (int i = 0; i < MaxRoleSteps; i++)
        {
            _store.Guard.Tick();
            PdfDictionary? owner = _store.Resolve(space).AsDictionary();
            PdfObject target = _store.Resolve((owner is null ? _roles : _store.Resolve(owner.Get("RoleMapNS"u8)).AsDictionary())?.Get(type));
            (PdfName? Type, PdfObject? Space) next = target switch
            {
                // A name leads into the default namespace, an array names another one.
                PdfName name => (name, null),
                PdfArray { Count: >= 2 } pair => (_store.Resolve(pair[0]) as PdfName, pair[1]),
                _ => default,
            };
            if (next.Type is null)
            {
                break;
            }

            if (!visited.Add((next.Type, next.Space)))
            {
                if (!next.Type.Equals(type))
                {
                    _store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
                }

                break;
            }

            type = next.Type;
            space = next.Space;
        }

        return IsStandardSpace(space) && (s_standard.Contains(type.Text) || ReadHeading(type.Text) is not null) ? type.Text : null;
    }

    private bool IsStandardSpace(PdfObject? space)
    {
        return _store.Resolve(space).AsDictionary() is not { } owner
            || (_store.Resolve(owner.Get("NS"u8)).AsString() is { } name && PdfTextString.Decode(name).Text is "http://iso.org/pdf2/ssn" or "http://iso.org/pdf/ssn");
    }

    private StructureElement? Get(PdfReference reference)
    {
        if (_elements.TryGetValue(reference, out StructureElement? known))
        {
            return known;
        }

        List<(PdfReference Reference, PdfDictionary Dictionary)> chain = [];
        HashSet<PdfReference> visited = [];
        PdfReference? next = reference;
        while (next is not null && !_elements.TryGetValue(next, out known))
        {
            _store.Guard.Tick();
            if (!visited.Add(next) || visited.Count > MaxDepth)
            {
                _store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
                break;
            }

            // The root has no type.
            if (_store.Resolve(next).AsDictionary() is not { } dictionary || _store.Resolve(dictionary.Get("S"u8)) is not PdfName)
            {
                break;
            }

            chain.Add((next, dictionary));
            next = dictionary.Get("P"u8)?.AsReference();
        }

        for (int i = chain.Count - 1; i >= 0; i--)
        {
            // Below a chain that is as long as it can be, a new one begins.
            StructureElement? parent = known is { Depth: >= MaxDepth } ? null : known;
            known = new StructureElement(_store, chain[i].Reference, chain[i].Dictionary, parent, GetStandardType(chain[i].Dictionary));
            _elements.Add(chain[i].Reference, known);
        }

        if (chain.Count == 0)
        {
            _elements.Add(reference, null);
            return null;
        }

        return known;
    }
}
