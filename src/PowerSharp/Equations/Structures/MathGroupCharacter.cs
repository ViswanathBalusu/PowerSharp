// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Equations;

/// <summary>
/// A grouping character, such as a brace, drawn above or below a base (<c>m:groupChr</c>, <c>CT_GroupChr</c> of ECMA-376-1 section
/// 22.1.2; spec 19 section 3.3, FR-MTH-028, SR-MTH-028).
/// </summary>
/// <remarks>
/// <para>
/// The structure has the argument <see cref="Base"/>. Every property is declared or <see langword="null"/>; the <c>Effective</c>
/// properties report the defaults: the character U+23DF, the position <see cref="MathVerticalPosition.Bottom"/> and the vertical
/// justification <see cref="MathVerticalPosition.Top"/>.
/// </para>
/// </remarks>
public sealed class MathGroupCharacter : MathNode
{
    /// <summary>The character of an <c>m:groupChr</c> without <c>m:chr</c>: BOTTOM CURLY BRACKET, U+23DF (SR-MTH-028).</summary>
    internal const string DefaultCharacter = "\u23DF";

    /// <summary>The position of an <c>m:groupChr</c> without <c>m:pos</c>: below the base (SR-MTH-028).</summary>
    internal const MathVerticalPosition DefaultPosition = MathVerticalPosition.Bottom;

    /// <summary>The vertical justification of an <c>m:groupChr</c> without <c>m:vertJc</c> (SR-MTH-028).</summary>
    internal const MathVerticalPosition DefaultVerticalJustification = MathVerticalPosition.Top;

    private string? _character;
    private MathEnumSlot<MathVerticalPosition>? _position;
    private MathEnumSlot<MathVerticalPosition>? _verticalJustification;

    /// <summary>Initializes a detached group character with an empty base that declares no property.</summary>
    public MathGroupCharacter()
    {
        Base = CreateArgument();
    }

    /// <summary>
    /// Gets or sets the declared grouping character (<c>m:groupChrPr/m:chr</c>): one Unicode code point; the empty string declares
    /// no character at all. <see langword="null"/> declares nothing.
    /// </summary>
    /// <exception cref="ArgumentException">The value has more than one code point or is not valid XML 1.0 text; nothing changes.</exception>
    public string? Character
    {
        get => _character;
        set
        {
            MathProperties.ThrowIfInvalidCharacter(value, nameof(value));
            _ = ModelProperty.Set(this, ref _character, value);
        }
    }

    /// <summary>
    /// Gets or sets the declared side of the base on which the character is drawn (<c>m:pos</c>), or <see langword="null"/>. A value
    /// that a file holds and the schema does not define reads as <see cref="MathVerticalPosition.Unknown"/> and is written back as it was read.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="MathVerticalPosition"/>; nothing changes.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="MathVerticalPosition.Unknown"/> and the property holds no unknown token; nothing changes.</exception>
    public MathVerticalPosition? Position
    {
        get => _position?.Value;
        set => MathProperties.SetEnum(this, MathTokens.VerticalPositions, ref _position, value, nameof(value));
    }

    /// <summary>
    /// Gets or sets the declared vertical justification of the base against the character (<c>m:vertJc</c>), or
    /// <see langword="null"/>. A value that a file holds and the schema does not define reads as
    /// <see cref="MathVerticalPosition.Unknown"/> and is written back as it was read.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="MathVerticalPosition"/>; nothing changes.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="MathVerticalPosition.Unknown"/> and the property holds no unknown token; nothing changes.</exception>
    public MathVerticalPosition? VerticalJustification
    {
        get => _verticalJustification?.Value;
        set => MathProperties.SetEnum(this, MathTokens.VerticalPositions, ref _verticalJustification, value, nameof(value));
    }

    /// <summary>Gets <see cref="Character"/> when declared, otherwise the default U+23DF.</summary>
    public string EffectiveCharacter => _character ?? DefaultCharacter;

    /// <summary>Gets <see cref="Position"/> when declared with a schema member, otherwise the default <see cref="MathVerticalPosition.Bottom"/>.</summary>
    public MathVerticalPosition EffectivePosition => MathProperties.Resolve(MathTokens.VerticalPositions, _position, DefaultPosition);

    /// <summary>Gets <see cref="VerticalJustification"/> when declared with a schema member, otherwise the default <see cref="MathVerticalPosition.Top"/>.</summary>
    public MathVerticalPosition EffectiveVerticalJustification => MathProperties.Resolve(MathTokens.VerticalPositions, _verticalJustification, DefaultVerticalJustification);

    /// <summary>Gets the argument the character groups (<c>m:e</c>).</summary>
    public MathArgument Base { get; }

    /// <summary>Gets the attribute value of <see cref="Position"/> for writers: the raw token of an unknown value, or <see langword="null"/> when none is declared.</summary>
    internal string? PositionToken => MathProperties.ToToken(MathTokens.VerticalPositions, _position);

    /// <summary>Gets the attribute value of <see cref="VerticalJustification"/> for writers: the raw token of an unknown value, or <see langword="null"/> when none is declared.</summary>
    internal string? VerticalJustificationToken => MathProperties.ToToken(MathTokens.VerticalPositions, _verticalJustification);

    /// <inheritdoc/>
    internal override void CollectArguments(List<MathArgument> arguments)
    {
        arguments.Add(Base);
    }

    /// <summary>Creates a detached deep copy: the declared values, the base, the control properties and the preserved content (FR-MTH-009).</summary>
    /// <returns>The copy, which has no owner.</returns>
    public override MathGroupCharacter Clone()
    {
        var copy = new MathGroupCharacter
        {
            _character = _character,
            _position = _position,
            _verticalJustification = _verticalJustification,
        };
        copy.Base.CopyFrom(Base);
        CopyCommonTo(copy);
        return copy;
    }

    /// <summary>Sets <see cref="Position"/> from the <c>m:val</c> attribute of a file; a token that the schema does not define is kept as <c>Unknown</c>. For readers.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetPositionFromToken(string token)
    {
        MathProperties.SetEnumFromToken(this, MathTokens.VerticalPositions, ref _position, token, nameof(token));
    }

    /// <summary>Sets <see cref="VerticalJustification"/> from the <c>m:val</c> attribute of a file; a token that the schema does not define is kept as <c>Unknown</c>. For readers.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetVerticalJustificationFromToken(string token)
    {
        MathProperties.SetEnumFromToken(this, MathTokens.VerticalPositions, ref _verticalJustification, token, nameof(token));
    }
}
