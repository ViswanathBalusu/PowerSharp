// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Animation;

/// <summary>What a slot of the state stands for.</summary>
internal enum SlotKind
{
    /// <summary>A shape with everything in it.</summary>
    Shape,

    /// <summary>A shape without its text.</summary>
    Background,

    /// <summary>A range of the text of a shape.</summary>
    Text,

    /// <summary>A part of a chart or a diagram.</summary>
    Element,
}

/// <summary>Something whose state the engine follows. It is not changed after the compilation.</summary>
internal sealed class Slot
{
    /// <summary>Gets the ID of the shape.</summary>
    public required uint ShapeId { get; init; }

    /// <summary>Gets what the slot stands for.</summary>
    public required SlotKind Kind { get; init; }

    /// <summary>Gets the start of the text range.</summary>
    public int Start { get; init; }

    /// <summary>Gets the length of the text range.</summary>
    public int Length { get; init; }

    /// <summary>Gets the part of the chart or diagram.</summary>
    public ShapeSubTarget? Element { get; init; }

    /// <summary>Gets the declared place.</summary>
    public required ShapeVariables Declared { get; init; }

    /// <summary>Gets or sets whether the target is there before anything ran.</summary>
    public bool IsInitiallyVisible { get; set; } = true;

    /// <summary>Gets or sets the behavior that <see cref="IsInitiallyVisible"/> comes from, or -1.</summary>
    public int InitialNode { get; set; } = -1;

    /// <summary>Gets or sets the declared color of the fill.</summary>
    public ColorF? FillColor { get; set; }

    /// <summary>Gets or sets the declared color of the line.</summary>
    public ColorF? LineColor { get; set; }

    /// <summary>Gets or sets the declared color of the text.</summary>
    public ColorF? TextColor { get; set; }

    /// <summary>Gets the values before anything ran.</summary>
    /// <returns>The values.</returns>
    public SlotValues Start0()
    {
        return new SlotValues { Place = Declared, ScaleX = 1, ScaleY = 1, Opacity = 1, IsVisible = IsInitiallyVisible };
    }
}

/// <summary>The values of a slot while behaviors are put on top of each other.</summary>
internal struct SlotValues
{
    /// <summary>The place and size.</summary>
    public ShapeVariables Place;

    /// <summary>The horizontal scale.</summary>
    public double ScaleX;

    /// <summary>The vertical scale.</summary>
    public double ScaleY;

    /// <summary>The rotation in degrees.</summary>
    public double Rotation;

    /// <summary>The rotation of the style in degrees.</summary>
    public double StyleRotation;

    /// <summary>The opacity.</summary>
    public double Opacity;

    /// <summary>Whether the target is drawn.</summary>
    public bool IsVisible;

    /// <summary>Whether a scale asked for its contents to be scaled as a picture.</summary>
    public bool? ZoomContents;

    /// <summary>The color of the fill.</summary>
    public ColorF? FillColor;

    /// <summary>The color of the line.</summary>
    public ColorF? LineColor;

    /// <summary>The color of the text.</summary>
    public ColorF? TextColor;

    /// <summary>The color of what was animated before.</summary>
    public ColorF? DimColor;

    /// <summary>The filter.</summary>
    public FilterState? Filter;

    /// <summary>The other attributes.</summary>
    public SortedDictionary<string, AnimatedValue>? Others;

    /// <summary>Gets a number.</summary>
    /// <param name="info">The attribute.</param>
    /// <returns>The number, or NaN when it is not known.</returns>
    public readonly double GetNumber(AttributeInfo info)
    {
        return info.Channel switch
        {
            AttributeChannel.X => Place.X,
            AttributeChannel.Y => Place.Y,
            AttributeChannel.W => Place.W,
            AttributeChannel.H => Place.H,
            AttributeChannel.ScaleX => ScaleX,
            AttributeChannel.ScaleY => ScaleY,
            AttributeChannel.Rotation => Rotation,
            AttributeChannel.StyleRotation => StyleRotation,
            AttributeChannel.Opacity => Opacity,
            _ => Others is not null && Others.TryGetValue(info.Name.Name, out AnimatedValue value) && value.Number is { } number ? number : info.Base,
        };
    }

    /// <summary>Sets a number.</summary>
    /// <param name="info">The attribute.</param>
    /// <param name="value">The number.</param>
    public void SetNumber(AttributeInfo info, double value)
    {
        switch (info.Channel)
        {
            case AttributeChannel.X:
                Place = Place with { X = value };
                break;
            case AttributeChannel.Y:
                Place = Place with { Y = value };
                break;
            case AttributeChannel.W:
                Place = Place with { W = value };
                break;
            case AttributeChannel.H:
                Place = Place with { H = value };
                break;
            case AttributeChannel.ScaleX:
                ScaleX = value;
                break;
            case AttributeChannel.ScaleY:
                ScaleY = value;
                break;
            case AttributeChannel.Rotation:
                Rotation = value;
                break;
            case AttributeChannel.StyleRotation:
                StyleRotation = value;
                break;
            case AttributeChannel.Opacity:
                Opacity = value;
                break;
            default:
                SetOther(info, new AnimatedValue(value));
                break;
        }
    }

    /// <summary>Gets a color.</summary>
    /// <param name="info">The attribute.</param>
    /// <param name="slot">The slot, which knows the declared colors.</param>
    /// <returns>The color, or <see langword="null"/> when it is not known.</returns>
    public readonly ColorF? GetColor(AttributeInfo info, Slot slot)
    {
        return info.Channel switch
        {
            AttributeChannel.FillColor => FillColor ?? slot.FillColor,
            AttributeChannel.LineColor => LineColor ?? slot.LineColor,
            AttributeChannel.TextColor => TextColor ?? slot.TextColor,
            AttributeChannel.DimColor => DimColor,
            _ => Others is not null && Others.TryGetValue(info.Name.Name, out AnimatedValue value) && value.Color is { } color ? Quantization.ToColorF(color) : null,
        };
    }

    /// <summary>Sets a color.</summary>
    /// <param name="info">The attribute.</param>
    /// <param name="color">The color.</param>
    public void SetColor(AttributeInfo info, ColorF color)
    {
        switch (info.Channel)
        {
            case AttributeChannel.FillColor:
                FillColor = color;
                break;
            case AttributeChannel.LineColor:
                LineColor = color;
                break;
            case AttributeChannel.TextColor:
                TextColor = color;
                break;
            case AttributeChannel.DimColor:
                DimColor = color;
                break;
            default:
                SetOther(info, new AnimatedValue(Quantization.ToRgba32(color)));
                break;
        }
    }

    /// <summary>Sets a text or a switch.</summary>
    /// <param name="info">The attribute.</param>
    /// <param name="text">The text.</param>
    public void SetText(AttributeInfo info, string text)
    {
        if (info.Channel == AttributeChannel.Visibility)
        {
            IsVisible = !string.Equals(text, "hidden", System.StringComparison.OrdinalIgnoreCase);
            return;
        }

        SetOther(info, new AnimatedValue(text));
    }

    private void SetOther(AttributeInfo info, AnimatedValue value)
    {
        Others ??= new SortedDictionary<string, AnimatedValue>(System.StringComparer.Ordinal);
        Others[info.Name.Name] = value;
    }
}
