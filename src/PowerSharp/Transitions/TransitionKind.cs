// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Transitions;

/// <summary>The kind of a slide transition (spec 20 section 3.8, FR-ANI-301): the kinds of ECMA-376, of PowerPoint 2010 (<c>p14</c>), the presets of PowerPoint 2013 (<c>p15</c>) and Morph (<c>p159</c>).</summary>
public enum TransitionKind
{
    /// <summary>No transition effect. A slide can still advance on its own or play a sound.</summary>
    None = 0,

    /// <summary><c>p:blinds</c>.</summary>
    Blinds = 1,

    /// <summary><c>p:checker</c>.</summary>
    Checker = 2,

    /// <summary><c>p:comb</c>.</summary>
    Comb = 3,

    /// <summary><c>p:randomBar</c>.</summary>
    RandomBar = 4,

    /// <summary><c>p:circle</c>.</summary>
    Circle = 5,

    /// <summary><c>p:diamond</c>.</summary>
    Diamond = 6,

    /// <summary><c>p:dissolve</c>.</summary>
    Dissolve = 7,

    /// <summary><c>p:newsflash</c>.</summary>
    Newsflash = 8,

    /// <summary><c>p:plus</c>.</summary>
    Plus = 9,

    /// <summary><c>p:random</c>.</summary>
    Random = 10,

    /// <summary><c>p:wedge</c>.</summary>
    Wedge = 11,

    /// <summary><c>p:cover</c>.</summary>
    Cover = 12,

    /// <summary><c>p:pull</c>.</summary>
    Pull = 13,

    /// <summary><c>p:cut</c>.</summary>
    Cut = 14,

    /// <summary><c>p:fade</c>.</summary>
    Fade = 15,

    /// <summary><c>p:push</c>.</summary>
    Push = 16,

    /// <summary><c>p:wipe</c>.</summary>
    Wipe = 17,

    /// <summary><c>p:split</c>.</summary>
    Split = 18,

    /// <summary><c>p:strips</c>.</summary>
    Strips = 19,

    /// <summary><c>p:wheel</c>.</summary>
    Wheel = 20,

    /// <summary><c>p:zoom</c>.</summary>
    Zoom = 21,

    /// <summary><c>p14:vortex</c>.</summary>
    Vortex = 22,

    /// <summary><c>p14:switch</c>.</summary>
    Switch = 23,

    /// <summary><c>p14:flip</c>.</summary>
    Flip = 24,

    /// <summary><c>p14:ripple</c>.</summary>
    Ripple = 25,

    /// <summary><c>p14:honeycomb</c>.</summary>
    Honeycomb = 26,

    /// <summary><c>p14:flash</c>.</summary>
    Flash = 27,

    /// <summary><c>p14:prism</c> without <c>isContent</c> and <c>isInverted</c>.</summary>
    Cube = 28,

    /// <summary><c>p14:prism</c> with <c>isInverted</c>.</summary>
    Box = 29,

    /// <summary><c>p14:prism</c> with <c>isContent</c>.</summary>
    Rotate = 30,

    /// <summary><c>p14:prism</c> with <c>isContent</c> and <c>isInverted</c>.</summary>
    Orbit = 31,

    /// <summary><c>p14:doors</c>.</summary>
    Doors = 32,

    /// <summary><c>p14:window</c>.</summary>
    Window = 33,

    /// <summary><c>p14:ferris</c>.</summary>
    Ferris = 34,

    /// <summary><c>p14:gallery</c>.</summary>
    Gallery = 35,

    /// <summary><c>p14:conveyor</c>.</summary>
    Conveyor = 36,

    /// <summary><c>p14:pan</c>.</summary>
    Pan = 37,

    /// <summary><c>p14:glitter</c>.</summary>
    Glitter = 38,

    /// <summary><c>p14:warp</c>.</summary>
    Warp = 39,

    /// <summary><c>p14:flythrough</c>.</summary>
    Flythrough = 40,

    /// <summary><c>p14:shred</c>.</summary>
    Shred = 41,

    /// <summary><c>p14:reveal</c>.</summary>
    Reveal = 42,

    /// <summary><c>p14:wheelReverse</c>.</summary>
    WheelReverse = 43,

    /// <summary><c>p15:prstTrans</c> with the preset <c>fallOver</c>.</summary>
    FallOver = 44,

    /// <summary><c>p15:prstTrans</c> with the preset <c>drape</c>.</summary>
    Drape = 45,

    /// <summary><c>p15:prstTrans</c> with the preset <c>curtains</c>.</summary>
    Curtains = 46,

    /// <summary><c>p15:prstTrans</c> with the preset <c>wind</c>.</summary>
    Wind = 47,

    /// <summary><c>p15:prstTrans</c> with the preset <c>prestige</c>.</summary>
    Prestige = 48,

    /// <summary><c>p15:prstTrans</c> with the preset <c>fracture</c>.</summary>
    Fracture = 49,

    /// <summary><c>p15:prstTrans</c> with the preset <c>crush</c>.</summary>
    Crush = 50,

    /// <summary><c>p15:prstTrans</c> with the preset <c>peelOff</c>.</summary>
    PeelOff = 51,

    /// <summary><c>p15:prstTrans</c> with the preset <c>pageCurlDouble</c>.</summary>
    PageCurlDouble = 52,

    /// <summary><c>p15:prstTrans</c> with the preset <c>pageCurlSingle</c>.</summary>
    PageCurlSingle = 53,

    /// <summary><c>p15:prstTrans</c> with the preset <c>airplane</c>.</summary>
    Airplane = 54,

    /// <summary><c>p15:prstTrans</c> with the preset <c>origami</c>.</summary>
    Origami = 55,

    /// <summary><c>p159:morph</c>.</summary>
    Morph = 56,

    /// <summary>A transition that PowerSharp does not know. It is kept as read and written back (FR-ANI-310); it cannot be set.</summary>
    Unknown = 57,
}
