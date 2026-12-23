// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;

namespace PowerSharp.Animation;

/// <summary>The value of an animated attribute that has no property of its own in <see cref="AnimatedState"/>. One of the properties is set.</summary>
public readonly record struct AnimatedValue
{
    /// <summary>Initializes a number.</summary>
    /// <param name="number">The number.</param>
    public AnimatedValue(double number)
    {
        Number = number;
    }

    /// <summary>Initializes a text, such as a font name or <c>true</c>.</summary>
    /// <param name="text">The text.</param>
    public AnimatedValue(string text)
    {
        Text = text;
    }

    /// <summary>Initializes a color.</summary>
    /// <param name="color">The color.</param>
    public AnimatedValue(Rgba32 color)
    {
        Color = color;
    }

    /// <summary>Gets the number, or <see langword="null"/>.</summary>
    public double? Number { get; }

    /// <summary>Gets the text, or <see langword="null"/>.</summary>
    public string? Text { get; }

    /// <summary>Gets the color, or <see langword="null"/>.</summary>
    public Rgba32? Color { get; }
}
