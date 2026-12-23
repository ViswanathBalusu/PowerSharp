// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formats.Odf.Styles;

/// <summary>How the text of a property value is compared with another value of the same property when the reader decides what to declare (spec 23 section 6.2 step 4).</summary>
internal enum OdfValueKind
{
    /// <summary>Plain text (a name, a keyword): equal when the trimmed texts are equal.</summary>
    Text = 0,

    /// <summary>A length (<c>1cm</c> equals <c>10mm</c>).</summary>
    Length,

    /// <summary>A percentage (<c>50%</c> equals <c>50.0%</c>).</summary>
    Percent,

    /// <summary>A length or a percentage; a length never equals a percentage.</summary>
    LengthOrPercent,

    /// <summary>A <c>#rrggbb</c> color (the case of the digits does not matter).</summary>
    Color,

    /// <summary>A number (<c>1</c> equals <c>1.0</c>).</summary>
    Number,

    /// <summary>A boolean (<c>true</c> equals <c>1</c>).</summary>
    Boolean,

    /// <summary>An angle with a unit (<c>90deg</c> equals <c>100grad</c>); an angle without a unit is compared as written, because its unit depends on the producer (FR-ODP-171).</summary>
    Angle,
}

/// <summary>
/// One property that the emission looks at: where it is written (the property element and the attribute), how its values are compared, and the ODF
/// default of the property, which ends the lookup when no style and no default style defines it (spec 23 section 6.2 step 2).
/// </summary>
/// <param name="Group">The property element the attribute is written in, for example <see cref="OdfPropertyGroup.Text"/> for <c>fo:font-size</c>.</param>
/// <param name="Namespace">The namespace of the attribute, or of the child element for a structured property.</param>
/// <param name="LocalName">The local name of the attribute, or of the child element for a structured property.</param>
/// <param name="Kind">How two values of the property are compared.</param>
/// <param name="OdfDefault">The value ODF gives the property when nothing defines it, or <see langword="null"/> when the caller does not know one and an undefined property stays undefined.</param>
/// <param name="IsElement">Whether the property is a child element of the property element (<c>style:tab-stops</c>) rather than an attribute; its value is the canonical text of the element.</param>
internal readonly record struct OdfPropertySpec(
    OdfPropertyGroup Group,
    OdfNamespace Namespace,
    string LocalName,
    OdfValueKind Kind = OdfValueKind.Text,
    string? OdfDefault = null,
    bool IsElement = false)
{
    /// <summary>Gets the qualified name for messages, for example <c>fo:font-size</c>.</summary>
    public string QualifiedName => (OdfNamespaces.PrefixOf(Namespace) ?? "?") + ":" + LocalName;
}

/// <summary>Where a value of an emitted property came from.</summary>
internal enum OdfValueOrigin
{
    /// <summary>A style of the layers or one of its parents.</summary>
    Style = 0,

    /// <summary>The <c>style:default-style</c> of a family.</summary>
    DefaultStyle,

    /// <summary>The ODF default that the property specification carries; no style defines the property.</summary>
    OdfDefault,
}

/// <summary>The value one property resolved to through the layers, and where it came from.</summary>
/// <param name="Property">The property.</param>
/// <param name="Value">The attribute value as the document wrote it, or the canonical text of a structured property; its interpretation is the mapper's.</param>
/// <param name="Style">The style whose property element defined the value; <see langword="null"/> for <see cref="OdfValueOrigin.OdfDefault"/>.</param>
/// <param name="Origin">Where the value came from.</param>
internal readonly record struct OdfEmittedValue(OdfPropertySpec Property, string Value, OdfStyle? Style, OdfValueOrigin Origin);

/// <summary>
/// The properties of one element that the reader declares on the model (FR-ODP-053, FR-ODP-054): the resolved values that differ from what the model
/// inherits at that point, in the order of the property list that was asked about.
/// </summary>
internal sealed class OdfEmittedProperties
{
    private static readonly OdfEmittedValue[] s_none = [];

    private readonly OdfEmittedValue[] _values;

    /// <summary>Initializes the set.</summary>
    /// <param name="values">The declared values.</param>
    /// <param name="resolvedCount">The number of asked-about properties that resolved to a value, declared or not.</param>
    internal OdfEmittedProperties(OdfEmittedValue[] values, int resolvedCount)
    {
        _values = values.Length == 0 ? s_none : values;
        ResolvedCount = resolvedCount;
    }

    /// <summary>Gets the declared values.</summary>
    public IReadOnlyList<OdfEmittedValue> Values => _values;

    /// <summary>Gets the number of declared values.</summary>
    public int Count => _values.Length;

    /// <summary>Gets the number of asked-about properties that resolved to a value, whether it was declared or equal to the inherited one.</summary>
    public int ResolvedCount { get; }

    /// <summary>Gets the declared value of a property.</summary>
    /// <param name="property">The property.</param>
    /// <param name="value">The value, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the property is declared.</returns>
    public bool TryGet(OdfPropertySpec property, out OdfEmittedValue value)
    {
        foreach (OdfEmittedValue candidate in _values)
        {
            if (candidate.Property.Group == property.Group
                && candidate.Property.Namespace == property.Namespace
                && candidate.Property.IsElement == property.IsElement
                && string.Equals(candidate.Property.LocalName, property.LocalName, StringComparison.Ordinal))
            {
                value = candidate;
                return true;
            }
        }

        value = default;
        return false;
    }

    /// <summary>Tells whether a property is declared.</summary>
    /// <param name="property">The property.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool Contains(OdfPropertySpec property)
    {
        return TryGet(property, out _);
    }
}

/// <summary>
/// An ordered list of the places a property is looked for (spec 23 section 6.2): a style with its parents (a <em>chain</em>), or the default style of a
/// family. The first place that defines the property wins, then the ODF default of the property, if the property specification has one. A shape is
/// the presentation style chain, the graphic style chain and the default graphic style (FR-ODP-053); a paragraph adds its own chain in front
/// (FR-ODP-054). The lists are immutable, and the chains are read through <see cref="OdfStyleResolver"/>, so the cache and the diagnostics of the
/// resolver (PS2306, PS2307) serve them.
/// </summary>
internal sealed class OdfStyleLayers
{
    // Structured properties are compared as text; a property element that deep is not a property of any style the format defines.
    private const int MaxCanonicalDepth = 16;

    private readonly OdfStyleResolver _resolver;
    private readonly OdfStyleIndex _index;
    private readonly Layer[] _layers;

    private OdfStyleLayers(OdfStyleResolver resolver, OdfStyleIndex index, Layer[] layers)
    {
        _resolver = resolver;
        _index = index;
        _layers = layers;
    }

    /// <summary>Gets the number of places.</summary>
    public int Count => _layers.Length;

    /// <summary>
    /// Gets a value that tells whether any place is a style chain. Places that are only default styles are the model's own defaults: the model does not
    /// know the ODF default of a property, so it is not part of what they inherit. A list with a chain is the resolution of a placeholder, whose
    /// declared values were found by the same procedure, ODF defaults included.
    /// </summary>
    public bool HasChain
    {
        get
        {
            foreach (Layer layer in _layers)
            {
                if (layer.Style is not null)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Creates an empty list: nothing inherited.</summary>
    /// <param name="resolver">The resolver that reads the chains.</param>
    /// <param name="index">The index that the resolver reads.</param>
    /// <returns>The empty list.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static OdfStyleLayers Create(OdfStyleResolver resolver, OdfStyleIndex index)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(index);
        return new OdfStyleLayers(resolver, index, []);
    }

    /// <summary>Gets a list with a style chain (the style, its parents) added behind the places of this list.</summary>
    /// <param name="style">The style, or <see langword="null"/> for none (the list is returned as it is).</param>
    /// <returns>The longer list.</returns>
    public OdfStyleLayers WithChain(OdfStyle? style)
    {
        return style is null ? this : Add(new Layer(style, null));
    }

    /// <summary>Gets a list with the default style of a family added behind the places of this list.</summary>
    /// <param name="familyName">The <c>style:family</c> value.</param>
    /// <returns>The longer list.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="familyName"/> is <see langword="null"/>.</exception>
    public OdfStyleLayers WithDefault(string familyName)
    {
        ArgumentNullException.ThrowIfNull(familyName);
        return Add(new Layer(null, familyName));
    }

    /// <summary>Gets a list with the places of another list added behind the places of this one.</summary>
    /// <param name="other">The other list, or <see langword="null"/> for none.</param>
    /// <returns>The longer list.</returns>
    public OdfStyleLayers Append(OdfStyleLayers? other)
    {
        if (other is null || other._layers.Length == 0)
        {
            return this;
        }

        var layers = new Layer[_layers.Length + other._layers.Length];
        _layers.CopyTo(layers, 0);
        other._layers.CopyTo(layers, _layers.Length);
        return new OdfStyleLayers(_resolver, _index, layers);
    }

    /// <summary>Resolves a property through the places in order, then to its ODF default.</summary>
    /// <param name="property">The property.</param>
    /// <param name="value">The value and where it came from, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when a place or the ODF default of the property defines it.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">A chain is longer than <see cref="OdpLimits.MaxStyleChainDepth"/> (PS0511).</exception>
    public bool TryResolve(OdfPropertySpec property, out OdfEmittedValue value)
    {
        return TryResolve(property, includeOdfDefault: true, out value);
    }

    private bool TryResolve(OdfPropertySpec property, bool includeOdfDefault, out OdfEmittedValue value)
    {
        ArgumentNullException.ThrowIfNull(property.LocalName);
        foreach (Layer layer in _layers)
        {
            if (layer.Style is { } style)
            {
                if (TryResolveInChain(style, property, out value))
                {
                    return true;
                }
            }
            else if (TryResolveDefault(layer.DefaultFamily!, property, out value))
            {
                return true;
            }
        }

        if (includeOdfDefault && property.OdfDefault is { } odfDefault)
        {
            value = new OdfEmittedValue(property, odfDefault, null, OdfValueOrigin.OdfDefault);
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>
    /// Resolves a list of properties and keeps those that differ from what the model inherits (spec 23 section 6.2 step 4): a property is declared when
    /// it resolves here and either does not resolve against <paramref name="inherited"/> or resolves to a value that is not equal to this one.
    /// </summary>
    /// <param name="properties">The properties to look at.</param>
    /// <param name="inherited">The places the model's inherited value comes from (the placeholder chain, or the defaults of the model), or <see langword="null"/> when nothing is known: every resolved property is then declared.</param>
    /// <returns>The declared values.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="properties"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">A chain is longer than <see cref="OdpLimits.MaxStyleChainDepth"/> (PS0511).</exception>
    public OdfEmittedProperties Emit(IReadOnlyList<OdfPropertySpec> properties, OdfStyleLayers? inherited)
    {
        ArgumentNullException.ThrowIfNull(properties);
        var declared = new List<OdfEmittedValue>();
        int resolved = 0;
        foreach (OdfPropertySpec property in properties)
        {
            if (!TryResolve(property, out OdfEmittedValue own))
            {
                continue;
            }

            resolved++;
            if (inherited is not null && inherited.TryResolve(property, inherited.HasChain, out OdfEmittedValue baseline) && OdfValueComparer.AreEqual(property.Kind, own.Value, baseline.Value))
            {
                continue;
            }

            declared.Add(own);
        }

        return new OdfEmittedProperties([.. declared], resolved);
    }

    /// <summary>Tells which of two properties a style nearer to the element defines, for two that set the same thing.</summary>
    /// <param name="property">The property that wins when one style defines both.</param>
    /// <param name="other">The other property.</param>
    /// <returns><see langword="true"/> when <paramref name="property"/> is defined and <paramref name="other"/> is not defined nearer.</returns>
    public bool IsNearest(OdfPropertySpec property, OdfPropertySpec other)
    {
        foreach (Layer layer in _layers)
        {
            OdfEmittedValue own;
            OdfEmittedValue against;
            bool hasOwn;
            bool hasOther;
            if (layer.Style is { } style)
            {
                hasOwn = TryResolveInChain(style, property, out own);
                hasOther = TryResolveInChain(style, other, out against);
            }
            else
            {
                hasOwn = TryResolveDefault(layer.DefaultFamily!, property, out own);
                hasOther = TryResolveDefault(layer.DefaultFamily!, other, out against);
            }

            if (hasOwn && hasOther && layer.Style is { } chain && own.Style != against.Style)
            {
                foreach (OdfStyle member in _resolver.GetChain(chain).Styles)
                {
                    if (member == own.Style || member == against.Style)
                    {
                        return member == own.Style;
                    }
                }
            }

            if (hasOwn || hasOther)
            {
                return hasOwn;
            }
        }

        return false;
    }

    private OdfStyleLayers Add(Layer layer)
    {
        var layers = new Layer[_layers.Length + 1];
        _layers.CopyTo(layers, 0);
        layers[^1] = layer;
        return new OdfStyleLayers(_resolver, _index, layers);
    }

    private bool TryResolveInChain(OdfStyle style, OdfPropertySpec property, out OdfEmittedValue value)
    {
        if (!property.IsElement)
        {
            if (_resolver.TryResolveInChain(style, property.Group, property.Namespace, property.LocalName, out OdfResolvedValue found))
            {
                value = new OdfEmittedValue(property, found.Value, found.Style, OdfValueOrigin.Style);
                return true;
            }

            value = default;
            return false;
        }

        foreach (OdfStyle member in _resolver.GetChain(style).Styles)
        {
            if (member.FindPropertyChild(property.Group, property.Namespace, property.LocalName) is { } child)
            {
                value = new OdfEmittedValue(property, Canonical(child), member, OdfValueOrigin.Style);
                return true;
            }
        }

        value = default;
        return false;
    }

    private bool TryResolveDefault(string familyName, OdfPropertySpec property, out OdfEmittedValue value)
    {
        if (!property.IsElement)
        {
            if (_resolver.TryResolveDefault(familyName, property.Group, property.Namespace, property.LocalName, out OdfResolvedValue found))
            {
                value = new OdfEmittedValue(property, found.Value, found.Style, OdfValueOrigin.DefaultStyle);
                return true;
            }

            value = default;
            return false;
        }

        if (_index.TryFindDefault(familyName, out OdfStyle? defaultStyle) && defaultStyle.FindPropertyChild(property.Group, property.Namespace, property.LocalName) is { } child)
        {
            value = new OdfEmittedValue(property, Canonical(child), defaultStyle, OdfValueOrigin.DefaultStyle);
            return true;
        }

        value = default;
        return false;
    }

    // The text of a structured property: the namespace names and local names, the attributes in a fixed order and the children in document order, so that
    // two elements are equal exactly when they say the same. The ODP writer compares structured properties the same way (AutomaticStyleSpec).
    internal static string Canonical(OdfStyleElement element)
    {
        var builder = new StringBuilder();
        AppendCanonical(builder, element, 0);
        return builder.ToString();
    }

    private static void AppendCanonical(StringBuilder builder, OdfStyleElement element, int depth)
    {
        builder.Append('<').Append(element.NamespaceUri).Append('|').Append(element.LocalName);
        var attributes = new List<OdfStyleAttribute>(element.Attributes);
        attributes.Sort(static (left, right) =>
        {
            int byNamespace = string.CompareOrdinal(left.NamespaceUri, right.NamespaceUri);
            return byNamespace != 0 ? byNamespace : string.CompareOrdinal(left.LocalName, right.LocalName);
        });

        foreach (OdfStyleAttribute attribute in attributes)
        {
            builder.Append(' ').Append(attribute.NamespaceUri).Append('|').Append(attribute.LocalName).Append("=\"").Append(attribute.Value).Append('"');
        }

        builder.Append('>');
        if (depth < MaxCanonicalDepth)
        {
            foreach (OdfStyleElement child in element.Children)
            {
                AppendCanonical(builder, child, depth + 1);
            }
        }

        builder.Append(element.Text).Append("</>");
    }

    private readonly record struct Layer(OdfStyle? Style, string? DefaultFamily);
}

/// <summary>Decides whether two values of one property are the same value, so that a value that the model already inherits is not declared again.</summary>
internal static class OdfValueComparer
{
    /// <summary>Compares two attribute values of a property.</summary>
    /// <param name="kind">How the values are read.</param>
    /// <param name="left">The first value.</param>
    /// <param name="right">The second value.</param>
    /// <returns>
    /// <see langword="true"/> when the texts are equal after trimming, or both read as the same value of the kind. A value that does not read as the
    /// kind is compared as text.
    /// </returns>
    /// <exception cref="ArgumentNullException">A value is <see langword="null"/>.</exception>
    public static bool AreEqual(OdfValueKind kind, string left, string right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        if (string.Equals(left.Trim(), right.Trim(), StringComparison.Ordinal))
        {
            return true;
        }

        switch (kind)
        {
            case OdfValueKind.Length:
                return OdfLength.TryParse(left, out Length l1) && OdfLength.TryParse(right, out Length r1) && l1 == r1;
            case OdfValueKind.Percent:
                return OdfPercent.TryParse(left, out Ratio l2) && OdfPercent.TryParse(right, out Ratio r2) && l2 == r2;
            case OdfValueKind.LengthOrPercent:
                return AreEqual(OdfValueKind.Length, left, right) || AreEqual(OdfValueKind.Percent, left, right);
            case OdfValueKind.Color:
                return OdfColor.TryParse(left, out Rgb24 l3) && OdfColor.TryParse(right, out Rgb24 r3) && l3 == r3;
            case OdfValueKind.Number:
                return OdfNumber.TryParseDouble(left, out double l4) && OdfNumber.TryParseDouble(right, out double r4) && l4 == r4;
            case OdfValueKind.Boolean:
                return OdfBoolean.TryParse(left, out bool l5) && OdfBoolean.TryParse(right, out bool r5) && l5 == r5;
            case OdfValueKind.Angle:
                return OdfAngle.TryParse(left, false, out Angle l6, out bool unit1)
                    && OdfAngle.TryParse(right, false, out Angle r6, out bool unit2)
                    && unit1 && unit2 && l6 == r6;
            default:
                return false;
        }
    }
}
