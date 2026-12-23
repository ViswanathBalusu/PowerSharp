// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.RichText;
using PowerSharp.Themes;

namespace PowerSharp.Charts;

/// <summary>Makes a deep copy of a chart or of a part of one (FR-CHM-415): every value, every child and the preserved content, whose relationship IDs and images the maps translate.</summary>
/// <param name="text">What text and preserved content translate, or <see langword="null"/> to keep all as it is.</param>
/// <param name="mapImages">Translates the images of a format, or <see langword="null"/> to keep them.</param>
/// <param name="onTextCloned">Gets each text body with its copy, or <see langword="null"/>.</param>
internal sealed class ChartCloner(TextCloneMap? text = null, Action<ShapeFormat>? mapImages = null, Action<TextBody, TextBody>? onTextCloned = null)
{
    /// <summary>Gets what text and preserved content translate.</summary>
    public TextCloneMap? Text => text;

    /// <summary>Copies a theme override with its components.</summary>
    /// <param name="source">The override.</param>
    /// <returns>The detached copy.</returns>
    public static ThemeOverride CopyThemeOverride(ThemeOverride source)
    {
        var copy = new ThemeOverride { Colors = source.Colors?.Clone(), Fonts = source.Fonts?.Clone(), Formats = source.Formats?.Clone() };
        ShapeFormat.CopyPreserved(source, copy);
        return copy;
    }

    /// <summary>Copies an element.</summary>
    /// <typeparam name="T">The type of the element.</typeparam>
    /// <param name="source">The element.</param>
    /// <returns>The detached copy.</returns>
    public T Clone<T>(T source)
        where T : ChartElement
    {
        var copy = (T)source.Copy(this);
        copy.ReadChildren = source.ReadChildren;
        copy.ReadExtensions = source.ReadExtensions;
        copy.ReadAttributes = source.ReadAttributes;
        copy.CopyKeptChildren(source, this);
        TextCloning.CopyPreserved(source, copy, text);
        return copy;
    }

    /// <summary>Copies an optional child and gives the copy to its owner, which stores it.</summary>
    /// <typeparam name="T">The type of the child.</typeparam>
    /// <param name="owner">The copy of the owner.</param>
    /// <param name="source">The child, or <see langword="null"/>.</param>
    /// <returns>The copy, or <see langword="null"/>.</returns>
    public T? Child<T>(ChartElement owner, T? source)
        where T : ChartElement
    {
        if (source is null)
        {
            return null;
        }

        T copy = Clone(source);
        copy.AttachTo(owner);
        return copy;
    }

    /// <summary>Copies the elements of a list to an empty one.</summary>
    /// <typeparam name="T">The type of the elements.</typeparam>
    /// <param name="source">The list.</param>
    /// <param name="target">The list of the copy.</param>
    public void Copy<T>(ChartElementList<T> source, ChartElementList<T> target)
        where T : ChartElement
    {
        foreach (T item in source)
        {
            target.AttachLastForRead(Clone(item));
        }
    }

    /// <summary>Translates the images of a copied format.</summary>
    /// <param name="format">The format.</param>
    public void MapImages(ShapeFormat format)
    {
        mapImages?.Invoke(format);
    }

    /// <summary>Copies a text body, and tells the caller, which keeps what the read has beside it.</summary>
    /// <param name="source">The body.</param>
    /// <returns>The detached copy.</returns>
    public TextBody Clone(TextBody source)
    {
        TextBody copy = source.Clone(text);
        onTextCloned?.Invoke(source, copy);
        return copy;
    }
}
