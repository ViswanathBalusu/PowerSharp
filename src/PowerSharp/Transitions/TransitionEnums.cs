// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Transitions;

/// <summary>The speed of a transition (<c>p:transition@spd</c>, SR-ANI-140), which gives its duration when none is declared.</summary>
public enum TransitionSpeed
{
    /// <summary>One second (<c>slow</c>).</summary>
    Slow = 0,

    /// <summary>Three quarters of a second (<c>med</c>).</summary>
    Medium = 1,

    /// <summary>Half a second (<c>fast</c>), which an absent attribute means.</summary>
    Fast = 2,
}

/// <summary>The orientation of a transition (<c>ST_Direction</c>).</summary>
public enum TransitionOrientation
{
    /// <summary>Horizontal (<c>horz</c>).</summary>
    Horizontal = 0,

    /// <summary>Vertical (<c>vert</c>).</summary>
    Vertical = 1,
}

/// <summary>One of the four sides (<c>ST_TransitionSideDirectionType</c>).</summary>
public enum SideDirection
{
    /// <summary>Left (<c>l</c>).</summary>
    Left = 0,

    /// <summary>Up (<c>u</c>).</summary>
    Up = 1,

    /// <summary>Right (<c>r</c>).</summary>
    Right = 2,

    /// <summary>Down (<c>d</c>).</summary>
    Down = 3,
}

/// <summary>One of the four sides and four corners (<c>ST_TransitionEightDirectionType</c>).</summary>
public enum EightDirection
{
    /// <summary>Left (<c>l</c>).</summary>
    Left = 0,

    /// <summary>Up (<c>u</c>).</summary>
    Up = 1,

    /// <summary>Right (<c>r</c>).</summary>
    Right = 2,

    /// <summary>Down (<c>d</c>).</summary>
    Down = 3,

    /// <summary>Left and up (<c>lu</c>).</summary>
    LeftUp = 4,

    /// <summary>Right and up (<c>ru</c>).</summary>
    RightUp = 5,

    /// <summary>Left and down (<c>ld</c>).</summary>
    LeftDown = 6,

    /// <summary>Right and down (<c>rd</c>).</summary>
    RightDown = 7,
}

/// <summary>One of the four corners (<c>ST_TransitionCornerDirectionType</c>).</summary>
public enum CornerDirection
{
    /// <summary>Left and up (<c>lu</c>).</summary>
    LeftUp = 0,

    /// <summary>Right and up (<c>ru</c>).</summary>
    RightUp = 1,

    /// <summary>Left and down (<c>ld</c>).</summary>
    LeftDown = 2,

    /// <summary>Right and down (<c>rd</c>).</summary>
    RightDown = 3,
}

/// <summary>Left or right.</summary>
public enum LeftRightDirection
{
    /// <summary>Left (<c>l</c>).</summary>
    Left = 0,

    /// <summary>Right (<c>r</c>).</summary>
    Right = 1,
}

/// <summary>In or out (<c>ST_TransitionInOutDirectionType</c>).</summary>
public enum InOutDirection
{
    /// <summary>In (<c>in</c>).</summary>
    In = 0,

    /// <summary>Out (<c>out</c>).</summary>
    Out = 1,
}

/// <summary>Where a ripple starts.</summary>
public enum RippleOrigin
{
    /// <summary>The center (<c>center</c>).</summary>
    Center = 0,

    /// <summary>The upper left corner (<c>lu</c>).</summary>
    LeftUp = 1,

    /// <summary>The upper right corner (<c>ru</c>).</summary>
    RightUp = 2,

    /// <summary>The lower left corner (<c>ld</c>).</summary>
    LeftDown = 3,

    /// <summary>The lower right corner (<c>rd</c>).</summary>
    RightDown = 4,
}

/// <summary>The shape of the pieces of a glitter transition.</summary>
public enum GlitterPattern
{
    /// <summary>Diamonds (<c>diamond</c>).</summary>
    Diamond = 0,

    /// <summary>Hexagons (<c>hexagon</c>).</summary>
    Hexagon = 1,
}

/// <summary>The shape of the pieces of a shred transition.</summary>
public enum ShredPattern
{
    /// <summary>Strips (<c>strip</c>).</summary>
    Strip = 0,

    /// <summary>Rectangles (<c>rectangle</c>).</summary>
    Rectangle = 1,
}

/// <summary>What a Morph transition moves (<c>p159:morph@option</c>).</summary>
public enum MorphGranularity
{
    /// <summary>Whole objects (<c>byObject</c>).</summary>
    ByObject = 0,

    /// <summary>The words of a text (<c>byWord</c>).</summary>
    ByWord = 1,

    /// <summary>The characters of a text (<c>byChar</c>).</summary>
    ByCharacter = 2,
}
