// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Animation;

/// <summary>What an attribute changes in the state.</summary>
internal enum AttributeChannel
{
    /// <summary>The horizontal position of the center, as a part of the slide width.</summary>
    X,

    /// <summary>The vertical position of the center, as a part of the slide height.</summary>
    Y,

    /// <summary>The width, as a part of the slide width.</summary>
    W,

    /// <summary>The height, as a part of the slide height.</summary>
    H,

    /// <summary>The horizontal scale.</summary>
    ScaleX,

    /// <summary>The vertical scale.</summary>
    ScaleY,

    /// <summary>The rotation in degrees.</summary>
    Rotation,

    /// <summary>The rotation in degrees that comes on top of <see cref="Rotation"/>.</summary>
    StyleRotation,

    /// <summary>The opacity.</summary>
    Opacity,

    /// <summary>Whether the target is drawn.</summary>
    Visibility,

    /// <summary>The color of the fill.</summary>
    FillColor,

    /// <summary>The color of the line.</summary>
    LineColor,

    /// <summary>The color of the text.</summary>
    TextColor,

    /// <summary>The color of what was animated before.</summary>
    DimColor,

    /// <summary>Another number.</summary>
    Number,

    /// <summary>Another text or switch.</summary>
    Text,

    /// <summary>Another color.</summary>
    Color,
}

/// <summary>What the engine does with an attribute.</summary>
/// <param name="Name">The attribute as the state names it.</param>
/// <param name="Channel">What it changes.</param>
/// <param name="Base">The value without animation of a <see cref="AttributeChannel.Number"/>, or NaN when it is not known.</param>
internal sealed record AttributeInfo(AnimatedAttribute Name, AttributeChannel Channel, double Base = double.NaN)
{
    /// <summary>Gets whether the values are colors.</summary>
    public bool IsColor => Channel is AttributeChannel.FillColor or AttributeChannel.LineColor or AttributeChannel.TextColor or AttributeChannel.DimColor or AttributeChannel.Color;

    /// <summary>Gets whether the values are texts, which change in steps.</summary>
    public bool IsDiscrete => Channel is AttributeChannel.Visibility or AttributeChannel.Text;
}

/// <summary>The attributes that the engine evaluates (spec 20 section 3.10).</summary>
internal static class AttributeCatalog
{
    private static readonly string[] s_factors = ["style.fontSize", "fill.opacity", "stroke.opacity", "shadow.opacity"];
    private static readonly string[] s_amounts = ["xshear", "yshear", "imageData.cropTop", "imageData.cropBottom", "imageData.cropLeft", "imageData.cropRight"];
    private static readonly string[] s_texts =
    [
        "style.fontWeight", "style.fontStyle", "style.fontFamily", "style.textEffectEmboss", "style.textShadow", "style.textTransform", "style.textDecorationUnderline", "style.textEffectOutline", "style.textDecorationLineThrough",
        "fill.type", "fill.on", "stroke.on", "shadow.on", "imageData.grayscale",
    ];

    // After the names, which it reads.
    private static readonly FrozenDictionary<string, AttributeInfo> s_attributes = Create();

    /// <summary>Finds an attribute.</summary>
    /// <param name="attribute">The attribute.</param>
    /// <returns>What the engine does with it, or <see langword="null"/> when it does nothing.</returns>
    public static AttributeInfo? Find(AnimatedAttribute attribute)
    {
        return s_attributes.GetValueOrDefault(attribute.Name);
    }

    private static FrozenDictionary<string, AttributeInfo> Create()
    {
        AttributeInfo[] own =
        [
            Info("ppt_x", AttributeChannel.X), Info("ppt_y", AttributeChannel.Y), Info("ppt_w", AttributeChannel.W), Info("ppt_h", AttributeChannel.H),
            Info("ScaleX", AttributeChannel.ScaleX), Info("ScaleY", AttributeChannel.ScaleY), Info("r", AttributeChannel.Rotation), Info("ppt_r", AttributeChannel.Rotation), Info("style.sRotation", AttributeChannel.Rotation),
            Info("style.rotation", AttributeChannel.StyleRotation), Info("style.opacity", AttributeChannel.Opacity), Info("style.visibility", AttributeChannel.Visibility),
            Info("fillcolor", AttributeChannel.FillColor), Info("fill.color", AttributeChannel.FillColor), Info("stroke.color", AttributeChannel.LineColor), Info("style.color", AttributeChannel.TextColor), Info("ppt_c", AttributeChannel.DimColor),
            Info("shadow.color", AttributeChannel.Color), Info("stroke.weight", AttributeChannel.Number),
        ];
        IEnumerable<AttributeInfo> ones = s_factors.Select(static name => new AttributeInfo(new AnimatedAttribute(name), AttributeChannel.Number, 1));
        IEnumerable<AttributeInfo> zeros = s_amounts.Select(static name => new AttributeInfo(new AnimatedAttribute(name), AttributeChannel.Number, 0));
        IEnumerable<AttributeInfo> texts = s_texts.Select(static name => Info(name, AttributeChannel.Text));
        return own.Concat(ones).Concat(zeros).Concat(texts).ToFrozenDictionary(static info => info.Name.Name, StringComparer.Ordinal);
    }

    private static AttributeInfo Info(string name, AttributeChannel channel)
    {
        return new AttributeInfo(new AnimatedAttribute(name), channel);
    }
}
