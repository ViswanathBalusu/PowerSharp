// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;

namespace PowerSharp.Animation;

/// <summary>
/// The tokens of one enumeration of the common time node: the schema tokens in the order of the members of the enumeration, and
/// the <c>Unknown</c> member that follows them and has no token of its own (IR-ANI-005). Token comparison is ordinal and
/// case-sensitive, like every XSD enumeration.
/// </summary>
/// <typeparam name="TEnum">An enumeration with the default <see cref="int"/> underlying type whose last member is <c>Unknown</c>.</typeparam>
internal sealed class TimingTokenTable<TEnum>
    where TEnum : unmanaged, Enum
{
    private readonly string[] _tokens;

    /// <summary>Initializes the table.</summary>
    /// <param name="tokens">The schema tokens, indexed by the value of the member they stand for.</param>
    internal TimingTokenTable(string[] tokens)
    {
        _tokens = tokens;
    }

    /// <summary>Gets the <c>Unknown</c> member.</summary>
    internal TEnum Unknown => FromIndex(_tokens.Length);

    /// <summary>Returns whether <paramref name="value"/> is a member that has a schema token.</summary>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> for every member except <c>Unknown</c> and values that are not members.</returns>
    internal bool IsKnown(TEnum value)
    {
        return (uint)ToIndex(value) < (uint)_tokens.Length;
    }

    /// <summary>Returns whether <paramref name="value"/> is the <c>Unknown</c> member.</summary>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when the value is <c>Unknown</c>.</returns>
    internal bool IsUnknown(TEnum value)
    {
        return ToIndex(value) == _tokens.Length;
    }

    /// <summary>Gets the schema token of a known member.</summary>
    /// <param name="value">A member other than <c>Unknown</c>.</param>
    /// <returns>The token.</returns>
    internal string ToToken(TEnum value)
    {
        return _tokens[ToIndex(value)];
    }

    /// <summary>Maps a token to its member; every other spelling is <c>Unknown</c>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <returns>The member.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal TEnum Parse(string token)
    {
        int index = ModelProperty.IndexOfToken(_tokens, token);
        return FromIndex(index < 0 ? _tokens.Length : index);
    }

    private static int ToIndex(TEnum value)
    {
        return Unsafe.As<TEnum, int>(ref value);
    }

    private static TEnum FromIndex(int index)
    {
        return Unsafe.As<int, TEnum>(ref index);
    }
}

/// <summary>
/// The declared value of an enumeration property of the common time node, with the raw token when the value is <c>Unknown</c>.
/// The property stores a slot, or <see langword="null"/> when the attribute is absent, so that the member and its token change in
/// one mutation.
/// </summary>
/// <typeparam name="TEnum">The enumeration.</typeparam>
/// <param name="Value">The member, which is <c>Unknown</c> exactly when <paramref name="RawToken"/> is not <see langword="null"/>.</param>
/// <param name="RawToken">The token of an unknown value, or <see langword="null"/> for a schema member.</param>
internal readonly record struct TimingEnumSlot<TEnum>(TEnum Value, string? RawToken)
    where TEnum : unmanaged, Enum;

/// <summary>The token tables of the enumerations of the common time node (SR-ANI-012, SR-ANI-015, SR-ANI-017).</summary>
internal static class TimingTokens
{
    /// <summary>The tokens of <see cref="EffectClass"/> (<c>ST_TLTimeNodePresetClassType</c>).</summary>
    internal static readonly TimingTokenTable<EffectClass> EffectClasses =
        new(["entr", "exit", "emph", "path", "verb", "mediacall"]);

    /// <summary>The tokens of <see cref="TimeNodeRestart"/> (<c>ST_TLTimeNodeRestartType</c>).</summary>
    internal static readonly TimingTokenTable<TimeNodeRestart> Restarts =
        new(["always", "whenNotActive", "never"]);

    /// <summary>The tokens of <see cref="TimeNodeFill"/> (<c>ST_TLTimeNodeFillType</c>).</summary>
    internal static readonly TimingTokenTable<TimeNodeFill> Fills =
        new(["remove", "freeze", "hold", "transition"]);

    /// <summary>The tokens of <see cref="TimeNodeSync"/> (<c>ST_TLTimeNodeSyncType</c>).</summary>
    internal static readonly TimingTokenTable<TimeNodeSync> Syncs =
        new(["canSlip", "locked"]);

    /// <summary>The tokens of <see cref="MasterRelation"/> (<c>ST_TLTimeNodeMasterRelation</c>).</summary>
    internal static readonly TimingTokenTable<MasterRelation> MasterRelations =
        new(["sameClick", "lastClick", "nextClick"]);

    /// <summary>The tokens of <see cref="TimeNodeType"/> (<c>ST_TLTimeNodeType</c>).</summary>
    internal static readonly TimingTokenTable<TimeNodeType> NodeTypes =
        new(["clickEffect", "withEffect", "afterEffect", "mainSeq", "interactiveSeq", "clickPar", "withGroup", "afterGroup", "tmRoot"]);
}
