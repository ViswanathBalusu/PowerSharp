// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.AgentInterface;

/// <summary>
/// One step of an element ref after its scope (spec 38 section 4.1, production <c>step</c>): a step kind and its argument, for example
/// <c>shape:4</c>, <c>text</c>, <c>cell:r0c2</c>, <c>axis:secondaryValue</c> or <c>node:{5A2E...}</c>.
/// </summary>
/// <remarks>
/// <para>
/// The argument form depends on <see cref="Kind"/>: steps such as <c>shape</c>, <c>control</c> and <c>comment</c> take a file id
/// (<see cref="Id"/>); positional steps such as <c>para</c>, <c>series</c> and <c>effect</c> take a zero-based index (<see cref="Index"/>);
/// <c>cell</c> takes a row (<see cref="Index"/>) and a column (<see cref="Column"/>); <c>node</c>, <c>axis</c> and <c>errorBars</c> take a
/// key, an axis name or a direction (<see cref="Key"/>); the other steps take no argument. Numbers are written as decimal digits without
/// leading zeros.
/// </para>
/// <para>
/// A step is always valid: the factories check the argument against the grammar. <c>default(RefStep)</c> is <c>shape:0</c>.
/// <see cref="ToString"/> returns the canonical text of the step.
/// </para>
/// </remarks>
public readonly struct RefStep : IEquatable<RefStep>
{
    // The id, the index or the cell row; 0 for steps without a number.
    private readonly uint _value;

    private RefStep(RefStepKind kind, uint value, int column, string? key)
    {
        Kind = kind;
        _value = value;
        Column = column;
        Key = key;
    }

    /// <summary>Gets the text step, <c>text</c>.</summary>
    public static RefStep Text => new(RefStepKind.Text, 0, 0, null);

    /// <summary>Gets the kind of the step.</summary>
    public RefStepKind Kind { get; }

    /// <summary>Gets the name of the step in the ref text, for example <c>para</c> or <c>legendEntry</c>.</summary>
    public string Name => RefGrammar.NameOf(Kind);

    /// <summary>Gets the file id of a <c>shape</c>, <c>control</c> or <c>comment</c> step; 0 for other steps.</summary>
    public uint Id => RefGrammar.FormOf(Kind) == RefArgumentForm.Id ? _value : 0;

    /// <summary>Gets the zero-based index of a positional step, or the row of a <c>cell</c> step; 0 for other steps.</summary>
    public int Index => RefGrammar.FormOf(Kind) is RefArgumentForm.Index or RefArgumentForm.Cell ? (int)_value : 0;

    /// <summary>Gets the zero-based column of a <c>cell</c> step; 0 for other steps.</summary>
    public int Column { get; }

    /// <summary>
    /// Gets the key of a <c>node</c> step, the axis name of an <c>axis</c> step or the direction (<c>x</c> or <c>y</c>) of an
    /// <c>errorBars</c> step; <see langword="null"/> for other steps.
    /// </summary>
    public string? Key { get; }

    /// <summary>Creates a step that takes no argument, such as <c>text</c>, <c>chart</c> or <c>timing</c>.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The step.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined kind.</exception>
    /// <exception cref="ArgumentException"><paramref name="kind"/> takes an argument.</exception>
    public static RefStep Create(RefStepKind kind)
    {
        CheckForm(kind, RefArgumentForm.None, "takes an argument; use the factory for its argument");
        return new RefStep(kind, 0, 0, null);
    }

    /// <summary>Creates a step that takes a file id: <c>shape</c>, <c>control</c> or <c>comment</c>.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="id">The id.</param>
    /// <returns>The step.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined kind.</exception>
    /// <exception cref="ArgumentException"><paramref name="kind"/> does not take an id.</exception>
    public static RefStep WithId(RefStepKind kind, uint id)
    {
        CheckForm(kind, RefArgumentForm.Id, "does not take an id");
        return new RefStep(kind, id, 0, null);
    }

    /// <summary>Creates a positional step that takes a zero-based index, such as <c>para</c>, <c>series</c> or <c>effect</c>.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="index">The zero-based index.</param>
    /// <returns>The step.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="kind"/> is not a defined kind, or <paramref name="index"/> is negative.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="kind"/> does not take an index.</exception>
    public static RefStep WithIndex(RefStepKind kind, int index)
    {
        CheckForm(kind, RefArgumentForm.Index, "does not take an index");
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        return new RefStep(kind, (uint)index, 0, null);
    }

    /// <summary>Creates a <c>node</c>, <c>axis</c> or <c>errorBars</c> step.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="key">
    /// For <c>node</c>, a non-empty run of ASCII letters, digits, <c>-</c>, <c>{</c> and <c>}</c>; for <c>axis</c>, one of <c>category</c>,
    /// <c>value</c>, <c>secondaryValue</c>, <c>secondaryCategory</c> and <c>series</c>; for <c>errorBars</c>, <c>x</c> or <c>y</c>.
    /// </param>
    /// <returns>The step.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined kind.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="kind"/> does not take a key, or <paramref name="key"/> is not valid for it.
    /// </exception>
    public static RefStep WithKey(RefStepKind kind, string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        CheckDefined(kind);
        switch (RefGrammar.FormOf(kind))
        {
            case RefArgumentForm.Key:
                if (!RefGrammar.IsRun(key, RefGrammar.IsKeyChar))
                {
                    throw new ArgumentException("A node key is a non-empty run of ASCII letters, digits, '-', '{' and '}'.", nameof(key));
                }

                return new RefStep(kind, 0, 0, key);

            case RefArgumentForm.Axis:
                return new RefStep(
                    kind,
                    0,
                    0,
                    RefGrammar.Find(RefGrammar.AxisNames, key)
                        ?? throw new ArgumentException("An axis is category, value, secondaryValue, secondaryCategory or series.", nameof(key)));

            case RefArgumentForm.Direction:
                return new RefStep(
                    kind,
                    0,
                    0,
                    RefGrammar.Find(RefGrammar.Directions, key) ?? throw new ArgumentException("An error-bar direction is x or y.", nameof(key)));

            default:
                throw new ArgumentException("The step '" + RefGrammar.NameOf(kind) + "' does not take a key.", nameof(kind));
        }
    }

    /// <summary>Creates a cell step, <c>cell:r</c><paramref name="row"/><c>c</c><paramref name="column"/>.</summary>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <returns>The step.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> or <paramref name="column"/> is negative.</exception>
    public static RefStep Cell(int row, int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        return new RefStep(RefStepKind.Cell, (uint)row, column, null);
    }

    /// <summary>Creates a shape step, <c>shape:</c><paramref name="id"/>.</summary>
    /// <param name="id">The shape id, <c>cNvPr@id</c>.</param>
    /// <returns>The step.</returns>
    public static RefStep Shape(uint id)
    {
        return new RefStep(RefStepKind.Shape, id, 0, null);
    }

    /// <summary>Creates a paragraph step, <c>para:</c><paramref name="index"/>.</summary>
    /// <param name="index">The zero-based paragraph index.</param>
    /// <returns>The step.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative.</exception>
    public static RefStep Paragraph(int index)
    {
        return WithIndex(RefStepKind.Paragraph, index);
    }

    /// <summary>Creates a run step, <c>run:</c><paramref name="index"/>.</summary>
    /// <param name="index">The zero-based run index within its paragraph.</param>
    /// <returns>The step.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative.</exception>
    public static RefStep Run(int index)
    {
        return WithIndex(RefStepKind.Run, index);
    }

    /// <summary>Tells whether two steps are equal.</summary>
    /// <param name="left">The left step.</param>
    /// <param name="right">The right step.</param>
    /// <returns><see langword="true"/> when they have the same kind and argument.</returns>
    public static bool operator ==(RefStep left, RefStep right)
    {
        return left.Equals(right);
    }

    /// <summary>Tells whether two steps differ.</summary>
    /// <param name="left">The left step.</param>
    /// <param name="right">The right step.</param>
    /// <returns><see langword="true"/> when they differ in kind or argument.</returns>
    public static bool operator !=(RefStep left, RefStep right)
    {
        return !left.Equals(right);
    }

    /// <summary>Tells whether this step equals another: same kind and argument (keys compare ordinal).</summary>
    /// <param name="other">The other step.</param>
    /// <returns><see langword="true"/> when they are equal.</returns>
    public bool Equals(RefStep other)
    {
        return Kind == other.Kind && _value == other._value && Column == other.Column && string.Equals(Key, other.Key, StringComparison.Ordinal);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is RefStep other && Equals(other);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(Kind, _value, Column, Key is null ? 0 : string.GetHashCode(Key, StringComparison.Ordinal));
    }

    /// <summary>Returns the canonical text of the step, for example <c>shape:4</c>, <c>text</c> or <c>cell:r0c2</c>.</summary>
    /// <returns>The text, without a leading <c>/</c>.</returns>
    public override string ToString()
    {
        return string.Create(FormattedLength, this, static (span, step) => step.WriteTo(span));
    }

    /// <summary>Gets the length of the canonical text, without the leading <c>/</c>.</summary>
    internal int FormattedLength
    {
        get
        {
            int length = RefGrammar.NameOf(Kind).Length;
            switch (RefGrammar.FormOf(Kind))
            {
                case RefArgumentForm.Id:
                case RefArgumentForm.Index:
                    return length + 1 + RefGrammar.DigitCount(_value);
                case RefArgumentForm.Cell:
                    return length + 3 + RefGrammar.DigitCount(_value) + RefGrammar.DigitCount((uint)Column);
                case RefArgumentForm.Key:
                case RefArgumentForm.Axis:
                case RefArgumentForm.Direction:
                    return length + 1 + Key!.Length;
                default:
                    return length;
            }
        }
    }

    /// <summary>Creates a step from parts that the parser has validated.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="value">The id, index or row.</param>
    /// <param name="column">The cell column, or 0.</param>
    /// <param name="key">The key, axis name or direction, or <see langword="null"/>.</param>
    /// <returns>The step.</returns>
    internal static RefStep CreateUnchecked(RefStepKind kind, uint value, int column, string? key)
    {
        return new RefStep(kind, value, column, key);
    }

    /// <summary>Writes the canonical text, without the leading <c>/</c>.</summary>
    /// <param name="destination">The span, at least <see cref="FormattedLength"/> long.</param>
    /// <returns>The number of characters written.</returns>
    internal int WriteTo(Span<char> destination)
    {
        int written = RefGrammar.Write(destination, RefGrammar.NameOf(Kind));
        switch (RefGrammar.FormOf(Kind))
        {
            case RefArgumentForm.Id:
            case RefArgumentForm.Index:
                destination[written++] = ':';
                written += RefGrammar.WriteDigits(destination[written..], _value);
                break;
            case RefArgumentForm.Cell:
                destination[written++] = ':';
                destination[written++] = 'r';
                written += RefGrammar.WriteDigits(destination[written..], _value);
                destination[written++] = 'c';
                written += RefGrammar.WriteDigits(destination[written..], (uint)Column);
                break;
            case RefArgumentForm.Key:
            case RefArgumentForm.Axis:
            case RefArgumentForm.Direction:
                destination[written++] = ':';
                written += RefGrammar.Write(destination[written..], Key!);
                break;
            default:
                break;
        }

        return written;
    }

    private static void CheckDefined(RefStepKind kind)
    {
        if (!RefGrammar.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The value is not a defined step kind.");
        }
    }

    private static void CheckForm(RefStepKind kind, RefArgumentForm form, string mismatch)
    {
        CheckDefined(kind);
        if (RefGrammar.FormOf(kind) != form)
        {
            throw new ArgumentException("The step '" + RefGrammar.NameOf(kind) + "' " + mismatch + ".", nameof(kind));
        }
    }
}
