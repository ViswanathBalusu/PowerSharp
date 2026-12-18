// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Animation;

/// <summary>
/// What the coordinates of a motion path are measured from (<c>p:animMotion@origin</c>, <c>ST_TLAnimateMotionBehaviorOrigin</c>, spec
/// 20 section 3.5, FR-ANI-068, SR-ANI-067, FR-ANI-417).
/// </summary>
public enum MotionOrigin
{
    /// <summary>The path is measured in the coordinate system of the parent of the animated shape (<c>parent</c>).</summary>
    Parent,

    /// <summary>The path is measured in the coordinate system of the slide layout, with the offset rules of spec 20 section 6.8 (<c>layout</c>).</summary>
    Layout,

    /// <summary>A token that the schema does not define; <see cref="AnimateMotionBehavior.OriginToken"/> keeps it.</summary>
    Unknown,
}

/// <summary>
/// How the path of a motion behavior follows the shape when the shape moves (<c>p:animMotion@pathEditMode</c>,
/// <c>ST_TLAnimateMotionPathEditMode</c>, spec 20 section 3.5, FR-ANI-068, SR-ANI-067, FR-ANI-451).
/// </summary>
public enum MotionPathEditMode
{
    /// <summary>The path coordinates are offsets from the declared center of the shape (<c>relative</c>, the default).</summary>
    Relative,

    /// <summary>The path coordinates are offsets from the slide origin (<c>fixed</c>).</summary>
    Fixed,

    /// <summary>A token that the schema does not define; <see cref="AnimateMotionBehavior.PathEditModeToken"/> keeps it.</summary>
    Unknown,
}

/// <summary>The token tables of the enumerations of the motion behavior (SR-ANI-067).</summary>
internal static class MotionTokens
{
    /// <summary>The tokens of <see cref="MotionOrigin"/> (<c>ST_TLAnimateMotionBehaviorOrigin</c>).</summary>
    internal static readonly TimingTokenTable<MotionOrigin> Origins =
        new(["parent", "layout"]);

    /// <summary>The tokens of <see cref="MotionPathEditMode"/> (<c>ST_TLAnimateMotionPathEditMode</c>).</summary>
    internal static readonly TimingTokenTable<MotionPathEditMode> EditModes =
        new(["relative", "fixed"]);
}

/// <summary>
/// A behavior that moves its target along a path (<c>p:animMotion</c>, spec 20 section 3.5, FR-ANI-068, SR-ANI-067): the
/// <see cref="Path"/> and, for the simple moves that PowerPoint writes without one, the points <see cref="FromPoint"/>,
/// <see cref="ToPoint"/> and <see cref="ByPoint"/>.
/// </summary>
/// <remarks>
/// <para>
/// The attributes are declared values (spec 01 section 6.2): <see langword="null"/> means that the attribute or element is absent and is
/// not written. The points are fractions of the slide (<see cref="SlidePoint"/>); the file has them as percentages in units of
/// 1/100,000 (<see cref="SlidePoint.FromRatios(Ratio, Ratio)"/>). <see cref="PointTypes"/> is the raw text of <c>@ptsTypes</c>, one
/// letter for each point of the path; the engine checks it against the path (FR-ANI-232) and the behavior keeps what the file has.
/// </para>
/// <para>
/// The enumerations (<see cref="Origin"/> and <see cref="PathEditMode"/>) end with <c>Unknown</c>, for a token that the schema does not
/// define; the token itself is available from the property with the suffix <c>Token</c>. An unknown value only comes from a file:
/// assigning <c>Unknown</c> throws, except when it is already the value.
/// </para>
/// </remarks>
public sealed class AnimateMotionBehavior : BehaviorNode
{
    private TimingEnumSlot<MotionOrigin>? _origin;
    private MotionPath? _path;
    private TimingEnumSlot<MotionPathEditMode>? _pathEditMode;
    private Angle? _pathRotation;
    private string? _pointTypes;
    private SlidePoint? _byPoint;
    private SlidePoint? _fromPoint;
    private SlidePoint? _toPoint;
    private SlidePoint? _rotationCenter;

    /// <summary>Initializes a detached motion behavior without declared attributes.</summary>
    public AnimateMotionBehavior()
    {
    }

    /// <summary>
    /// Gets or sets what the path is measured from (<c>origin</c>), or <see langword="null"/> when the attribute is absent. A token that
    /// the schema does not define is <see cref="MotionOrigin.Unknown"/> and <see cref="OriginToken"/> keeps it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="MotionOrigin"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="MotionOrigin.Unknown"/> and the behavior does not have an unknown value.</exception>
    public MotionOrigin? Origin
    {
        get => _origin?.Value;
        set => SetEnum(ref _origin, MotionTokens.Origins, value);
    }

    /// <summary>Gets the <c>origin</c> token that is written: the schema token or the raw token of an unknown value; <see langword="null"/> when absent.</summary>
    public string? OriginToken => TokenOf(_origin, MotionTokens.Origins);

    /// <summary>
    /// Gets or sets the path (<c>path</c>), or <see langword="null"/> when the attribute is absent. A path that was parsed is written
    /// with its own text, and a replacement that only spells an equal path differently replaces that text too.
    /// </summary>
    public MotionPath? Path
    {
        get => _path;
        set
        {
            if (ReferenceEquals(_path, value))
            {
                return;
            }

            ModelProperty.WillSet(this, ref _path);
            _path = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets or sets whether the path coordinates are offsets from the shape or from the slide origin (<c>pathEditMode</c>), or
    /// <see langword="null"/> when the attribute is absent. A token that the schema does not define is
    /// <see cref="MotionPathEditMode.Unknown"/> and <see cref="PathEditModeToken"/> keeps it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="MotionPathEditMode"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="MotionPathEditMode.Unknown"/> and the behavior does not have an unknown value.</exception>
    public MotionPathEditMode? PathEditMode
    {
        get => _pathEditMode?.Value;
        set => SetEnum(ref _pathEditMode, MotionTokens.EditModes, value);
    }

    /// <summary>Gets the <c>pathEditMode</c> token that is written: the schema token or the raw token of an unknown value; <see langword="null"/> when absent.</summary>
    public string? PathEditModeToken => TokenOf(_pathEditMode, MotionTokens.EditModes);

    /// <summary>Gets or sets the angle by which the path is rotated about <see cref="RotationCenter"/> (<c>rAng</c>); <see langword="null"/> when the attribute is absent. Multiple turns are allowed.</summary>
    public Angle? PathRotation
    {
        get => _pathRotation;
        set => ModelProperty.Set(this, ref _pathRotation, value);
    }

    /// <summary>Gets or sets the raw point types of the path (<c>ptsTypes</c>), one letter for each point; <see langword="null"/> when the attribute is absent.</summary>
    public string? PointTypes
    {
        get => _pointTypes;
        set => ModelProperty.Set(this, ref _pointTypes, value);
    }

    /// <summary>Gets or sets the offset of the move (<c>p:by</c>), or <see langword="null"/> when the element is absent.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is NaN or infinite.</exception>
    public SlidePoint? ByPoint
    {
        get => _byPoint;
        set => ModelProperty.Set(this, ref _byPoint, CheckPoint(value));
    }

    /// <summary>Gets or sets the start of the move (<c>p:from</c>), or <see langword="null"/> when the element is absent.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is NaN or infinite.</exception>
    public SlidePoint? FromPoint
    {
        get => _fromPoint;
        set => ModelProperty.Set(this, ref _fromPoint, CheckPoint(value));
    }

    /// <summary>Gets or sets the end of the move (<c>p:to</c>), or <see langword="null"/> when the element is absent.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is NaN or infinite.</exception>
    public SlidePoint? ToPoint
    {
        get => _toPoint;
        set => ModelProperty.Set(this, ref _toPoint, CheckPoint(value));
    }

    /// <summary>Gets or sets the center of the path rotation (<c>p:rCtr</c>), relative to the path origin, or <see langword="null"/> when the element is absent.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is NaN or infinite.</exception>
    public SlidePoint? RotationCenter
    {
        get => _rotationCenter;
        set => ModelProperty.Set(this, ref _rotationCenter, CheckPoint(value));
    }

    /// <summary>Sets the origin from the <c>origin</c> attribute of a file; any token that is not in the schema is kept as <see cref="MotionOrigin.Unknown"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal void SetOriginFromToken(string token)
    {
        SetEnumFromToken(ref _origin, MotionTokens.Origins, token);
    }

    /// <summary>Sets the edit mode from the <c>pathEditMode</c> attribute of a file; any token that is not in the schema is kept as <see cref="MotionPathEditMode.Unknown"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal void SetPathEditModeFromToken(string token)
    {
        SetEnumFromToken(ref _pathEditMode, MotionTokens.EditModes, token);
    }

    private static SlidePoint? CheckPoint(SlidePoint? point)
    {
        if (point is { IsFinite: false } invalid)
        {
            throw new ArgumentOutOfRangeException(nameof(point), invalid, "A point of a motion behavior needs finite coordinates, not NaN or infinity.");
        }

        return point;
    }
}
