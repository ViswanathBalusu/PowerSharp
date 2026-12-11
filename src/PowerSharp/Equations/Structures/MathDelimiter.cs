// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;

namespace PowerSharp.Equations;

/// <summary>
/// Delimiters around one or more arguments, such as parentheses, brackets or an absolute value (<c>m:d</c>, <c>CT_D</c> of
/// ECMA-376-1 section 22.1.2; spec 19 section 3.3, FR-MTH-024, SR-MTH-024).
/// </summary>
/// <remarks>
/// <para>
/// The structure always has at least one argument (FR-MTH-073): a new delimiter has one, <see cref="AddArgument"/> adds more and
/// <see cref="RemoveArgumentAt(int)"/> refuses to remove the last. The separator character stands between the arguments.
/// </para>
/// <para>
/// The begin, separator and end characters are each declared, <see langword="null"/> or the empty string, which declares that
/// there is no character. <see cref="EffectiveBeginCharacter"/>, <see cref="EffectiveSeparatorCharacter"/> and
/// <see cref="EffectiveEndCharacter"/> report the defaults <c>(</c>, U+007C and <c>)</c> when nothing is declared, and
/// <see cref="EffectiveGrow"/> and <see cref="EffectiveShape"/> the defaults of the other properties. Every change records one
/// change and marks the text body layout-dirty (FR-MTH-010).
/// </para>
/// </remarks>
public sealed class MathDelimiter : MathNode
{
    /// <summary>The begin character of an <c>m:d</c> without <c>m:begChr</c> (SR-MTH-024).</summary>
    internal const string DefaultBeginCharacter = "(";

    /// <summary>The separator character of an <c>m:d</c> without <c>m:sepChr</c>: U+007C VERTICAL LINE (SR-MTH-024).</summary>
    internal const string DefaultSeparatorCharacter = "|";

    /// <summary>The end character of an <c>m:d</c> without <c>m:endChr</c> (SR-MTH-024).</summary>
    internal const string DefaultEndCharacter = ")";

    /// <summary>The value of <see cref="Grow"/> of an <c>m:d</c> without <c>m:grow</c>: on (SR-MTH-024).</summary>
    internal const bool DefaultGrow = true;

    /// <summary>The shape of an <c>m:d</c> without <c>m:shp</c> (SR-MTH-024).</summary>
    internal const MathDelimiterShape DefaultShape = MathDelimiterShape.Centered;

    private readonly ArgumentList _arguments;
    private string? _beginCharacter;
    private string? _separatorCharacter;
    private string? _endCharacter;
    private bool? _grow;
    private MathEnumSlot<MathDelimiterShape>? _shape;

    /// <summary>Initializes a detached delimiter with one empty argument that declares no property.</summary>
    public MathDelimiter()
    {
        _arguments = new ArgumentList(this);
        _arguments.AttachLast(new MathArgument());
    }

    /// <summary>
    /// Gets or sets the declared opening character (<c>m:dPr/m:begChr</c>): one Unicode code point, or the empty string for none.
    /// <see langword="null"/> declares nothing.
    /// </summary>
    /// <exception cref="ArgumentException">The value has more than one code point or is not valid XML 1.0 text; nothing changes.</exception>
    public string? BeginCharacter
    {
        get => _beginCharacter;
        set
        {
            MathProperties.ThrowIfInvalidCharacter(value, nameof(value));
            _ = ModelProperty.Set(this, ref _beginCharacter, value);
        }
    }

    /// <summary>
    /// Gets or sets the declared separator character between the arguments (<c>m:sepChr</c>): one Unicode code point, or the empty
    /// string for none. <see langword="null"/> declares nothing.
    /// </summary>
    /// <exception cref="ArgumentException">The value has more than one code point or is not valid XML 1.0 text; nothing changes.</exception>
    public string? SeparatorCharacter
    {
        get => _separatorCharacter;
        set
        {
            MathProperties.ThrowIfInvalidCharacter(value, nameof(value));
            _ = ModelProperty.Set(this, ref _separatorCharacter, value);
        }
    }

    /// <summary>
    /// Gets or sets the declared closing character (<c>m:endChr</c>): one Unicode code point, or the empty string for none.
    /// <see langword="null"/> declares nothing.
    /// </summary>
    /// <exception cref="ArgumentException">The value has more than one code point or is not valid XML 1.0 text; nothing changes.</exception>
    public string? EndCharacter
    {
        get => _endCharacter;
        set
        {
            MathProperties.ThrowIfInvalidCharacter(value, nameof(value));
            _ = ModelProperty.Set(this, ref _endCharacter, value);
        }
    }

    /// <summary>Gets or sets the declared flag that makes the delimiters grow with their content (<c>m:grow</c>).</summary>
    public bool? Grow
    {
        get => _grow;
        set => ModelProperty.Set(this, ref _grow, value);
    }

    /// <summary>
    /// Gets or sets the declared shape of the delimiters (<c>m:shp</c>), or <see langword="null"/>. A value that a file holds and the
    /// schema does not define reads as <see cref="MathDelimiterShape.Unknown"/> and is written back as it was read.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="MathDelimiterShape"/>; nothing changes.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="MathDelimiterShape.Unknown"/> and the property holds no unknown token; nothing changes.</exception>
    public MathDelimiterShape? Shape
    {
        get => _shape?.Value;
        set => MathProperties.SetEnum(this, MathTokens.DelimiterShapes, ref _shape, value, nameof(value));
    }

    /// <summary>Gets <see cref="BeginCharacter"/> when declared (the empty string means none), otherwise <c>(</c>.</summary>
    public string EffectiveBeginCharacter => _beginCharacter ?? DefaultBeginCharacter;

    /// <summary>Gets <see cref="SeparatorCharacter"/> when declared (the empty string means none), otherwise U+007C.</summary>
    public string EffectiveSeparatorCharacter => _separatorCharacter ?? DefaultSeparatorCharacter;

    /// <summary>Gets <see cref="EndCharacter"/> when declared (the empty string means none), otherwise <c>)</c>.</summary>
    public string EffectiveEndCharacter => _endCharacter ?? DefaultEndCharacter;

    /// <summary>Gets <see cref="Grow"/> when declared, otherwise the default <see langword="true"/>.</summary>
    public bool EffectiveGrow => _grow ?? DefaultGrow;

    /// <summary>Gets <see cref="Shape"/> when declared with a schema member, otherwise the default <see cref="MathDelimiterShape.Centered"/>.</summary>
    public MathDelimiterShape EffectiveShape => MathProperties.Resolve(MathTokens.DelimiterShapes, _shape, DefaultShape);

    /// <summary>Gets the arguments in document order (<c>m:e</c>), one for each part between the separators. There is always at least one.</summary>
    public IReadOnlyList<MathArgument> Arguments => _arguments;

    /// <summary>Gets the attribute value of <see cref="Shape"/> for writers: the raw token of an unknown value, or <see langword="null"/> when none is declared.</summary>
    internal string? ShapeToken => MathProperties.ToToken(MathTokens.DelimiterShapes, _shape);

    /// <summary>Appends a new empty argument.</summary>
    /// <returns>The new argument, which the structure owns.</returns>
    public MathArgument AddArgument()
    {
        var argument = new MathArgument();
        TextBody.MarkLayoutDirty(this);
        _arguments.AttachLast(argument);
        return argument;
    }

    /// <summary>Removes the argument at <paramref name="index"/> with its nodes; the argument is detached and keeps its content.</summary>
    /// <param name="index">The position of the argument.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than the number of arguments.</exception>
    /// <exception cref="InvalidOperationException">The delimiter has only one argument, which it keeps (FR-MTH-073). Nothing changes.</exception>
    public void RemoveArgumentAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _arguments.Count);
        if (_arguments.Count == 1)
        {
            throw new InvalidOperationException("A delimiter keeps at least one argument; the last cannot be removed.");
        }

        TextBody.MarkLayoutDirty(this);
        _ = _arguments.DetachAt(index);
    }

    /// <inheritdoc/>
    internal override void CollectArguments(List<MathArgument> arguments)
    {
        arguments.AddRange(_arguments);
    }

    /// <summary>Creates a detached deep copy: the declared values, every argument, the control properties and the preserved content (FR-MTH-009).</summary>
    /// <returns>The copy, which has no owner.</returns>
    public override MathDelimiter Clone()
    {
        var copy = new MathDelimiter
        {
            _beginCharacter = _beginCharacter,
            _separatorCharacter = _separatorCharacter,
            _endCharacter = _endCharacter,
            _grow = _grow,
            _shape = _shape,
        };
        copy._arguments[0].CopyFrom(_arguments[0]);
        for (int i = 1; i < _arguments.Count; i++)
        {
            var argument = new MathArgument();
            argument.CopyFrom(_arguments[i]);
            copy._arguments.AttachLast(argument);
        }

        CopyCommonTo(copy);
        return copy;
    }

    /// <summary>Sets <see cref="Shape"/> from the <c>m:val</c> attribute of a file; a token that the schema does not define is kept as <c>Unknown</c>. For readers.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetShapeFromToken(string token)
    {
        MathProperties.SetEnumFromToken(this, MathTokens.DelimiterShapes, ref _shape, token, nameof(token));
    }

    // The arguments are the only collection of the delimiter, so the anchors of its preserved content count them from position 0.
    private sealed class ArgumentList : ModelCollection<MathArgument>
    {
        internal ArgumentList(MathDelimiter owner)
            : base(owner)
        {
        }
    }
}
