// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Imaging.Svg.Css;

/// <summary>The value of a property for an element, with the style that declared it.</summary>
/// <param name="Value">The value as text (see <see cref="CssProperties"/>); never a CSS-wide keyword.</param>
/// <param name="Source">
/// The style whose declaration supplies the value: the element's own style, the style of an ancestor it inherits from, or
/// <see langword="null"/> when the value is the initial value. Stages that resolve relative values (<c>em</c>, percentages of
/// <c>font-size</c>) resolve them against <c>Source</c>'s parent, so an inherited relative size does not compound.
/// </param>
internal readonly record struct SvgPropertyValue(string Value, SvgStyle? Source)
{
    /// <summary>Gets a value that tells whether the value is the property's initial value.</summary>
    internal bool IsInitial => Source is null;
}

/// <summary>
/// The style of an element after the cascade (spec 14 section 6.9.2, FR-IMG-503): the winning declared value of each property that the
/// element declares, and its inheritance parent, from which <see cref="Resolve"/> takes inherited values and <c>inherit</c>.
/// </summary>
/// <remarks>
/// <para>
/// A style stores only the properties that its element declares, so a tree of styles costs memory in proportion to the declarations, not
/// to elements times properties. <see cref="Resolve"/> walks up the inheritance chain without recursion: a declared value wins; a
/// declared <c>inherit</c> takes the parent's value; <c>initial</c> takes the initial value; <c>unset</c> acts as <c>inherit</c> for an
/// inherited property and as <c>initial</c> otherwise; an undeclared inherited property takes the parent's value, and an undeclared
/// property that is not inherited takes its initial value (SVG 1.1 property index).
/// </para>
/// <para>
/// <c>currentColor</c> is kept as a keyword and inherits as one (CSS Color 4 section 4.4); <see cref="GetColor"/> and
/// <see cref="GetPaint"/> resolve it against the <c>color</c> of the element where it is used. <c>color: currentColor</c> means
/// <c>color: inherit</c>. A style is immutable and safe to read from several threads.
/// </para>
/// </remarks>
internal sealed class SvgStyle
{
    private static readonly ColorF s_black = new(0, 0, 0, 1);

    private readonly Declared[] _declared;

    /// <summary>Initializes a style.</summary>
    /// <param name="element">The element.</param>
    /// <param name="parent">The inheritance parent, or <see langword="null"/>.</param>
    /// <param name="declared">The declared values in ascending property order; the style keeps the array.</param>
    internal SvgStyle(SvgElement element, SvgStyle? parent, Declared[] declared)
    {
        Element = element;
        Parent = parent;
        _declared = declared;
    }

    /// <summary>Gets the element.</summary>
    internal SvgElement Element { get; }

    /// <summary>Gets the inheritance parent: the style of the parent element, or of the <c>use</c> element that instantiated this one.</summary>
    internal SvgStyle? Parent { get; }

    /// <summary>Gets the declared values in ascending property order, CSS-wide keywords included.</summary>
    internal ReadOnlySpan<Declared> DeclaredValues => _declared;

    /// <summary>Gets the declared value of a property, which may be a CSS-wide keyword.</summary>
    /// <param name="property">The property.</param>
    /// <param name="value">The declared value.</param>
    /// <returns><see langword="true"/> when the element declares the property.</returns>
    internal bool TryGetDeclared(CssProperty property, out string value)
    {
        int low = 0;
        int high = _declared.Length - 1;
        while (low <= high)
        {
            int middle = (low + high) >>> 1;
            CssProperty current = _declared[middle].Property;
            if (current == property)
            {
                value = _declared[middle].Value;
                return true;
            }

            if (current < property)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        value = string.Empty;
        return false;
    }

    /// <summary>Gets the value of a property: declared, inherited or initial.</summary>
    /// <param name="property">The property.</param>
    /// <returns>The value with its source.</returns>
    internal SvgPropertyValue Resolve(CssProperty property)
    {
        bool inherited = CssProperties.IsInherited(property);
        SvgStyle? style = this;
        while (style is not null)
        {
            if (style.TryGetDeclared(property, out string value))
            {
                switch (value)
                {
                    case CssKeywords.Inherit:
                        style = style.Parent;
                        continue;
                    case CssKeywords.Initial:
                        return new SvgPropertyValue(CssProperties.GetInitialValue(property), null);
                    case CssKeywords.Unset:
                        if (!inherited)
                        {
                            return new SvgPropertyValue(CssProperties.GetInitialValue(property), null);
                        }

                        style = style.Parent;
                        continue;
                    default:
                        return new SvgPropertyValue(value, style);
                }
            }

            if (!inherited)
            {
                break;
            }

            style = style.Parent;
        }

        return new SvgPropertyValue(CssProperties.GetInitialValue(property), null);
    }

    /// <summary>Gets the value of a property as text: declared, inherited or initial.</summary>
    /// <param name="property">The property.</param>
    /// <returns>The value.</returns>
    internal string GetValue(CssProperty property)
    {
        return Resolve(property).Value;
    }

    /// <summary>Gets the used value of the <c>color</c> property, the colour that <c>currentColor</c> stands for.</summary>
    /// <returns>The colour.</returns>
    internal ColorF GetCurrentColor()
    {
        SvgStyle? style = this;
        while (style is not null)
        {
            SvgPropertyValue value = style.Resolve(CssProperty.Color);
            if (value.Source is null)
            {
                break;
            }

            if (CssColor.TryParse(value.Value, out CssColor color) && !color.IsCurrentColor)
            {
                return color.Value;
            }

            // 'color: currentColor' is 'color: inherit' (CSS Color 4 section 4.4).
            style = value.Source.Parent;
        }

        return CssColor.TryParse(CssProperties.GetInitialValue(CssProperty.Color), out CssColor initial) ? initial.Value : s_black;
    }

    /// <summary>Gets the used value of a colour property (<c>color</c>, <c>stop-color</c>, <c>flood-color</c>, <c>lighting-color</c>).</summary>
    /// <param name="property">The property.</param>
    /// <returns>The colour, with <c>currentColor</c> resolved.</returns>
    internal ColorF GetColor(CssProperty property)
    {
        if (property == CssProperty.Color)
        {
            return GetCurrentColor();
        }

        SvgPropertyValue value = Resolve(property);
        if (!CssColor.TryParse(value.Value, out CssColor color))
        {
            return s_black;
        }

        return color.IsCurrentColor ? GetCurrentColor() : color.Value;
    }

    /// <summary>Gets the used value of a paint property (<c>fill</c>, <c>stroke</c>), with <c>currentColor</c> resolved (FR-IMG-510).</summary>
    /// <param name="property">The property.</param>
    /// <returns>The paint; <see cref="CssPaint.None"/> when the value does not parse.</returns>
    internal CssPaint GetPaint(CssProperty property)
    {
        if (!CssPaint.TryParse(GetValue(property), out CssPaint paint))
        {
            return CssPaint.None;
        }

        if (paint.Color.IsCurrentColor && (paint.Kind == CssPaintKind.Color || paint.FallbackKind == CssPaintKind.Color))
        {
            paint = paint with { Color = CssColor.FromColor(GetCurrentColor()) };
        }

        return paint;
    }

    /// <summary>A declared value.</summary>
    /// <param name="Property">The property.</param>
    /// <param name="Value">The value, possibly a CSS-wide keyword.</param>
    internal readonly record struct Declared(CssProperty Property, string Value);
}
