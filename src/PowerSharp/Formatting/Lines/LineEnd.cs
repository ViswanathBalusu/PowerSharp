// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Formatting;

/// <summary>
/// The decoration at one end of a line (<c>a:headEnd</c> or <c>a:tailEnd</c>, FR-FMT-096): its type, its width and its length.
/// </summary>
/// <remarks>
/// The width and the length are kept as declared: <see langword="null"/> means that the file has no <c>w</c> or <c>len</c>
/// attribute, which resolves to <see cref="LineEndSize.Medium"/> (FR-FMT-098). The record is immutable; two ends are equal when
/// all three members are equal. Every member must be a defined member of its enumeration.
/// </remarks>
public sealed record LineEnd
{
    private readonly LineEndType _type;
    private readonly LineEndSize? _width;
    private readonly LineEndSize? _length;

    /// <summary>Initializes a line end.</summary>
    /// <param name="type">The decoration.</param>
    /// <param name="width">The decoration width, or <see langword="null"/> when not declared.</param>
    /// <param name="length">The decoration length, or <see langword="null"/> when not declared.</param>
    /// <exception cref="ArgumentOutOfRangeException">A value is not a defined member of its enumeration.</exception>
    /// <remarks>Part of the mapping of <c>a:headEnd</c> and <c>a:tailEnd</c> (ECMA-376 Part 1).</remarks>
    public LineEnd(LineEndType type, LineEndSize? width = null, LineEndSize? length = null)
    {
        LineValidation.RequireDefined(type, nameof(type));
        LineValidation.RequireDefined(width, nameof(width));
        LineValidation.RequireDefined(length, nameof(length));
        _type = type;
        _width = width;
        _length = length;
    }

    /// <summary>Gets the decoration (<c>type</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value assigned in an object initializer or <see langword="with"/> expression is not a defined member.</exception>
    /// <remarks>Part of the mapping of <c>a:headEnd</c> and <c>a:tailEnd</c> (ECMA-376 Part 1).</remarks>
    public LineEndType Type
    {
        get => _type;
        init
        {
            LineValidation.RequireDefined(value, nameof(value));
            _type = value;
        }
    }

    /// <summary>Gets the decoration width (<c>w</c>), or <see langword="null"/> when not declared.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value assigned in an object initializer or <see langword="with"/> expression is not a defined member.</exception>
    /// <remarks>Part of the mapping of <c>a:headEnd</c> and <c>a:tailEnd</c> (ECMA-376 Part 1).</remarks>
    public LineEndSize? Width
    {
        get => _width;
        init
        {
            LineValidation.RequireDefined(value, nameof(value));
            _width = value;
        }
    }

    /// <summary>Gets the decoration length (<c>len</c>), or <see langword="null"/> when not declared.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value assigned in an object initializer or <see langword="with"/> expression is not a defined member.</exception>
    /// <remarks>Part of the mapping of <c>a:headEnd</c> and <c>a:tailEnd</c> (ECMA-376 Part 1).</remarks>
    public LineEndSize? Length
    {
        get => _length;
        init
        {
            LineValidation.RequireDefined(value, nameof(value));
            _length = value;
        }
    }

    /// <summary>Deconstructs the line end into its members.</summary>
    /// <param name="type">The decoration.</param>
    /// <param name="width">The decoration width.</param>
    /// <param name="length">The decoration length.</param>
    /// <remarks>Part of the mapping of <c>a:headEnd</c> and <c>a:tailEnd</c> (ECMA-376 Part 1).</remarks>
    public void Deconstruct(out LineEndType type, out LineEndSize? width, out LineEndSize? length)
    {
        type = _type;
        width = _width;
        length = _length;
    }
}
