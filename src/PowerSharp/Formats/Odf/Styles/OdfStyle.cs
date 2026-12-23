// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Odf.Styles;

/// <summary>The file of an ODF package that a style or font face was read from; automatic styles are scoped to it (FR-ODP-050).</summary>
internal enum OdfStyleSource
{
    /// <summary><c>styles.xml</c> (a flat document's styles part): the common styles, the default styles and the automatic styles of the master pages.</summary>
    Styles = 0,

    /// <summary><c>content.xml</c> (a flat document's content part): the automatic styles of the pages and their shapes.</summary>
    Content = 1,
}

/// <summary>What kind of style an entry of the index is (FR-ODP-050).</summary>
internal enum OdfStyleKind
{
    /// <summary>A style of <c>office:styles</c>: named, visible to the user, a parent of other styles.</summary>
    Common,

    /// <summary>A style of <c>office:automatic-styles</c>: one per distinct direct formatting, scoped to its file.</summary>
    Automatic,

    /// <summary>A <c>style:default-style</c>: the defaults of one family, without a name.</summary>
    Default,
}

/// <summary>The <c>style:family</c> values of ODF 1.4 (OASIS ODF 1.4 Part 1 section 19.480); a value outside the list is <see cref="Unknown"/>.</summary>
internal enum OdfStyleFamily
{
    /// <summary>A family that this enumeration does not name; the text is in <see cref="OdfStyle.FamilyName"/>.</summary>
    Unknown = 0,

    /// <summary><c>text</c>: character formatting of spans.</summary>
    Text,

    /// <summary><c>paragraph</c>.</summary>
    Paragraph,

    /// <summary><c>section</c>.</summary>
    Section,

    /// <summary><c>ruby</c>.</summary>
    Ruby,

    /// <summary><c>table</c>.</summary>
    Table,

    /// <summary><c>table-column</c>.</summary>
    TableColumn,

    /// <summary><c>table-row</c>.</summary>
    TableRow,

    /// <summary><c>table-cell</c>.</summary>
    TableCell,

    /// <summary><c>table-page</c>.</summary>
    TablePage,

    /// <summary><c>chart</c>.</summary>
    Chart,

    /// <summary><c>default</c>.</summary>
    Default,

    /// <summary><c>drawing-page</c>: the properties of a slide (background, transition).</summary>
    DrawingPage,

    /// <summary><c>graphic</c>: shapes.</summary>
    Graphic,

    /// <summary><c>presentation</c>: placeholders and presentation objects.</summary>
    Presentation,

    /// <summary><c>control</c>.</summary>
    Control,
}

/// <summary>The names of the style families.</summary>
internal static class OdfStyleFamilies
{
    private static readonly (OdfStyleFamily Family, string Name)[] s_names =
    [
        (OdfStyleFamily.Text, "text"),
        (OdfStyleFamily.Paragraph, "paragraph"),
        (OdfStyleFamily.Section, "section"),
        (OdfStyleFamily.Ruby, "ruby"),
        (OdfStyleFamily.Table, "table"),
        (OdfStyleFamily.TableColumn, "table-column"),
        (OdfStyleFamily.TableRow, "table-row"),
        (OdfStyleFamily.TableCell, "table-cell"),
        (OdfStyleFamily.TablePage, "table-page"),
        (OdfStyleFamily.Chart, "chart"),
        (OdfStyleFamily.Default, "default"),
        (OdfStyleFamily.DrawingPage, "drawing-page"),
        (OdfStyleFamily.Graphic, "graphic"),
        (OdfStyleFamily.Presentation, "presentation"),
        (OdfStyleFamily.Control, "control"),
    ];

    /// <summary>Reads a <c>style:family</c> value; the comparison is ordinal.</summary>
    /// <param name="name">The attribute value.</param>
    /// <param name="family">The family, or <see cref="OdfStyleFamily.Unknown"/> when the value names none.</param>
    /// <returns><see langword="true"/> when the value is one of the families.</returns>
    public static bool TryParse(string? name, out OdfStyleFamily family)
    {
        foreach ((OdfStyleFamily candidate, string text) in s_names)
        {
            if (string.Equals(name, text, StringComparison.Ordinal))
            {
                family = candidate;
                return true;
            }
        }

        family = OdfStyleFamily.Unknown;
        return false;
    }

    /// <summary>Gets the <c>style:family</c> value of a family.</summary>
    /// <param name="family">The family.</param>
    /// <returns>The value, or <see langword="null"/> for <see cref="OdfStyleFamily.Unknown"/> and a value outside the enumeration.</returns>
    public static string? NameOf(OdfStyleFamily family)
    {
        foreach ((OdfStyleFamily candidate, string text) in s_names)
        {
            if (candidate == family)
            {
                return text;
            }
        }

        return null;
    }
}

/// <summary>The property elements of a style, each a group of properties that resolve together (FR-ODP-052).</summary>
internal enum OdfPropertyGroup
{
    /// <summary>An element that is not a property element of the table.</summary>
    None = 0,

    /// <summary><c>style:text-properties</c>.</summary>
    Text,

    /// <summary><c>style:paragraph-properties</c>.</summary>
    Paragraph,

    /// <summary><c>style:graphic-properties</c>.</summary>
    Graphic,

    /// <summary><c>style:drawing-page-properties</c>.</summary>
    DrawingPage,

    /// <summary><c>style:section-properties</c>.</summary>
    Section,

    /// <summary><c>style:ruby-properties</c>.</summary>
    Ruby,

    /// <summary><c>style:table-properties</c>.</summary>
    Table,

    /// <summary><c>style:table-column-properties</c>.</summary>
    TableColumn,

    /// <summary><c>style:table-row-properties</c>.</summary>
    TableRow,

    /// <summary><c>style:table-cell-properties</c>.</summary>
    TableCell,

    /// <summary><c>style:chart-properties</c>.</summary>
    Chart,
}

/// <summary>The local names of the property elements.</summary>
internal static class OdfPropertyGroups
{
    private static readonly (OdfPropertyGroup Group, string LocalName)[] s_names =
    [
        (OdfPropertyGroup.Text, "text-properties"),
        (OdfPropertyGroup.Paragraph, "paragraph-properties"),
        (OdfPropertyGroup.Graphic, "graphic-properties"),
        (OdfPropertyGroup.DrawingPage, "drawing-page-properties"),
        (OdfPropertyGroup.Section, "section-properties"),
        (OdfPropertyGroup.Ruby, "ruby-properties"),
        (OdfPropertyGroup.Table, "table-properties"),
        (OdfPropertyGroup.TableColumn, "table-column-properties"),
        (OdfPropertyGroup.TableRow, "table-row-properties"),
        (OdfPropertyGroup.TableCell, "table-cell-properties"),
        (OdfPropertyGroup.Chart, "chart-properties"),
    ];

    /// <summary>Tells which group a child element of a style is.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The group when the element is a <c>style:</c> property element of the table or <c>loext:graphic-properties</c>, otherwise <see cref="OdfPropertyGroup.None"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
    public static OdfPropertyGroup Of(OdfStyleElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element.Namespace == OdfNamespace.Loext)
        {
            // LibreOffice writes the fill of a table cell so, because the standard has no graphic properties in a cell style.
            return string.Equals(element.LocalName, "graphic-properties", StringComparison.Ordinal) ? OdfPropertyGroup.Graphic : OdfPropertyGroup.None;
        }

        if (element.Namespace != OdfNamespace.Style)
        {
            return OdfPropertyGroup.None;
        }

        foreach ((OdfPropertyGroup group, string localName) in s_names)
        {
            if (string.Equals(element.LocalName, localName, StringComparison.Ordinal))
            {
                return group;
            }
        }

        return OdfPropertyGroup.None;
    }

    /// <summary>Gets the local name of the property element of a group.</summary>
    /// <param name="group">The group.</param>
    /// <returns>The local name, for example <c>text-properties</c>; <see langword="null"/> for <see cref="OdfPropertyGroup.None"/>.</returns>
    public static string? NameOf(OdfPropertyGroup group)
    {
        foreach ((OdfPropertyGroup candidate, string localName) in s_names)
        {
            if (candidate == group)
            {
                return localName;
            }
        }

        return null;
    }
}

/// <summary>A property element of a style and the group it belongs to.</summary>
/// <param name="Group">The group.</param>
/// <param name="Element">The element with the properties as attributes and the structured properties (<c>style:tab-stops</c>, <c>style:background-image</c>) as children.</param>
internal readonly record struct OdfStylePropertySet(OdfPropertyGroup Group, OdfStyleElement Element);

/// <summary>
/// A <c>style:style</c> or <c>style:default-style</c> of the index (FR-ODP-050): its name, family, the style names it refers to, and its property
/// elements, with the element itself kept whole so that nothing the style says is lost.
/// </summary>
/// <remarks>
/// A property is looked up by <see cref="TryGetProperty(OdfPropertyGroup, OdfNamespace, string, out string)"/> in the style's own property elements only: the
/// walk up the parent chain and down to the default style is the resolver's (FR-ODP-051, FR-ODP-052). A style that has two property elements of one
/// group (the schema allows one) is read as one set in which the first element's value wins.
/// </remarks>
internal sealed class OdfStyle
{
    private readonly List<OdfStylePropertySet> _propertySets = [];
    private readonly List<OdfStyleElement> _maps = [];
    private readonly List<OdfStyleElement> _otherChildren = [];

    /// <summary>Initializes a style from its element.</summary>
    /// <param name="element">The <c>style:style</c> or <c>style:default-style</c> element.</param>
    /// <param name="kind">The kind of style.</param>
    /// <param name="source">The file the style was read from.</param>
    /// <param name="family">The family.</param>
    /// <param name="familyName">The <c>style:family</c> value as written.</param>
    /// <param name="name">The style name; empty for a default style.</param>
    /// <param name="parentName">The parent style name, or <see langword="null"/> for none.</param>
    /// <param name="order">The number of the style in the order the index read them.</param>
    /// <param name="location">Where the element is, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    public OdfStyle(
        OdfStyleElement element,
        OdfStyleKind kind,
        OdfStyleSource source,
        OdfStyleFamily family,
        string familyName,
        string name,
        string? parentName,
        int order,
        DiagnosticLocation? location)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(familyName);
        ArgumentNullException.ThrowIfNull(name);
        Element = element;
        Kind = kind;
        Source = source;
        Family = family;
        FamilyName = familyName;
        Name = name;
        ParentName = parentName;
        Order = order;
        Location = location;
        string? display = NonEmpty(element.GetAttribute(OdfNamespace.Style, "display-name"));
        DisplayName = display ?? OdfName.Decode(name);
        NextName = NonEmpty(element.GetAttribute(OdfNamespace.Style, "next-style-name"));
        ListStyleName = NonEmpty(element.GetAttribute(OdfNamespace.Style, "list-style-name"));
        MasterPageName = NonEmpty(element.GetAttribute(OdfNamespace.Style, "master-page-name"));
        DataStyleName = NonEmpty(element.GetAttribute(OdfNamespace.Style, "data-style-name"));
        PercentageDataStyleName = NonEmpty(element.GetAttribute(OdfNamespace.Style, "percentage-data-style-name"));
        ClassName = NonEmpty(element.GetAttribute(OdfNamespace.Style, "class"));
        foreach (OdfStyleElement child in element.Children)
        {
            OdfPropertyGroup group = OdfPropertyGroups.Of(child);
            if (group != OdfPropertyGroup.None)
            {
                _propertySets.Add(new OdfStylePropertySet(group, child));
            }
            else if (child.Is(OdfNamespace.Style, "map"))
            {
                _maps.Add(child);
            }
            else
            {
                _otherChildren.Add(child);
            }
        }
    }

    /// <summary>Gets the element of the style, with all its attributes (including those of foreign namespaces) and children.</summary>
    public OdfStyleElement Element { get; }

    /// <summary>Gets the kind of style.</summary>
    public OdfStyleKind Kind { get; }

    /// <summary>Gets the file the style was read from; for an automatic style, the scope it belongs to (FR-ODP-050).</summary>
    public OdfStyleSource Source { get; }

    /// <summary>Gets the family, or <see cref="OdfStyleFamily.Unknown"/> when <see cref="FamilyName"/> is not one of the families of ODF 1.4.</summary>
    public OdfStyleFamily Family { get; }

    /// <summary>Gets the <c>style:family</c> value as written.</summary>
    public string FamilyName { get; }

    /// <summary>Gets the <c>style:name</c>, compared as given (SR-ODP-008); empty for a default style.</summary>
    public string Name { get; }

    /// <summary>Gets the name the user sees: <c>style:display-name</c>, or the <see cref="Name"/> with its <c>_HH_</c> escapes decoded (SR-ODP-008).</summary>
    public string DisplayName { get; }

    /// <summary>Gets <c>style:parent-style-name</c>, or <see langword="null"/> when the style has none (or an empty one, reported with PS2308).</summary>
    public string? ParentName { get; }

    /// <summary>Gets <c>style:next-style-name</c>, or <see langword="null"/>.</summary>
    public string? NextName { get; }

    /// <summary>Gets <c>style:list-style-name</c>, or <see langword="null"/>.</summary>
    public string? ListStyleName { get; }

    /// <summary>Gets <c>style:master-page-name</c>, or <see langword="null"/>.</summary>
    public string? MasterPageName { get; }

    /// <summary>Gets <c>style:data-style-name</c>, or <see langword="null"/>.</summary>
    public string? DataStyleName { get; }

    /// <summary>Gets <c>style:percentage-data-style-name</c>, or <see langword="null"/>.</summary>
    public string? PercentageDataStyleName { get; }

    /// <summary>Gets <c>style:class</c> (<c>text</c>, <c>title</c>, <c>subtitle</c>, <c>outline</c>, ...), or <see langword="null"/>.</summary>
    public string? ClassName { get; }

    /// <summary>Gets the number of the style in the order the index read them, which is the document order within a file.</summary>
    public int Order { get; }

    /// <summary>Gets where the element is, or <see langword="null"/>.</summary>
    public DiagnosticLocation? Location { get; }

    /// <summary>Gets the property elements of the style in document order.</summary>
    public IReadOnlyList<OdfStylePropertySet> PropertySets => _propertySets;

    /// <summary>Gets the <c>style:map</c> children (conditional styles), in document order.</summary>
    public IReadOnlyList<OdfStyleElement> Maps => _maps;

    /// <summary>Gets the children that are neither property elements nor maps (foreign elements and elements of newer editions), kept for preservation.</summary>
    public IReadOnlyList<OdfStyleElement> OtherChildren => _otherChildren;

    /// <summary>Tells whether the style has at least one property element of a group.</summary>
    /// <param name="group">The group.</param>
    /// <returns><see langword="true"/> when the style has one.</returns>
    public bool HasPropertySet(OdfPropertyGroup group)
    {
        foreach (OdfStylePropertySet set in _propertySets)
        {
            if (set.Group == group)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gets the value one property has in this style, without looking at the parent (FR-ODP-052).</summary>
    /// <param name="group">The property element the property is written in, for example <see cref="OdfPropertyGroup.Text"/> for <c>fo:font-size</c>.</param>
    /// <param name="ns">The namespace of the property attribute.</param>
    /// <param name="localName">The local name of the property attribute.</param>
    /// <param name="value">The value, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the style defines the property.</returns>
    public bool TryGetProperty(OdfPropertyGroup group, OdfNamespace ns, string localName, out string value)
    {
        foreach (OdfStylePropertySet set in _propertySets)
        {
            if (set.Group == group && set.Element.GetAttribute(ns, localName) is { } found)
            {
                value = found;
                return true;
            }
        }

        value = string.Empty;
        return false;
    }

    /// <summary>Gets the value of a property attribute of a foreign namespace or without one, without looking at the parent.</summary>
    /// <param name="group">The property element.</param>
    /// <param name="namespaceUri">The namespace name; empty for none.</param>
    /// <param name="localName">The local name.</param>
    /// <param name="value">The value, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the style defines the property.</returns>
    public bool TryGetProperty(OdfPropertyGroup group, string namespaceUri, string localName, out string value)
    {
        foreach (OdfStylePropertySet set in _propertySets)
        {
            if (set.Group == group && set.Element.GetAttribute(namespaceUri, localName) is { } found)
            {
                value = found;
                return true;
            }
        }

        value = string.Empty;
        return false;
    }

    /// <summary>Gets a structured property: a child of a property element (<c>style:tab-stops</c>, <c>style:background-image</c>, <c>style:columns</c>).</summary>
    /// <param name="group">The property element.</param>
    /// <param name="ns">The namespace of the child.</param>
    /// <param name="localName">The local name of the child.</param>
    /// <returns>The child, or <see langword="null"/> when the style does not define it.</returns>
    public OdfStyleElement? FindPropertyChild(OdfPropertyGroup group, OdfNamespace ns, string localName)
    {
        foreach (OdfStylePropertySet set in _propertySets)
        {
            if (set.Group == group && set.Element.FindChild(ns, localName) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static string? NonEmpty(string? value)
    {
        return string.IsNullOrEmpty(value) ? null : value;
    }
}

/// <summary>
/// A named or unnamed element of a styles container that is not a style or a font face: a drawing resource (<c>draw:gradient</c>, <c>draw:hatch</c>,
/// <c>draw:marker</c>, <c>draw:stroke-dash</c>, <c>draw:fill-image</c>, <c>draw:opacity</c>), a list style (<c>text:list-style</c>,
/// <c>text:outline-style</c>), a data style (<c>number:date-style</c> and the like), a page layout, a presentation page layout, a table template, a
/// configuration element, or an element of a foreign namespace (FR-ODP-050, FR-ODP-033).
/// </summary>
internal sealed class OdfStyleResource
{
    /// <summary>Initializes a resource.</summary>
    /// <param name="element">The element, whole.</param>
    /// <param name="name">The name that references use (<c>style:name</c>, <c>draw:name</c> or <c>table:name</c>), or <see langword="null"/> for an unnamed element.</param>
    /// <param name="kind">Whether the element is in <c>office:styles</c> (<see cref="OdfStyleKind.Common"/>) or <c>office:automatic-styles</c> (<see cref="OdfStyleKind.Automatic"/>).</param>
    /// <param name="source">The file the element was read from.</param>
    /// <param name="order">The number of the resource in the order the index read them.</param>
    /// <param name="location">Where the element is, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
    public OdfStyleResource(OdfStyleElement element, string? name, OdfStyleKind kind, OdfStyleSource source, int order, DiagnosticLocation? location)
    {
        ArgumentNullException.ThrowIfNull(element);
        Element = element;
        Name = name;
        Kind = kind;
        Source = source;
        Order = order;
        Location = location;
    }

    /// <summary>Gets the element.</summary>
    public OdfStyleElement Element { get; }

    /// <summary>Gets the name that references use, or <see langword="null"/> for an unnamed element.</summary>
    public string? Name { get; }

    /// <summary>Gets <see cref="OdfStyleKind.Common"/> or <see cref="OdfStyleKind.Automatic"/>.</summary>
    public OdfStyleKind Kind { get; }

    /// <summary>Gets the file the element was read from.</summary>
    public OdfStyleSource Source { get; }

    /// <summary>Gets the number of the resource in the order the index read them.</summary>
    public int Order { get; }

    /// <summary>Gets where the element is, or <see langword="null"/>.</summary>
    public DiagnosticLocation? Location { get; }
}
