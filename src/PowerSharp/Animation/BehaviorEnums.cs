// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

// The enumerations of the common behavior data (p:cBhvr, spec 20 section 3.5, FR-ANI-060, SR-ANI-060). Each one mirrors an ST_* simple
// type and ends with Unknown, which stands for a token the schema does not define; the token itself is kept by the property that
// holds the value (BehaviorNode.AdditiveToken and its siblings, IR-ANI-005, spec 01 section 6.2). The properties that hold them are
// nullable, where null means that the attribute is absent.

/// <summary>
/// How the value of a behavior combines with the value that the behaviors below it produce (<c>p:cBhvr@additive</c>,
/// <c>ST_TLBehaviorAdditiveType</c>, spec 20 section 3.5, FR-ANI-060, SR-ANI-060, FR-ANI-416).
/// </summary>
public enum BehaviorAdditive
{
    /// <summary>The value is added to the declared, unanimated value of the attribute (<c>base</c>).</summary>
    Base,

    /// <summary>The value is added to the value of the behaviors below (<c>sum</c>).</summary>
    Sum,

    /// <summary>The value replaces the value below (<c>repl</c>).</summary>
    Replace,

    /// <summary>The value is multiplied with the value below (<c>mult</c>).</summary>
    Multiply,

    /// <summary>The behavior does not combine with the value below, which it replaces (<c>none</c>).</summary>
    None,

    /// <summary>A token that the schema does not define; <see cref="BehaviorNode.AdditiveToken"/> keeps it.</summary>
    Unknown,
}

/// <summary>
/// Whether the end value of an earlier repetition is added to the value of the next one (<c>p:cBhvr@accumulate</c>,
/// <c>ST_TLBehaviorAccumulateType</c>, spec 20 section 3.5, FR-ANI-060, SR-ANI-060, FR-ANI-416).
/// </summary>
public enum BehaviorAccumulate
{
    /// <summary>Every repetition starts again from its own start value (<c>none</c>).</summary>
    None,

    /// <summary>Every repetition adds the end value of the earlier ones (<c>always</c>).</summary>
    Always,

    /// <summary>A token that the schema does not define; <see cref="BehaviorNode.AccumulateToken"/> keeps it.</summary>
    Unknown,
}

/// <summary>
/// What a transformation behavior transforms (<c>p:cBhvr@xfrmType</c>, <c>ST_TLBehaviorTransformType</c>, spec 20 section 3.5,
/// FR-ANI-060, SR-ANI-060).
/// </summary>
public enum BehaviorTransformType
{
    /// <summary>The transformation applies to the point that is animated (<c>pt</c>).</summary>
    Point,

    /// <summary>The transformation applies to the image of the target (<c>img</c>).</summary>
    Image,

    /// <summary>A token that the schema does not define; <see cref="BehaviorNode.TransformTypeToken"/> keeps it.</summary>
    Unknown,
}

/// <summary>
/// Which values the animation overrides when the target also has a style (<c>p:cBhvr@override</c>,
/// <c>ST_TLOverride</c>, spec 20 section 3.5, FR-ANI-060, SR-ANI-060).
/// </summary>
public enum BehaviorOverride
{
    /// <summary>The behavior overrides the value of the target itself (<c>normal</c>).</summary>
    Normal,

    /// <summary>The behavior overrides the values of the child style of the target (<c>childStyle</c>).</summary>
    ChildStyle,

    /// <summary>A token that the schema does not define; <see cref="BehaviorNode.OverrideToken"/> keeps it.</summary>
    Unknown,
}

/// <summary>The token tables of the enumerations of the common behavior data (SR-ANI-060).</summary>
internal static class BehaviorTokens
{
    /// <summary>The tokens of <see cref="BehaviorAdditive"/> (<c>ST_TLBehaviorAdditiveType</c>).</summary>
    internal static readonly TimingTokenTable<BehaviorAdditive> Additives =
        new(["base", "sum", "repl", "mult", "none"]);

    /// <summary>The tokens of <see cref="BehaviorAccumulate"/> (<c>ST_TLBehaviorAccumulateType</c>).</summary>
    internal static readonly TimingTokenTable<BehaviorAccumulate> Accumulates =
        new(["none", "always"]);

    /// <summary>The tokens of <see cref="BehaviorTransformType"/> (<c>ST_TLBehaviorTransformType</c>).</summary>
    internal static readonly TimingTokenTable<BehaviorTransformType> TransformTypes =
        new(["pt", "img"]);

    /// <summary>The tokens of <see cref="BehaviorOverride"/> (<c>ST_TLOverride</c>).</summary>
    internal static readonly TimingTokenTable<BehaviorOverride> Overrides =
        new(["normal", "childStyle"]);
}
