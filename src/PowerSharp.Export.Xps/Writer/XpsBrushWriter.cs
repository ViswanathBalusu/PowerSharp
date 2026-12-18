// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Xml;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Export.Xps.Writer;

/// <summary>What <see cref="XpsBrushWriter.Plan"/> decides for a paint.</summary>
internal enum XpsBrushOutcome
{
    /// <summary>The paint is one visible color (<see cref="XpsBrushPlan.Color"/>): write a solid brush in attribute syntax.</summary>
    Solid,

    /// <summary>The paint is a gradient that XPS draws: <see cref="XpsBrushWriter.Prepare"/> builds its brush.</summary>
    Gradient,

    /// <summary>The paint draws nothing: it is transparent at 8 bits everywhere, or its transform cannot be inverted, or its circles are the same and not degenerate.</summary>
    Nothing,

    /// <summary>XPS cannot draw the gradient (FR-XPS-042): the fill or stroke is a raster island (T28.05.03).</summary>
    Island,
}

/// <summary>The decision about a paint.</summary>
/// <param name="Outcome">What to write.</param>
/// <param name="Color">The color of a <see cref="XpsBrushOutcome.Solid"/> outcome; transparent black otherwise.</param>
internal readonly record struct XpsBrushPlan(XpsBrushOutcome Outcome, ColorF Color = default);

/// <summary>
/// Writes the solid, linear-gradient and radial-gradient brushes of a <c>Path</c> (spec 28 FR-XPS-040, FR-XPS-041, FR-XPS-042, FR-XPS-048, SR-XPS-013, SR-XPS-021;
/// ECMA-388, the brush elements).
/// </summary>
/// <remarks>
/// <para>
/// <b>Solid (FR-XPS-040).</b> A color is the attribute value <c>#AARRGGBB</c> in upper case, the alpha left out as <c>#RRGGBB</c> when it is 255; the components are the
/// 8-bit values of <see cref="ColorFExtensions.ToRgba8"/> (out-of-range components are clamped there), as every backend quantizes them. XPS has an scRGB color syntax
/// (<c>sc#</c>), but the display list holds sRGB and the spec asks for 8 bits, so it is not used. Constant opacity is the alpha of the color (FR-XPS-050: one brush).
/// </para>
/// <para>
/// <b>Plan.</b> <see cref="Plan"/> decides first what a paint becomes, as the SVG gradient writer does: a gradient with one stop, or whose axis is a point (the reference evaluator paints the last
/// stop everywhere), is a <see cref="XpsBrushOutcome.Solid"/> color; a gradient whose stops are all transparent at 8 bits, whose paint transform is not invertible (FR-DLS-037) or whose
/// two circles are the same with a radius above zero (the evaluator paints nothing) is <see cref="XpsBrushOutcome.Nothing"/>; a radial gradient XPS cannot express is an
/// <see cref="XpsBrushOutcome.Island"/>.
/// </para>
/// <para>
/// <b>Linear (FR-XPS-041).</b> <c>&lt;LinearGradientBrush ColorInterpolationMode SpreadMethod MappingMode="Absolute" StartPoint EndPoint Transform&gt;</c> with a
/// <c>LinearGradientBrush.GradientStops</c> property element. <c>MappingMode="Absolute"</c> makes the points the coordinates of the path's own space, which is the space of
/// the display-list command, and the paint transform maps the paint space of the points to it, exactly as the display list says, so the six members go to <c>Transform</c> as they are
/// (SR-XPS-023; not written when they are the identity). Points are rounded to 1/10,000 like every coordinate. <c>SpreadMethod</c> and <c>ColorInterpolationMode</c> are always written, so that
/// a consumer never depends on a default (SR-XPS-021; the same decision as for the stroke attributes).
/// </para>
/// <para>
/// <b>Radial (FR-XPS-042).</b> <c>&lt;RadialGradientBrush … MappingMode="Absolute" Center GradientOrigin RadiusX RadiusY Transform&gt;</c>: <c>Center</c> and <c>RadiusX</c> =
/// <c>RadiusY</c> are the end circle (t = 1) and <c>GradientOrigin</c> is the focal point (t = 0). XPS has no focal radius, and a focal point on or outside the end circle is moved to
/// the circle by consumers while the display list paints a cone (ISO 32000-2 §8.7.4.5), so a non-zero focal radius and a focal point that is not strictly inside the end circle (which includes an end
/// radius of zero) are <see cref="XpsBrushOutcome.Island"/>: the fill is rasterized (spec 28 section 6.6, T28.05.03). That differs from the SVG writer, which keeps a focal point on the circle, because
/// RR-XPS-007 asks for exact focal semantics only for a focal point inside.
/// </para>
/// <para>
/// <b>Stops (FR-XPS-048).</b> The stops of a paint are normalized and sorted already (<see cref="GradientStops"/>). The brush gets a stop at offset 0 when the first stop lies after it and at 1 when the last
/// lies before it, with the color of the neighbouring stop, which paints what the evaluator paints outside the first and last stop for every extend mode. Stops at the same offset stay in order, so that a hard
/// edge is kept. Offsets have six fractional digits, so equal offsets stay equal and the order never inverts. Colors are <c>#AARRGGBB</c> as for solid brushes, so that stop alpha needs no mask.
/// </para>
/// <para>
/// <b>Interpolation.</b> <see cref="GradientSpace.Srgb"/> is <c>SRgbLinearInterpolation</c> and <see cref="GradientSpace.LinearSrgb"/> is <c>ScRgbLinearInterpolation</c> (SR-XPS-021), which a consumer
/// evaluates in linear light, so no stops are inserted (unlike the SVG writer). XPS has no switch for premultiplied alpha, so <see cref="AlphaInterpolation"/> is not written: stops that differ in both color and alpha
/// are blended slightly differently by a consumer, which RR-XPS-002 allows (4/255).
/// </para>
/// <para>
/// <b>Failure.</b> <see cref="Prepare"/> formats every value before the page writer starts an element, so that a value that cannot be written (a coordinate above 1e9) leaves the page as it was.
/// The brush is written as a property element of the path (<c>Path.Fill</c> or <c>Path.Stroke</c>, SR-XPS-013) by <see cref="XpsPathWriter"/>.
/// </para>
/// </remarks>
internal static class XpsBrushWriter
{
    private const string Digits = "0123456789ABCDEF";

    private const string IdentityMatrix = "1,0,0,1,0,0";

    private const string LinearElement = "LinearGradientBrush";
    private const string RadialElement = "RadialGradientBrush";

    /// <summary>Formats a color as the value of a <c>Fill</c> or <c>Stroke</c> attribute, or of the <c>Color</c> of a gradient stop (FR-XPS-040, FR-XPS-041).</summary>
    /// <param name="color">The straight color.</param>
    /// <returns><c>#RRGGBB</c> when the 8-bit alpha is 255, otherwise <c>#AARRGGBB</c>, with upper-case hexadecimal digits.</returns>
    public static string FormatColor(ColorF color)
    {
        Rgba32 value = color.ToRgba8();
        bool opaque = value.A == byte.MaxValue;
        return string.Create(opaque ? 7 : 9, value, static (span, c) =>
        {
            int index = 0;
            span[index++] = '#';
            if (span.Length == 9)
            {
                span[index++] = Digits[c.A >> 4];
                span[index++] = Digits[c.A & 0xF];
            }

            span[index++] = Digits[c.R >> 4];
            span[index++] = Digits[c.R & 0xF];
            span[index++] = Digits[c.G >> 4];
            span[index++] = Digits[c.G & 0xF];
            span[index++] = Digits[c.B >> 4];
            span[index] = Digits[c.B & 0xF];
        });
    }

    /// <summary>Tells whether painting with a color changes the page.</summary>
    /// <param name="color">The color.</param>
    /// <returns><see langword="false"/> when the 8-bit alpha is 0, so that nothing is drawn.</returns>
    public static bool IsVisible(ColorF color)
    {
        return color.ToRgba8().A != 0;
    }

    /// <summary>Decides how a solid, linear-gradient or radial-gradient paint is written.</summary>
    /// <param name="paint">A <see cref="SolidPaint"/>, <see cref="LinearGradientPaint"/> or <see cref="RadialGradientPaint"/>.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="paint"/> is another kind of paint; the other kinds belong to the stories of S28.04.</exception>
    public static XpsBrushPlan Plan(Paint paint)
    {
        ArgumentNullException.ThrowIfNull(paint);
        return paint switch
        {
            SolidPaint solid => SolidOrNothing(solid.Color),
            LinearGradientPaint linear => PlanLinear(linear),
            RadialGradientPaint radial => PlanRadial(radial),
            _ => throw new ArgumentException("Only solid, linear-gradient and radial-gradient paints are planned here; the paint is " + paint.Kind + ".", nameof(paint)),
        };
    }

    /// <summary>Formats the brush element of a gradient paint whose plan is <see cref="XpsBrushOutcome.Gradient"/>.</summary>
    /// <param name="paint">The paint.</param>
    /// <returns>The brush, ready to be written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The plan of the paint is not <see cref="XpsBrushOutcome.Gradient"/>, or a coordinate is larger than 1e9 in magnitude.</exception>
    public static XpsGradientBrush Prepare(Paint paint)
    {
        ArgumentNullException.ThrowIfNull(paint);
        if (Plan(paint).Outcome != XpsBrushOutcome.Gradient)
        {
            throw new ArgumentException("The paint is not written as a gradient brush; see Plan.", nameof(paint));
        }

        if (paint is LinearGradientPaint linear)
        {
            return new XpsGradientBrush(
                LinearElement,
                [
                    new("ColorInterpolationMode", InterpolationMode(linear.Space)),
                    new("SpreadMethod", SpreadMethod(linear.Extend)),
                    new("MappingMode", "Absolute"),
                    new("StartPoint", Point(linear.Start.X, linear.Start.Y)),
                    new("EndPoint", Point(linear.End.X, linear.End.Y)),
                    .. TransformAttribute(linear.Transform),
                ],
                FormatStops(linear.Stops));
        }

        var radial = (RadialGradientPaint)paint;
        string radius = XpsNumberFormat.Coordinate(radial.Radius);
        return new XpsGradientBrush(
            RadialElement,
            [
                new("ColorInterpolationMode", InterpolationMode(radial.Space)),
                new("SpreadMethod", SpreadMethod(radial.Extend)),
                new("MappingMode", "Absolute"),
                new("Center", Point(radial.Center.X, radial.Center.Y)),
                new("GradientOrigin", Point(radial.FocalCenter.X, radial.FocalCenter.Y)),
                new("RadiusX", radius),
                new("RadiusY", radius),
                .. TransformAttribute(radial.Transform),
            ],
            FormatStops(radial.Stops));
    }

    /// <summary>Gets the value of <c>SpreadMethod</c> for an extend mode (SR-XPS-021).</summary>
    /// <param name="extend">The extend mode.</param>
    /// <returns><c>Pad</c>, <c>Repeat</c> or <c>Reflect</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="extend"/> is not defined.</exception>
    public static string SpreadMethod(ExtendMode extend)
    {
        return extend switch
        {
            ExtendMode.Pad => "Pad",
            ExtendMode.Repeat => "Repeat",
            ExtendMode.Reflect => "Reflect",
            _ => throw new ArgumentOutOfRangeException(nameof(extend), extend, "The extend mode is not defined."),
        };
    }

    /// <summary>Gets the value of <c>ColorInterpolationMode</c> for a gradient space (SR-XPS-021).</summary>
    /// <param name="space">The interpolation space.</param>
    /// <returns><c>SRgbLinearInterpolation</c> or <c>ScRgbLinearInterpolation</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="space"/> is not defined.</exception>
    public static string InterpolationMode(GradientSpace space)
    {
        return space switch
        {
            GradientSpace.Srgb => "SRgbLinearInterpolation",
            GradientSpace.LinearSrgb => "ScRgbLinearInterpolation",
            _ => throw new ArgumentOutOfRangeException(nameof(space), space, "The gradient space is not defined."),
        };
    }

    private static XpsBrushPlan SolidOrNothing(ColorF color)
    {
        return IsVisible(color) ? new XpsBrushPlan(XpsBrushOutcome.Solid, color) : new XpsBrushPlan(XpsBrushOutcome.Nothing);
    }

    // The outcome that the stops alone decide, or null when the gradient has to be looked at: one stop is a solid color, and stops that are all transparent paint nothing.
    // The rectangle gradient writer asks the same question of its stops.
    internal static XpsBrushPlan? PlanStops(GradientStops stops)
    {
        if (stops.IsSolid)
        {
            return SolidOrNothing(stops[0].Color);
        }

        foreach (GradientStop stop in stops.AsSpan())
        {
            if (IsVisible(stop.Color))
            {
                return null;
            }
        }

        return new XpsBrushPlan(XpsBrushOutcome.Nothing);
    }

    private static ColorF LastStop(GradientStops stops)
    {
        return stops[stops.Count - 1].Color;
    }

    // FR-DLS-037: a paint transform that cannot be inverted draws nothing.
    private static bool IsInvertible(Matrix3x2 transform)
    {
        double determinant = ((double)transform.M11 * transform.M22) - ((double)transform.M12 * transform.M21);
        return double.IsFinite(determinant) && determinant != 0.0;
    }

    private static XpsBrushPlan PlanLinear(LinearGradientPaint linear)
    {
        if (!IsInvertible(linear.Transform))
        {
            return new XpsBrushPlan(XpsBrushOutcome.Nothing);
        }

        if (PlanStops(linear.Stops) is { } early)
        {
            return early;
        }

        // A start that equals the end has no direction: the last stop everywhere, as the reference evaluator paints it.
        return linear.Start.Equals(linear.End) ? SolidOrNothing(LastStop(linear.Stops)) : new XpsBrushPlan(XpsBrushOutcome.Gradient);
    }

    private static XpsBrushPlan PlanRadial(RadialGradientPaint radial)
    {
        if (!IsInvertible(radial.Transform))
        {
            return new XpsBrushPlan(XpsBrushOutcome.Nothing);
        }

        if (PlanStops(radial.Stops) is { } early)
        {
            return early;
        }

        double dx = (double)radial.Center.X - radial.FocalCenter.X;
        double dy = (double)radial.Center.Y - radial.FocalCenter.Y;
        if (dx == 0.0 && dy == 0.0 && radial.FocalRadius == radial.Radius)
        {
            // Equal circles carry no direction: the last stop when the radius is zero, nothing otherwise, as the reference evaluator has it.
            return radial.Radius == 0f ? SolidOrNothing(LastStop(radial.Stops)) : new XpsBrushPlan(XpsBrushOutcome.Nothing);
        }

        // FR-XPS-042: a focal radius, or a focal point that is not strictly inside the end circle (an end radius of zero never has one), is not a RadialGradientBrush.
        bool island = radial.FocalRadius != 0f || Math.Sqrt((dx * dx) + (dy * dy)) >= radial.Radius;
        return new XpsBrushPlan(island ? XpsBrushOutcome.Island : XpsBrushOutcome.Gradient);
    }

    private static string Point(float x, float y)
    {
        return XpsNumberFormat.Coordinate(x) + "," + XpsNumberFormat.Coordinate(y);
    }

    // The Transform attribute of a brush: the paint transform as it is (SR-XPS-023), or nothing for the identity.
    private static KeyValuePair<string, string>[] TransformAttribute(Matrix3x2 transform)
    {
        string text = XpsNumberFormat.Matrix(transform.M11, transform.M12, transform.M21, transform.M22, transform.M31, transform.M32);
        return string.Equals(text, IdentityMatrix, StringComparison.Ordinal) ? [] : [new("Transform", text)];
    }

    // FR-XPS-048: the stops in order with the offsets 0 and 1 present; equal offsets stay, which keeps a hard edge.
    private static XpsGradientStop[] FormatStops(GradientStops stops)
    {
        ReadOnlySpan<GradientStop> all = stops.AsSpan();
        var result = new List<XpsGradientStop>(all.Length + 2);
        string first = Offset(all[0].Offset);
        if (!string.Equals(first, "0", StringComparison.Ordinal))
        {
            result.Add(new XpsGradientStop(FormatColor(all[0].Color), "0"));
        }

        foreach (GradientStop stop in all)
        {
            result.Add(new XpsGradientStop(FormatColor(stop.Color), Offset(stop.Offset)));
        }

        string last = Offset(all[^1].Offset);
        if (!string.Equals(last, "1", StringComparison.Ordinal))
        {
            result.Add(new XpsGradientStop(FormatColor(all[^1].Color), "1"));
        }

        return [.. result];
    }

    // Six fractional digits like a matrix member: rounding never reorders offsets, and equal offsets stay equal.
    private static string Offset(float offset)
    {
        return XpsNumberFormat.Matrix(offset);
    }
}

/// <summary>One <c>GradientStop</c> of a brush as it is written.</summary>
/// <param name="Color">The value of <c>Color</c>.</param>
/// <param name="Offset">The value of <c>Offset</c>.</param>
internal readonly record struct XpsGradientStop(string Color, string Offset);

/// <summary>
/// A brush that a <c>Path</c> takes as its <c>Fill</c> or <c>Stroke</c>: a gradient or tile brush with all its markup (<see cref="XpsGradientBrush"/>, <see cref="XpsTileBrush"/>), or a reference to a resource
/// (<see cref="XpsBrushReference"/>, FR-XPS-047).
/// </summary>
internal interface IXpsBrush
{
    /// <summary>Gets the value of the <c>Fill</c> or <c>Stroke</c> attribute when the brush is a reference to a resource (<c>{StaticResource B1}</c>), or <see langword="null"/> when the brush is an element.</summary>
    string? ReferenceValue { get; }

    /// <summary>Writes the brush element.</summary>
    /// <param name="xml">The writer.</param>
    /// <param name="ns">The namespace of the markup.</param>
    void Write(XmlWriter xml, string ns);

    /// <summary>Writes the brush as a property element of a <c>Path</c>, <c>Path.Fill</c> or <c>Path.Stroke</c> (SR-XPS-013).</summary>
    /// <param name="xml">The writer; the start tag of the path is complete or open.</param>
    /// <param name="ns">The namespace of the markup.</param>
    /// <param name="property">The property element name.</param>
    void WriteProperty(XmlWriter xml, string ns, string property);

    /// <summary>Writes the brush element as an entry of a resource dictionary, with the <c>x:Key</c> attribute first (FR-XPS-047).</summary>
    /// <param name="xml">The writer, inside a <c>ResourceDictionary</c>.</param>
    /// <param name="ns">The namespace of the markup.</param>
    /// <param name="keyNamespace">The namespace of <c>x:Key</c> (<see cref="XpsResourceDictionaryWriter.KeyNamespace"/>), which the dictionary declares with the prefix <c>x</c>.</param>
    /// <param name="key">The key.</param>
    void WriteResource(XmlWriter xml, string ns, string keyNamespace, string key);
}

/// <summary>
/// A <c>LinearGradientBrush</c> or <c>RadialGradientBrush</c> with every attribute and stop formatted (<see cref="XpsBrushWriter.Prepare"/>), so that writing it cannot fail halfway.
/// </summary>
internal sealed class XpsGradientBrush : IXpsBrush
{
    private readonly string _element;
    private readonly KeyValuePair<string, string>[] _attributes;
    private readonly XpsGradientStop[] _stops;

    internal XpsGradientBrush(string element, KeyValuePair<string, string>[] attributes, XpsGradientStop[] stops)
    {
        _element = element;
        _attributes = attributes;
        _stops = stops;
    }

    /// <summary>Gets the name of the brush element, <c>LinearGradientBrush</c> or <c>RadialGradientBrush</c>.</summary>
    public string Element => _element;

    /// <summary>Gets the attributes of the brush element in the order they are written.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Attributes => _attributes;

    /// <summary>Gets the stops in the order they are written: sorted, from offset 0 to offset 1.</summary>
    public IReadOnlyList<XpsGradientStop> Stops => _stops;

    /// <inheritdoc/>
    public string? ReferenceValue => null;

    /// <summary>Writes the brush element with its <c>GradientStops</c> property element.</summary>
    /// <param name="xml">The writer.</param>
    /// <param name="ns">The namespace of the markup.</param>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/> or <paramref name="ns"/> is <see langword="null"/>.</exception>
    public void Write(XmlWriter xml, string ns)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(ns);
        WriteCore(xml, ns, null, null);
    }

    /// <inheritdoc/>
    public void WriteResource(XmlWriter xml, string ns, string keyNamespace, string key)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(ns);
        ArgumentNullException.ThrowIfNull(keyNamespace);
        ArgumentNullException.ThrowIfNull(key);
        WriteCore(xml, ns, keyNamespace, key);
    }

    private void WriteCore(XmlWriter xml, string ns, string? keyNamespace, string? key)
    {
        xml.WriteStartElement(_element, ns);
        if (key is not null)
        {
            xml.WriteAttributeString("x", "Key", keyNamespace, key);
        }

        foreach (KeyValuePair<string, string> attribute in _attributes)
        {
            xml.WriteAttributeString(attribute.Key, attribute.Value);
        }

        xml.WriteStartElement(_element + ".GradientStops", ns);
        foreach (XpsGradientStop stop in _stops)
        {
            xml.WriteStartElement("GradientStop", ns);
            xml.WriteAttributeString("Color", stop.Color);
            xml.WriteAttributeString("Offset", stop.Offset);
            xml.WriteEndElement();
        }

        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    /// <summary>Writes the brush as a property element of a <c>Path</c>, <c>Path.Fill</c> or <c>Path.Stroke</c> (SR-XPS-013).</summary>
    /// <param name="xml">The writer; the start tag of the path is complete or open.</param>
    /// <param name="ns">The namespace of the markup.</param>
    /// <param name="property">The property element name, <c>Path.Fill</c> or <c>Path.Stroke</c>.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void WriteProperty(XmlWriter xml, string ns, string property)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(ns);
        ArgumentNullException.ThrowIfNull(property);
        xml.WriteStartElement(property, ns);
        Write(xml, ns);
        xml.WriteEndElement();
    }
}
