// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>
/// A behavior that sets an attribute of its target to a value for its active duration (<c>p:set</c>, spec 20 section 3.5, FR-ANI-071,
/// SR-ANI-069, FR-ANI-418): a visibility change, for example, which an entrance effect uses to show the shape.
/// </summary>
/// <remarks>
/// The value is a declared value (spec 01 section 6.2): <see langword="null"/> means that <c>p:to</c> is absent and is not written. A set
/// that has no <c>dur</c> lasts 0 (spec 20 section 6.1). A string value of a numeric attribute is a formula that the engine evaluates
/// (spec 20 section 6.6); the behavior does not interpret it.
/// </remarks>
public sealed class SetBehavior : BehaviorNode
{
    private AnimVariant? _toValue;

    /// <summary>Initializes a detached set behavior without a value.</summary>
    public SetBehavior()
    {
    }

    /// <summary>Gets or sets the value that the attribute is set to (<c>p:to</c>), or <see langword="null"/> when the element is absent.</summary>
    public AnimVariant? ToValue
    {
        get => _toValue;
        set => ModelProperty.Set(this, ref _toValue, value);
    }

    /// <inheritdoc/>
    internal override TimeValue? DefaultDuration => TimeValue.Zero;
}
