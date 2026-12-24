// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>The families of automatic style that the ODP writer generates, each with the prefix of its generated names (FR-ODP-371).</summary>
internal enum AutomaticStyleFamily
{
    /// <summary><c>graphic</c> styles of shapes and frames: <c>gr1</c>, <c>gr2</c>, ...</summary>
    Graphic = 0,

    /// <summary><c>presentation</c> styles of placeholders and presentation objects: <c>pr1</c>, ...</summary>
    Presentation,

    /// <summary><c>paragraph</c> styles: <c>P1</c>, ...</summary>
    Paragraph,

    /// <summary><c>text</c> styles of spans: <c>T1</c>, ...</summary>
    Text,

    /// <summary>List styles (<c>text:list-style</c>, not a <c>style:style</c>): <c>L1</c>, ...</summary>
    List,

    /// <summary><c>drawing-page</c> styles of slides and master pages: <c>dp1</c>, ...</summary>
    DrawingPage,

    /// <summary><c>table</c> styles: <c>ta1</c>, ...</summary>
    Table,

    /// <summary><c>table-column</c> styles: <c>co1</c>, ...</summary>
    TableColumn,

    /// <summary><c>table-row</c> styles: <c>ro1</c>, ...</summary>
    TableRow,

    /// <summary><c>table-cell</c> styles: <c>ce1</c>, ...</summary>
    TableCell,

    /// <summary><c>chart</c> styles of the elements of a chart document: <c>ch1</c>, ...</summary>
    Chart,
}

/// <summary>The names that belong to the automatic style families.</summary>
internal static class AutomaticStyleFamilies
{
    private static readonly string[] s_prefixes = ["gr", "pr", "P", "T", "L", "dp", "ta", "co", "ro", "ce", "ch"];

    private static readonly OdfStyleFamily[] s_odfFamilies =
    [
        OdfStyleFamily.Graphic,
        OdfStyleFamily.Presentation,
        OdfStyleFamily.Paragraph,
        OdfStyleFamily.Text,
        OdfStyleFamily.Unknown,
        OdfStyleFamily.DrawingPage,
        OdfStyleFamily.Table,
        OdfStyleFamily.TableColumn,
        OdfStyleFamily.TableRow,
        OdfStyleFamily.TableCell,
        OdfStyleFamily.Chart,
    ];

    /// <summary>Gets the number of families.</summary>
    public static int Count => s_prefixes.Length;

    /// <summary>Gets the prefix of the generated names of a family.</summary>
    /// <param name="family">The family.</param>
    /// <returns>The prefix, for example <c>gr</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="family"/> is not a member of <see cref="AutomaticStyleFamily"/>.</exception>
    public static string PrefixOf(AutomaticStyleFamily family)
    {
        Check(family);
        return s_prefixes[(int)family];
    }

    /// <summary>Gets the <c>style:family</c> of a family of <c>style:style</c> elements.</summary>
    /// <param name="family">The family.</param>
    /// <returns>The family of the style index; <see cref="OdfStyleFamily.Unknown"/> for <see cref="AutomaticStyleFamily.List"/>, which is not a <c>style:style</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="family"/> is not a member of <see cref="AutomaticStyleFamily"/>.</exception>
    public static OdfStyleFamily OdfFamilyOf(AutomaticStyleFamily family)
    {
        Check(family);
        return s_odfFamilies[(int)family];
    }

    internal static void Check(AutomaticStyleFamily family)
    {
        if ((uint)family >= (uint)s_prefixes.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(family), family, "The family is not a member of AutomaticStyleFamily.");
        }
    }
}

/// <summary>One property of an automatic style: an attribute of a property element, or a structured child of it (<c>style:tab-stops</c>).</summary>
/// <param name="Group">The property element that holds it, for example <see cref="OdfPropertyGroup.Text"/>.</param>
/// <param name="Namespace">The namespace of the attribute or child; a namespace of the table, not <see cref="OdfNamespace.Unknown"/>.</param>
/// <param name="LocalName">The local name of the attribute or child.</param>
/// <param name="Value">The attribute value as it is written; empty for a structured child.</param>
/// <param name="Kind">How the value is compared with the same property of another style, so that <c>1cm</c> and <c>10mm</c> are one value.</param>
/// <param name="Element">The structured child, or <see langword="null"/> for an attribute.</param>
internal readonly record struct AutomaticStyleProperty(
    OdfPropertyGroup Group,
    OdfNamespace Namespace,
    string LocalName,
    string Value,
    OdfValueKind Kind = OdfValueKind.Text,
    OdfStyleElement? Element = null)
{
    /// <summary>Gets a value indicating whether the property is a structured child element and not an attribute.</summary>
    public bool IsElement => Element is not null;

    /// <summary>Creates an attribute property from a property specification and its value.</summary>
    /// <param name="property">The specification; it names the group, the attribute and how its values are compared.</param>
    /// <param name="value">The value as it is written.</param>
    /// <returns>The property.</returns>
    /// <exception cref="ArgumentException"><paramref name="property"/> is a structured child (use <see cref="FromElement"/>).</exception>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static AutomaticStyleProperty From(OdfPropertySpec property, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (property.IsElement)
        {
            throw new ArgumentException("A structured property is given as its element.", nameof(property));
        }

        return new AutomaticStyleProperty(property.Group, property.Namespace, property.LocalName, value, property.Kind);
    }

    /// <summary>Creates a structured property: a child element of a property element.</summary>
    /// <param name="group">The property element that holds it.</param>
    /// <param name="element">The child, in a namespace of the table.</param>
    /// <returns>The property.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
    public static AutomaticStyleProperty FromElement(OdfPropertyGroup group, OdfStyleElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return new AutomaticStyleProperty(group, element.Namespace, element.LocalName, string.Empty, OdfValueKind.Text, element);
    }
}

/// <summary>An attribute of the style element itself, other than its name, family and parent: <c>style:list-style-name</c>, <c>style:master-page-name</c>, <c>style:data-style-name</c> and the like.</summary>
/// <param name="Namespace">The namespace of the attribute; a namespace of the table.</param>
/// <param name="LocalName">The local name of the attribute.</param>
/// <param name="Value">The attribute value.</param>
internal readonly record struct AutomaticStyleAttribute(OdfNamespace Namespace, string LocalName, string Value);

/// <summary>
/// The content of one automatic style, after the context was subtracted (spec 23 section 6.8 steps 2 and 3): its parent, the attributes of the style
/// element, its properties and, for a list style, its level elements. The content is immutable and is the key that the table deduplicates by.
/// </summary>
/// <remarks>
/// The properties and attributes are held in a canonical order (property element, namespace of the table, local name), so two styles that say the same
/// are equal whatever order the caller listed them in. Values are compared in a normal form that follows <see cref="OdfValueKind"/> (lengths in
/// centimeters, percentages, lowercase colors, numbers, booleans and angles), and a value that no kind names is compared as a length, a percentage or
/// a color when it reads as one and otherwise as text; the value that is written is the caller's own text, so a font size given in points stays in points.
/// </remarks>
internal sealed class AutomaticStyleSpec
{
    // The order in which a style writes its property elements, as LibreOffice writes them: the element of the family first, text last.
    private static readonly OdfPropertyGroup[] s_groupOrder =
    [
        OdfPropertyGroup.Table,
        OdfPropertyGroup.TableColumn,
        OdfPropertyGroup.TableRow,
        OdfPropertyGroup.TableCell,
        OdfPropertyGroup.DrawingPage,
        OdfPropertyGroup.Chart,
        OdfPropertyGroup.Graphic,
        OdfPropertyGroup.Section,
        OdfPropertyGroup.Ruby,
        OdfPropertyGroup.Paragraph,
        OdfPropertyGroup.Text,
    ];

    private static readonly Dictionary<(OdfPropertyGroup, OdfNamespace, string), OdfValueKind> s_kinds = BuildKinds();

    private readonly AutomaticStyleAttribute[] _attributes;
    private readonly AutomaticStyleProperty[] _properties;
    private readonly OdfStyleElement[] _children;
    private string? _key;

    /// <summary>Initializes the content of a style.</summary>
    /// <param name="parentName"><c>style:parent-style-name</c>, or <see langword="null"/> for none.</param>
    /// <param name="properties">The properties, in any order, or <see langword="null"/> for none.</param>
    /// <param name="attributes">The attributes of the style element, in any order, or <see langword="null"/> for none.</param>
    /// <param name="children">The child elements of a list style (its level styles), in document order, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentException">A property or attribute has an empty name, a namespace outside the table, or repeats another.</exception>
    public AutomaticStyleSpec(
        string? parentName = null,
        IEnumerable<AutomaticStyleProperty>? properties = null,
        IEnumerable<AutomaticStyleAttribute>? attributes = null,
        IEnumerable<OdfStyleElement>? children = null)
    {
        ParentName = string.IsNullOrEmpty(parentName) ? null : parentName;
        _properties = properties is null ? [] : [.. properties];
        _attributes = attributes is null ? [] : [.. attributes];
        _children = children is null ? [] : [.. children];
        foreach (AutomaticStyleProperty property in _properties)
        {
            CheckName(property.Namespace, property.LocalName, nameof(properties));
            if (GroupRank(property.Group) < 0)
            {
                throw new ArgumentException("A property needs the group of a property element.", nameof(properties));
            }

            if (property.Value is null || (property.IsElement && property.Element is null))
            {
                throw new ArgumentException("A property needs a value.", nameof(properties));
            }
        }

        foreach (AutomaticStyleAttribute attribute in _attributes)
        {
            CheckName(attribute.Namespace, attribute.LocalName, nameof(attributes));
            ArgumentNullException.ThrowIfNull(attribute.Value, nameof(attributes));
        }

        foreach (OdfStyleElement child in _children)
        {
            ArgumentNullException.ThrowIfNull(child, nameof(children));
        }

        Array.Sort(_properties, CompareProperties);
        Array.Sort(_attributes, CompareAttributes);
        for (int i = 1; i < _properties.Length; i++)
        {
            if (CompareProperties(_properties[i - 1], _properties[i]) == 0)
            {
                throw new ArgumentException("The property " + _properties[i].LocalName + " is given twice.", nameof(properties));
            }
        }

        for (int i = 1; i < _attributes.Length; i++)
        {
            if (CompareAttributes(_attributes[i - 1], _attributes[i]) == 0)
            {
                throw new ArgumentException("The attribute " + _attributes[i].LocalName + " is given twice.", nameof(attributes));
            }
        }
    }

    /// <summary>Gets <c>style:parent-style-name</c>, or <see langword="null"/>.</summary>
    public string? ParentName { get; }

    /// <summary>Gets the properties in canonical order.</summary>
    public IReadOnlyList<AutomaticStyleProperty> Properties => _properties;

    /// <summary>Gets the attributes of the style element in canonical order.</summary>
    public IReadOnlyList<AutomaticStyleAttribute> Attributes => _attributes;

    /// <summary>Gets the child elements of a list style in document order.</summary>
    public IReadOnlyList<OdfStyleElement> Children => _children;

    /// <summary>Gets a value indicating whether the content says nothing: no parent, attribute, property or child. The context already provides everything, so no style is needed.</summary>
    public bool IsEmpty => ParentName is null && _properties.Length == 0 && _attributes.Length == 0 && _children.Length == 0;

    /// <summary>Gets the canonical text of the content: equal for two contents exactly when they say the same.</summary>
    public string Key => _key ??= BuildKey();

    /// <summary>
    /// Reads the content of a <c>style:style</c> that was loaded: its parent, the attributes of its element other than name and family, and the
    /// attributes and structured children of its own property elements. Attributes of namespaces outside the table are not part of the content.
    /// </summary>
    /// <param name="style">The loaded style.</param>
    /// <returns>The content, in the form that the table compares.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is <see langword="null"/>.</exception>
    public static AutomaticStyleSpec FromStyle(OdfStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        var attributes = new List<AutomaticStyleAttribute>();
        foreach (OdfStyleAttribute attribute in style.Element.Attributes)
        {
            if (attribute.Namespace == OdfNamespace.Unknown || IsStyleIdentity(attribute))
            {
                continue;
            }

            attributes.Add(new AutomaticStyleAttribute(attribute.Namespace, attribute.LocalName, attribute.Value));
        }

        var properties = new Dictionary<(OdfPropertyGroup, OdfNamespace, string, bool), AutomaticStyleProperty>();
        foreach (OdfStylePropertySet set in style.PropertySets)
        {
            foreach (OdfStyleAttribute attribute in set.Element.Attributes)
            {
                if (attribute.Namespace == OdfNamespace.Unknown)
                {
                    continue;
                }

                // A style with two property elements of one group reads as one set in which the first element's value wins (OdfStyle).
                _ = properties.TryAdd(
                    (set.Group, attribute.Namespace, attribute.LocalName, false),
                    new AutomaticStyleProperty(set.Group, attribute.Namespace, attribute.LocalName, attribute.Value, KindOf(set.Group, attribute.Namespace, attribute.LocalName)));
            }

            foreach (OdfStyleElement child in set.Element.Children)
            {
                if (child.Namespace != OdfNamespace.Unknown)
                {
                    _ = properties.TryAdd((set.Group, child.Namespace, child.LocalName, true), AutomaticStyleProperty.FromElement(set.Group, child));
                }
            }
        }

        return new AutomaticStyleSpec(style.ParentName, properties.Values, attributes);
    }

    /// <summary>Reads the content of a loaded <c>text:list-style</c>: its attributes other than the name and its level elements.</summary>
    /// <param name="listStyle">The element.</param>
    /// <returns>The content, in the form that the table compares.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="listStyle"/> is <see langword="null"/>.</exception>
    public static AutomaticStyleSpec FromListStyle(OdfStyleElement listStyle)
    {
        ArgumentNullException.ThrowIfNull(listStyle);
        var attributes = new List<AutomaticStyleAttribute>();
        foreach (OdfStyleAttribute attribute in listStyle.Attributes)
        {
            if (attribute.Namespace != OdfNamespace.Unknown && !(attribute.Namespace == OdfNamespace.Style && attribute.LocalName == "name"))
            {
                attributes.Add(new AutomaticStyleAttribute(attribute.Namespace, attribute.LocalName, attribute.Value));
            }
        }

        var children = new List<OdfStyleElement>();
        foreach (OdfStyleElement child in listStyle.Children)
        {
            if (child.Namespace != OdfNamespace.Unknown)
            {
                children.Add(child);
            }
        }

        return new AutomaticStyleSpec(null, null, attributes, children);
    }

    internal static int GroupRank(OdfPropertyGroup group)
    {
        return Array.IndexOf(s_groupOrder, group);
    }

    internal static int CompareProperties(AutomaticStyleProperty left, AutomaticStyleProperty right)
    {
        int byGroup = GroupRank(left.Group).CompareTo(GroupRank(right.Group));
        if (byGroup != 0)
        {
            return byGroup;
        }

        int byNamespace = ((int)left.Namespace).CompareTo((int)right.Namespace);
        if (byNamespace != 0)
        {
            return byNamespace;
        }

        int byName = string.CompareOrdinal(left.LocalName, right.LocalName);
        return byName != 0 ? byName : left.IsElement.CompareTo(right.IsElement);
    }

    internal static int CompareAttributes(AutomaticStyleAttribute left, AutomaticStyleAttribute right)
    {
        int byNamespace = ((int)left.Namespace).CompareTo((int)right.Namespace);
        return byNamespace != 0 ? byNamespace : string.CompareOrdinal(left.LocalName, right.LocalName);
    }

    private static bool IsStyleIdentity(OdfStyleAttribute attribute)
    {
        return attribute.Namespace == OdfNamespace.Style
            && attribute.LocalName is "name" or "family" or "parent-style-name";
    }

    private static void CheckName(OdfNamespace ns, string localName, string parameter)
    {
        if (ns == OdfNamespace.Unknown || OdfNamespaces.UriOf(ns) is null || ns == OdfNamespace.Xml)
        {
            throw new ArgumentException("A property or attribute is in a namespace of the table.", parameter);
        }

        if (string.IsNullOrEmpty(localName))
        {
            throw new ArgumentException("A property or attribute has a name.", parameter);
        }
    }

    private string BuildKey()
    {
        var key = new StringBuilder();
        AppendText(key, 'P', ParentName ?? string.Empty);
        foreach (AutomaticStyleAttribute attribute in _attributes)
        {
            key.Append('A').Append((int)attribute.Namespace).Append('|').Append(attribute.LocalName);
            AppendText(key, '=', NormalizeValue(OdfValueKind.Text, attribute.Value));
        }

        foreach (AutomaticStyleProperty property in _properties)
        {
            key.Append('G').Append((int)property.Group).Append('|').Append((int)property.Namespace).Append('|').Append(property.LocalName).Append(property.IsElement ? 'E' : 'V');
            AppendText(key, '=', property.IsElement ? OdfStyleLayers.Canonical(property.Element!) : NormalizeValue(property.Kind, property.Value));
        }

        foreach (OdfStyleElement child in _children)
        {
            AppendText(key, 'C', OdfStyleLayers.Canonical(child));
        }

        return key.ToString();
    }

    // The text carries its length, so two different contents never give the same key.
    private static void AppendText(StringBuilder key, char tag, string text)
    {
        key.Append(tag).Append(text.Length).Append(':').Append(text).Append(';');
    }

    /// <summary>Gives the normal form of a value that two styles are compared by.</summary>
    /// <param name="kind">How the value is read.</param>
    /// <param name="text">The value as written.</param>
    /// <returns>The normal form: a length in centimeters, a percentage, a lowercase color, a shortest number, <c>true</c> or <c>false</c>, an angle in degrees, or the trimmed text.</returns>
    internal static string NormalizeValue(OdfValueKind kind, string text)
    {
        string trimmed = text.Trim();
        switch (kind)
        {
            case OdfValueKind.Number when OdfNumber.TryParseDouble(trimmed, out double number):
                return OdfNumber.Format(number);
            case OdfValueKind.Boolean when OdfBoolean.TryParse(trimmed, out bool flag):
                return OdfBoolean.Format(flag);
            case OdfValueKind.Angle when OdfAngle.TryParse(trimmed, false, out Angle angle, out bool hadUnit) && hadUnit:
                return OdfAngle.FormatDegrees(angle);
            default:
                break;
        }

        // Lengths, percentages and colors are told by their shape, so that a property that no list knows is compared the same way.
        if (OdfLength.TryParse(trimmed, out Length length))
        {
            return OdfLength.Format(length);
        }

        if (OdfPercent.TryParse(trimmed, out Ratio ratio))
        {
            return OdfPercent.Format(ratio);
        }

        return OdfColor.TryParse(trimmed, out Rgb24 color) ? OdfColor.Format(color) : trimmed;
    }

    private static OdfValueKind KindOf(OdfPropertyGroup group, OdfNamespace ns, string localName)
    {
        return s_kinds.TryGetValue((group, ns, localName), out OdfValueKind kind) ? kind : OdfValueKind.Text;
    }

    private static Dictionary<(OdfPropertyGroup, OdfNamespace, string), OdfValueKind> BuildKinds()
    {
        var kinds = new Dictionary<(OdfPropertyGroup, OdfNamespace, string), OdfValueKind>();
        foreach (IReadOnlyList<OdfPropertySpec> list in new[] { ShapeStyleEmitter.StandardProperties, TextStyleEmitter.ParagraphProperties, TextStyleEmitter.TextProperties })
        {
            foreach (OdfPropertySpec spec in list)
            {
                if (!spec.IsElement)
                {
                    _ = kinds.TryAdd((spec.Group, spec.Namespace, spec.LocalName), spec.Kind);
                }
            }
        }

        return kinds;
    }
}

/// <summary>The style that an element had when it was loaded: the name it used and the content that style had, so the table can reuse the name while that content is unchanged (FR-ODP-371).</summary>
/// <param name="Name">The name of the automatic style.</param>
/// <param name="Spec">What the style said, as <see cref="AutomaticStyleSpec.FromStyle"/> reads it.</param>
internal readonly record struct PreservedAutomaticStyle(string Name, AutomaticStyleSpec Spec);

/// <summary>One style of the table: its family, its name and what it says.</summary>
/// <param name="Family">The family.</param>
/// <param name="Name">The name that elements refer to.</param>
/// <param name="Spec">The content.</param>
internal sealed record AutomaticStyleEntry(AutomaticStyleFamily Family, string Name, AutomaticStyleSpec Spec);

/// <summary>
/// The automatic styles of one part of an ODP package (spec 23 section 6.8, FR-ODP-371): it takes the content that remains after the context was
/// subtracted from an element's effective formatting, deduplicates it per family, names it, and writes the <c>office:automatic-styles</c> children.
/// </summary>
/// <remarks>
/// <para>
/// <b>Names.</b> A new style gets the prefix of its family (<c>gr</c>, <c>pr</c>, <c>P</c>, <c>T</c>, <c>L</c>, <c>dp</c>, <c>ta</c>, <c>co</c>,
/// <c>ro</c>, <c>ce</c>) and the next number of that family, counted from 1 in the order in which styles are first asked for, so the names depend on the
/// order of the calls and on nothing else. A table has the optional <c>namePrefix</c> in front of every generated name: automatic names are scoped to
/// their file (FR-ODP-050), and a flat document has one scope, so the table of <c>styles.xml</c> of a document that is also written flat takes a
/// prefix (<c>M</c>, as LibreOffice names them) to keep its names apart from those of <c>content.xml</c>.
/// </para>
/// <para>
/// <b>Reuse.</b> An element that was loaded brings the style it had (<see cref="PreservedAutomaticStyle"/>, found by
/// <see cref="FindPreserved"/> through <see cref="StyleNameMemory"/>). When the content that the writer now needs equals the content of that style
/// (parent included), the style keeps its name, unless the name is already taken by a different content in this table; then a generated name is used,
/// so the output is valid whatever the loaded names were. <see cref="Reserve"/> sets names aside before the first call so that a generated name never
/// takes a name that a later element will bring.
/// </para>
/// <para>
/// <b>Output.</b> <see cref="Write"/> writes the styles family by family in the order of <see cref="AutomaticStyleFamily"/>, each in the order of its
/// first request: <c>style:style</c> with <c>style:name</c>, <c>style:family</c>, <c>style:parent-style-name</c>, the other attributes, and the
/// property elements in the order of <see cref="OdfPropertyGroup"/>, with their attributes and then their structured children in canonical order; or
/// <c>text:list-style</c> with its attributes and level elements. The table is not thread-safe.
/// </para>
/// </remarks>
internal sealed class AutomaticStyleTable
{
    private readonly string _namePrefix;
    private readonly Dictionary<string, AutomaticStyleEntry>[] _byKey;
    private readonly Dictionary<string, AutomaticStyleEntry>[] _byName;
    private readonly List<AutomaticStyleEntry>[] _entries;
    private readonly HashSet<string>[] _reserved;
    private readonly int[] _lastNumber;

    /// <summary>Initializes an empty table.</summary>
    /// <param name="namePrefix">The text in front of every generated name, or empty for none; it must keep the name an NCName.</param>
    /// <exception cref="ArgumentNullException"><paramref name="namePrefix"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="namePrefix"/> makes a generated name something other than an NCName.</exception>
    public AutomaticStyleTable(string namePrefix = "")
    {
        ArgumentNullException.ThrowIfNull(namePrefix);
        if (!OdfName.IsNCName(namePrefix + "x"))
        {
            throw new ArgumentException("The prefix must keep the generated names NCNames.", nameof(namePrefix));
        }

        _namePrefix = namePrefix;
        int count = AutomaticStyleFamilies.Count;
        _byKey = new Dictionary<string, AutomaticStyleEntry>[count];
        _byName = new Dictionary<string, AutomaticStyleEntry>[count];
        _entries = new List<AutomaticStyleEntry>[count];
        _reserved = new HashSet<string>[count];
        _lastNumber = new int[count];
        for (int i = 0; i < count; i++)
        {
            _byKey[i] = new Dictionary<string, AutomaticStyleEntry>(StringComparer.Ordinal);
            _byName[i] = new Dictionary<string, AutomaticStyleEntry>(StringComparer.Ordinal);
            _entries[i] = [];
            _reserved[i] = new HashSet<string>(StringComparer.Ordinal);
        }
    }

    /// <summary>Gets the number of styles in the table.</summary>
    public int Count
    {
        get
        {
            int count = 0;
            foreach (List<AutomaticStyleEntry> list in _entries)
            {
                count += list.Count;
            }

            return count;
        }
    }

    /// <summary>Gets the styles in the order they are written: by family, then by first request.</summary>
    public IReadOnlyList<AutomaticStyleEntry> Entries
    {
        get
        {
            var all = new List<AutomaticStyleEntry>(Count);
            foreach (List<AutomaticStyleEntry> list in _entries)
            {
                all.AddRange(list);
            }

            return all;
        }
    }

    /// <summary>Sets a name aside, so that a generated name of the family never takes it; the name stays available for the element that brings it.</summary>
    /// <param name="family">The family.</param>
    /// <param name="name">The name of a loaded automatic style that a later request may reuse.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="family"/> is not a member of <see cref="AutomaticStyleFamily"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is null or empty.</exception>
    public void Reserve(AutomaticStyleFamily family, string name)
    {
        AutomaticStyleFamilies.Check(family);
        ArgumentException.ThrowIfNullOrEmpty(name);
        _ = _reserved[(int)family].Add(name);
    }

    /// <summary>Gives the name of the style that says what a spec says, adding the style on its first request.</summary>
    /// <param name="family">The family of the element's style.</param>
    /// <param name="spec">What the element needs beyond its context.</param>
    /// <param name="preserved">The style that the element had when it was loaded, or <see langword="null"/>.</param>
    /// <returns>The name, or <see langword="null"/> when <paramref name="spec"/> is empty: the element needs no automatic style.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spec"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="family"/> is not a member of <see cref="AutomaticStyleFamily"/>.</exception>
    public string? GetName(AutomaticStyleFamily family, AutomaticStyleSpec spec, PreservedAutomaticStyle? preserved = null)
    {
        AutomaticStyleFamilies.Check(family);
        ArgumentNullException.ThrowIfNull(spec);
        if (spec.IsEmpty)
        {
            return null;
        }

        int index = (int)family;
        string key = spec.Key;
        if (_byKey[index].TryGetValue(key, out AutomaticStyleEntry? known))
        {
            return known.Name;
        }

        string name;
        if (preserved is { } kept
            && !string.IsNullOrEmpty(kept.Name)
            && OdfName.IsNCName(kept.Name)
            && !_byName[index].ContainsKey(kept.Name)
            && string.Equals(kept.Spec.Key, key, StringComparison.Ordinal))
        {
            name = kept.Name;
        }
        else
        {
            name = Generate(index);
        }

        var entry = new AutomaticStyleEntry(family, name, spec);
        _byKey[index].Add(key, entry);
        _byName[index].Add(name, entry);
        _entries[index].Add(entry);
        return name;
    }

    /// <summary>Finds a style by family and name.</summary>
    /// <param name="family">The family.</param>
    /// <param name="name">The name.</param>
    /// <param name="entry">The style, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the table has the style.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="family"/> is not a member of <see cref="AutomaticStyleFamily"/>.</exception>
    public bool TryGet(AutomaticStyleFamily family, string name, out AutomaticStyleEntry entry)
    {
        AutomaticStyleFamilies.Check(family);
        ArgumentNullException.ThrowIfNull(name);
        if (_byName[(int)family].TryGetValue(name, out AutomaticStyleEntry? found))
        {
            entry = found;
            return true;
        }

        entry = null!;
        return false;
    }

    /// <summary>
    /// Finds the style that a loaded element used for an attribute: the name that <see cref="StyleNameMemory"/> kept on its model node and the content
    /// of the automatic style of that name in the loaded file. A name that no automatic style of the family has in the file, or that names a common
    /// style, gives <see langword="null"/>: a common style is not renamed into the automatic names.
    /// </summary>
    /// <param name="node">The model node the element became.</param>
    /// <param name="ns">The namespace of the attribute that carried the name, for example <see cref="OdfNamespace.Draw"/>.</param>
    /// <param name="localName">The local name of the attribute, for example <c>style-name</c>.</param>
    /// <param name="family">The family that the name belongs to.</param>
    /// <param name="index">The styles of the loaded document.</param>
    /// <param name="source">The file that contained the element.</param>
    /// <returns>The style, or <see langword="null"/> when the node has no usable name.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="family"/> is not a member of <see cref="AutomaticStyleFamily"/>.</exception>
    public static PreservedAutomaticStyle? FindPreserved(
        ModelNode node,
        OdfNamespace ns,
        string localName,
        AutomaticStyleFamily family,
        OdfStyleIndex index,
        OdfStyleSource source)
    {
        AutomaticStyleFamilies.Check(family);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(localName);
        ArgumentNullException.ThrowIfNull(index);
        if (!StyleNameMemory.TryGet(node, ns, localName, out string name) || name.Length == 0)
        {
            return null;
        }

        if (family == AutomaticStyleFamily.List)
        {
            return index.TryFindResource(OdfNamespace.Text, "list-style", name, source, out OdfStyleResource list) && list.Kind == OdfStyleKind.Automatic
                ? new PreservedAutomaticStyle(name, AutomaticStyleSpec.FromListStyle(list.Element))
                : null;
        }

        return index.TryFind(AutomaticStyleFamilies.OdfFamilyOf(family), name, source, out OdfStyle style) && style.Kind == OdfStyleKind.Automatic
            ? new PreservedAutomaticStyle(name, AutomaticStyleSpec.FromStyle(style))
            : null;
    }

    /// <summary>Writes the styles as the children of <c>office:automatic-styles</c>; the element itself is the caller's.</summary>
    /// <param name="writer">The writer of the part.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public void Write(XmlWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        foreach (List<AutomaticStyleEntry> list in _entries)
        {
            foreach (AutomaticStyleEntry entry in list)
            {
                if (entry.Family == AutomaticStyleFamily.List)
                {
                    WriteListStyle(writer, entry);
                }
                else
                {
                    WriteStyle(writer, entry);
                }
            }
        }
    }

    private string Generate(int index)
    {
        string prefix = _namePrefix + AutomaticStyleFamilies.PrefixOf((AutomaticStyleFamily)index);
        while (true)
        {
            string candidate = prefix + (++_lastNumber[index]).ToString(CultureInfo.InvariantCulture);
            if (!_byName[index].ContainsKey(candidate) && !_reserved[index].Contains(candidate))
            {
                return candidate;
            }
        }
    }

    private static void WriteStyle(XmlWriter writer, AutomaticStyleEntry entry)
    {
        AutomaticStyleSpec spec = entry.Spec;
        writer.WriteStartElement("style", "style", OdfNamespaces.StyleUri);
        Attribute(writer, OdfNamespace.Style, "name", entry.Name);
        Attribute(writer, OdfNamespace.Style, "family", OdfStyleFamilies.NameOf(AutomaticStyleFamilies.OdfFamilyOf(entry.Family))!);
        if (spec.ParentName is not null)
        {
            Attribute(writer, OdfNamespace.Style, "parent-style-name", spec.ParentName);
        }

        foreach (AutomaticStyleAttribute attribute in spec.Attributes)
        {
            Attribute(writer, attribute.Namespace, attribute.LocalName, attribute.Value);
        }

        int at = 0;
        IReadOnlyList<AutomaticStyleProperty> properties = spec.Properties;
        while (at < properties.Count)
        {
            OdfPropertyGroup group = properties[at].Group;
            if (group == OdfPropertyGroup.Graphic && entry.Family == AutomaticStyleFamily.TableCell)
            {
                // The standard has no graphic properties in a cell style; this is where LibreOffice has them.
                writer.WriteStartElement("loext", "graphic-properties", OdfNamespaces.LoextUri);
            }
            else
            {
                writer.WriteStartElement("style", OdfPropertyGroups.NameOf(group)!, OdfNamespaces.StyleUri);
            }

            int end = at;
            while (end < properties.Count && properties[end].Group == group)
            {
                if (!properties[end].IsElement)
                {
                    Attribute(writer, properties[end].Namespace, properties[end].LocalName, properties[end].Value);
                }

                end++;
            }

            for (int i = at; i < end; i++)
            {
                if (properties[i].IsElement)
                {
                    WriteElement(writer, properties[i].Element!);
                }
            }

            writer.WriteEndElement();
            at = end;
        }

        writer.WriteEndElement();
    }

    private static void WriteListStyle(XmlWriter writer, AutomaticStyleEntry entry)
    {
        writer.WriteStartElement("text", "list-style", OdfNamespaces.TextUri);
        Attribute(writer, OdfNamespace.Style, "name", entry.Name);
        foreach (AutomaticStyleAttribute attribute in entry.Spec.Attributes)
        {
            Attribute(writer, attribute.Namespace, attribute.LocalName, attribute.Value);
        }

        foreach (OdfStyleElement child in entry.Spec.Children)
        {
            WriteElement(writer, child);
        }

        writer.WriteEndElement();
    }

    private static void Attribute(XmlWriter writer, OdfNamespace ns, string localName, string value)
    {
        writer.WriteAttributeString(OdfNamespaces.PrefixOf(ns)!, localName, OdfNamespaces.UriOf(ns)!, value);
    }

    // Writes a loaded element again: names in the namespaces of the table get the conventional prefixes, other names keep the prefix they had.
    private static void WriteElement(XmlWriter writer, OdfStyleElement element)
    {
        string prefix = OdfNamespaces.PrefixOf(element.Namespace) ?? element.Prefix;
        writer.WriteStartElement(prefix, element.LocalName, element.NamespaceUri);
        foreach (OdfStyleAttribute attribute in element.Attributes)
        {
            if (attribute.NamespaceUri.Length == 0)
            {
                writer.WriteAttributeString(attribute.LocalName, attribute.Value);
            }
            else
            {
                writer.WriteAttributeString(OdfNamespaces.PrefixOf(attribute.Namespace) ?? attribute.Prefix, attribute.LocalName, attribute.NamespaceUri, attribute.Value);
            }
        }

        foreach (OdfStyleElement child in element.Children)
        {
            WriteElement(writer, child);
        }

        if (element.Text.Length > 0)
        {
            writer.WriteString(element.Text);
        }

        writer.WriteEndElement();
    }
}
