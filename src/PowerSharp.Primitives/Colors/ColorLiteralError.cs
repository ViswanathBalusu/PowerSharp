// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Colors;

/// <summary>Why <see cref="ColorText.TryParse"/> rejected a color literal.</summary>
public enum ColorLiteralFailure
{
    /// <summary>No failure.</summary>
    None = 0,

    /// <summary>The text is empty or only whitespace.</summary>
    Empty,

    /// <summary>The text is longer than <see cref="ColorText.MaxLiteralLength"/> characters.</summary>
    TooLong,

    /// <summary>A text that starts with '#' does not have 3, 6 or 8 hexadecimal digits.</summary>
    InvalidHex,

    /// <summary>A name is not a theme slot, a preset color or a system color.</summary>
    UnknownName,

    /// <summary>The name after <c>sys:</c> is not a system color.</summary>
    UnknownSystemName,

    /// <summary>A color function is written wrongly, or there is no base color before the transforms.</summary>
    InvalidColor,

    /// <summary>A component of <c>rgb()</c> or <c>hsl()</c> is outside its range.</summary>
    ComponentOutOfRange,

    /// <summary>A call names no transform.</summary>
    UnknownTransform,

    /// <summary>A transform call has no closing parenthesis, a missing or extra argument, or an argument of the wrong type.</summary>
    InvalidTransformCall,

    /// <summary>The argument of a transform is outside the range of the transform.</summary>
    TransformOutOfRange,
}

/// <summary>The failure of a color literal and where it is.</summary>
/// <param name="Failure">The reason.</param>
/// <param name="Position">The zero-based index of the offending part in the text that was given to the parser.</param>
/// <param name="Length">The number of characters of the offending part; 0 when something is missing.</param>
public readonly record struct ColorLiteralError(ColorLiteralFailure Failure, int Position, int Length);
