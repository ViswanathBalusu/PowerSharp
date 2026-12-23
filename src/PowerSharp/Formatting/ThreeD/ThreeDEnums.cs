// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;

namespace PowerSharp.Formatting;

// The closed value lists of the 3D scene (spec 10 section 3.3, FR-FMT-181, FR-FMT-182, SR-FMT-101, SR-FMT-102): the camera
// presets of ST_PresetCameraType, the light rigs of ST_LightRigType and the light directions of ST_LightRigDirection, each with
// an Unknown member for a token that is not in the schema. The members are in schema order; map members to and from the exact
// schema tokens with the *Tokens classes, never with the member names.

/// <summary>The 62 camera presets of <c>ST_PresetCameraType</c> (FR-FMT-181) plus <see cref="Unknown"/>, in schema order.</summary>
/// <remarks>Maps to ST_PresetCameraType (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public enum PresetCamera
{
    /// <summary>Token <c>legacyObliqueTopLeft</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    LegacyObliqueTopLeft,

    /// <summary>Token <c>legacyObliqueTop</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    LegacyObliqueTop,

    /// <summary>Token <c>legacyObliqueTopRight</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    LegacyObliqueTopRight,

    /// <summary>Token <c>legacyObliqueLeft</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    LegacyObliqueLeft,

    /// <summary>Token <c>legacyObliqueFront</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    LegacyObliqueFront,

    /// <summary>Token <c>legacyObliqueRight</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    LegacyObliqueRight,

    /// <summary>Token <c>legacyObliqueBottomLeft</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    LegacyObliqueBottomLeft,

    /// <summary>Token <c>legacyObliqueBottom</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    LegacyObliqueBottom,

    /// <summary>Token <c>legacyObliqueBottomRight</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    LegacyObliqueBottomRight,

    /// <summary>Token <c>legacyPerspectiveTopLeft</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    LegacyPerspectiveTopLeft,

    /// <summary>Token <c>legacyPerspectiveTop</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    LegacyPerspectiveTop,

    /// <summary>Token <c>legacyPerspectiveTopRight</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    LegacyPerspectiveTopRight,

    /// <summary>Token <c>legacyPerspectiveLeft</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    LegacyPerspectiveLeft,

    /// <summary>Token <c>legacyPerspectiveFront</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    LegacyPerspectiveFront,

    /// <summary>Token <c>legacyPerspectiveRight</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    LegacyPerspectiveRight,

    /// <summary>Token <c>legacyPerspectiveBottomLeft</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    LegacyPerspectiveBottomLeft,

    /// <summary>Token <c>legacyPerspectiveBottom</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    LegacyPerspectiveBottom,

    /// <summary>Token <c>legacyPerspectiveBottomRight</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    LegacyPerspectiveBottomRight,

    /// <summary>Token <c>orthographicFront</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    OrthographicFront,

    /// <summary>Token <c>isometricTopUp</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    IsometricTopUp,

    /// <summary>Token <c>isometricTopDown</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    IsometricTopDown,

    /// <summary>Token <c>isometricBottomUp</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    IsometricBottomUp,

    /// <summary>Token <c>isometricBottomDown</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    IsometricBottomDown,

    /// <summary>Token <c>isometricLeftUp</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    IsometricLeftUp,

    /// <summary>Token <c>isometricLeftDown</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    IsometricLeftDown,

    /// <summary>Token <c>isometricRightUp</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    IsometricRightUp,

    /// <summary>Token <c>isometricRightDown</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    IsometricRightDown,

    /// <summary>Token <c>isometricOffAxis1Left</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    IsometricOffAxis1Left,

    /// <summary>Token <c>isometricOffAxis1Right</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    IsometricOffAxis1Right,

    /// <summary>Token <c>isometricOffAxis1Top</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    IsometricOffAxis1Top,

    /// <summary>Token <c>isometricOffAxis2Left</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    IsometricOffAxis2Left,

    /// <summary>Token <c>isometricOffAxis2Right</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    IsometricOffAxis2Right,

    /// <summary>Token <c>isometricOffAxis2Top</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    IsometricOffAxis2Top,

    /// <summary>Token <c>isometricOffAxis3Left</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    IsometricOffAxis3Left,

    /// <summary>Token <c>isometricOffAxis3Right</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    IsometricOffAxis3Right,

    /// <summary>Token <c>isometricOffAxis3Bottom</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    IsometricOffAxis3Bottom,

    /// <summary>Token <c>isometricOffAxis4Left</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    IsometricOffAxis4Left,

    /// <summary>Token <c>isometricOffAxis4Right</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    IsometricOffAxis4Right,

    /// <summary>Token <c>isometricOffAxis4Bottom</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    IsometricOffAxis4Bottom,

    /// <summary>Token <c>obliqueTopLeft</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    ObliqueTopLeft,

    /// <summary>Token <c>obliqueTop</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    ObliqueTop,

    /// <summary>Token <c>obliqueTopRight</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    ObliqueTopRight,

    /// <summary>Token <c>obliqueLeft</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    ObliqueLeft,

    /// <summary>Token <c>obliqueRight</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    ObliqueRight,

    /// <summary>Token <c>obliqueBottomLeft</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    ObliqueBottomLeft,

    /// <summary>Token <c>obliqueBottom</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    ObliqueBottom,

    /// <summary>Token <c>obliqueBottomRight</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    ObliqueBottomRight,

    /// <summary>Token <c>perspectiveFront</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    PerspectiveFront,

    /// <summary>Token <c>perspectiveLeft</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    PerspectiveLeft,

    /// <summary>Token <c>perspectiveRight</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    PerspectiveRight,

    /// <summary>Token <c>perspectiveAbove</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    PerspectiveAbove,

    /// <summary>Token <c>perspectiveBelow</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    PerspectiveBelow,

    /// <summary>Token <c>perspectiveAboveLeftFacing</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    PerspectiveAboveLeftFacing,

    /// <summary>Token <c>perspectiveAboveRightFacing</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    PerspectiveAboveRightFacing,

    /// <summary>Token <c>perspectiveContrastingLeftFacing</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    PerspectiveContrastingLeftFacing,

    /// <summary>Token <c>perspectiveContrastingRightFacing</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    PerspectiveContrastingRightFacing,

    /// <summary>Token <c>perspectiveHeroicLeftFacing</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    PerspectiveHeroicLeftFacing,

    /// <summary>Token <c>perspectiveHeroicRightFacing</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    PerspectiveHeroicRightFacing,

    /// <summary>Token <c>perspectiveHeroicExtremeLeftFacing</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    PerspectiveHeroicExtremeLeftFacing,

    /// <summary>Token <c>perspectiveHeroicExtremeRightFacing</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    PerspectiveHeroicExtremeRightFacing,

    /// <summary>Token <c>perspectiveRelaxed</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    PerspectiveRelaxed,

    /// <summary>Token <c>perspectiveRelaxedModerately</c>.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    PerspectiveRelaxedModerately,

    /// <summary>A token that is not an <c>ST_PresetCameraType</c> value; it has no schema token of its own.</summary>
    /// <remarks>A value of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    Unknown,
}

/// <summary>The 27 light rigs of <c>ST_LightRigType</c> (FR-FMT-182) plus <see cref="Unknown"/>, in schema order.</summary>
/// <remarks>Maps to ST_LightRigType (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public enum LightRigType
{
    /// <summary>Token <c>legacyFlat1</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    LegacyFlat1,

    /// <summary>Token <c>legacyFlat2</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    LegacyFlat2,

    /// <summary>Token <c>legacyFlat3</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    LegacyFlat3,

    /// <summary>Token <c>legacyFlat4</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    LegacyFlat4,

    /// <summary>Token <c>legacyNormal1</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    LegacyNormal1,

    /// <summary>Token <c>legacyNormal2</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    LegacyNormal2,

    /// <summary>Token <c>legacyNormal3</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    LegacyNormal3,

    /// <summary>Token <c>legacyNormal4</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    LegacyNormal4,

    /// <summary>Token <c>legacyHarsh1</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    LegacyHarsh1,

    /// <summary>Token <c>legacyHarsh2</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    LegacyHarsh2,

    /// <summary>Token <c>legacyHarsh3</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    LegacyHarsh3,

    /// <summary>Token <c>legacyHarsh4</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    LegacyHarsh4,

    /// <summary>Token <c>threePt</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    ThreePoint,

    /// <summary>Token <c>balanced</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    Balanced,

    /// <summary>Token <c>soft</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    Soft,

    /// <summary>Token <c>harsh</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    Harsh,

    /// <summary>Token <c>flood</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    Flood,

    /// <summary>Token <c>contrasting</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    Contrasting,

    /// <summary>Token <c>morning</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    Morning,

    /// <summary>Token <c>sunrise</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    Sunrise,

    /// <summary>Token <c>sunset</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    Sunset,

    /// <summary>Token <c>chilly</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    Chilly,

    /// <summary>Token <c>freezing</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    Freezing,

    /// <summary>Token <c>flat</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    Flat,

    /// <summary>Token <c>twoPt</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    TwoPoint,

    /// <summary>Token <c>glow</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    Glow,

    /// <summary>Token <c>brightRoom</c>.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    BrightRoom,

    /// <summary>A token that is not an <c>ST_LightRigType</c> value; it has no schema token of its own.</summary>
    /// <remarks>A value of ST_LightRigType (ECMA-376 Part 1).</remarks>
    Unknown,
}

/// <summary>The 8 light directions of <c>ST_LightRigDirection</c> (FR-FMT-182) plus <see cref="Unknown"/>, in schema order: the side of the shape the rig lights from.</summary>
/// <remarks>Maps to ST_LightRigDirection (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public enum LightRigDirection
{
    /// <summary>Token <c>tl</c>.</summary>
    /// <remarks>A value of ST_LightRigDirection (ECMA-376 Part 1).</remarks>
    TopLeft,

    /// <summary>Token <c>t</c>.</summary>
    /// <remarks>A value of ST_LightRigDirection (ECMA-376 Part 1).</remarks>
    Top,

    /// <summary>Token <c>tr</c>.</summary>
    /// <remarks>A value of ST_LightRigDirection (ECMA-376 Part 1).</remarks>
    TopRight,

    /// <summary>Token <c>l</c>.</summary>
    /// <remarks>A value of ST_LightRigDirection (ECMA-376 Part 1).</remarks>
    Left,

    /// <summary>Token <c>r</c>.</summary>
    /// <remarks>A value of ST_LightRigDirection (ECMA-376 Part 1).</remarks>
    Right,

    /// <summary>Token <c>bl</c>.</summary>
    /// <remarks>A value of ST_LightRigDirection (ECMA-376 Part 1).</remarks>
    BottomLeft,

    /// <summary>Token <c>b</c>.</summary>
    /// <remarks>A value of ST_LightRigDirection (ECMA-376 Part 1).</remarks>
    Bottom,

    /// <summary>Token <c>br</c>.</summary>
    /// <remarks>A value of ST_LightRigDirection (ECMA-376 Part 1).</remarks>
    BottomRight,

    /// <summary>A token that is not an <c>ST_LightRigDirection</c> value; it has no schema token of its own.</summary>
    /// <remarks>A value of ST_LightRigDirection (ECMA-376 Part 1).</remarks>
    Unknown,
}

/// <summary>
/// The exact, case-sensitive schema tokens of <see cref="PresetCamera"/> (<c>ST_PresetCameraType</c>) and the lookups between members and tokens.
/// </summary>
/// <remarks>
/// The table is built once and never changes. A token that is not in the schema, including one that differs only in case, maps to
/// <see cref="PresetCamera.Unknown"/>; the caller keeps the raw token for write-back.
/// </remarks>
public static class PresetCameraTokens
{
    // Tokens in the member order of PresetCamera; the position in the array is the numeric value of the member.
    private static readonly string[] s_tokens =
    [
        "legacyObliqueTopLeft",
        "legacyObliqueTop",
        "legacyObliqueTopRight",
        "legacyObliqueLeft",
        "legacyObliqueFront",
        "legacyObliqueRight",
        "legacyObliqueBottomLeft",
        "legacyObliqueBottom",
        "legacyObliqueBottomRight",
        "legacyPerspectiveTopLeft",
        "legacyPerspectiveTop",
        "legacyPerspectiveTopRight",
        "legacyPerspectiveLeft",
        "legacyPerspectiveFront",
        "legacyPerspectiveRight",
        "legacyPerspectiveBottomLeft",
        "legacyPerspectiveBottom",
        "legacyPerspectiveBottomRight",
        "orthographicFront",
        "isometricTopUp",
        "isometricTopDown",
        "isometricBottomUp",
        "isometricBottomDown",
        "isometricLeftUp",
        "isometricLeftDown",
        "isometricRightUp",
        "isometricRightDown",
        "isometricOffAxis1Left",
        "isometricOffAxis1Right",
        "isometricOffAxis1Top",
        "isometricOffAxis2Left",
        "isometricOffAxis2Right",
        "isometricOffAxis2Top",
        "isometricOffAxis3Left",
        "isometricOffAxis3Right",
        "isometricOffAxis3Bottom",
        "isometricOffAxis4Left",
        "isometricOffAxis4Right",
        "isometricOffAxis4Bottom",
        "obliqueTopLeft",
        "obliqueTop",
        "obliqueTopRight",
        "obliqueLeft",
        "obliqueRight",
        "obliqueBottomLeft",
        "obliqueBottom",
        "obliqueBottomRight",
        "perspectiveFront",
        "perspectiveLeft",
        "perspectiveRight",
        "perspectiveAbove",
        "perspectiveBelow",
        "perspectiveAboveLeftFacing",
        "perspectiveAboveRightFacing",
        "perspectiveContrastingLeftFacing",
        "perspectiveContrastingRightFacing",
        "perspectiveHeroicLeftFacing",
        "perspectiveHeroicRightFacing",
        "perspectiveHeroicExtremeLeftFacing",
        "perspectiveHeroicExtremeRightFacing",
        "perspectiveRelaxed",
        "perspectiveRelaxedModerately",
    ];

    private static readonly TokenTable s_table = new(s_tokens);

    /// <summary>Gets the number of <c>ST_PresetCameraType</c> tokens, which is the number of <see cref="PresetCamera"/> members except <see cref="PresetCamera.Unknown"/> (62).</summary>
    /// <remarks>Part of the mapping of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    public static int Count => s_tokens.Length;

    /// <summary>Gets the schema token of a camera preset.</summary>
    /// <param name="value">The camera preset.</param>
    /// <returns>The exact token. The same instance is returned on every call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is <see cref="PresetCamera.Unknown"/> or not a defined member.</exception>
    /// <remarks>Part of the mapping of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    public static string GetToken(PresetCamera value)
    {
        if ((uint)value >= (uint)s_tokens.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The camera preset has no schema token.");
        }

        return s_tokens[(int)value];
    }

    /// <summary>Finds the camera preset of a schema token, comparing ordinally and case-sensitively.</summary>
    /// <param name="token">The token as UTF-16 characters, for example the value of <c>a:camera@prst</c>.</param>
    /// <returns>The member, or <see cref="PresetCamera.Unknown"/> when <paramref name="token"/> is not an <c>ST_PresetCameraType</c> token.</returns>
    /// <remarks>Part of the mapping of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    public static PresetCamera GetPresetCamera(ReadOnlySpan<char> token)
    {
        int index = s_table.Find(token);
        return index < 0 ? PresetCamera.Unknown : (PresetCamera)index;
    }

    /// <summary>Finds the camera preset of a schema token, comparing ordinally and case-sensitively.</summary>
    /// <param name="utf8Token">The token as UTF-8 bytes.</param>
    /// <returns>The member, or <see cref="PresetCamera.Unknown"/> when the bytes are not an <c>ST_PresetCameraType</c> token.</returns>
    /// <remarks>Part of the mapping of ST_PresetCameraType (ECMA-376 Part 1).</remarks>
    public static PresetCamera GetPresetCamera(ReadOnlySpan<byte> utf8Token)
    {
        int index = s_table.Find(utf8Token);
        return index < 0 ? PresetCamera.Unknown : (PresetCamera)index;
    }
}

/// <summary>
/// The exact, case-sensitive schema tokens of <see cref="LightRigType"/> (<c>ST_LightRigType</c>) and the lookups between members and tokens.
/// </summary>
/// <remarks>
/// The table is built once and never changes. A token that is not in the schema, including one that differs only in case, maps to
/// <see cref="LightRigType.Unknown"/>; the caller keeps the raw token for write-back.
/// </remarks>
public static class LightRigTypeTokens
{
    // Tokens in the member order of LightRigType; the position in the array is the numeric value of the member.
    private static readonly string[] s_tokens =
    [
        "legacyFlat1",
        "legacyFlat2",
        "legacyFlat3",
        "legacyFlat4",
        "legacyNormal1",
        "legacyNormal2",
        "legacyNormal3",
        "legacyNormal4",
        "legacyHarsh1",
        "legacyHarsh2",
        "legacyHarsh3",
        "legacyHarsh4",
        "threePt",
        "balanced",
        "soft",
        "harsh",
        "flood",
        "contrasting",
        "morning",
        "sunrise",
        "sunset",
        "chilly",
        "freezing",
        "flat",
        "twoPt",
        "glow",
        "brightRoom",
    ];

    private static readonly TokenTable s_table = new(s_tokens);

    /// <summary>Gets the number of <c>ST_LightRigType</c> tokens, which is the number of <see cref="LightRigType"/> members except <see cref="LightRigType.Unknown"/> (27).</summary>
    /// <remarks>Part of the mapping of ST_LightRigType (ECMA-376 Part 1).</remarks>
    public static int Count => s_tokens.Length;

    /// <summary>Gets the schema token of a light rig.</summary>
    /// <param name="value">The light rig.</param>
    /// <returns>The exact token. The same instance is returned on every call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is <see cref="LightRigType.Unknown"/> or not a defined member.</exception>
    /// <remarks>Part of the mapping of ST_LightRigType (ECMA-376 Part 1).</remarks>
    public static string GetToken(LightRigType value)
    {
        if ((uint)value >= (uint)s_tokens.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The light rig has no schema token.");
        }

        return s_tokens[(int)value];
    }

    /// <summary>Finds the light rig of a schema token, comparing ordinally and case-sensitively.</summary>
    /// <param name="token">The token as UTF-16 characters, for example the value of <c>a:lightRig@rig</c>.</param>
    /// <returns>The member, or <see cref="LightRigType.Unknown"/> when <paramref name="token"/> is not an <c>ST_LightRigType</c> token.</returns>
    /// <remarks>Part of the mapping of ST_LightRigType (ECMA-376 Part 1).</remarks>
    public static LightRigType GetLightRigType(ReadOnlySpan<char> token)
    {
        int index = s_table.Find(token);
        return index < 0 ? LightRigType.Unknown : (LightRigType)index;
    }

    /// <summary>Finds the light rig of a schema token, comparing ordinally and case-sensitively.</summary>
    /// <param name="utf8Token">The token as UTF-8 bytes.</param>
    /// <returns>The member, or <see cref="LightRigType.Unknown"/> when the bytes are not an <c>ST_LightRigType</c> token.</returns>
    /// <remarks>Part of the mapping of ST_LightRigType (ECMA-376 Part 1).</remarks>
    public static LightRigType GetLightRigType(ReadOnlySpan<byte> utf8Token)
    {
        int index = s_table.Find(utf8Token);
        return index < 0 ? LightRigType.Unknown : (LightRigType)index;
    }
}

/// <summary>
/// The exact, case-sensitive schema tokens of <see cref="LightRigDirection"/> (<c>ST_LightRigDirection</c>) and the lookups between members and tokens.
/// </summary>
/// <remarks>
/// The table is built once and never changes. A token that is not in the schema, including one that differs only in case, maps to
/// <see cref="LightRigDirection.Unknown"/>; the caller keeps the raw token for write-back.
/// </remarks>
public static class LightRigDirectionTokens
{
    // Tokens in the member order of LightRigDirection; the position in the array is the numeric value of the member.
    private static readonly string[] s_tokens =
    [
        "tl",
        "t",
        "tr",
        "l",
        "r",
        "bl",
        "b",
        "br",
    ];

    private static readonly TokenTable s_table = new(s_tokens);

    /// <summary>Gets the number of <c>ST_LightRigDirection</c> tokens, which is the number of <see cref="LightRigDirection"/> members except <see cref="LightRigDirection.Unknown"/> (8).</summary>
    /// <remarks>Part of the mapping of ST_LightRigDirection (ECMA-376 Part 1).</remarks>
    public static int Count => s_tokens.Length;

    /// <summary>Gets the schema token of a light direction.</summary>
    /// <param name="value">The light direction.</param>
    /// <returns>The exact token. The same instance is returned on every call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is <see cref="LightRigDirection.Unknown"/> or not a defined member.</exception>
    /// <remarks>Part of the mapping of ST_LightRigDirection (ECMA-376 Part 1).</remarks>
    public static string GetToken(LightRigDirection value)
    {
        if ((uint)value >= (uint)s_tokens.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The light direction has no schema token.");
        }

        return s_tokens[(int)value];
    }

    /// <summary>Finds the light direction of a schema token, comparing ordinally and case-sensitively.</summary>
    /// <param name="token">The token as UTF-16 characters, for example the value of <c>a:lightRig@dir</c>.</param>
    /// <returns>The member, or <see cref="LightRigDirection.Unknown"/> when <paramref name="token"/> is not an <c>ST_LightRigDirection</c> token.</returns>
    /// <remarks>Part of the mapping of ST_LightRigDirection (ECMA-376 Part 1).</remarks>
    public static LightRigDirection GetLightRigDirection(ReadOnlySpan<char> token)
    {
        int index = s_table.Find(token);
        return index < 0 ? LightRigDirection.Unknown : (LightRigDirection)index;
    }

    /// <summary>Finds the light direction of a schema token, comparing ordinally and case-sensitively.</summary>
    /// <param name="utf8Token">The token as UTF-8 bytes.</param>
    /// <returns>The member, or <see cref="LightRigDirection.Unknown"/> when the bytes are not an <c>ST_LightRigDirection</c> token.</returns>
    /// <remarks>Part of the mapping of ST_LightRigDirection (ECMA-376 Part 1).</remarks>
    public static LightRigDirection GetLightRigDirection(ReadOnlySpan<byte> utf8Token)
    {
        int index = s_table.Find(utf8Token);
        return index < 0 ? LightRigDirection.Unknown : (LightRigDirection)index;
    }
}

// An immutable token table shared by the three token classes: the lookup by UTF-16 or UTF-8 token, ordinal and case-sensitive.
internal sealed class TokenTable
{
    // The longest token ("perspectiveHeroicExtremeRightFacing") has 35 characters; 48 leaves room for the check in the UTF-8 lookup.
    private const int MaxTokenLength = 48;

    private readonly Dictionary<string, int> _lookup;

    internal TokenTable(string[] tokens)
    {
        _lookup = new Dictionary<string, int>(tokens.Length, StringComparer.Ordinal);
        for (int i = 0; i < tokens.Length; i++)
        {
            _lookup.Add(tokens[i], i);
        }
    }

    // Returns the position of the token, or -1 when it is not in the table.
    internal int Find(ReadOnlySpan<char> token)
    {
        return _lookup.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(token, out int index) ? index : -1;
    }

    internal int Find(ReadOnlySpan<byte> utf8Token)
    {
        if (utf8Token.Length > MaxTokenLength)
        {
            return -1;
        }

        Span<char> chars = stackalloc char[MaxTokenLength];
        if (System.Text.Ascii.ToUtf16(utf8Token, chars, out int written) != OperationStatus.Done)
        {
            return -1;
        }

        return Find(chars[..written]);
    }
}

