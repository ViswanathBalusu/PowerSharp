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
public enum PresetCamera
{
    /// <summary>Token <c>legacyObliqueTopLeft</c>.</summary>
    LegacyObliqueTopLeft,

    /// <summary>Token <c>legacyObliqueTop</c>.</summary>
    LegacyObliqueTop,

    /// <summary>Token <c>legacyObliqueTopRight</c>.</summary>
    LegacyObliqueTopRight,

    /// <summary>Token <c>legacyObliqueLeft</c>.</summary>
    LegacyObliqueLeft,

    /// <summary>Token <c>legacyObliqueFront</c>.</summary>
    LegacyObliqueFront,

    /// <summary>Token <c>legacyObliqueRight</c>.</summary>
    LegacyObliqueRight,

    /// <summary>Token <c>legacyObliqueBottomLeft</c>.</summary>
    LegacyObliqueBottomLeft,

    /// <summary>Token <c>legacyObliqueBottom</c>.</summary>
    LegacyObliqueBottom,

    /// <summary>Token <c>legacyObliqueBottomRight</c>.</summary>
    LegacyObliqueBottomRight,

    /// <summary>Token <c>legacyPerspectiveTopLeft</c>.</summary>
    LegacyPerspectiveTopLeft,

    /// <summary>Token <c>legacyPerspectiveTop</c>.</summary>
    LegacyPerspectiveTop,

    /// <summary>Token <c>legacyPerspectiveTopRight</c>.</summary>
    LegacyPerspectiveTopRight,

    /// <summary>Token <c>legacyPerspectiveLeft</c>.</summary>
    LegacyPerspectiveLeft,

    /// <summary>Token <c>legacyPerspectiveFront</c>.</summary>
    LegacyPerspectiveFront,

    /// <summary>Token <c>legacyPerspectiveRight</c>.</summary>
    LegacyPerspectiveRight,

    /// <summary>Token <c>legacyPerspectiveBottomLeft</c>.</summary>
    LegacyPerspectiveBottomLeft,

    /// <summary>Token <c>legacyPerspectiveBottom</c>.</summary>
    LegacyPerspectiveBottom,

    /// <summary>Token <c>legacyPerspectiveBottomRight</c>.</summary>
    LegacyPerspectiveBottomRight,

    /// <summary>Token <c>orthographicFront</c>.</summary>
    OrthographicFront,

    /// <summary>Token <c>isometricTopUp</c>.</summary>
    IsometricTopUp,

    /// <summary>Token <c>isometricTopDown</c>.</summary>
    IsometricTopDown,

    /// <summary>Token <c>isometricBottomUp</c>.</summary>
    IsometricBottomUp,

    /// <summary>Token <c>isometricBottomDown</c>.</summary>
    IsometricBottomDown,

    /// <summary>Token <c>isometricLeftUp</c>.</summary>
    IsometricLeftUp,

    /// <summary>Token <c>isometricLeftDown</c>.</summary>
    IsometricLeftDown,

    /// <summary>Token <c>isometricRightUp</c>.</summary>
    IsometricRightUp,

    /// <summary>Token <c>isometricRightDown</c>.</summary>
    IsometricRightDown,

    /// <summary>Token <c>isometricOffAxis1Left</c>.</summary>
    IsometricOffAxis1Left,

    /// <summary>Token <c>isometricOffAxis1Right</c>.</summary>
    IsometricOffAxis1Right,

    /// <summary>Token <c>isometricOffAxis1Top</c>.</summary>
    IsometricOffAxis1Top,

    /// <summary>Token <c>isometricOffAxis2Left</c>.</summary>
    IsometricOffAxis2Left,

    /// <summary>Token <c>isometricOffAxis2Right</c>.</summary>
    IsometricOffAxis2Right,

    /// <summary>Token <c>isometricOffAxis2Top</c>.</summary>
    IsometricOffAxis2Top,

    /// <summary>Token <c>isometricOffAxis3Left</c>.</summary>
    IsometricOffAxis3Left,

    /// <summary>Token <c>isometricOffAxis3Right</c>.</summary>
    IsometricOffAxis3Right,

    /// <summary>Token <c>isometricOffAxis3Bottom</c>.</summary>
    IsometricOffAxis3Bottom,

    /// <summary>Token <c>isometricOffAxis4Left</c>.</summary>
    IsometricOffAxis4Left,

    /// <summary>Token <c>isometricOffAxis4Right</c>.</summary>
    IsometricOffAxis4Right,

    /// <summary>Token <c>isometricOffAxis4Bottom</c>.</summary>
    IsometricOffAxis4Bottom,

    /// <summary>Token <c>obliqueTopLeft</c>.</summary>
    ObliqueTopLeft,

    /// <summary>Token <c>obliqueTop</c>.</summary>
    ObliqueTop,

    /// <summary>Token <c>obliqueTopRight</c>.</summary>
    ObliqueTopRight,

    /// <summary>Token <c>obliqueLeft</c>.</summary>
    ObliqueLeft,

    /// <summary>Token <c>obliqueRight</c>.</summary>
    ObliqueRight,

    /// <summary>Token <c>obliqueBottomLeft</c>.</summary>
    ObliqueBottomLeft,

    /// <summary>Token <c>obliqueBottom</c>.</summary>
    ObliqueBottom,

    /// <summary>Token <c>obliqueBottomRight</c>.</summary>
    ObliqueBottomRight,

    /// <summary>Token <c>perspectiveFront</c>.</summary>
    PerspectiveFront,

    /// <summary>Token <c>perspectiveLeft</c>.</summary>
    PerspectiveLeft,

    /// <summary>Token <c>perspectiveRight</c>.</summary>
    PerspectiveRight,

    /// <summary>Token <c>perspectiveAbove</c>.</summary>
    PerspectiveAbove,

    /// <summary>Token <c>perspectiveBelow</c>.</summary>
    PerspectiveBelow,

    /// <summary>Token <c>perspectiveAboveLeftFacing</c>.</summary>
    PerspectiveAboveLeftFacing,

    /// <summary>Token <c>perspectiveAboveRightFacing</c>.</summary>
    PerspectiveAboveRightFacing,

    /// <summary>Token <c>perspectiveContrastingLeftFacing</c>.</summary>
    PerspectiveContrastingLeftFacing,

    /// <summary>Token <c>perspectiveContrastingRightFacing</c>.</summary>
    PerspectiveContrastingRightFacing,

    /// <summary>Token <c>perspectiveHeroicLeftFacing</c>.</summary>
    PerspectiveHeroicLeftFacing,

    /// <summary>Token <c>perspectiveHeroicRightFacing</c>.</summary>
    PerspectiveHeroicRightFacing,

    /// <summary>Token <c>perspectiveHeroicExtremeLeftFacing</c>.</summary>
    PerspectiveHeroicExtremeLeftFacing,

    /// <summary>Token <c>perspectiveHeroicExtremeRightFacing</c>.</summary>
    PerspectiveHeroicExtremeRightFacing,

    /// <summary>Token <c>perspectiveRelaxed</c>.</summary>
    PerspectiveRelaxed,

    /// <summary>Token <c>perspectiveRelaxedModerately</c>.</summary>
    PerspectiveRelaxedModerately,

    /// <summary>A token that is not an <c>ST_PresetCameraType</c> value; it has no schema token of its own.</summary>
    Unknown,
}

/// <summary>The 27 light rigs of <c>ST_LightRigType</c> (FR-FMT-182) plus <see cref="Unknown"/>, in schema order.</summary>
public enum LightRigType
{
    /// <summary>Token <c>legacyFlat1</c>.</summary>
    LegacyFlat1,

    /// <summary>Token <c>legacyFlat2</c>.</summary>
    LegacyFlat2,

    /// <summary>Token <c>legacyFlat3</c>.</summary>
    LegacyFlat3,

    /// <summary>Token <c>legacyFlat4</c>.</summary>
    LegacyFlat4,

    /// <summary>Token <c>legacyNormal1</c>.</summary>
    LegacyNormal1,

    /// <summary>Token <c>legacyNormal2</c>.</summary>
    LegacyNormal2,

    /// <summary>Token <c>legacyNormal3</c>.</summary>
    LegacyNormal3,

    /// <summary>Token <c>legacyNormal4</c>.</summary>
    LegacyNormal4,

    /// <summary>Token <c>legacyHarsh1</c>.</summary>
    LegacyHarsh1,

    /// <summary>Token <c>legacyHarsh2</c>.</summary>
    LegacyHarsh2,

    /// <summary>Token <c>legacyHarsh3</c>.</summary>
    LegacyHarsh3,

    /// <summary>Token <c>legacyHarsh4</c>.</summary>
    LegacyHarsh4,

    /// <summary>Token <c>threePt</c>.</summary>
    ThreePoint,

    /// <summary>Token <c>balanced</c>.</summary>
    Balanced,

    /// <summary>Token <c>soft</c>.</summary>
    Soft,

    /// <summary>Token <c>harsh</c>.</summary>
    Harsh,

    /// <summary>Token <c>flood</c>.</summary>
    Flood,

    /// <summary>Token <c>contrasting</c>.</summary>
    Contrasting,

    /// <summary>Token <c>morning</c>.</summary>
    Morning,

    /// <summary>Token <c>sunrise</c>.</summary>
    Sunrise,

    /// <summary>Token <c>sunset</c>.</summary>
    Sunset,

    /// <summary>Token <c>chilly</c>.</summary>
    Chilly,

    /// <summary>Token <c>freezing</c>.</summary>
    Freezing,

    /// <summary>Token <c>flat</c>.</summary>
    Flat,

    /// <summary>Token <c>twoPt</c>.</summary>
    TwoPoint,

    /// <summary>Token <c>glow</c>.</summary>
    Glow,

    /// <summary>Token <c>brightRoom</c>.</summary>
    BrightRoom,

    /// <summary>A token that is not an <c>ST_LightRigType</c> value; it has no schema token of its own.</summary>
    Unknown,
}

/// <summary>The 8 light directions of <c>ST_LightRigDirection</c> (FR-FMT-182) plus <see cref="Unknown"/>, in schema order: the side of the shape the rig lights from.</summary>
public enum LightRigDirection
{
    /// <summary>Token <c>tl</c>.</summary>
    TopLeft,

    /// <summary>Token <c>t</c>.</summary>
    Top,

    /// <summary>Token <c>tr</c>.</summary>
    TopRight,

    /// <summary>Token <c>l</c>.</summary>
    Left,

    /// <summary>Token <c>r</c>.</summary>
    Right,

    /// <summary>Token <c>bl</c>.</summary>
    BottomLeft,

    /// <summary>Token <c>b</c>.</summary>
    Bottom,

    /// <summary>Token <c>br</c>.</summary>
    BottomRight,

    /// <summary>A token that is not an <c>ST_LightRigDirection</c> value; it has no schema token of its own.</summary>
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
    public static int Count => s_tokens.Length;

    /// <summary>Gets the schema token of a camera preset.</summary>
    /// <param name="value">The camera preset.</param>
    /// <returns>The exact token. The same instance is returned on every call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is <see cref="PresetCamera.Unknown"/> or not a defined member.</exception>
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
    public static PresetCamera GetPresetCamera(ReadOnlySpan<char> token)
    {
        int index = s_table.Find(token);
        return index < 0 ? PresetCamera.Unknown : (PresetCamera)index;
    }

    /// <summary>Finds the camera preset of a schema token, comparing ordinally and case-sensitively.</summary>
    /// <param name="utf8Token">The token as UTF-8 bytes.</param>
    /// <returns>The member, or <see cref="PresetCamera.Unknown"/> when the bytes are not an <c>ST_PresetCameraType</c> token.</returns>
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
    public static int Count => s_tokens.Length;

    /// <summary>Gets the schema token of a light rig.</summary>
    /// <param name="value">The light rig.</param>
    /// <returns>The exact token. The same instance is returned on every call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is <see cref="LightRigType.Unknown"/> or not a defined member.</exception>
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
    public static LightRigType GetLightRigType(ReadOnlySpan<char> token)
    {
        int index = s_table.Find(token);
        return index < 0 ? LightRigType.Unknown : (LightRigType)index;
    }

    /// <summary>Finds the light rig of a schema token, comparing ordinally and case-sensitively.</summary>
    /// <param name="utf8Token">The token as UTF-8 bytes.</param>
    /// <returns>The member, or <see cref="LightRigType.Unknown"/> when the bytes are not an <c>ST_LightRigType</c> token.</returns>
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
    public static int Count => s_tokens.Length;

    /// <summary>Gets the schema token of a light direction.</summary>
    /// <param name="value">The light direction.</param>
    /// <returns>The exact token. The same instance is returned on every call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is <see cref="LightRigDirection.Unknown"/> or not a defined member.</exception>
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
    public static LightRigDirection GetLightRigDirection(ReadOnlySpan<char> token)
    {
        int index = s_table.Find(token);
        return index < 0 ? LightRigDirection.Unknown : (LightRigDirection)index;
    }

    /// <summary>Finds the light direction of a schema token, comparing ordinally and case-sensitively.</summary>
    /// <param name="utf8Token">The token as UTF-8 bytes.</param>
    /// <returns>The member, or <see cref="LightRigDirection.Unknown"/> when the bytes are not an <c>ST_LightRigDirection</c> token.</returns>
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

