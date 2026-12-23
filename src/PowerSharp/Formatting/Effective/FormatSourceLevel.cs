// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;

namespace PowerSharp.Formatting;

/// <summary>The levels of the effective formatting chain (spec 10 section 6.1, FR-FMT-207).</summary>
/// <remarks>Maps to the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum FormatSourceLevel
{
    /// <summary>The shape declares the value.</summary>
    /// <remarks>A value of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    Declared = 0,

    /// <summary>The placeholder of the layout declares it.</summary>
    /// <remarks>A value of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    LayoutPlaceholder = 1,

    /// <summary>The placeholder of the master declares it.</summary>
    /// <remarks>A value of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    MasterPlaceholder = 2,

    /// <summary>A style reference into the theme supplies it.</summary>
    /// <remarks>A value of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    StyleReference = 3,

    /// <summary>A group supplies it through a group fill.</summary>
    /// <remarks>A value of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    Group = 4,

    /// <summary>The background of the page supplies it (<c>useBgFill</c>).</summary>
    /// <remarks>A value of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    Background = 5,

    /// <summary>No level declares it.</summary>
    /// <remarks>A value of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    BuiltInDefault = 6,
}

/// <summary>Names the level of an effective formatting value in the terms of the formatting chain.</summary>
/// <remarks>Maps to the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public static class FormatSourceLevels
{
    /// <summary>Gets the formatting level of a source level. The levels that only text has give <see cref="FormatSourceLevel.Declared"/>.</summary>
    /// <param name="level">The level of an effective value.</param>
    /// <returns>The formatting level.</returns>
    /// <remarks>Part of the mapping of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    public static FormatSourceLevel ToFormatSourceLevel(this SourceLevel level)
    {
        return level switch
        {
            SourceLevel.Layout => FormatSourceLevel.LayoutPlaceholder,
            SourceLevel.Master => FormatSourceLevel.MasterPlaceholder,
            SourceLevel.ShapeStyle or SourceLevel.ColorsDefinition or SourceLevel.QuickStyle or SourceLevel.Automatic => FormatSourceLevel.StyleReference,
            SourceLevel.Group => FormatSourceLevel.Group,
            SourceLevel.Background => FormatSourceLevel.Background,
            SourceLevel.BuiltInDefault => FormatSourceLevel.BuiltInDefault,
            _ => FormatSourceLevel.Declared,
        };
    }
}
