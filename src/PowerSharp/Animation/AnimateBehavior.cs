// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;

namespace PowerSharp.Animation;

/// <summary>
/// How an animate behavior moves between its values (<c>p:anim@calcmode</c>, <c>ST_TLAnimateBehaviorCalcMode</c>, spec 20 section
/// 3.5, FR-ANI-062, SR-ANI-062, FR-ANI-413).
/// </summary>
public enum AnimateCalcMode
{
    /// <summary>The value holds each keyframe value until the next key time (<c>discrete</c>).</summary>
    Discrete,

    /// <summary>The value changes linearly between keyframe values (<c>lin</c>).</summary>
    Linear,

    /// <summary>The value is the result of the formula of the keyframe (<c>fmla</c>).</summary>
    Formula,

    /// <summary>A token that the schema does not define; <see cref="AnimateBehavior.CalcModeToken"/> keeps it.</summary>
    Unknown,
}

/// <summary>
/// The kind of the values of an animate behavior (<c>p:anim@valueType</c>, <c>ST_TLAnimateBehaviorValueType</c>, spec 20 section 3.5,
/// FR-ANI-062, SR-ANI-062, FR-ANI-414).
/// </summary>
public enum AnimateValueType
{
    /// <summary>The values are strings, which change in discrete steps (<c>str</c>).</summary>
    [SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "The member is named String by spec 20 section 4.4 (FR-ANI-062); it is the string value type of a behavior, next to Number and Color.")]
    String,

    /// <summary>The values are numbers, which interpolate (<c>num</c>).</summary>
    Number,

    /// <summary>The values are colors, which interpolate in the color space of the behavior (<c>clr</c>).</summary>
    Color,

    /// <summary>A token that the schema does not define; <see cref="AnimateBehavior.ValueTypeToken"/> keeps it.</summary>
    Unknown,
}

/// <summary>The token tables of the enumerations of the animate behavior (SR-ANI-062).</summary>
internal static class AnimateTokens
{
    /// <summary>The tokens of <see cref="AnimateCalcMode"/> (<c>ST_TLAnimateBehaviorCalcMode</c>).</summary>
    internal static readonly TimingTokenTable<AnimateCalcMode> CalcModes =
        new(["discrete", "lin", "fmla"]);

    /// <summary>The tokens of <see cref="AnimateValueType"/> (<c>ST_TLAnimateBehaviorValueType</c>).</summary>
    internal static readonly TimingTokenTable<AnimateValueType> ValueTypes =
        new(["str", "num", "clr"]);
}

/// <summary>
/// A behavior that animates an attribute from one value to another or through keyframes (<c>p:anim</c>, spec 20 section 3.5,
/// FR-ANI-062, SR-ANI-062): it moves the position, size, opacity, visibility and the other numeric, string and color attributes that
/// <see cref="BehaviorNode.AttributeNames"/> names.
/// </summary>
/// <remarks>
/// <para>
/// The values are declared values (spec 01 section 6.2): <see langword="null"/> means that the attribute is absent and is not written.
/// <see cref="FromValue"/>, <see cref="ToValue"/> and <see cref="ByValue"/> are the raw text of the attributes <c>from</c>, <c>to</c>
/// and <c>by</c> of <c>p:anim</c>; a numeric value is a formula (spec 20 section 6.6) that the engine evaluates, so the text is kept
/// as the file has it. They are separate from <see cref="BehaviorNode.From"/>, <see cref="BehaviorNode.To"/> and
/// <see cref="BehaviorNode.By"/>, the rarely used attributes of <c>p:cBhvr</c>, and hide nothing.
/// </para>
/// <para>
/// The enumerations (<see cref="CalcMode"/> and <see cref="ValueType"/>) end with <c>Unknown</c>, for a token that the schema does not
/// define; the token itself is available from the property with the suffix <c>Token</c>. An unknown value only comes from a file:
/// assigning <c>Unknown</c> throws, except when it is already the value.
/// </para>
/// </remarks>
public sealed class AnimateBehavior : BehaviorNode
{
    private string? _byValue;
    private string? _fromValue;
    private string? _toValue;
    private string? _calcMode;
    private string? _valueType;

    // Allocated on first use: most animate behaviors are plain from/to behaviors without keyframes.
    // It is an array instead of a list while the node still has the keyframes that a file gave it.
    private object? _keyframes;

    /// <summary>Initializes a detached animate behavior without declared attributes and without keyframes.</summary>
    public AnimateBehavior()
    {
    }

    /// <summary>Gets or sets the raw offset of the animation (<c>p:anim@by</c>), or <see langword="null"/> when the attribute is absent.</summary>
    public string? ByValue
    {
        get => _byValue;
        set => ModelProperty.Set(this, ref _byValue, value);
    }

    /// <summary>Gets or sets the raw start value of the animation (<c>p:anim@from</c>), or <see langword="null"/> when the attribute is absent.</summary>
    public string? FromValue
    {
        get => _fromValue;
        set => ModelProperty.Set(this, ref _fromValue, value);
    }

    /// <summary>Gets or sets the raw end value of the animation (<c>p:anim@to</c>), or <see langword="null"/> when the attribute is absent.</summary>
    public string? ToValue
    {
        get => _toValue;
        set => ModelProperty.Set(this, ref _toValue, value);
    }

    /// <summary>
    /// Gets or sets how the value moves between the values (<c>calcmode</c>), or <see langword="null"/> when the attribute is absent. A
    /// token that the schema does not define is <see cref="AnimateCalcMode.Unknown"/> and <see cref="CalcModeToken"/> keeps it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="AnimateCalcMode"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="AnimateCalcMode.Unknown"/> and the behavior does not have an unknown value.</exception>
    public AnimateCalcMode? CalcMode
    {
        get => AnimateTokens.CalcModes.ValueOf(_calcMode);
        set => SetEnum(ref _calcMode, AnimateTokens.CalcModes, value);
    }

    /// <summary>Gets the <c>calcmode</c> token that is written: the schema token or the raw token of an unknown value; <see langword="null"/> when absent.</summary>
    public string? CalcModeToken => _calcMode;

    /// <summary>
    /// Gets or sets the kind of the values (<c>valueType</c>), or <see langword="null"/> when the attribute is absent. A token that
    /// the schema does not define is <see cref="AnimateValueType.Unknown"/> and <see cref="ValueTypeToken"/> keeps it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="AnimateValueType"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="AnimateValueType.Unknown"/> and the behavior does not have an unknown value.</exception>
    public AnimateValueType? ValueType
    {
        get => AnimateTokens.ValueTypes.ValueOf(_valueType);
        set => SetEnum(ref _valueType, AnimateTokens.ValueTypes, value);
    }

    /// <summary>Gets the <c>valueType</c> token that is written: the schema token or the raw token of an unknown value; <see langword="null"/> when absent.</summary>
    public string? ValueTypeToken => _valueType;

    /// <summary>
    /// Gets the ordered keyframes of the animation (<c>p:tavLst</c>, FR-ANI-063). The list is never <see langword="null"/>; a behavior
    /// that has no keyframes has an empty list, which is not written.
    /// </summary>
    public KeyframeList Keyframes
    {
        get
        {
            object? existing = Volatile.Read(ref _keyframes);
            if (existing is KeyframeList list)
            {
                return list;
            }

            var created = new KeyframeList(existing as AnimationKeyframe[] ?? []);
            created.AttachTo(this);
            return Interlocked.CompareExchange(ref _keyframes, created, existing) as KeyframeList ?? created;
        }
    }

    /// <summary>Sets the keyframes of a node that a file reader makes.</summary>
    /// <param name="keyframes">The keyframes, whose times are in order. The node keeps the array.</param>
    internal void SetReadKeyframes(AnimationKeyframe[] keyframes)
    {
        _keyframes = keyframes;
    }

    /// <summary>Sets the calculation mode from the <c>calcmode</c> attribute of a file; any token that is not in the schema is kept as <see cref="AnimateCalcMode.Unknown"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal void SetCalcModeFromToken(string token)
    {
        SetEnumFromToken(ref _calcMode, AnimateTokens.CalcModes, token);
    }

    /// <summary>Sets the value type from the <c>valueType</c> attribute of a file; any token that is not in the schema is kept as <see cref="AnimateValueType.Unknown"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal void SetValueTypeFromToken(string token)
    {
        SetEnumFromToken(ref _valueType, AnimateTokens.ValueTypes, token);
    }
}
