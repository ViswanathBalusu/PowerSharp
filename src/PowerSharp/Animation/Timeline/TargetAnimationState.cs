// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Animation;

/// <summary>The colors that effects give a target; a property is <see langword="null"/> when no effect changes that color. The record is immutable.</summary>
/// <param name="Fill">The color of the fill.</param>
/// <param name="Line">The color of the line.</param>
/// <param name="Text">The color of the text.</param>
/// <param name="Dim">The color of a target that was animated before. It takes the place of the colors of the fill, the line and the text alike, of each that the target has.</param>
public sealed record AnimatedColors(Rgba32? Fill, Rgba32? Line, Rgba32? Text, Rgba32? Dim);

/// <summary>How a target looks at a moment of the show, compared with its declared look (spec 20 section 3.9). The records of this family are immutable and compare by value.</summary>
[ModelHierarchy]
public abstract record AnimatedState
{
    private protected AnimatedState()
    {
    }

    /// <summary>Gets whether the target is drawn.</summary>
    public bool IsVisible { get; init; } = true;

    /// <summary>Gets how far the center is from its declared place, as parts of the slide width and height.</summary>
    public SlidePoint Offset { get; init; }

    /// <summary>Gets the horizontal scale about the center; 1 is the declared width.</summary>
    public double ScaleX { get; init; } = 1;

    /// <summary>Gets the vertical scale about the center; 1 is the declared height.</summary>
    public double ScaleY { get; init; } = 1;

    /// <summary>Gets the rotation about the center that comes on top of the declared one, clockwise.</summary>
    public Angle Rotation { get; init; }

    /// <summary>Gets the opacity from 0 to 1, which goes with the target as a whole.</summary>
    public double Opacity { get; init; } = 1;

    /// <summary>Gets the changed colors, or <see langword="null"/>.</summary>
    public AnimatedColors? Colors { get; init; }

    /// <summary>Gets the filter through which the target comes in or goes out, or <see langword="null"/>.</summary>
    public FilterState? Filter { get; init; }

    /// <summary>Gets whether an effect asks for the contents to be scaled as a picture, or <see langword="null"/> when none says so.</summary>
    public bool? ZoomContents { get; init; }

    /// <summary>
    /// Gets the values of the other animated attributes by the name of the attribute, such as <c>style.fontFamily</c>. The font size, the opacity of fill, line and shadow are factors of the declared values.
    /// </summary>
    public IReadOnlyDictionary<string, AnimatedValue> OtherAttributes { get; init; } = ReadOnlyDictionary<string, AnimatedValue>.Empty;

    /// <summary>Gets whether the target looks as declared.</summary>
    public virtual bool IsStatic => IsVisible && Offset == SlidePoint.Zero && ScaleX == 1 && ScaleY == 1 && Rotation == Angle.Zero && Opacity == 1 && Colors is null && Filter is null && OtherAttributes.Count == 0;

    /// <summary>Compares the values.</summary>
    /// <param name="other">The other state.</param>
    /// <returns>Whether they are equal.</returns>
    public virtual bool Equals(AnimatedState? other)
    {
        return other is not null
            && EqualityContract == other.EqualityContract
            && IsVisible == other.IsVisible
            && Offset == other.Offset
            && ScaleX == other.ScaleX
            && ScaleY == other.ScaleY
            && Rotation == other.Rotation
            && Opacity == other.Opacity
            && Colors == other.Colors
            && Filter == other.Filter
            && ZoomContents == other.ZoomContents
            && OtherAttributes.Count == other.OtherAttributes.Count
            && OtherAttributes.All(pair => other.OtherAttributes.TryGetValue(pair.Key, out AnimatedValue value) && value == pair.Value);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(IsVisible, Offset, ScaleX, ScaleY, Rotation, Opacity, Colors, Filter);
    }
}

/// <summary>How a part of a chart or a diagram looks. The record is immutable.</summary>
/// <param name="Target">The part.</param>
public sealed record ElementAnimationState(ShapeSubTarget Target) : AnimatedState;

/// <summary>How a shape looks. The record is immutable and compares by value.</summary>
public sealed record TargetAnimationState : AnimatedState
{
    /// <summary>Gets the state of the shape without its text, on top of the state of the shape, or <see langword="null"/> when no effect animates it alone.</summary>
    public BackgroundAnimationState? Background { get; init; }

    /// <summary>
    /// Gets the states of the text ranges that effects animate, sorted and without overlaps, on top of the state of the shape. Text outside them looks as the shape does. Their places are offsets like that of the shape, because the
    /// engine knows no layout.
    /// </summary>
    public IReadOnlyList<TextRangeState> TextRanges { get; init; } = ReadOnlyCollection<TextRangeState>.Empty;

    /// <summary>Gets the states of the parts of a chart or diagram, on top of the state of the shape.</summary>
    public IReadOnlyList<ElementAnimationState> Elements { get; init; } = ReadOnlyCollection<ElementAnimationState>.Empty;

    /// <inheritdoc/>
    public override bool IsStatic => base.IsStatic && Background?.IsStatic != false && TextRanges.All(static range => range.IsStatic) && Elements.All(static element => element.IsStatic);

    /// <summary>Compares the values.</summary>
    /// <param name="other">The other state.</param>
    /// <returns>Whether they are equal.</returns>
    public bool Equals(TargetAnimationState? other)
    {
        return base.Equals(other) && Background == other.Background && TextRanges.SequenceEqual(other.TextRanges) && Elements.SequenceEqual(other.Elements);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(base.GetHashCode(), Background, TextRanges.Count, Elements.Count);
    }
}

/// <summary>How a shape without its text looks. The record is immutable.</summary>
public sealed record BackgroundAnimationState : AnimatedState;
