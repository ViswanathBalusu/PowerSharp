// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The level of an inheritance chain that supplied an effective value (spec 01 section 6.3, FR-ARC-030). Every
/// <see cref="EffectiveValue{T}"/> reports one, so diagnostics, tests and agents can tell why a value is what it is.
/// </summary>
/// <remarks>
/// <para>
/// The members are listed from the strongest to the weakest level of a typical chain, but each area chapter declares the
/// levels of its own chains and their order (for example spec 11 section 6.1.1 for text). A chain may visit the same
/// level more than once: a run property is <see cref="Declared"/> whether the run or its paragraph declares it, and
/// <see cref="EffectiveValue{T}.SourceNode"/> tells them apart.
/// </para>
/// <para>
/// The names are stable: they appear in explanations, in the JSON of agent views and in test expectations.
/// </para>
/// </remarks>
public enum SourceLevel
{
    /// <summary>The element itself, or an element whose declarations it shares (a run's paragraph), declares the value.</summary>
    Declared = 0,

    /// <summary>A list style of the element's own text body or table style supplies the value (spec 11 levels 3 and 4).</summary>
    ListStyle = 1,

    /// <summary>
    /// A matching placeholder supplies the value, in a chain that does not report the layout and the master separately.
    /// </summary>
    Placeholder = 2,

    /// <summary>The matching placeholder of the slide layout supplies the value.</summary>
    Layout = 3,

    /// <summary>The matching placeholder of the slide master (or notes or handout master) supplies the value.</summary>
    Master = 4,

    /// <summary>
    /// The shape style (<c>p:style</c>: <c>a:lnRef</c>, <c>a:fillRef</c>, <c>a:effectRef</c>, <c>a:fontRef</c>) supplies the
    /// value through a reference into the theme (spec 11 section 6.1.1 level 7 and open question 10).
    /// </summary>
    ShapeStyle = 5,

    /// <summary>The master's text styles (<c>p:txStyles</c>: title, body or other) supply the value.</summary>
    MasterTextStyle = 6,

    /// <summary>The presentation's default text style (<c>p:defaultTextStyle</c>) supplies the value.</summary>
    PresentationDefault = 7,

    /// <summary>The theme supplies the value, for example a major or minor font for <c>+mj-lt</c> or <c>+mn-lt</c>.</summary>
    Theme = 8,

    /// <summary>No level declares the value; it is the built-in default of the owning chapter.</summary>
    BuiltInDefault = 9,

    /// <summary>A group of the shape supplies the value through a group fill (spec 10, FR-FMT-207).</summary>
    Group = 10,

    /// <summary>The background of the page supplies the value (spec 10, FR-FMT-207).</summary>
    Background = 11,

    /// <summary>The formatting of a presentation point of a SmartArt diagram.</summary>
    PresentationPoint = 12,

    /// <summary>A color of the colors definition of a SmartArt diagram.</summary>
    ColorsDefinition = 13,

    /// <summary>A reference or a value of the quick-style definition of a SmartArt diagram.</summary>
    QuickStyle = 14,

    /// <summary>An element of a chart that this one inherits from, for example the series of a point (spec 16 section 6.1).</summary>
    Inherited = 15,

    /// <summary>The style of a chart, through the automatic formatting of PowerPoint (spec 16 section 6.2).</summary>
    Automatic = 16,
}
