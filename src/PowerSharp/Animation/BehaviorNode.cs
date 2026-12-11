// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;

namespace PowerSharp.Animation;

/// <summary>
/// The base of the behavior nodes (<c>p:anim</c>, <c>p:animClr</c>, <c>p:animEffect</c>, <c>p:animMotion</c>, <c>p:animRot</c>,
/// <c>p:animScale</c>, <c>p:set</c> and <c>p:cmd</c>, spec 20 section 3.5, FR-ANI-060): the common behavior data of <c>p:cBhvr</c>,
/// which every behavior carries. A behavior is a leaf of the timing tree; its own timing is its <see cref="TimeNode.Timing"/>, the
/// <c>p:cTn</c> inside <c>p:cBhvr</c>.
/// </summary>
/// <remarks>
/// <para>
/// The attributes are declared values (spec 01 section 6.2, FR-ANI-031, SR-ANI-060): <see langword="null"/> means that the attribute
/// is absent and is not written. <see cref="From"/>, <see cref="To"/> and <see cref="By"/> are the raw text of the rarely used
/// <c>p:cBhvr</c> attributes of the same names, kept as the file has them; the typed values of each behavior are members of the
/// behavior kinds.
/// </para>
/// <para>
/// The enumerations (<see cref="Additive"/>, <see cref="Accumulate"/>, <see cref="TransformType"/> and <see cref="Override"/>) end
/// with <c>Unknown</c>, for a token that the schema does not define. The token of such a value, and the schema token of any other, is
/// available from the property with the suffix <c>Token</c>. An unknown value only comes from a file: assigning <c>Unknown</c>
/// throws, except when it is already the value.
/// </para>
/// <para>
/// A behavior without a <see cref="Target"/> animates the target of the effect that contains it (FR-ANI-074).
/// </para>
/// </remarks>
[ModelHierarchy]
public abstract class BehaviorNode : TimeNode
{
    private TimingEnumSlot<BehaviorAdditive>? _additive;
    private TimingEnumSlot<BehaviorAccumulate>? _accumulate;
    private TimingEnumSlot<BehaviorTransformType>? _transformType;
    private string? _from;
    private string? _to;
    private string? _by;
    private string? _runtimeContext;
    private TimingEnumSlot<BehaviorOverride>? _override;
    private AnimationTarget? _target;

    // Allocated on first use: most behaviors are read once and never get a name added.
    private AttributeNameList? _attributeNames;

    /// <summary>Initializes a detached behavior without declared attributes. Only the behavior kinds of this library derive from this class.</summary>
    internal BehaviorNode()
        : base(isContainer: false)
    {
    }

    /// <summary>
    /// Gets or sets how the value of the behavior combines with the values below it (<c>additive</c>), or <see langword="null"/> when
    /// the attribute is absent. A token that the schema does not define is <see cref="BehaviorAdditive.Unknown"/> and
    /// <see cref="AdditiveToken"/> keeps it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="BehaviorAdditive"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="BehaviorAdditive.Unknown"/> and the behavior does not have an unknown value.</exception>
    public BehaviorAdditive? Additive
    {
        get => _additive?.Value;
        set => SetEnum(ref _additive, BehaviorTokens.Additives, value);
    }

    /// <summary>Gets the <c>additive</c> token that is written: the schema token or the raw token of an unknown value; <see langword="null"/> when absent.</summary>
    public string? AdditiveToken => TokenOf(_additive, BehaviorTokens.Additives);

    /// <summary>
    /// Gets or sets whether the end value of an earlier repetition is added to the next one (<c>accumulate</c>), or
    /// <see langword="null"/> when the attribute is absent.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="BehaviorAccumulate"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="BehaviorAccumulate.Unknown"/> and the behavior does not have an unknown value.</exception>
    public BehaviorAccumulate? Accumulate
    {
        get => _accumulate?.Value;
        set => SetEnum(ref _accumulate, BehaviorTokens.Accumulates, value);
    }

    /// <summary>Gets the <c>accumulate</c> token that is written: the schema token or the raw token of an unknown value; <see langword="null"/> when absent.</summary>
    public string? AccumulateToken => TokenOf(_accumulate, BehaviorTokens.Accumulates);

    /// <summary>
    /// Gets or sets what a transformation behavior transforms (<c>xfrmType</c>), or <see langword="null"/> when the attribute is
    /// absent.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="BehaviorTransformType"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="BehaviorTransformType.Unknown"/> and the behavior does not have an unknown value.</exception>
    public BehaviorTransformType? TransformType
    {
        get => _transformType?.Value;
        set => SetEnum(ref _transformType, BehaviorTokens.TransformTypes, value);
    }

    /// <summary>Gets the <c>xfrmType</c> token that is written: the schema token or the raw token of an unknown value; <see langword="null"/> when absent.</summary>
    public string? TransformTypeToken => TokenOf(_transformType, BehaviorTokens.TransformTypes);

    /// <summary>Gets or sets the raw start value of the behavior (<c>p:cBhvr@from</c>), kept as the file has it; <see langword="null"/> when the attribute is absent.</summary>
    public string? From
    {
        get => _from;
        set => ModelProperty.Set(this, ref _from, value);
    }

    /// <summary>Gets or sets the raw end value of the behavior (<c>p:cBhvr@to</c>), kept as the file has it; <see langword="null"/> when the attribute is absent.</summary>
    public string? To
    {
        get => _to;
        set => ModelProperty.Set(this, ref _to, value);
    }

    /// <summary>Gets or sets the raw offset of the behavior (<c>p:cBhvr@by</c>), kept as the file has it; <see langword="null"/> when the attribute is absent.</summary>
    public string? By
    {
        get => _by;
        set => ModelProperty.Set(this, ref _by, value);
    }

    /// <summary>
    /// Gets or sets the runtime context of the behavior (<c>rctx</c>), which names the application whose runtime evaluates it, for
    /// example <c>PPT</c>; <see langword="null"/> when the attribute is absent.
    /// </summary>
    public string? RuntimeContext
    {
        get => _runtimeContext;
        set => ModelProperty.Set(this, ref _runtimeContext, value);
    }

    /// <summary>
    /// Gets or sets which values the behavior overrides (<c>override</c>), or <see langword="null"/> when the attribute is absent.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="BehaviorOverride"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="BehaviorOverride.Unknown"/> and the behavior does not have an unknown value.</exception>
    public BehaviorOverride? Override
    {
        get => _override?.Value;
        set => SetEnum(ref _override, BehaviorTokens.Overrides, value);
    }

    /// <summary>Gets the <c>override</c> token that is written: the schema token or the raw token of an unknown value; <see langword="null"/> when absent.</summary>
    public string? OverrideToken => TokenOf(_override, BehaviorTokens.Overrides);

    /// <summary>
    /// Gets or sets what the behavior animates (<c>p:tgtEl</c>), or <see langword="null"/> when the behavior animates the target of
    /// the effect that contains it (FR-ANI-074).
    /// </summary>
    public AnimationTarget? Target
    {
        get => _target;
        set => ModelProperty.Set(this, ref _target, value);
    }

    /// <summary>
    /// Returns what the behavior animates for evaluation (FR-ANI-074): its own <see cref="Target"/> when it declares one, and else the
    /// target of the nearest ancestor effect, which is the first explicit target of a behavior of that effect, in document order; with
    /// no effect among the ancestors, of the first behavior of the container that holds this one. Reading does not change the
    /// behavior, so the file keeps the absent target.
    /// </summary>
    /// <returns>The target, or <see langword="null"/> when neither the behavior nor an effect above it has one.</returns>
    public AnimationTarget? GetEffectiveTarget()
    {
        if (_target is { } own)
        {
            return own;
        }

        return Parent is TimeNode container ? BehaviorTargets.Resolve(container) : null;
    }

    /// <summary>
    /// Gets the names of the attributes that the behavior animates (<c>p:attrNameLst</c>), in order. The list is never
    /// <see langword="null"/>; a behavior that has no names has an empty list, which is not written.
    /// </summary>
    public AttributeNameList AttributeNames
    {
        get
        {
            AttributeNameList? existing = Volatile.Read(ref _attributeNames);
            if (existing is not null)
            {
                return existing;
            }

            var created = new AttributeNameList();
            created.AttachTo(this);
            return Interlocked.CompareExchange(ref _attributeNames, created, null) ?? created;
        }
    }

    /// <summary>Sets the additive mode from the <c>additive</c> attribute of a file; any token that is not in the schema is kept as <see cref="BehaviorAdditive.Unknown"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal void SetAdditiveFromToken(string token)
    {
        SetEnumFromToken(ref _additive, BehaviorTokens.Additives, token);
    }

    /// <summary>Sets the accumulate mode from the <c>accumulate</c> attribute of a file; any token that is not in the schema is kept as <see cref="BehaviorAccumulate.Unknown"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal void SetAccumulateFromToken(string token)
    {
        SetEnumFromToken(ref _accumulate, BehaviorTokens.Accumulates, token);
    }

    /// <summary>Sets the transform type from the <c>xfrmType</c> attribute of a file; any token that is not in the schema is kept as <see cref="BehaviorTransformType.Unknown"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal void SetTransformTypeFromToken(string token)
    {
        SetEnumFromToken(ref _transformType, BehaviorTokens.TransformTypes, token);
    }

    /// <summary>Sets the override from the <c>override</c> attribute of a file; any token that is not in the schema is kept as <see cref="BehaviorOverride.Unknown"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal void SetOverrideFromToken(string token)
    {
        SetEnumFromToken(ref _override, BehaviorTokens.Overrides, token);
    }

    // The enumeration helpers are shared with the behavior kinds, whose own enumerations (calculation mode, filter transition, ...)
    // follow the same rules as the common behavior data above.
    private protected static string? TokenOf<TEnum>(TimingEnumSlot<TEnum>? slot, TimingTokenTable<TEnum> table)
        where TEnum : unmanaged, Enum
    {
        return slot is { } declared ? declared.RawToken ?? table.ToToken(declared.Value) : null;
    }

    private protected void SetEnum<TEnum>(ref TimingEnumSlot<TEnum>? field, TimingTokenTable<TEnum> table, TEnum? value)
        where TEnum : unmanaged, Enum
    {
        TimingEnumSlot<TEnum>? slot;
        if (value is not { } member)
        {
            slot = null;
        }
        else if (table.IsKnown(member))
        {
            slot = new TimingEnumSlot<TEnum>(member, null);
        }
        else if (table.IsUnknown(member))
        {
            if (field is { RawToken: not null })
            {
                return;
            }

            throw new ArgumentException(
                "The Unknown member cannot be assigned: it only arises from a token that is not in the schema, which a file reader sets.",
                nameof(value));
        }
        else
        {
            throw new ArgumentOutOfRangeException(nameof(value), member, "The value is not a member of " + typeof(TEnum).Name + ".");
        }

        ModelProperty.Set(this, ref field, slot);
    }

    private protected void SetEnumFromToken<TEnum>(ref TimingEnumSlot<TEnum>? field, TimingTokenTable<TEnum> table, string token)
        where TEnum : unmanaged, Enum
    {
        TEnum member = table.Parse(token);
        TimingEnumSlot<TEnum> slot = table.IsKnown(member) ? new TimingEnumSlot<TEnum>(member, null) : new TimingEnumSlot<TEnum>(member, token);
        ModelProperty.Set(this, ref field, (TimingEnumSlot<TEnum>?)slot);
    }
}
