// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives;

namespace PowerSharp.Formatting;

// The dash model of spec 10 section 3.3 (FR-FMT-093, FR-FMT-094, SR-FMT-052). The two kinds of the dash choice of a:ln
// (a:prstDash and a:custDash) are a closed hierarchy: the base constructor is not accessible outside the assembly. A declared
// dash that is null means "inherit" and is never represented by a record. The records are immutable and carry value equality.

/// <summary>The 11 preset dashes of <c>ST_PresetLineDashVal</c> (<c>a:prstDash@val</c>, FR-FMT-093) and the member for a token that is not in the schema.</summary>
/// <remarks>Maps to ST_PresetLineDashVal (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public enum PresetLineDash
{
    /// <summary>A continuous line, token <c>solid</c>.</summary>
    /// <remarks>A value of ST_PresetLineDashVal (ECMA-376 Part 1).</remarks>
    Solid,

    /// <summary>A dotted line, token <c>dot</c>.</summary>
    /// <remarks>A value of ST_PresetLineDashVal (ECMA-376 Part 1).</remarks>
    Dot,

    /// <summary>A dashed line, token <c>dash</c>.</summary>
    /// <remarks>A value of ST_PresetLineDashVal (ECMA-376 Part 1).</remarks>
    Dash,

    /// <summary>A line of long dashes, token <c>lgDash</c>.</summary>
    /// <remarks>A value of ST_PresetLineDashVal (ECMA-376 Part 1).</remarks>
    LargeDash,

    /// <summary>A line of alternating dashes and dots, token <c>dashDot</c>.</summary>
    /// <remarks>A value of ST_PresetLineDashVal (ECMA-376 Part 1).</remarks>
    DashDot,

    /// <summary>A line of alternating long dashes and dots, token <c>lgDashDot</c>.</summary>
    /// <remarks>A value of ST_PresetLineDashVal (ECMA-376 Part 1).</remarks>
    LargeDashDot,

    /// <summary>A line of a long dash followed by two dots, token <c>lgDashDotDot</c>.</summary>
    /// <remarks>A value of ST_PresetLineDashVal (ECMA-376 Part 1).</remarks>
    LargeDashDotDot,

    /// <summary>The system dash, token <c>sysDash</c>.</summary>
    /// <remarks>A value of ST_PresetLineDashVal (ECMA-376 Part 1).</remarks>
    SystemDash,

    /// <summary>The system dot, token <c>sysDot</c>.</summary>
    /// <remarks>A value of ST_PresetLineDashVal (ECMA-376 Part 1).</remarks>
    SystemDot,

    /// <summary>The system dash and dot, token <c>sysDashDot</c>.</summary>
    /// <remarks>A value of ST_PresetLineDashVal (ECMA-376 Part 1).</remarks>
    SystemDashDot,

    /// <summary>The system dash and two dots, token <c>sysDashDotDot</c>.</summary>
    /// <remarks>A value of ST_PresetLineDashVal (ECMA-376 Part 1).</remarks>
    SystemDashDotDot,

    /// <summary>
    /// A token that is not one of the 11 schema values (PS1002). It resolves like <see cref="Solid"/>: the default is used while
    /// the token is preserved by the reader.
    /// </summary>
    /// <remarks>A value of ST_PresetLineDashVal (ECMA-376 Part 1).</remarks>
    Unknown,
}

/// <summary>
/// One dash and the gap that follows it in a <see cref="CustomDash"/> (<c>a:ds</c>, <c>d</c> and <c>sp</c>, <c>ST_PositivePercentage</c>).
/// Both values are ratios of the line width: 100,000 units is a length of one line width. A stop inside a <see cref="CustomDash"/>
/// has two ratios greater than zero (FR-FMT-094).
/// </summary>
/// <param name="Dash">The length of the dash as a ratio of the line width (<c>d</c>).</param>
/// <param name="Space">The length of the gap after the dash as a ratio of the line width (<c>sp</c>).</param>
/// <remarks>Maps to <c>a:ds</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public readonly record struct DashStop(Ratio Dash, Ratio Space);

/// <summary>
/// How a line is dashed: <see cref="PresetDash"/> (<c>a:prstDash</c>) or <see cref="CustomDash"/> (<c>a:custDash</c>). A
/// <see langword="null"/> declared dash means "inherit" and is never a <see cref="LineDash"/>; the built-in default is the solid
/// dash (FR-FMT-098).
/// </summary>
/// <remarks>Maps to <c>a:prstDash</c> and <c>a:custDash</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
[ModelHierarchy]
public abstract record LineDash
{
    private protected LineDash()
    {
    }

    /// <summary>Gets the solid preset dash (<c>a:prstDash val="solid"</c>), a declared dash that is continuous.</summary>
    /// <remarks>Part of the mapping of <c>a:prstDash</c> and <c>a:custDash</c> (ECMA-376 Part 1).</remarks>
    public static PresetDash Solid => PresetDash.SolidDash;

    /// <summary>Creates a preset dash (<c>a:prstDash</c>).</summary>
    /// <param name="value">The preset.</param>
    /// <returns>A preset dash of <paramref name="value"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a defined member of <see cref="PresetLineDash"/>.</exception>
    /// <remarks>Part of the mapping of <c>a:prstDash</c> and <c>a:custDash</c> (ECMA-376 Part 1).</remarks>
    public static PresetDash Preset(PresetLineDash value)
    {
        return new PresetDash(value);
    }

    /// <summary>Creates a custom dash (<c>a:custDash</c>).</summary>
    /// <param name="stops">The dash and gap pairs, at least one. The list is copied.</param>
    /// <returns>A custom dash of <paramref name="stops"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stops"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stops"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A dash or a gap is zero or negative.</exception>
    /// <remarks>Part of the mapping of <c>a:prstDash</c> and <c>a:custDash</c> (ECMA-376 Part 1).</remarks>
    public static CustomDash Custom(IReadOnlyList<DashStop> stops)
    {
        return new CustomDash(stops);
    }
}

/// <summary>
/// A preset dash (<c>a:prstDash</c>, FR-FMT-093). The dash array of each preset in multiples of the line width is in
/// <see cref="PresetDashTable"/>.
/// </summary>
/// <remarks>Maps to <c>a:prstDash</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record PresetDash : LineDash
{
    internal static readonly PresetDash SolidDash = new(PresetLineDash.Solid);

    private readonly PresetLineDash _value;

    /// <summary>Initializes a preset dash.</summary>
    /// <param name="value">The preset.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a defined member of <see cref="PresetLineDash"/>.</exception>
    /// <remarks>Part of the mapping of <c>a:prstDash</c> (ECMA-376 Part 1).</remarks>
    public PresetDash(PresetLineDash value)
    {
        LineValidation.RequireDefined(value, nameof(value));
        _value = value;
    }

    /// <summary>Gets the preset (<c>val</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value assigned in an object initializer or <see langword="with"/> expression is not a defined member.</exception>
    /// <remarks>Part of the mapping of <c>a:prstDash</c> (ECMA-376 Part 1).</remarks>
    public PresetLineDash Value
    {
        get => _value;
        init
        {
            LineValidation.RequireDefined(value, nameof(value));
            _value = value;
        }
    }

    /// <summary>Deconstructs the dash into its member.</summary>
    /// <param name="value">The preset.</param>
    /// <remarks>Part of the mapping of <c>a:prstDash</c> (ECMA-376 Part 1).</remarks>
    public void Deconstruct(out PresetLineDash value)
    {
        value = _value;
    }
}

/// <summary>
/// A custom dash (<c>a:custDash</c>, FR-FMT-094): one or more <see cref="DashStop"/> pairs whose dash and gap are ratios of the line
/// width greater than zero. The pattern repeats along the line. A list longer than the rendering limit
/// <c>MaxCustomDashStops</c> (256) is kept whole; the extra stops are preserved, not rendered.
/// </summary>
/// <remarks>The stop list is copied on construction, exposed read-only and compared by element, so two custom dashes built from equal lists are equal.</remarks>
public sealed record CustomDash : LineDash
{
    private ReadOnlyCollection<DashStop> _stops;

    /// <summary>Initializes a custom dash.</summary>
    /// <param name="stops">The dash and gap pairs, at least one. The list is copied.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stops"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stops"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A dash or a gap is zero or negative.</exception>
    /// <remarks>Part of the mapping of <c>a:custDash</c> (ECMA-376 Part 1).</remarks>
    public CustomDash(IReadOnlyList<DashStop> stops)
    {
        _stops = Copy(stops, nameof(stops));
    }

    /// <summary>Gets the dash and gap pairs, in the order of the pattern.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value assigned is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A dash or a gap of the value assigned is zero or negative.</exception>
    /// <remarks>Part of the mapping of <c>a:custDash</c> (ECMA-376 Part 1).</remarks>
    public IReadOnlyList<DashStop> Stops
    {
        get => _stops;
        init => _stops = Copy(value, nameof(value));
    }

    /// <summary>Deconstructs the dash into its member.</summary>
    /// <param name="stops">The dash and gap pairs.</param>
    /// <remarks>Part of the mapping of <c>a:custDash</c> (ECMA-376 Part 1).</remarks>
    public void Deconstruct(out IReadOnlyList<DashStop> stops)
    {
        stops = _stops;
    }

    /// <summary>Tells whether another custom dash has equal stops, compared element by element.</summary>
    /// <param name="other">The dash to compare with.</param>
    /// <returns><see langword="true"/> when both have the same stops in the same order.</returns>
    /// <remarks>Part of the mapping of <c>a:custDash</c> (ECMA-376 Part 1).</remarks>
    public bool Equals(CustomDash? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(_stops, other._stops))
        {
            return true;
        }

        if (_stops.Count != other._stops.Count)
        {
            return false;
        }

        for (int i = 0; i < _stops.Count; i++)
        {
            if (_stops[i] != other._stops[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets a hash code over the stops that <see cref="Equals(CustomDash)"/> compares.</summary>
    /// <returns>The hash code.</returns>
    /// <remarks>Part of the mapping of <c>a:custDash</c> (ECMA-376 Part 1).</remarks>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(_stops.Count);
        foreach (DashStop stop in _stops)
        {
            hash.Add(stop);
        }

        return hash.ToHashCode();
    }

    private static ReadOnlyCollection<DashStop> Copy(IReadOnlyList<DashStop> stops, string paramName)
    {
        ArgumentNullException.ThrowIfNull(stops, paramName);
        if (stops.Count == 0)
        {
            throw new ArgumentException("A custom dash holds at least one dash and gap pair (FR-FMT-094).", paramName);
        }

        var copy = new DashStop[stops.Count];
        for (int i = 0; i < copy.Length; i++)
        {
            DashStop stop = stops[i];
            if (stop.Dash.Units <= 0)
            {
                throw new ArgumentOutOfRangeException(paramName, stop.Dash, "The dash of stop " + i.ToString(CultureInfo.InvariantCulture) + " is not greater than zero (FR-FMT-094).");
            }

            if (stop.Space.Units <= 0)
            {
                throw new ArgumentOutOfRangeException(paramName, stop.Space, "The gap of stop " + i.ToString(CultureInfo.InvariantCulture) + " is not greater than zero (FR-FMT-094).");
            }

            copy[i] = stop;
        }

        return new ReadOnlyCollection<DashStop>(copy);
    }

    /// <inheritdoc/>
    protected override bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Stops = ").Append(_stops.Count);
        return true;
    }
}
