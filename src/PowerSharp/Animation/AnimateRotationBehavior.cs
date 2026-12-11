// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.Animation;

/// <summary>
/// A behavior that rotates its target about its center (<c>p:animRot</c>, spec 20 section 3.5, FR-ANI-069, SR-ANI-068, FR-ANI-418):
/// from one angle to another or by an angle.
/// </summary>
/// <remarks>
/// <para>
/// The attributes are declared values (spec 01 section 6.2): <see langword="null"/> means that the attribute is absent and is not
/// written. The angles are not limited to a range: a negative angle turns the other way and an angle of more than 360 degrees turns the
/// target several times (FR-ANI-069).
/// </para>
/// <para>
/// <see cref="By"/>, <see cref="From"/> and <see cref="To"/> are the attributes of <c>p:animRot</c> itself, in <c>ST_Angle</c>. They hide
/// the properties of the same names of <see cref="BehaviorNode"/>, which are the raw text of the rarely used attributes of
/// <c>p:cBhvr</c>: the two sets are different attributes of the file and neither changes the other. Reading them through a
/// <see cref="BehaviorNode"/> gives the raw text of <c>p:cBhvr</c>.
/// </para>
/// </remarks>
public sealed class AnimateRotationBehavior : BehaviorNode
{
    private Angle? _by;
    private Angle? _from;
    private Angle? _to;

    /// <summary>Initializes a detached rotation behavior without declared attributes.</summary>
    public AnimateRotationBehavior()
    {
    }

    /// <summary>Gets or sets the angle that the rotation adds to the current angle (<c>p:animRot@by</c>), or <see langword="null"/> when the attribute is absent. Negative angles and multiple turns are allowed.</summary>
    public new Angle? By
    {
        get => _by;
        set => ModelProperty.Set(this, ref _by, value);
    }

    /// <summary>Gets or sets the angle that the rotation starts from (<c>p:animRot@from</c>), or <see langword="null"/> when the attribute is absent. Negative angles and multiple turns are allowed.</summary>
    public new Angle? From
    {
        get => _from;
        set => ModelProperty.Set(this, ref _from, value);
    }

    /// <summary>Gets or sets the angle that the rotation ends at (<c>p:animRot@to</c>), or <see langword="null"/> when the attribute is absent. Negative angles and multiple turns are allowed.</summary>
    public new Angle? To
    {
        get => _to;
        set => ModelProperty.Set(this, ref _to, value);
    }
}
