// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Odf.Formatting;

/// <summary>Reads the resolved graphic properties of one element as values, reporting those that are invalid (PS2308) and names that nothing has (PS2306).</summary>
internal sealed class OdfPropertyReader
{
    private readonly OdfStyleLayers _layers;
    private readonly OdfPropertyGroup _group;
    private readonly OdfEmittedProperties? _declared;

    /// <summary>Initializes the reader.</summary>
    /// <param name="document">The document.</param>
    /// <param name="layers">The places the properties are looked for.</param>
    /// <param name="group">The property group: graphic properties of a shape or drawing-page properties of a page.</param>
    /// <param name="source">The part that names are looked up from.</param>
    /// <param name="location">Where the element is, or <see langword="null"/>.</param>
    /// <param name="declared">The properties to read, when the others are inherited in the model, or <see langword="null"/> to read all.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="layers"/> is <see langword="null"/>.</exception>
    public OdfPropertyReader(OdfReadContext document, OdfStyleLayers layers, OdfPropertyGroup group, OdfStyleSource source, DiagnosticLocation? location, OdfEmittedProperties? declared = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(layers);
        Document = document;
        _layers = layers;
        _group = group;
        _declared = declared;
        Source = source;
        Location = location;
    }

    /// <summary>Gets the document.</summary>
    public OdfReadContext Document { get; }

    /// <summary>Gets the part that names are looked up from.</summary>
    public OdfStyleSource Source { get; }

    /// <summary>Gets where the element is, or <see langword="null"/>.</summary>
    public DiagnosticLocation? Location { get; }

    /// <summary>Gets the text of a property, or <see langword="null"/>. An extension is <see langword="null"/> when the options do not read extensions.</summary>
    /// <param name="ns">The namespace.</param>
    /// <param name="localName">The local name.</param>
    /// <returns>The trimmed text.</returns>
    public string? Get(OdfNamespace ns, string localName)
    {
        var property = new OdfPropertySpec(_group, ns, localName);
        return (ns == OdfNamespace.Loext && !Document.Options.ReadExtensions) || _declared?.Contains(property) == false
            ? null
            : _layers.TryResolve(property, out OdfEmittedValue value) ? value.Value.Trim() : null;
    }

    /// <summary>Reads a length.</summary>
    /// <param name="ns">The namespace.</param>
    /// <param name="localName">The local name.</param>
    /// <returns>The length, or <see langword="null"/> when it is absent, invalid or beyond the coordinates of the model.</returns>
    public Length? GetLength(OdfNamespace ns, string localName)
    {
        string name = NameOf(ns, localName);
        if (!OdfLength.TryRead(Get(ns, localName), Document.Scope, name, Location, out Length value))
        {
            return null;
        }

        if (value.IsCoordinate)
        {
            return value;
        }

        ReportInvalid(name);
        return null;
    }

    /// <summary>Reads a length that must not be negative.</summary>
    /// <param name="ns">The namespace.</param>
    /// <param name="localName">The local name.</param>
    /// <returns>The length, or <see langword="null"/>.</returns>
    public Length? GetDistance(OdfNamespace ns, string localName)
    {
        Length? value = GetLength(ns, localName);
        if (value < Length.Zero)
        {
            ReportInvalid(NameOf(ns, localName));
            return null;
        }

        return value;
    }

    /// <summary>Reads a percentage.</summary>
    /// <param name="ns">The namespace.</param>
    /// <param name="localName">The local name.</param>
    /// <returns>The ratio, or <see langword="null"/>.</returns>
    public Ratio? GetPercent(OdfNamespace ns, string localName)
    {
        return OdfPercent.TryRead(Get(ns, localName), Document.Scope, NameOf(ns, localName), Location, out Ratio value) ? value : null;
    }

    /// <summary>Reads a color.</summary>
    /// <param name="ns">The namespace.</param>
    /// <param name="localName">The local name.</param>
    /// <returns>The color, or <see langword="null"/>.</returns>
    public Rgb24? GetColor(OdfNamespace ns, string localName)
    {
        return OdfColor.TryRead(Get(ns, localName), Document.Scope, NameOf(ns, localName), Location, out Rgb24 value) ? value : null;
    }

    /// <summary>Reads a truth value.</summary>
    /// <param name="ns">The namespace.</param>
    /// <param name="localName">The local name.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    public bool? GetBoolean(OdfNamespace ns, string localName)
    {
        return OdfBoolean.TryRead(Get(ns, localName), Document.Scope, NameOf(ns, localName), Location, out bool value) ? value : null;
    }

    /// <summary>Finds the drawing resource that a property names.</summary>
    /// <param name="property">The local name of the property in the <c>draw:</c> namespace.</param>
    /// <param name="element">The local name of the resource in the <c>draw:</c> namespace.</param>
    /// <returns>The resource, or <see langword="null"/> when the property is absent, empty or names nothing (PS2306).</returns>
    public OdfStyleResource? FindResource(string property, string element)
    {
        string? name = Get(OdfNamespace.Draw, property);
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        if (Document.Index.TryFindResource(OdfNamespace.Draw, element, name, Source, out OdfStyleResource resource))
        {
            return resource;
        }

        Document.Scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, Location, deduplicationKey: "odf." + element + ":" + name);
        return null;
    }

    /// <summary>Reports PS2308.</summary>
    /// <param name="name">The qualified name of the attribute.</param>
    public void ReportInvalid(string name)
    {
        OdfValueSupport.ReportInvalid(Document.Scope, name, Location);
    }

    /// <summary>Makes a color with an opacity.</summary>
    /// <param name="color">The color.</param>
    /// <param name="opacity">The opacity as ODF writes it, or <see langword="null"/> for opaque.</param>
    /// <returns>The color; an opaque one has no transform.</returns>
    public static ColorSpec Color(Rgb24 color, Ratio? opacity)
    {
        var spec = ColorSpec.FromSrgb(color);
        return opacity is { } value && OdfColor.OpacityToAlpha(value) is var alpha && alpha != Ratio.One ? spec.WithAlpha(alpha) : spec;
    }

    private static string NameOf(OdfNamespace ns, string localName)
    {
        return (OdfNamespaces.PrefixOf(ns) ?? "?") + ":" + localName;
    }
}
