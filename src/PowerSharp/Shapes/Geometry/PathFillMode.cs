// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// How a geometry path is filled (<c>a:path@fill</c>, <c>ST_PathFillMode</c> of ECMA-376 Part 1 section 20.1.10.37; spec 09
/// FR-SHP-134). The modes other than <see cref="None"/> and <see cref="Normal"/> fill with the shape fill made lighter or darker,
/// which is how presets such as <c>can</c> and <c>cube</c> shade their faces.
/// </summary>
public enum PathFillMode
{
    /// <summary><c>none</c>: the path is not filled.</summary>
    None,

    /// <summary><c>norm</c>: the path is filled with the shape fill (the default).</summary>
    Normal,

    /// <summary><c>lighten</c>: the path is filled with a lighter shade of the shape fill.</summary>
    Lighten,

    /// <summary><c>lightenLess</c>: the path is filled with a slightly lighter shade of the shape fill.</summary>
    LightenLess,

    /// <summary><c>darken</c>: the path is filled with a darker shade of the shape fill.</summary>
    Darken,

    /// <summary><c>darkenLess</c>: the path is filled with a slightly darker shade of the shape fill.</summary>
    DarkenLess,
}
