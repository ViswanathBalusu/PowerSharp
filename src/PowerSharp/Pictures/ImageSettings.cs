// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Pictures;

/// <summary>
/// What PowerPoint is told to do with the pictures of a presentation when it saves it (spec 14 section 3.3, SR-IMG-030 to SR-IMG-032): the settings of the image size and quality
/// options of the file. Loading, editing and reading the presentation change no picture because of them.
/// </summary>
/// <remarks>The record is an immutable value: change a copy with a <c>with</c> expression and assign it to <see cref="Presentation.ImageSettings"/>.</remarks>
public sealed record ImageSettings
{
    private readonly int? _defaultTargetPpi;

    /// <summary>Gets whether pictures are compressed on save (<c>p:presentation@autoCompressPictures</c>). The default is <see langword="true"/>.</summary>
    public bool AutoCompressPictures { get; init; } = true;

    /// <summary>
    /// Gets the resolution in pixels per inch that pictures are compressed to by default (<c>p14:defaultImageDpi</c>), or <see langword="null"/>, the default, when the presentation states none.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public int? DefaultTargetPpi
    {
        get => _defaultTargetPpi;
        init
        {
            if (value is { } ppi)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(ppi, nameof(DefaultTargetPpi));
            }

            _defaultTargetPpi = value;
        }
    }

    /// <summary>Gets whether the data that undoes picture edits is discarded on save (<c>p14:discardImageEditData</c>). The default is <see langword="false"/>.</summary>
    public bool DiscardEditingData { get; init; }
}
