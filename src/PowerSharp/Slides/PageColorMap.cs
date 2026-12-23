// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Themes;

namespace PowerSharp;

// The color maps of the pages (spec 08 section 3.3, FR-THM-121): a master always has one; a slide, a layout and a notes slide have an optional override.
public sealed partial class SlideMaster
{
    // Created on first use, like the theme.
    private ColorMap? _colorMap;

    /// <summary>Gets or sets the color map of the master; setting stores a copy of the value.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>; a master always has a map.</exception>
    public ColorMap ColorMap
    {
        get => Volatile.Read(ref _colorMap) ?? CreateColorMap();
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (!ReferenceEquals(value, Volatile.Read(ref _colorMap)))
            {
                _ = SetChild(ref _colorMap, value.Clone());
            }
        }
    }

    // For readers that must not change the model: the getter above creates the map.
    internal ColorMap? ColorMapOrNull => Volatile.Read(ref _colorMap);

    // Creating the map the master holds for its whole life is not a mutation, so it records nothing.
    private ColorMap CreateColorMap()
    {
        ColorMap created = Adopt(new ColorMap());
        return Interlocked.CompareExchange(ref _colorMap, created, null) ?? created;
    }
}

public sealed partial class NotesMaster
{
    private ColorMap? _colorMap;

    /// <summary>Gets or sets the color map of the notes master; setting stores a copy of the value.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>; a master always has a map.</exception>
    public ColorMap ColorMap
    {
        get => Volatile.Read(ref _colorMap) ?? CreateColorMap();
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (!ReferenceEquals(value, Volatile.Read(ref _colorMap)))
            {
                _ = SetChild(ref _colorMap, value.Clone());
            }
        }
    }

    // For readers that must not change the model: the getter above creates the map.
    internal ColorMap? ColorMapOrNull => Volatile.Read(ref _colorMap);

    private ColorMap CreateColorMap()
    {
        ColorMap created = Adopt(new ColorMap());
        return Interlocked.CompareExchange(ref _colorMap, created, null) ?? created;
    }
}

public sealed partial class HandoutMaster
{
    private ColorMap? _colorMap;

    /// <summary>Gets or sets the color map of the handout master; setting stores a copy of the value.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>; a master always has a map.</exception>
    public ColorMap ColorMap
    {
        get => Volatile.Read(ref _colorMap) ?? CreateColorMap();
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (!ReferenceEquals(value, Volatile.Read(ref _colorMap)))
            {
                _ = SetChild(ref _colorMap, value.Clone());
            }
        }
    }

    // For readers that must not change the model: the getter above creates the map.
    internal ColorMap? ColorMapOrNull => Volatile.Read(ref _colorMap);

    private ColorMap CreateColorMap()
    {
        ColorMap created = Adopt(new ColorMap());
        return Interlocked.CompareExchange(ref _colorMap, created, null) ?? created;
    }
}

public sealed partial class Slide
{
    private ColorMap? _colorMapOverride;

    /// <summary>Gets or sets the color map override of the slide, or <see langword="null"/> to use the inherited map (<c>a:masterClrMapping</c>).</summary>
    public ColorMap? ColorMapOverride
    {
        get => _colorMapOverride;
        set => _ = SetChild(ref _colorMapOverride, value);
    }
}

public sealed partial class SlideLayout
{
    private ColorMap? _colorMapOverride;

    /// <summary>Gets or sets the color map override of the layout, or <see langword="null"/> to use the map of the master.</summary>
    public ColorMap? ColorMapOverride
    {
        get => _colorMapOverride;
        set => _ = SetChild(ref _colorMapOverride, value);
    }
}

public sealed partial class NotesSlide
{
    private ColorMap? _colorMapOverride;

    /// <summary>Gets or sets the color map override of the notes slide, or <see langword="null"/> to use the map of the notes master.</summary>
    public ColorMap? ColorMapOverride
    {
        get => _colorMapOverride;
        set => _ = SetChild(ref _colorMapOverride, value);
    }
}
