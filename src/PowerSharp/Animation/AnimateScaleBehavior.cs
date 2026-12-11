// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>
/// A behavior that scales its target about its center (<c>p:animScale</c>, spec 20 section 3.5, FR-ANI-070, SR-ANI-068, FR-ANI-418): from
/// one size to another or by a factor.
/// </summary>
/// <remarks>
/// <para>
/// The attributes are declared values (spec 01 section 6.2): <see langword="null"/> means that the attribute or element is absent and is
/// not written. The factors are <see cref="ScalePoint"/> pairs of ratios, where 100,000 is 100 percent. A negative factor is valid and
/// mirrors the target (FR-ANI-070).
/// </para>
/// <para>
/// <see cref="By"/>, <see cref="From"/> and <see cref="To"/> are the elements <c>p:by</c>, <c>p:from</c> and <c>p:to</c> of
/// <c>p:animScale</c>. They hide the properties of the same names of <see cref="BehaviorNode"/>, which are the raw text of the rarely
/// used attributes of <c>p:cBhvr</c>: the two sets are different parts of the file and neither changes the other. Reading them through
/// a <see cref="BehaviorNode"/> gives the raw text of <c>p:cBhvr</c>.
/// </para>
/// </remarks>
public sealed class AnimateScaleBehavior : BehaviorNode
{
    private bool? _zoomContents;
    private ScalePoint? _by;
    private ScalePoint? _from;
    private ScalePoint? _to;

    /// <summary>Initializes a detached scale behavior without declared attributes.</summary>
    public AnimateScaleBehavior()
    {
    }

    /// <summary>
    /// Gets or sets whether the contents of the target scale with it (<c>zoomContents</c>), or <see langword="null"/> when the attribute
    /// is absent. The value is recorded and not interpreted: the engine scales text with the shape whatever it says (FR-ANI-418).
    /// </summary>
    public bool? ZoomContents
    {
        get => _zoomContents;
        set => ModelProperty.Set(this, ref _zoomContents, value);
    }

    /// <summary>Gets or sets the factors that the scale adds to the current scale (<c>p:by</c>), or <see langword="null"/> when the element is absent. Negative factors are allowed.</summary>
    public new ScalePoint? By
    {
        get => _by;
        set => ModelProperty.Set(this, ref _by, value);
    }

    /// <summary>Gets or sets the factors that the scale starts from (<c>p:from</c>), or <see langword="null"/> when the element is absent. Negative factors are allowed.</summary>
    public new ScalePoint? From
    {
        get => _from;
        set => ModelProperty.Set(this, ref _from, value);
    }

    /// <summary>Gets or sets the factors that the scale ends at (<c>p:to</c>), or <see langword="null"/> when the element is absent. Negative factors are allowed.</summary>
    public new ScalePoint? To
    {
        get => _to;
        set => ModelProperty.Set(this, ref _to, value);
    }
}
